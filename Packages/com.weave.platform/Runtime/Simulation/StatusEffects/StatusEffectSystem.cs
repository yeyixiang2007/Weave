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
        public StatusInstanceId Id { get; } public ContentId DefinitionId { get; } public EntityId Source { get; } public EntityId Owner { get; }
        public int Stacks { get; internal set; } public long AppliedTick { get; } public long ExpiresAtTick { get; internal set; } public long NextIntervalTick { get; internal set; }
    }

    public sealed class StatusEffectState
    {
        private readonly List<StatusEffectInstance> _instances = new List<StatusEffectInstance>();
        public IReadOnlyList<StatusEffectInstance> Instances => _instances.AsReadOnly();
        public ulong NextInstanceSequence { get; private set; }
        internal StatusEffectInstance Add(ContentId id, EntityId source, EntityId owner, int stacks, long tick, long expires, long nextInterval) { var instance = new StatusEffectInstance(new StatusInstanceId(++NextInstanceSequence), id, source, owner, stacks, tick, expires, nextInterval); _instances.Add(instance); return instance; }
        internal void Remove(StatusEffectInstance instance) => _instances.Remove(instance);
        internal bool Contains(StatusEffectInstance instance) => _instances.Contains(instance);
        public StatusEffectState Copy() { var copy = new StatusEffectState { NextInstanceSequence = NextInstanceSequence }; foreach (var value in _instances) copy._instances.Add(new StatusEffectInstance(value.Id, value.DefinitionId, value.Source, value.Owner, value.Stacks, value.AppliedTick, value.ExpiresAtTick, value.NextIntervalTick)); return copy; }
        public void Restore(StatusEffectState source) { if (source == null) throw new ArgumentNullException(nameof(source)); _instances.Clear(); NextInstanceSequence = source.NextInstanceSequence; foreach (var value in source._instances) _instances.Add(new StatusEffectInstance(value.Id, value.DefinitionId, value.Source, value.Owner, value.Stacks, value.AppliedTick, value.ExpiresAtTick, value.NextIntervalTick)); }
        public void Restore(IEnumerable<StatusEffectSnapshot> snapshots) { if (snapshots == null) throw new ArgumentNullException(nameof(snapshots)); _instances.Clear(); NextInstanceSequence = 0; foreach (var snapshot in snapshots) { var id = new StatusInstanceId(snapshot.InstanceSequence); _instances.Add(new StatusEffectInstance(id, snapshot.DefinitionId, snapshot.Source, snapshot.Owner, snapshot.Stacks, snapshot.AppliedTick, snapshot.ExpiresAtTick, snapshot.NextIntervalTick)); if (snapshot.InstanceSequence > NextInstanceSequence) NextInstanceSequence = snapshot.InstanceSequence; } }
    }

    public readonly struct StatusEffectSnapshot
    {
        public StatusEffectSnapshot(ulong instanceSequence, ContentId definitionId, EntityId source, EntityId owner, int stacks, long appliedTick, long expiresAtTick, long nextIntervalTick) { InstanceSequence = instanceSequence; DefinitionId = definitionId; Source = source; Owner = owner; Stacks = stacks; AppliedTick = appliedTick; ExpiresAtTick = expiresAtTick; NextIntervalTick = nextIntervalTick; }
        public ulong InstanceSequence { get; } public ContentId DefinitionId { get; } public EntityId Source { get; } public EntityId Owner { get; } public int Stacks { get; } public long AppliedTick { get; } public long ExpiresAtTick { get; } public long NextIntervalTick { get; }
    }

    public readonly struct StatusProcessResult
    {
        public StatusProcessResult(bool succeeded, string reason, int operations, int signals = 0) { Succeeded = succeeded; Reason = reason; Operations = operations; Signals = signals; }
        public bool Succeeded { get; } public string Reason { get; } public int Operations { get; } public int Signals { get; }
        public static StatusProcessResult Success(int operations, int signals) => new StatusProcessResult(true, string.Empty, operations, signals);
        public static StatusProcessResult Rejected(string reason, int operations, int signals) => new StatusProcessResult(false, reason, operations, signals);
    }

    /// <summary>Evaluated status changes that have not yet been committed.</summary>
    public sealed class StatusEffectEvaluation
    {
        internal StatusEffectEvaluation(StatusEffectState state, IReadOnlyList<StatusEffectIntent> intents, StatusProcessResult result)
        {
            State = state ?? throw new ArgumentNullException(nameof(state));
            Intents = intents ?? throw new ArgumentNullException(nameof(intents));
            Result = result;
        }

        public StatusEffectState State { get; }
        public IReadOnlyList<StatusEffectIntent> Intents { get; }
        public StatusProcessResult Result { get; }
        public bool Succeeded => Result.Succeeded;
    }

    /// <summary>Transactional, deterministic status lifecycle and rule dispatcher.</summary>
    public sealed class StatusEffectSystem
    {
        private readonly int _operationLimit; private readonly int _signalLimit; private readonly int _depthLimit;
        public StatusEffectSystem(int operationLimit = 256, int signalLimit = 256, int depthLimit = 16)
        { if (operationLimit <= 0 || signalLimit <= 0 || depthLimit <= 0) throw new ArgumentOutOfRangeException(nameof(operationLimit)); _operationLimit = operationLimit; _signalLimit = signalLimit; _depthLimit = depthLimit; }

        public StatusProcessResult Apply(in StatusApplyRequest request, IStatusEffectRuntime runtime, SimulationContext context)
        {
            var evaluation = Evaluate(request, runtime, context);
            return Commit(evaluation, runtime);
        }

        public StatusProcessResult Advance(IStatusEffectRuntime runtime, SimulationContext context) =>
            Commit(EvaluateAdvance(runtime, context), runtime);

        public StatusProcessResult Dispatch(in StatusSignal signal, IStatusEffectRuntime runtime, SimulationContext context)
        {
            return Commit(Evaluate(signal, runtime, context), runtime);
        }

        public StatusEffectEvaluation Evaluate(in StatusApplyRequest request, IStatusEffectRuntime runtime, SimulationContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            return Evaluate(request, runtime, new StatusEffectContext(context.Tick.Value));
        }

        public StatusEffectEvaluation Evaluate(in StatusApplyRequest request, IStatusEffectRuntime runtime, StatusEffectContext context)
        {
            var copiedRequest = request;
            return Evaluate(runtime, context, transaction => transaction.Apply(copiedRequest, 0));
        }

        public StatusEffectEvaluation EvaluateAdvance(IStatusEffectRuntime runtime, SimulationContext context) =>
            EvaluateAdvance(runtime, new StatusEffectContext((context ?? throw new ArgumentNullException(nameof(context))).Tick.Value));

        public StatusEffectEvaluation EvaluateAdvance(IStatusEffectRuntime runtime, StatusEffectContext context) =>
            Evaluate(runtime, context, transaction => transaction.Advance());

        public StatusEffectEvaluation Evaluate(in StatusSignal signal, IStatusEffectRuntime runtime, SimulationContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            return Evaluate(signal, runtime, new StatusEffectContext(context.Tick.Value));
        }

        public StatusEffectEvaluation Evaluate(in StatusSignal signal, IStatusEffectRuntime runtime, StatusEffectContext context)
        {
            var copiedSignal = signal;
            return Evaluate(runtime, context, transaction => transaction.Enqueue(copiedSignal, 0));
        }

        public IReadOnlyList<StatusModifier> CollectModifiers(ContentId statId, EntityId owner, IStatusEffectRuntime runtime)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var result = new List<StatusModifier>();
            foreach (var instance in runtime.StatusEffects.Instances)
                if (instance.Owner.Equals(owner))
                    foreach (var modifier in runtime.ResolveStatus(instance.DefinitionId).Modifiers)
                        if (modifier.StatId.Equals(statId)) result.Add(new StatusModifier(modifier.StatId, modifier.Operation, checked(modifier.Value * instance.Stacks), modifier.Stage, modifier.Priority, modifier.StableKey));
            result.Sort(ModifierComparer.Instance);
            return result.AsReadOnly();
        }

        private StatusEffectEvaluation Evaluate(IStatusEffectRuntime runtime, StatusEffectContext context, Action<Transaction> initialize)
        {
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            var transaction = new Transaction(runtime, context, _operationLimit, _signalLimit, _depthLimit);
            initialize(transaction);
            var result = transaction.Run();
            return new StatusEffectEvaluation(transaction.State, new List<StatusEffectIntent>(transaction.Intents).AsReadOnly(), result);
        }

        private static StatusProcessResult Commit(StatusEffectEvaluation evaluation, IStatusEffectRuntime runtime)
        {
            if (evaluation == null) throw new ArgumentNullException(nameof(evaluation));
            if (runtime == null) throw new ArgumentNullException(nameof(runtime));
            if (!evaluation.Succeeded) return evaluation.Result;
            return runtime.Commit(evaluation.State, evaluation.Intents, out var rejectionReason)
                ? evaluation.Result
                : StatusProcessResult.Rejected(string.IsNullOrWhiteSpace(rejectionReason) ? "status.commit.rejected" : rejectionReason, evaluation.Result.Operations, evaluation.Result.Signals);
        }

        private sealed class Transaction
        {
            private readonly IStatusEffectRuntime _runtime; private readonly StatusEffectContext _context; private readonly int _operationLimit; private readonly int _signalLimit; private readonly int _depthLimit;
            private readonly Queue<QueuedSignal> _signals = new Queue<QueuedSignal>(); private readonly List<StatusEffectIntent> _intents = new List<StatusEffectIntent>();
            public Transaction(IStatusEffectRuntime runtime, StatusEffectContext context, int operationLimit, int signalLimit, int depthLimit) { _runtime = runtime; _context = context; _operationLimit = operationLimit; _signalLimit = signalLimit; _depthLimit = depthLimit; State = runtime.StatusEffects.Copy(); }
            public StatusEffectState State { get; } public IReadOnlyList<StatusEffectIntent> Intents => _intents.AsReadOnly(); public int Operations { get; private set; } public int SignalCount { get; private set; }
            public void Enqueue(in StatusSignal signal, int depth) => _signals.Enqueue(new QueuedSignal(signal, depth));
            public void Apply(in StatusApplyRequest request, int depth)
            {
                if (depth >= _depthLimit) { Reject("status.application.depth.exhausted"); return; }
                if (!_runtime.Exists(request.Owner)) { Reject("status.owner.invalid"); return; }
                var definition = _runtime.ResolveStatus(request.DefinitionId); var matches = Matching(definition, request.Source, request.Owner); StatusEffectInstance? instance = null;
                if (matches.Count > 0 && definition.Stacking != StatusStackingPolicy.Independent)
                {
                    instance = matches[0];
                    if (definition.Stacking == StatusStackingPolicy.Reject) { Reject("status.stacking.rejected"); return; }
                    if (definition.Stacking == StatusStackingPolicy.Replace) foreach (var old in matches) State.Remove(old);
                    else { if (definition.Stacking == StatusStackingPolicy.AddStacks || definition.Stacking == StatusStackingPolicy.UniquePerSource) instance.Stacks = Math.Min(definition.MaximumStacks, checked(instance.Stacks + 1)); Refresh(instance, definition); Enqueue(new StatusSignal(StatusSignalKind.Refreshed, null, request.Source, request.Owner, checked((long)instance.Id.Value)), depth); return; }
                }
                var expires = definition.Lifetime == StatusLifetimeKind.FixedTicks ? checked(_context.Tick + definition.DurationTicks) : long.MaxValue;
                var next = definition.IntervalTicks > 0 ? checked(_context.Tick + definition.IntervalTicks) : long.MaxValue;
                instance = State.Add(definition.Id, request.Source, request.Owner, 1, _context.Tick, expires, next);
                Enqueue(new StatusSignal(StatusSignalKind.Applied, null, request.Source, request.Owner, checked((long)instance.Id.Value)), depth);
            }
            public void Advance()
            {
                var instances = new List<StatusEffectInstance>(State.Instances); instances.Sort(InstanceComparer.Instance);
                foreach (var instance in instances)
                {
                    if (!_runtime.Exists(instance.Owner)) { State.Remove(instance); continue; }
                    var definition = _runtime.ResolveStatus(instance.DefinitionId);
                    if (instance.NextIntervalTick <= _context.Tick) { Enqueue(new StatusSignal(StatusSignalKind.Interval, null, instance.Source, instance.Owner, checked((long)instance.Id.Value)), 0); instance.NextIntervalTick = checked(_context.Tick + definition.IntervalTicks); }
                    if (instance.ExpiresAtTick <= _context.Tick) Enqueue(new StatusSignal(StatusSignalKind.Expired, null, instance.Source, instance.Owner, checked((long)instance.Id.Value)), 0);
                }
            }
            public StatusProcessResult Run()
            {
                while (_signals.Count > 0 && string.IsNullOrEmpty(_rejection))
                {
                    var current = _signals.Dequeue(); if (SignalCount >= _signalLimit) return Result("status.signal.budget.exhausted"); SignalCount++;
                    var subject = Find(current.Signal.Sequence);
                    _intents.Add(StatusEffectIntent.PublishSignal(current.Signal, subject));
                    var instances = new List<StatusEffectInstance>(State.Instances); instances.Sort(InstanceComparer.Instance);
                    foreach (var instance in instances)
                    {
                        if (!State.Contains(instance) || !instance.Owner.Equals(current.Signal.Target)) continue;
                        var definition = _runtime.ResolveStatus(instance.DefinitionId); var triggers = MatchingTriggers(definition, current.Signal);
                        foreach (var trigger in triggers)
                            foreach (var action in OrderedActions(trigger.Actions))
                            {
                                if (Operations >= _operationLimit || current.Depth >= _depthLimit) return Result("status.operation.budget.exhausted"); Operations++;
                                ExecuteAction(action, instance, current, current.Depth + 1); if (!string.IsNullOrEmpty(_rejection)) return Result(_rejection);
                            }
                    }
                    if (current.Signal.Kind == StatusSignalKind.Expired)
                    {
                        if (subject != null) State.Remove(subject);
                    }
                }
                return string.IsNullOrEmpty(_rejection) ? StatusProcessResult.Success(Operations, SignalCount) : Result(_rejection);
            }
            private string _rejection = string.Empty;
            private void Reject(string reason) { if (string.IsNullOrEmpty(_rejection)) _rejection = reason; }
            private StatusProcessResult Result(string reason) => StatusProcessResult.Rejected(reason, Operations, SignalCount);
            private void ExecuteAction(StatusActionDefinition action, StatusEffectInstance instance, QueuedSignal signal, int depth)
            {
                switch (action.Kind)
                {
                    case StatusActionKind.ApplyStatus: Apply(new StatusApplyRequest(action.TargetId!.Value, instance.Source, instance.Owner, action.StableKey), depth); break;
                    case StatusActionKind.RemoveSelf: State.Remove(instance); break;
                    case StatusActionKind.EmitSignal: Enqueue(new StatusSignal(StatusSignalKind.Custom, action.TargetId, instance.Source, instance.Owner, signal.Signal.Sequence), depth); break;
                    case StatusActionKind.InvokeOperation: _intents.Add(StatusEffectIntent.InvokeOperation(new StatusOperationRequest(action.TargetId!.Value, instance.Source, instance.Owner, instance.Id, action.Argument, instance.DefinitionId, instance.Stacks))); break;
                    default: Reject("status.action.unsupported"); break;
                }
            }
            private List<StatusEffectInstance> Matching(StatusEffectDefinition definition, EntityId source, EntityId owner) { var result = new List<StatusEffectInstance>(); foreach (var instance in State.Instances) if (instance.DefinitionId.Equals(definition.Id) && instance.Owner.Equals(owner) && (definition.Stacking != StatusStackingPolicy.UniquePerSource || instance.Source.Equals(source))) result.Add(instance); result.Sort(InstanceComparer.Instance); return result; }
            private List<StatusTriggerDefinition> MatchingTriggers(StatusEffectDefinition definition, StatusSignal signal) { var result = new List<StatusTriggerDefinition>(); foreach (var trigger in definition.Triggers) if (trigger.Matches(signal) && MatchesCondition(trigger.Condition, signal)) result.Add(trigger); result.Sort(TriggerComparer.Instance); return result; }
            private bool MatchesCondition(StatusTriggerCondition condition, StatusSignal signal) { switch (condition) { case StatusTriggerCondition.Always: return true; case StatusTriggerCondition.SourceExists: return _runtime.Exists(signal.Source); case StatusTriggerCondition.TargetExists: return _runtime.Exists(signal.Target); default: return false; } }
            private StatusEffectInstance? Find(long sequence) { if (sequence < 0) return null; foreach (var instance in State.Instances) if (instance.Id.Value == (ulong)sequence) return instance; return null; }
            private void Refresh(StatusEffectInstance instance, StatusEffectDefinition definition) { if (definition.Lifetime == StatusLifetimeKind.FixedTicks) instance.ExpiresAtTick = checked(_context.Tick + definition.DurationTicks); if (definition.IntervalTicks > 0) instance.NextIntervalTick = checked(_context.Tick + definition.IntervalTicks); }
        }
        private readonly struct QueuedSignal { public QueuedSignal(StatusSignal signal, int depth) { Signal = signal; Depth = depth; } public StatusSignal Signal { get; } public int Depth { get; } }
        private static IEnumerable<StatusActionDefinition> OrderedActions(IReadOnlyList<StatusActionDefinition> actions) { var values = new List<StatusActionDefinition>(actions); values.Sort((left, right) => string.CompareOrdinal(left.StableKey, right.StableKey)); return values; }
        private sealed class InstanceComparer : IComparer<StatusEffectInstance> { public static readonly InstanceComparer Instance = new InstanceComparer(); public int Compare(StatusEffectInstance? x, StatusEffectInstance? y) { if (ReferenceEquals(x, y)) return 0; if (x == null) return -1; if (y == null) return 1; var owner = x.Owner.CompareTo(y.Owner); return owner != 0 ? owner : x.Id.CompareTo(y.Id); } }
        private sealed class TriggerComparer : IComparer<StatusTriggerDefinition> { public static readonly TriggerComparer Instance = new TriggerComparer(); public int Compare(StatusTriggerDefinition? x, StatusTriggerDefinition? y) { if (ReferenceEquals(x, y)) return 0; if (x == null) return -1; if (y == null) return 1; var priority = x.Priority.CompareTo(y.Priority); return priority != 0 ? priority : string.CompareOrdinal(TriggerKey(x), TriggerKey(y)); } private static string TriggerKey(StatusTriggerDefinition trigger) { var actions = new List<string>(); foreach (var action in trigger.Actions) actions.Add(action.StableKey); actions.Sort(StringComparer.Ordinal); return string.Join("\u001f", actions.ToArray()); } }
        private sealed class ModifierComparer : IComparer<StatusModifier> { public static readonly ModifierComparer Instance = new ModifierComparer(); public int Compare(StatusModifier x, StatusModifier y) { var stage = x.Stage.CompareTo(y.Stage); if (stage != 0) return stage; var priority = x.Priority.CompareTo(y.Priority); return priority != 0 ? priority : string.CompareOrdinal(x.StableKey, y.StableKey); } }
    }
}
