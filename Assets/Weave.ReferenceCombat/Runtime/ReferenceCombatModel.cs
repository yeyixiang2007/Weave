#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Weave.Contracts;
using Weave.Simulation.StatusEffects;

namespace Weave.ReferenceCombat
{
    public abstract class ReferenceCombatCommand : ICommand
    {
        protected ReferenceCombatCommand(CommandMetadata metadata)
        {
            Metadata = metadata;
        }

        public CommandMetadata Metadata { get; }
    }

    public sealed class StrikeCommand : ReferenceCombatCommand
    {
        public StrikeCommand(CommandMetadata metadata, EntityId attacker, EntityId target, int baseDamage)
            : base(metadata)
        {
            if (baseDamage < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(baseDamage));
            }

            Attacker = attacker;
            Target = target;
            BaseDamage = baseDamage;
        }

        public EntityId Attacker { get; }

        public EntityId Target { get; }

        public int BaseDamage { get; }
    }

    public sealed class ApplyStatusCommand : ReferenceCombatCommand
    {
        public ApplyStatusCommand(CommandMetadata metadata, EntityId source, EntityId target, ContentId effectId)
            : base(metadata)
        {
            Source = source;
            Target = target;
            EffectId = effectId;
        }

        public EntityId Source { get; }

        public EntityId Target { get; }

        public ContentId EffectId { get; }
    }

    public sealed class CombatantState
    {
        private readonly int _writerThreadId;
        private int _health;

        internal CombatantState(EntityId id, int health)
        {
            _writerThreadId = Thread.CurrentThread.ManagedThreadId;
            Id = id;
            _health = health;
        }

        public EntityId Id { get; }

        public int Health
        {
            get => _health;
            internal set
            {
                VerifyWriter();
                _health = value;
            }
        }

        private void VerifyWriter()
        {
            if (Thread.CurrentThread.ManagedThreadId != _writerThreadId)
            {
                throw new InvalidOperationException("Combatant state can only be changed by its owning thread.");
            }
        }
    }

    public sealed class ActiveStatusEffect
    {
        private readonly int _writerThreadId;
        private int _stacks;
        private int _remainingTicks;

        internal ActiveStatusEffect(ContentId definitionId, EntityId source, EntityId target, int stacks, int remainingTicks)
        {
            _writerThreadId = Thread.CurrentThread.ManagedThreadId;
            DefinitionId = definitionId;
            Source = source;
            Target = target;
            _stacks = stacks;
            _remainingTicks = remainingTicks;
        }

        public ContentId DefinitionId { get; }

        public EntityId Source { get; }

        public EntityId Target { get; }

        public int Stacks
        {
            get => _stacks;
            internal set
            {
                VerifyWriter();
                _stacks = value;
            }
        }

        public int RemainingTicks
        {
            get => _remainingTicks;
            internal set
            {
                VerifyWriter();
                _remainingTicks = value;
            }
        }

        private void VerifyWriter()
        {
            if (Thread.CurrentThread.ManagedThreadId != _writerThreadId)
            {
                throw new InvalidOperationException("Status effect state can only be changed by its owning thread.");
            }
        }
    }

    public enum CombatEventKind
    {
        StrikeResolved,
        StatusApplied,
        StatusRefreshed,
        PeriodicDamage,
        StatusExpired
    }

    public readonly struct CombatEvent
    {
        public CombatEvent(long sequence, long tick, CombatEventKind kind, EntityId target, ContentId contentId, int amount)
        {
            Sequence = sequence;
            Tick = tick;
            Kind = kind;
            Target = target;
            ContentId = contentId;
            Amount = amount;
        }

        public long Sequence { get; }

        public long Tick { get; }

        public CombatEventKind Kind { get; }

        public EntityId Target { get; }

        public ContentId ContentId { get; }

        public int Amount { get; }
    }

    public sealed class ReferenceCombatState
    {
        private readonly int _writerThreadId;
        private readonly SortedDictionary<EntityId, CombatantState> _combatants = new SortedDictionary<EntityId, CombatantState>();
        private readonly List<ActiveStatusEffect> _effects = new List<ActiveStatusEffect>();
        private readonly List<CombatEvent> _events = new List<CombatEvent>();
        private readonly System.Collections.ObjectModel.ReadOnlyDictionary<EntityId, CombatantState> _combatantView;
        private readonly System.Collections.ObjectModel.ReadOnlyCollection<ActiveStatusEffect> _effectView;
        private readonly System.Collections.ObjectModel.ReadOnlyCollection<CombatEvent> _eventView;
        private long _nextEventSequence;

        public ReferenceCombatState()
        {
            _writerThreadId = Thread.CurrentThread.ManagedThreadId;
            _combatantView = new System.Collections.ObjectModel.ReadOnlyDictionary<EntityId, CombatantState>(_combatants);
            _effectView = _effects.AsReadOnly();
            _eventView = _events.AsReadOnly();
        }

        public IReadOnlyDictionary<EntityId, CombatantState> Combatants => _combatantView;

        public IReadOnlyList<ActiveStatusEffect> Effects => _effectView;

        public IReadOnlyList<CombatEvent> Events => _eventView;

        internal StatusEffectState PlatformStatusEffects { get; } = new StatusEffectState();

        internal void AddCombatant(EntityId id, int health)
        {
            VerifyWriter();
            _combatants.Add(id, new CombatantState(id, health));
        }

        internal bool HasCombatant(EntityId id)
        {
            VerifyWriter();
            return _combatants.ContainsKey(id);
        }

        internal CombatantState GetCombatant(EntityId id)
        {
            VerifyWriter();
            return _combatants[id];
        }

        internal bool TryGetCombatant(EntityId id, out CombatantState combatant)
        {
            VerifyWriter();
            if (_combatants.TryGetValue(id, out var found))
            {
                combatant = found;
                return true;
            }

            combatant = null!;
            return false;
        }

        internal IReadOnlyList<KeyValuePair<EntityId, CombatantState>> CombatantEntries()
        {
            VerifyWriter();
            return new List<KeyValuePair<EntityId, CombatantState>>(_combatants);
        }

        internal ActiveStatusEffect? FindEffect(ContentId definitionId, EntityId target)
        {
            VerifyWriter();
            return _effects.Find(effect => effect.DefinitionId.Equals(definitionId) && effect.Target.Equals(target));
        }

        internal void AddEffect(ActiveStatusEffect effect)
        {
            VerifyWriter();
            _effects.Add(effect);
        }

        internal void RemoveEffect(ActiveStatusEffect effect)
        {
            VerifyWriter();
            _effects.Remove(effect);
        }

        internal void ReplaceEffects(IEnumerable<ActiveStatusEffect> effects)
        {
            VerifyWriter();
            _effects.Clear();
            _effects.AddRange(effects);
        }

        internal IReadOnlyList<ActiveStatusEffect> EffectEntries()
        {
            VerifyWriter();
            return _effects.ToArray();
        }

        internal int EventCount
        {
            get
            {
                VerifyWriter();
                return _events.Count;
            }
        }

        internal IReadOnlyList<CombatEvent> EventEntries()
        {
            VerifyWriter();
            return _events.ToArray();
        }

        internal void AddEvent(CombatEvent combatEvent)
        {
            VerifyWriter();
            _events.Add(combatEvent);
        }

        internal long NextEventSequence
        {
            get => _nextEventSequence;
            set
            {
                VerifyWriter();
                _nextEventSequence = value;
            }
        }

        internal ReferenceCombatState Copy()
        {
            var copy = new ReferenceCombatState { NextEventSequence = NextEventSequence };
            foreach (var pair in _combatants)
            {
                copy._combatants.Add(pair.Key, new CombatantState(pair.Key, pair.Value.Health));
            }

            foreach (var effect in _effects)
            {
                copy._effects.Add(new ActiveStatusEffect(
                    effect.DefinitionId,
                    effect.Source,
                    effect.Target,
                    effect.Stacks,
                    effect.RemainingTicks));
            }

            copy.PlatformStatusEffects.Restore(PlatformStatusEffects);

            copy._events.AddRange(_events);
            return copy;
        }

        internal void ReplaceWith(ReferenceCombatState source)
        {
            VerifyWriter();
            _combatants.Clear();
            _effects.Clear();
            _events.Clear();
            NextEventSequence = source.NextEventSequence;
            foreach (var pair in source._combatants)
            {
                _combatants.Add(pair.Key, new CombatantState(pair.Key, pair.Value.Health));
            }

            foreach (var effect in source._effects)
            {
                _effects.Add(new ActiveStatusEffect(
                    effect.DefinitionId,
                    effect.Source,
                    effect.Target,
                    effect.Stacks,
                    effect.RemainingTicks));
            }

            PlatformStatusEffects.Restore(source.PlatformStatusEffects);

            _events.AddRange(source._events);
        }

        private void VerifyWriter()
        {
            if (Thread.CurrentThread.ManagedThreadId != _writerThreadId)
            {
                throw new InvalidOperationException("Combat state can only be changed by its owning thread.");
            }
        }
    }

    public readonly struct EffectBudgetDiagnostic
    {
        public EffectBudgetDiagnostic(ContentId effectId, EntityId target, int recursionDepth, int consumedOperations)
        {
            EffectId = effectId;
            Target = target;
            RecursionDepth = recursionDepth;
            ConsumedOperations = consumedOperations;
        }

        public ContentId EffectId { get; }

        public EntityId Target { get; }

        public int RecursionDepth { get; }

        public int ConsumedOperations { get; }
    }

    public interface ICombatEventHandler
    {
        string StableKey { get; }

        void Handle(CombatEvent combatEvent);
    }

    public readonly struct RuntimeHandlerFailure
    {
        public RuntimeHandlerFailure(long eventSequence, string handlerName, string message)
        {
            EventSequence = eventSequence;
            HandlerName = handlerName;
            Message = message;
        }

        public long EventSequence { get; }

        public string HandlerName { get; }

        public string Message { get; }
    }
}
