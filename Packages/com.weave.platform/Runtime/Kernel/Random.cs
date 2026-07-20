#nullable enable

using System;

namespace Weave.Kernel
{
    public readonly struct RandomStreamName : IEquatable<RandomStreamName>
    {
        public RandomStreamName(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Random stream name is required.", nameof(value))
                : value.Trim();
        }

        public string Value { get; }

        public bool Equals(RandomStreamName other) =>
            string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is RandomStreamName other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct RandomStreamState : IEquatable<RandomStreamState>
    {
        public RandomStreamState(RandomStreamName streamName, ulong seed, ulong state)
        {
            StreamName = streamName;
            Seed = seed;
            State = state;
        }

        public RandomStreamName StreamName { get; }

        public ulong Seed { get; }

        public ulong State { get; }

        public bool Equals(RandomStreamState other) =>
            StreamName.Equals(other.StreamName) && Seed == other.Seed && State == other.State;

        public override bool Equals(object? obj) => obj is RandomStreamState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = StreamName.GetHashCode();
                hash = (hash * 397) ^ Seed.GetHashCode();
                hash = (hash * 397) ^ State.GetHashCode();
                return hash;
            }
        }
    }

    public interface IRandomSource
    {
        RandomStreamName StreamName { get; }

        ulong Seed { get; }

        uint NextUInt32();

        int NextInt32(int minimumInclusive, int maximumExclusive);

        double NextUnitDouble();

        RandomStreamState CaptureState();

        void RestoreState(RandomStreamState state);
    }

    public interface IRandomStreamProvider
    {
        IRandomSource GetStream(RandomStreamName streamName, ulong seed);
    }
}
