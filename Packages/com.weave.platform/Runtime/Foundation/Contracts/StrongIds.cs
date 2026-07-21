#nullable enable

using System;

namespace Weave.Contracts
{
    public readonly struct EntityId : IEquatable<EntityId>, IComparable<EntityId>
    {
        public EntityId(long value)
        {
            Value = value;
        }

        public long Value { get; }

        public int CompareTo(EntityId other) => Value.CompareTo(other.Value);

        public bool Equals(EntityId other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is EntityId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public readonly struct ContentId : IEquatable<ContentId>, IComparable<ContentId>
    {
        public ContentId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Content identifier is required.", nameof(value))
                : value.Trim().ToLowerInvariant();
        }

        public string Value { get; }

        public int CompareTo(ContentId other) => string.CompareOrdinal(Value, other.Value);

        public bool Equals(ContentId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ContentId other && Equals(other);

        public override int GetHashCode()
        {
            if (Value == null)
            {
                return 0;
            }

            unchecked
            {
                var hash = 17;
                foreach (var character in Value)
                {
                    hash = (hash * 31) + character;
                }

                return hash;
            }
        }

        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct CommandId : IEquatable<CommandId>
    {
        public CommandId(Guid value)
        {
            Value = value;
        }

        public Guid Value { get; }

        public bool Equals(CommandId other) => Value.Equals(other.Value);

        public override bool Equals(object? obj) => obj is CommandId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => Value.ToString("D");
    }

    public readonly struct CorrelationId : IEquatable<CorrelationId>
    {
        public CorrelationId(Guid value)
        {
            Value = value;
        }

        public Guid Value { get; }

        public bool Equals(CorrelationId other) => Value.Equals(other.Value);

        public override bool Equals(object? obj) => obj is CorrelationId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => Value.ToString("D");
    }

    public readonly struct TraceId : IEquatable<TraceId>
    {
        public TraceId(Guid value)
        {
            Value = value;
        }

        public Guid Value { get; }

        public bool Equals(TraceId other) => Value.Equals(other.Value);

        public override bool Equals(object? obj) => obj is TraceId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        public override string ToString() => Value.ToString("D");
    }
}
