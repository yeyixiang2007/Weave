#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Weave.Contracts;
using Weave.GameData;
using Weave.Simulation;
using PlatformStatus = Weave.Simulation.StatusEffects;

namespace Weave.ReferenceCombat
{
    public sealed class ReferenceCombatRuleSet :
        ISimulationRuleSet<ReferenceCombatState, ReferenceCombatCommand>,
        ITransactionalSimulationRuleSet<ReferenceCombatState>
    {
        private static readonly EntityId Hero = new EntityId(10);
        private static readonly EntityId Rival = new EntityId(20);
        private readonly ContentRegistry _content;
        private readonly ContentId _combatDefinitionId;
        private readonly int _effectOperationBudget;
        private readonly int _effectRecursionBudget;
        private readonly PlatformStatus.StatusEffectSystem _statusEffects;
        private readonly IReadOnlyList<ICombatEventHandler> _handlers;
        private readonly HashSet<long> _deliveredEvents = new HashSet<long>();
        private readonly SingleWriterGuard _runtimeNoteWriter = new SingleWriterGuard();
        private readonly BackgroundResultMailbox<string> _runtimeNotes = new BackgroundResultMailbox<string>();

        public ReferenceCombatRuleSet(
            ContentRegistry content,
            ContentId combatDefinitionId,
            int effectOperationBudget,
            int effectRecursionBudget,
            IReadOnlyList<ICombatEventHandler>? handlers = null)
        {
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _combatDefinitionId = combatDefinitionId;
            _effectOperationBudget = effectOperationBudget;
            _effectRecursionBudget = effectRecursionBudget;
            _statusEffects = new PlatformStatus.StatusEffectSystem(effectOperationBudget, effectOperationBudget, effectRecursionBudget);
            var sortedHandlers = new List<ICombatEventHandler>(handlers ?? Array.Empty<ICombatEventHandler>());
            sortedHandlers.Sort((left, right) => string.CompareOrdinal(left.StableKey, right.StableKey));
            for (var index = 1; index < sortedHandlers.Count; index++)
            {
                if (string.Equals(sortedHandlers[index - 1].StableKey, sortedHandlers[index].StableKey, StringComparison.Ordinal))
                {
                    throw new ArgumentException("Runtime handler stable keys must be unique.", nameof(handlers));
                }
            }

            _handlers = sortedHandlers;
        }

        public EffectBudgetDiagnostic? LastBudgetDiagnostic { get; private set; }

        public List<RuntimeHandlerFailure> RuntimeHandlerFailures { get; } = new List<RuntimeHandlerFailure>();

        public List<string> SynchronizedRuntimeNotes { get; } = new List<string>();

        public void PostRuntimeNote(string stableKey, string note)
        {
            if (note == null)
            {
                throw new ArgumentNullException(nameof(note));
            }

            _runtimeNotes.Post(stableKey, note);
        }

        public ReferenceCombatState CreateState(SimulationSession session)
        {
            var verified = _content.VerifyForExecution(new GameDataVersion(session.Version.GameDataVersion));
            if (!verified.IsSuccess)
            {
                throw new InvalidOperationException(verified.Error.Code + ": " + verified.Error.Message);
            }

            var combat = Resolve<CombatDefinition>(_combatDefinitionId);
            var state = new ReferenceCombatState();
            state.AddCombatant(Hero, combat.HeroHealth);
            state.AddCombatant(Rival, combat.RivalHealth);
            return state;
        }

        public void Start(ReferenceCombatState state, SimulationContext context)
        {
        }

        public void Stop(ReferenceCombatState state, SimulationContext context)
        {
        }

        public CommandApplication ApplyCommand(
            ReferenceCombatState state,
            ReferenceCombatCommand command,
            SimulationContext context)
        {
            LastBudgetDiagnostic = null;
            var draft = state.Copy();
            if (command is StrikeCommand strike)
            {
                if (!draft.HasCombatant(strike.Attacker) || !draft.HasCombatant(strike.Target))
                {
                    return CommandApplication.Rejected("combatant.missing");
                }

                var damage = ResolveDamage(draft, strike);
                var target = draft.GetCombatant(strike.Target);
                target.Health = Math.Max(0, target.Health - damage);
                AddEvent(draft, context.Tick.Value, CombatEventKind.StrikeResolved, strike.Target, _combatDefinitionId, damage);
                var combat = Resolve<CombatDefinition>(_combatDefinitionId);
                if (!TryApplyEffectTree(draft, strike.Attacker, strike.Target, combat.StrikeEffect, context))
                {
                    return CommandApplication.Rejected("effect.budget.exhausted");
                }
            }
            else if (command is ApplyStatusCommand apply)
            {
                if (!draft.HasCombatant(apply.Source) || !draft.HasCombatant(apply.Target))
                {
                    return CommandApplication.Rejected("combatant.missing");
                }

                if (!TryApplyEffectTree(draft, apply.Source, apply.Target, apply.EffectId, context))
                {
                    return CommandApplication.Rejected("effect.budget.exhausted");
                }
            }
            else
            {
                return CommandApplication.Rejected("command.unsupported");
            }

            state.ReplaceWith(draft);
            return CommandApplication.Applied();
        }

        public void AdvancePhase(ReferenceCombatState state, TickPhase phase, SimulationContext context)
        {
            if (phase == TickPhase.ScheduledEffects)
            {
                AdvanceEffects(state, context);
            }
            else if (phase == TickPhase.BackgroundSynchronization)
            {
                DeliverRuntimeHandlers(state);
                SynchronizedRuntimeNotes.AddRange(
                    _runtimeNotes.DrainAtSynchronizationPoint(_runtimeNoteWriter));
            }
        }

        public byte[] EncodeCanonicalState(ReferenceCombatState state)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(state.NextEventSequence);
            writer.Write(state.Combatants.Count);
            foreach (var pair in state.CombatantEntries())
            {
                writer.Write(pair.Key.Value);
                writer.Write(pair.Value.Health);
            }

            var effects = SortedEffects(state.EffectEntries());
            writer.Write(effects.Count);
            foreach (var effect in effects)
            {
                writer.Write(effect.DefinitionId.Value);
                writer.Write(effect.Source.Value);
                writer.Write(effect.Target.Value);
                writer.Write(effect.Stacks);
                writer.Write(effect.RemainingTicks);
            }

            writer.Write(state.EventCount);
            foreach (var combatEvent in state.EventEntries())
            {
                writer.Write(combatEvent.Sequence);
                writer.Write(combatEvent.Tick);
                writer.Write((int)combatEvent.Kind);
                writer.Write(combatEvent.Target.Value);
                writer.Write(combatEvent.ContentId.Value ?? string.Empty);
                writer.Write(combatEvent.Amount);
            }

            writer.Flush();
            return stream.ToArray();
        }

