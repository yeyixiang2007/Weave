#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Weave.Contracts;
using Weave.GameData;

namespace Weave.Simulation.StatusEffects
{
    public enum StatusLifetimeKind { Permanent, FixedTicks, UntilSignal, Charges }

    public enum StatusStackingPolicy { Refresh, AddStacks, Replace, Independent, UniquePerSource, Reject }

    public enum StatusSignalKind { Applied, Refreshed, StackChanged, Interval, Expired, Removed, Custom }

    public enum StatusTriggerCondition { Always, SourceExists, TargetExists }

    public enum StatusModifierOperation { SetBase, AddFlat, AddPercent, MultiplyPercent, ClampMin, ClampMax, Override }

    public enum StatusActionKind { ApplyStatus, RemoveSelf, EmitSignal, InvokeOperation }

    public enum StatusRemovalReason { Explicit, Expired, Replaced, Dispelled, OwnerInvalid, BudgetExceeded }

    public readonly struct StatusInstanceId : IEquatable<StatusInstanceId>, IComparable<StatusInstanceId>
    {
        public StatusInstanceId(ulong value) { Value = value; }
        public ulong Value { get; }
        public int CompareTo(StatusInstanceId other) => Value.CompareTo(other.Value);
        public bool Equals(StatusInstanceId other) => Value == other.Value;
        public override bool Equals(object? obj) => obj is StatusInstanceId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public readonly struct StatusModifier
    {
        public StatusModifier(ContentId statId, StatusModifierOperation operation, int value, int stage, int priority, string stableKey)
        {
            StatId = statId;
            Operation = operation;
            Value = value;
            Stage = stage;
            Priority = priority;
            StableKey = string.IsNullOrWhiteSpace(stableKey) ? throw new ArgumentException("A stable modifier key is required.", nameof(stableKey)) : stableKey;
        }
        public ContentId StatId { get; }
        public StatusModifierOperation Operation { get; }
        public int Value { get; }
        public int Stage { get; }
        public int Priority { get; }
        public string StableKey { get; }
    }

    public readonly struct StatusSignal
    {
        public StatusSignal(StatusSignalKind kind, ContentId? customId, EntityId source, EntityId target, long sequence)
        {
            if (kind == StatusSignalKind.Custom && !customId.HasValue) throw new ArgumentException("Custom signals require an identifier.", nameof(customId));
            Kind = kind; CustomId = customId; Source = source; Target = target; Sequence = sequence;
        }
        public StatusSignalKind Kind { get; }
        public ContentId? CustomId { get; }
        public EntityId Source { get; }
        public EntityId Target { get; }
        public long Sequence { get; }
    }

    public sealed class StatusActionDefinition
    {
        public StatusActionDefinition(StatusActionKind kind, ContentId? targetId, int argument, string stableKey)
        {
            if ((kind == StatusActionKind.ApplyStatus || kind == StatusActionKind.InvokeOperation || kind == StatusActionKind.EmitSignal) && !targetId.HasValue)
                throw new ArgumentException("This action requires an identifier.", nameof(targetId));
            Kind = kind; TargetId = targetId; Argument = argument;
            StableKey = string.IsNullOrWhiteSpace(stableKey) ? throw new ArgumentException("A stable action key is required.", nameof(stableKey)) : stableKey;
        }
        public StatusActionKind Kind { get; }
        public ContentId? TargetId { get; }
        public int Argument { get; }
        public string StableKey { get; }
    }

    public sealed class StatusTriggerDefinition
    {
        public StatusTriggerDefinition(StatusSignalKind signal, ContentId? customSignalId, int priority, IEnumerable<StatusActionDefinition> actions, StatusTriggerCondition condition = StatusTriggerCondition.Always)
        {
            if (signal == StatusSignalKind.Custom && !customSignalId.HasValue) throw new ArgumentException("Custom triggers require an identifier.", nameof(customSignalId));
            Signal = signal; CustomSignalId = customSignalId; Priority = priority; Condition = condition;
            Actions = new List<StatusActionDefinition>(actions ?? throw new ArgumentNullException(nameof(actions))).AsReadOnly();
        }
        public StatusSignalKind Signal { get; }
        public ContentId? CustomSignalId { get; }
        public int Priority { get; }
        public StatusTriggerCondition Condition { get; }
        public IReadOnlyList<StatusActionDefinition> Actions { get; }
        public bool Matches(StatusSignal signal) => Signal == signal.Kind && (!CustomSignalId.HasValue || CustomSignalId.Value.Equals(signal.CustomId));
    }

    public sealed class StatusEffectDefinition : Definition
    {
        public StatusEffectDefinition(ContentId id, StatusLifetimeKind lifetime, int durationTicks, int intervalTicks, StatusStackingPolicy stacking, int maximumStacks, IEnumerable<StatusModifier> modifiers, IEnumerable<StatusTriggerDefinition> triggers, IEnumerable<ContentId>? tags = null, string? conflictGroup = null, IEnumerable<ContentId>? dispelTags = null, IEnumerable<ContentId>? immunityTags = null)
            : base(id)
        {
            if (lifetime == StatusLifetimeKind.FixedTicks && durationTicks <= 0) throw new ArgumentOutOfRangeException(nameof(durationTicks));
            if (intervalTicks < 0) throw new ArgumentOutOfRangeException(nameof(intervalTicks));
            if (maximumStacks <= 0) throw new ArgumentOutOfRangeException(nameof(maximumStacks));
            Lifetime = lifetime; DurationTicks = durationTicks; IntervalTicks = intervalTicks; Stacking = stacking; MaximumStacks = maximumStacks;
            Modifiers = new List<StatusModifier>(modifiers ?? throw new ArgumentNullException(nameof(modifiers))).AsReadOnly();
            Triggers = new List<StatusTriggerDefinition>(triggers ?? throw new ArgumentNullException(nameof(triggers))).AsReadOnly();
            Tags = new List<ContentId>(tags ?? Array.Empty<ContentId>()).Distinct().OrderBy(item => item).ToArray();
            ConflictGroup = string.IsNullOrWhiteSpace(conflictGroup) ? null : conflictGroup.Trim();
            DispelTags = new List<ContentId>(dispelTags ?? Array.Empty<ContentId>()).Distinct().OrderBy(item => item).ToArray();
            ImmunityTags = new List<ContentId>(immunityTags ?? Array.Empty<ContentId>()).Distinct().OrderBy(item => item).ToArray();
        }
        public StatusLifetimeKind Lifetime { get; }
        public int DurationTicks { get; }
        public int IntervalTicks { get; }
        public StatusStackingPolicy Stacking { get; }
        public int MaximumStacks { get; }
        public IReadOnlyList<StatusModifier> Modifiers { get; }
        public IReadOnlyList<StatusTriggerDefinition> Triggers { get; }
        public IReadOnlyList<ContentId> Tags { get; }
        public string? ConflictGroup { get; }
        public IReadOnlyList<ContentId> DispelTags { get; }
        public IReadOnlyList<ContentId> ImmunityTags { get; }
    }

    public readonly struct StatusApplyRequest
    {
        public StatusApplyRequest(ContentId definitionId, EntityId source, EntityId owner, string stableKey)
        { DefinitionId = definitionId; Source = source; Owner = owner; StableKey = string.IsNullOrWhiteSpace(stableKey) ? throw new ArgumentException("A stable application key is required.", nameof(stableKey)) : stableKey; }
        public ContentId DefinitionId { get; }
        public EntityId Source { get; }
        public EntityId Owner { get; }
        public string StableKey { get; }
    }

    public readonly struct StatusOperationRequest
    {
        public StatusOperationRequest(ContentId operationId, EntityId source, EntityId target, StatusInstanceId instanceId, int argument)
        { OperationId = operationId; Source = source; Target = target; InstanceId = instanceId; Argument = argument; }
        public ContentId OperationId { get; }
        public EntityId Source { get; }
        public EntityId Target { get; }
        public StatusInstanceId InstanceId { get; }
        public int Argument { get; }
    }

    public interface IStatusEffectRuntime
    {
        StatusEffectState StatusEffects { get; }
        StatusEffectDefinition ResolveStatus(ContentId definitionId);
        bool Exists(EntityId entity);
        void Execute(in StatusOperationRequest request);
        void Emit(in StatusSignal signal);
    }
}
