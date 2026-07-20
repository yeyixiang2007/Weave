#nullable enable

using System;
using Weave.Contracts;

namespace Weave.Simulation
{
    public readonly struct SimulationTick : IEquatable<SimulationTick>, IComparable<SimulationTick>
    {
        public SimulationTick(long value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            Value = value;
        }

        public long Value { get; }

        public SimulationTick Next() => new SimulationTick(checked(Value + 1));

        public int CompareTo(SimulationTick other) => Value.CompareTo(other.Value);

        public bool Equals(SimulationTick other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is SimulationTick other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public enum TickPhase
    {
        CommandIngress,
        ScheduledEffects,
        RuleEvaluation,
        DomainEvents,
        StateCommit,
        BackgroundSynchronization,
        SnapshotCapture
    }

    public readonly struct SimulationSession
    {
        public SimulationSession(VersionMetadata version, ulong seed, TimeSpan tickInterval)
        {
            if (tickInterval <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(tickInterval));
            }

            Version = version;
            Seed = seed;
            TickInterval = tickInterval;
        }

        public VersionMetadata Version { get; }

        public ulong Seed { get; }

        public TimeSpan TickInterval { get; }
    }

    public enum CommandDisposition
    {
        Applied,
        Duplicate,
        Rejected
    }

    public enum SimulationLifecycle
    {
        Created,
        Running,
        Stopped
    }

    public readonly struct CommandApplication
    {
        private CommandApplication(CommandDisposition disposition, string reason)
        {
            Disposition = disposition;
            Reason = reason;
        }

        public CommandDisposition Disposition { get; }

        public string Reason { get; }

        public static CommandApplication Applied() => new CommandApplication(CommandDisposition.Applied, string.Empty);

        public static CommandApplication Duplicate() => new CommandApplication(CommandDisposition.Duplicate, string.Empty);

        public static CommandApplication Rejected(string reason) => new CommandApplication(
            CommandDisposition.Rejected,
            string.IsNullOrWhiteSpace(reason) ? throw new ArgumentException("Rejection reason is required.", nameof(reason)) : reason);
    }

    public readonly struct FrameAdvanceResult
    {
        public FrameAdvanceResult(int advancedTicks, long tickDebt, TimeSpan retainedTime)
        {
            AdvancedTicks = advancedTicks;
            TickDebt = tickDebt;
            RetainedTime = retainedTime;
        }

        public int AdvancedTicks { get; }

        public long TickDebt { get; }

        public TimeSpan RetainedTime { get; }
    }
}