        public ReferenceCombatState CopyStateForSnapshot(ReferenceCombatState state) => state.Copy();

        public void RestoreState(ReferenceCombatState target, ReferenceCombatState checkpoint) =>
            target.ReplaceWith(checkpoint);

        private bool TryApplyEffectTree(
            ReferenceCombatState draft,
            EntityId source,
            EntityId target,
            ContentId rootEffect,
            SimulationContext context)
        {
            EnsurePlatformEffects(draft, context.Tick.Value);
            var result = _statusEffects.Apply(
                new PlatformStatus.StatusApplyRequest(rootEffect, source, target, rootEffect.Value),
                new CombatStatusRuntime(this, draft, context.Tick.Value),
                context);
            SyncLegacyEffects(draft, context.Tick.Value);
            if (!result.Succeeded)
            {
                LastBudgetDiagnostic = new EffectBudgetDiagnostic(rootEffect, target, _effectRecursionBudget, result.Operations);
            }
            return result.Succeeded;
        }

        private void AdvanceEffects(ReferenceCombatState state, SimulationContext context)
        {
            var draft = state.Copy();
            EnsurePlatformEffects(draft, context.Tick.Value - 1);
            _statusEffects.Advance(new CombatStatusRuntime(this, draft, context.Tick.Value), context);
            SyncLegacyEffects(draft, context.Tick.Value);
            state.ReplaceWith(draft);
        }

        private void EnsurePlatformEffects(ReferenceCombatState state, long tick)
        {
            if (state.PlatformStatusEffects.Instances.Count != 0 || state.Effects.Count == 0) return;
            var snapshots = new List<PlatformStatus.StatusEffectSnapshot>();
            ulong sequence = 0;
            foreach (var effect in SortedEffects(state.EffectEntries()))
            {
                snapshots.Add(new PlatformStatus.StatusEffectSnapshot(++sequence, effect.DefinitionId, effect.Source, effect.Target, effect.Stacks, tick, checked(tick + effect.RemainingTicks), checked(tick + 1)));
            }
            state.PlatformStatusEffects.Restore(snapshots);
        }

        private static void SyncLegacyEffects(ReferenceCombatState state, long tick)
        {
            var effects = new List<ActiveStatusEffect>();
            foreach (var status in state.PlatformStatusEffects.Instances)
            {
                var remaining = status.ExpiresAtTick == long.MaxValue ? int.MaxValue : checked((int)Math.Max(0, status.ExpiresAtTick - tick));
                effects.Add(new ActiveStatusEffect(status.DefinitionId, status.Source, status.Owner, status.Stacks, remaining));
            }
            state.ReplaceEffects(SortedEffects(effects));
        }

