#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Simulation.StatusEffects
{
    public sealed class StatusEffectInstance
    {
        internal StatusEffectInstance(StatusInstanceId id, ContentId definitionId, EntityId source, EntityId owner, int stacks, long appliedTick, long expiresAtTick, long nextIntervalTick)
        { Id = id; DefinitionId = definitionId; Source = source; Owner = owner; Stacks = stacks; AppliedTick = appliedTick; ExpiresAtTick = expiresAtTick; NextIntervalTick = nextIntervalTick; }
        public StatusInstanceId Id { get; }
        public ContentId DefinitionId { get; }
        public EntityId Source { get; }
        public EntityId Owner { get; }
        public int Stacks { get; internal set; }
        public long AppliedTick { get; }
        public long ExpiresAtTick { get; internal set; }
        public long NextIntervalTick { get; internal set; }
    }

    public sealed class StatusEffectState
    {
        private readonly List<StatusEffectInstance> _instances = new List<StatusEffectInstance>();
        public IReadOnlyList<StatusEffectInstance> Instances => _instances.AsReadOnly();
        public ulong NextInstanceSequence { get; private set; }
        internal StatusEffectInstance Add(ContentId id, EntityId source, EntityId owner, int stacks, long tick, long expires, long nextInterval) { var instance = new StatusEffectInstance(new StatusInstanceId(++NextInstanceSequence), id, source, owner, stacks, tick, expires, nextInterval); _instances.Add(instance); return instance; }
        internal void Remove(StatusEffectInstance instance) => _instances.Remove(instance);
        public StatusEffectState Copy()
        { var copy = new StatusEffectState { NextInstanceSequence = NextInstanceSequence }; foreach (var value in _instances) copy._instances.Add(new StatusEffectInstance(value.Id, value.DefinitionId, value.Source, value.Owner, value.Stacks, value.AppliedTick, value.ExpiresAtTick, value.NextIntervalTick)); return copy; }
        public void Restore(StatusEffectState source) { if (source == null) throw new ArgumentNullException(nameof(source)); _instances.Clear(); NextInstanceSequence = source.NextInstanceSequence; foreach (var value in source._instances) _instances.Add(new StatusEffectInstance(value.Id, value.DefinitionId, value.Source, value.Owner, value.Stacks, value.AppliedTick, value.ExpiresAtTick, value.NextIntervalTick)); }
        public void Restore(IEnumerable<StatusEffectSnapshot> snapshots)
        {
            if (snapshots == null) throw new ArgumentNullException(nameof(snapshots));
            _instances.Clear(); NextInstanceSequence = 0;
            foreach (var snapshot in snapshots)
            {
                var id = new StatusInstanceId(snapshot.InstanceSequence);
                _instances.Add(new StatusEffectInstance(id, snapshot.DefinitionId, snapshot.Source, snapshot.Owner, snapshot.Stacks, snapshot.AppliedTick, snapshot.ExpiresAtTick, snapshot.NextIntervalTick));
                if (snapshot.InstanceSequence > NextInstanceSequence) NextInstanceSequence = snapshot.InstanceSequence;
            }
        }
    }

    public readonly struct StatusEffectSnapshot
    {
        public StatusEffectSnapshot(ulong instanceSequence, ContentId definitionId, EntityId source, EntityId owner, int stacks, long appliedTick, long expiresAtTick, long nextIntervalTick)
        { InstanceSequence = instanceSequence; DefinitionId = definitionId; Source = source; Owner = owner; Stacks = stacks; AppliedTick = appliedTick; ExpiresAtTick = expiresAtTick; NextIntervalTick = nextIntervalTick; }
        public ulong InstanceSequence { get; } public ContentId DefinitionId { get; } public EntityId Source { get; } public EntityId Owner { get; } public int Stacks { get; } public long AppliedTick { get; } public long ExpiresAtTick { get; } public long NextIntervalTick { get; }
    }

    public sealed class StatusEffectExecutionBudget
    {
        private readonly int _operationLimit; private readonly int _signalLimit; private readonly int _depthLimit;
        public StatusEffectExecutionBudget(int operationLimit, int signalLimit, int depthLimit) { if (operationLimit <= 0 || signalLimit <= 0 || depthLimit <= 0) throw new ArgumentOutOfRangeException(nameof(operationLimit)); _operationLimit = operationLimit; _signalLimit = signalLimit; _depthLimit = depthLimit; }
        public int Operations { get; private set; } public int Signals { get; private set; }
        public bool TryConsumeOperation(int depth) { if (depth >= _depthLimit || Operations >= _operationLimit) return false; Operations++; return true; }
        public bool TryConsumeSignal() { if (Signals >= _signalLimit) return false; Signals++; return true; }
    }

    public readonly struct StatusProcessResult
    {
        public StatusProcessResult(bool succeeded, string reason, int operations) { Succeeded = succeeded; Reason = reason; Operations = operations; }
        public bool Succeeded { get; } public string Reason { get; } public int Operations { get; }
        public static StatusProcessResult Success(int operations) => new StatusProcessResult(true, string.Empty, operations);
        public static StatusProcessResult Rejected(string reason, int operations) => new StatusProcessResult(false, reason, operations);
    }

    public sealed class StatusEffectSystem
    {
        private readonly int _operationLimit; private readonly int _signalLimit; private readonly int _depthLimit;
        private int _applyDepth;
        public StatusEffectSystem(int operationLimit = 256, int signalLimit = 256, int depthLimit = 16) { _operationLimit = operationLimit; _signalLimit = signalLimit; _depthLimit = depthLimit; }

        public StatusProcessResult Apply(in StatusApplyRequest request, IStatusEffectRuntime runtime, SimulationContext context)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var isRootApplication = _applyDepth == 0;
            var checkpoint = isRootApplication ? runtime.StatusEffects.Copy() : null;
            var result = ApplyCore(request, runtime, context);
            if (isRootApplication && !result.Succeeded) runtime.StatusEffects.Restore(checkpoint!);
            return result;
        }

        private StatusProcessResult ApplyCore(in StatusApplyRequest request, IStatusEffectRuntime runtime, SimulationContext context)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime)); if (context == null) throw new ArgumentNullException(nameof(context));
            if (_applyDepth >= _depthLimit) return StatusProcessResult.Rejected("status.application.depth.exhausted", 0);
            _applyDepth++;
            try
            {
            if (!runtime.Exists(request.Owner)) return StatusProcessResult.Rejected("status.owner.invalid", 0);
            var definition = runtime.ResolveStatus(request.DefinitionId);
            var matches = Matching(runtime.StatusEffects, definition, request.Source, request.Owner);
            StatusEffectInstance? instance = null;
            if (matches.Count > 0 && definition.Stacking != StatusStackingPolicy.Independent)
            {
                instance = matches[0];
                if (definition.Stacking == StatusStackingPolicy.Reject) return StatusProcessResult.Rejected("status.stacking.rejected", 0);
                if (definition.Stacking == StatusStackingPolicy.Replace) { foreach (var old in matches) runtime.StatusEffects.Remove(old); instance = null; }
                else { if (definition.Stacking == StatusStackingPolicy.AddStacks || definition.Stacking == StatusStackingPolicy.UniquePerSource) instance.Stacks = Math.Min(definition.MaximumStacks, checked(instance.Stacks + 1)); Refresh(instance, definition, context.Tick.Value); return Dispatch(new StatusSignal(StatusSignalKind.Refreshed, null, request.Source, request.Owner, (long)instance.Id.Value), runtime, context); }
            }
            var expires = definition.Lifetime == StatusLifetimeKind.FixedTicks ? checked(context.Tick.Value + definition.DurationTicks) : long.MaxValue;
            var next = definition.IntervalTicks > 0 ? checked(context.Tick.Value + definition.IntervalTicks) : long.MaxValue;
            instance = runtime.StatusEffects.Add(definition.Id, request.Source, request.Owner, 1, context.Tick.Value, expires, next);
            return Dispatch(new StatusSignal(StatusSignalKind.Applied, null, request.Source, request.Owner, (long)instance.Id.Value), runtime, context);
            }
            finally
            {
                _applyDepth--;
            }
        }

        public StatusProcessResult Advance(IStatusEffectRuntime runtime, SimulationContext context)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime)); if (context == null) throw new ArgumentNullException(nameof(context));
            var due = new List<StatusEffectInstance>(runtime.StatusEffects.Instances); due.Sort(InstanceComparer.Instance);
            var total = 0;
            foreach (var instance in due)
            {
                if (!runtime.Exists(instance.Owner)) { runtime.StatusEffects.Remove(instance); continue; }
                var definition = runtime.ResolveStatus(instance.DefinitionId);
                if (instance.NextIntervalTick <= context.Tick.Value) { var interval = Dispatch(new StatusSignal(StatusSignalKind.Interval, null, instance.Source, instance.Owner, (long)instance.Id.Value), runtime, context); if (!interval.Succeeded) return interval; instance.NextIntervalTick = checked(context.Tick.Value + definition.IntervalTicks); total += interval.Operations; }
                if (instance.ExpiresAtTick <= context.Tick.Value) { var expired = Dispatch(new StatusSignal(StatusSignalKind.Expired, null, instance.Source, instance.Owner, (long)instance.Id.Value), runtime, context); if (!expired.Succeeded) return expired; runtime.StatusEffects.Remove(instance); total += expired.Operations; }
            }
            return StatusProcessResult.Success(total);
        }

        public StatusProcessResult Dispatch(in StatusSignal signal, IStatusEffectRuntime runtime, SimulationContext context)
        {
            var budget = new StatusEffectExecutionBudget(_operationLimit, _signalLimit, _depthLimit);
            var queue = new Queue<QueuedSignal>(); queue.Enqueue(new QueuedSignal(signal, 0));
            while (queue.Count > 0)
            {
                var current = queue.Dequeue(); if (!budget.TryConsumeSignal()) return StatusProcessResult.Rejected("status.signal.budget.exhausted", budget.Operations);
                runtime.Emit(current.Signal);
                var instances = new List<StatusEffectInstance>(runtime.StatusEffects.Instances); instances.Sort(InstanceComparer.Instance);
                foreach (var instance in instances)
                {
                    if (!instance.Owner.Equals(current.Signal.Target)) continue;
                    var definition = runtime.ResolveStatus(instance.DefinitionId);
                    var triggers = new List<StatusTriggerDefinition>(); foreach (var trigger in definition.Triggers) if (trigger.Matches(current.Signal) && MatchesCondition(trigger.Condition, current.Signal, runtime)) triggers.Add(trigger); triggers.Sort(TriggerComparer.Instance);
                    foreach (var trigger in triggers) foreach (var action in trigger.Actions)
                    {
                        if (!budget.TryConsumeOperation(current.Depth)) return StatusProcessResult.Rejected("status.operation.budget.exhausted", budget.Operations);
                        if (!Execute(action, instance, current.Signal, runtime, context, queue, current.Depth + 1)) return StatusProcessResult.Rejected("status.action.rejected", budget.Operations);
                    }
                }
            }
            return StatusProcessResult.Success(budget.Operations);
        }

        public IReadOnlyList<StatusModifier> CollectModifiers(ContentId statId, EntityId owner, IStatusEffectRuntime runtime)
        { var result = new List<StatusModifier>(); foreach (var instance in runtime.StatusEffects.Instances) if (instance.Owner.Equals(owner)) foreach (var modifier in runtime.ResolveStatus(instance.DefinitionId).Modifiers) if (modifier.StatId.Equals(statId)) result.Add(new StatusModifier(modifier.StatId, modifier.Operation, checked(modifier.Value * instance.Stacks), modifier.Stage, modifier.Priority, modifier.StableKey)); result.Sort(ModifierComparer.Instance); return result.AsReadOnly(); }

        private static List<StatusEffectInstance> Matching(StatusEffectState state, StatusEffectDefinition definition, EntityId source, EntityId owner)
        { var result = new List<StatusEffectInstance>(); foreach (var instance in state.Instances) if (instance.DefinitionId.Equals(definition.Id) && instance.Owner.Equals(owner) && (definition.Stacking != StatusStackingPolicy.UniquePerSource || instance.Source.Equals(source))) result.Add(instance); result.Sort(InstanceComparer.Instance); return result; }
        private static bool MatchesCondition(StatusTriggerCondition condition, StatusSignal signal, IStatusEffectRuntime runtime)
        {
            switch (condition)
            {
                case StatusTriggerCondition.Always: return true;
                case StatusTriggerCondition.SourceExists: return runtime.Exists(signal.Source);
                case StatusTriggerCondition.TargetExists: return runtime.Exists(signal.Target);
                default: return false;
            }
        }
        private static void Refresh(StatusEffectInstance instance, StatusEffectDefinition definition, long tick) { if (definition.Lifetime == StatusLifetimeKind.FixedTicks) instance.ExpiresAtTick = checked(tick + definition.DurationTicks); if (definition.IntervalTicks > 0) instance.NextIntervalTick = checked(tick + definition.IntervalTicks); }
        private bool Execute(StatusActionDefinition action, StatusEffectInstance instance, StatusSignal signal, IStatusEffectRuntime runtime, SimulationContext context, Queue<QueuedSignal> queue, int depth)
        {
            switch (action.Kind)
            {
                case StatusActionKind.ApplyStatus:
                    if (depth >= _depthLimit) return false;
                    return Apply(new StatusApplyRequest(action.TargetId!.Value, instance.Source, instance.Owner, action.StableKey), runtime, context).Succeeded;
                case StatusActionKind.RemoveSelf:
                    runtime.StatusEffects.Remove(instance);
                    return true;
                case StatusActionKind.EmitSignal:
                    var emitted = new StatusSignal(StatusSignalKind.Custom, action.TargetId, instance.Source, instance.Owner, signal.Sequence);
                    runtime.Emit(emitted);
                    queue.Enqueue(new QueuedSignal(emitted, depth));
                    return true;
                case StatusActionKind.InvokeOperation:
                    runtime.Execute(new StatusOperationRequest(action.TargetId!.Value, instance.Source, instance.Owner, instance.Id, action.Argument));
                    return true;
                default:
                    return false;
            }
        }
        private readonly struct QueuedSignal { public QueuedSignal(StatusSignal signal, int depth) { Signal = signal; Depth = depth; } public StatusSignal Signal { get; } public int Depth { get; } }
        private sealed class InstanceComparer : IComparer<StatusEffectInstance> { public static readonly InstanceComparer Instance = new InstanceComparer(); public int Compare(StatusEffectInstance? x, StatusEffectInstance? y) { if (ReferenceEquals(x, y)) return 0; if (x == null) return -1; if (y == null) return 1; var owner = x.Owner.CompareTo(y.Owner); return owner != 0 ? owner : x.Id.CompareTo(y.Id); } }
        private sealed class TriggerComparer : IComparer<StatusTriggerDefinition> { public static readonly TriggerComparer Instance = new TriggerComparer(); public int Compare(StatusTriggerDefinition? x, StatusTriggerDefinition? y) { if (ReferenceEquals(x, y)) return 0; if (x == null) return -1; if (y == null) return 1; return x.Priority.CompareTo(y.Priority); } }
        private sealed class ModifierComparer : IComparer<StatusModifier> { public static readonly ModifierComparer Instance = new ModifierComparer(); public int Compare(StatusModifier x, StatusModifier y) { var stage = x.Stage.CompareTo(y.Stage); if (stage != 0) return stage; var priority = x.Priority.CompareTo(y.Priority); return priority != 0 ? priority : string.CompareOrdinal(x.StableKey, y.StableKey); } }
    }
}