        private PlatformStatus.StatusEffectDefinition ResolvePlatformStatus(ContentId id)
        {
            var definition = Resolve<StatusEffectDefinition>(id);
            var actions = new List<PlatformStatus.StatusActionDefinition>();
            if (definition.TriggeredEffect.HasValue) actions.Add(new PlatformStatus.StatusActionDefinition(PlatformStatus.StatusActionKind.ApplyStatus, definition.TriggeredEffect, 0, "reference-combat.triggered"));
            var triggers = new List<PlatformStatus.StatusTriggerDefinition>();
            if (actions.Count > 0)
            {
                triggers.Add(new PlatformStatus.StatusTriggerDefinition(PlatformStatus.StatusSignalKind.Applied, null, 0, actions));
                triggers.Add(new PlatformStatus.StatusTriggerDefinition(PlatformStatus.StatusSignalKind.Refreshed, null, 0, actions));
            }
            if (definition.PeriodicDamage != 0) triggers.Add(new PlatformStatus.StatusTriggerDefinition(PlatformStatus.StatusSignalKind.Interval, null, 0, new[] { new PlatformStatus.StatusActionDefinition(PlatformStatus.StatusActionKind.InvokeOperation, new ContentId("reference-combat.periodic-damage"), 0, "reference-combat.periodic-damage") }));
            return new PlatformStatus.StatusEffectDefinition(id, PlatformStatus.StatusLifetimeKind.FixedTicks, definition.DurationTicks, definition.PeriodicDamage == 0 ? 0 : 1, PlatformStatus.StatusStackingPolicy.AddStacks, definition.MaximumStacks, Array.Empty<PlatformStatus.StatusModifier>(), triggers);
        }

        private sealed class CombatStatusRuntime : PlatformStatus.IStatusEffectRuntime
        {
            private readonly ReferenceCombatRuleSet _ruleSet; private readonly ReferenceCombatState _state; private readonly long _tick;
            public CombatStatusRuntime(ReferenceCombatRuleSet ruleSet, ReferenceCombatState state, long tick) { _ruleSet = ruleSet; _state = state; _tick = tick; }
            public PlatformStatus.StatusEffectState StatusEffects => _state.PlatformStatusEffects;
            public PlatformStatus.StatusEffectDefinition ResolveStatus(ContentId definitionId) => _ruleSet.ResolvePlatformStatus(definitionId);
            public bool Exists(EntityId entity) => _state.HasCombatant(entity);
            public void Execute(in PlatformStatus.StatusOperationRequest request)
            {
                if (!request.OperationId.Equals(new ContentId("reference-combat.periodic-damage"))) throw new InvalidOperationException("Unsupported reference combat status operation.");
                foreach (var effect in _state.PlatformStatusEffects.Instances)
                {
                    if (!effect.Id.Equals(request.InstanceId)) continue;
                    var definition = _ruleSet.Resolve<StatusEffectDefinition>(effect.DefinitionId);
                    var amount = checked(definition.PeriodicDamage * effect.Stacks);
                    if (_state.TryGetCombatant(effect.Owner, out var target)) { target.Health = Math.Max(0, target.Health - amount); AddEvent(_state, _tick, CombatEventKind.PeriodicDamage, effect.Owner, effect.DefinitionId, amount); }
                    return;
                }
            }
            public void Emit(in PlatformStatus.StatusSignal signal)
            {
                if (signal.Kind != PlatformStatus.StatusSignalKind.Applied && signal.Kind != PlatformStatus.StatusSignalKind.Refreshed && signal.Kind != PlatformStatus.StatusSignalKind.Expired) return;
                foreach (var effect in _state.PlatformStatusEffects.Instances)
                {
                    if (effect.Id.Value != (ulong)signal.Sequence) continue;
                    var kind = signal.Kind == PlatformStatus.StatusSignalKind.Applied ? CombatEventKind.StatusApplied : signal.Kind == PlatformStatus.StatusSignalKind.Refreshed ? CombatEventKind.StatusRefreshed : CombatEventKind.StatusExpired;
                    AddEvent(_state, _tick, kind, effect.Owner, effect.DefinitionId, signal.Kind == PlatformStatus.StatusSignalKind.Expired ? 0 : effect.Stacks);
                    return;
                }
            }
        }

        private int ResolveDamage(ReferenceCombatState state, StrikeCommand command)
        {
            var resolved = new List<ResolvedModifier>();
            foreach (var effect in state.EffectEntries())
            {
                if (!effect.Source.Equals(command.Attacker) && !effect.Target.Equals(command.Target))
                {
                    continue;
                }

                foreach (var modifier in Resolve<StatusEffectDefinition>(effect.DefinitionId).Modifiers)
                {
                    resolved.Add(new ResolvedModifier(modifier, effect));
                }
            }

            resolved.Sort(ResolvedModifierComparer.Instance);
            decimal amount = command.BaseDamage;
            var percentAdd = 0;
            for (var index = 0; index < resolved.Count; index++)
            {
                var item = resolved[index];
                var scaled = checked(item.Modifier.Value * item.Effect.Stacks);
                switch (item.Modifier.Stage)
                {
                    case ModifierStage.Base:
                        amount = scaled;
                        break;
                    case ModifierStage.Flat:
                        amount += scaled;
                        break;
                    case ModifierStage.PercentAdd:
                        percentAdd = checked(percentAdd + scaled);
                        break;
                    case ModifierStage.PercentMultiply:
                        amount *= (10000m + scaled) / 10000m;
                        break;
                    case ModifierStage.Clamp:
                        amount = scaled < 0 ? Math.Max(amount, -scaled) : Math.Min(amount, scaled);
                        break;
                    case ModifierStage.Override:
                        amount = scaled;
                        break;
                }

                if (item.Modifier.Stage == ModifierStage.PercentAdd
                    && (index == resolved.Count - 1 || resolved[index + 1].Modifier.Stage != ModifierStage.PercentAdd))
                {
                    amount *= (10000m + percentAdd) / 10000m;
                }
            }

            return Math.Max(0, decimal.ToInt32(decimal.Truncate(amount)));
        }

        private void DeliverRuntimeHandlers(ReferenceCombatState state)
        {
            foreach (var combatEvent in state.EventEntries())
            {
                if (!_deliveredEvents.Add(combatEvent.Sequence))
                {
                    continue;
                }

                foreach (var handler in _handlers)
                {
                    try
                    {
                        handler.Handle(combatEvent);
                    }
                    catch (Exception exception)
                    {
                        RuntimeHandlerFailures.Add(new RuntimeHandlerFailure(
                            combatEvent.Sequence,
                            handler.GetType().FullName ?? handler.GetType().Name,
                            exception.Message));
                    }
                }
            }
        }

        private static List<ActiveStatusEffect> SortedEffects(IEnumerable<ActiveStatusEffect> effects)
        {
            var sorted = new List<ActiveStatusEffect>(effects);
            sorted.Sort((left, right) =>
            {
                var definition = left.DefinitionId.CompareTo(right.DefinitionId);
                if (definition != 0)
                {
                    return definition;
                }

                var target = left.Target.CompareTo(right.Target);
                return target != 0 ? target : left.Source.CompareTo(right.Source);
            });
            return sorted;
        }

        private static void AddEvent(
            ReferenceCombatState state,
            long tick,
            CombatEventKind kind,
            EntityId target,
            ContentId contentId,
            int amount)
        {
            var sequence = state.NextEventSequence++;
            state.AddEvent(new CombatEvent(sequence, tick, kind, target, contentId, amount));
        }

        private TDefinition Resolve<TDefinition>(ContentId id)
            where TDefinition : Definition
        {
            var resolved = _content.Resolve<TDefinition>(id);
            if (!resolved.IsSuccess)
            {
                throw new InvalidOperationException(resolved.Error.Code + ": " + resolved.Error.Message);
            }

            return resolved.Value;
        }

        private readonly struct ResolvedModifier : IEquatable<ResolvedModifier>
        {
            public ResolvedModifier(DamageModifier modifier, ActiveStatusEffect effect)
            {
                Modifier = modifier;
                Effect = effect;
            }

            public DamageModifier Modifier { get; }

            public ActiveStatusEffect Effect { get; }

            public bool Equals(ResolvedModifier other) =>
                Modifier.Stage == other.Modifier.Stage
                && Modifier.Priority == other.Modifier.Priority
                && string.Equals(Modifier.StableKey, other.Modifier.StableKey, StringComparison.Ordinal)
                && Effect.DefinitionId.Equals(other.Effect.DefinitionId)
                && Effect.Source.Equals(other.Effect.Source)
                && Effect.Target.Equals(other.Effect.Target);

            public override bool Equals(object? obj) => obj is ResolvedModifier other && Equals(other);

            public override int GetHashCode() => Modifier.StableKey.GetHashCode();
        }

        private sealed class ResolvedModifierComparer : IComparer<ResolvedModifier>
        {
            public static readonly ResolvedModifierComparer Instance = new ResolvedModifierComparer();

            public int Compare(ResolvedModifier left, ResolvedModifier right)
            {
                var modifier = DamageModifierComparer.Instance.Compare(left.Modifier, right.Modifier);
                if (modifier != 0)
                {
                    return modifier;
                }

                var definition = left.Effect.DefinitionId.CompareTo(right.Effect.DefinitionId);
                if (definition != 0)
                {
                    return definition;
                }

                var target = left.Effect.Target.CompareTo(right.Effect.Target);
                return target != 0 ? target : left.Effect.Source.CompareTo(right.Effect.Source);
            }
        }
    }
}
