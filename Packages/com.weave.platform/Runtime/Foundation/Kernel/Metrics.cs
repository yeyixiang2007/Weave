#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Kernel
{
    public readonly struct MetricTag : IEquatable<MetricTag>
    {
        public MetricTag(string name, string value)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Metric tag name is required.", nameof(name))
                : name;
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Name { get; }

        public string Value { get; }

        public bool Equals(MetricTag other) =>
            string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is MetricTag other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((Name?.GetHashCode() ?? 0) * 397) ^ (Value?.GetHashCode() ?? 0);
            }
        }
    }

    public interface IMetrics
    {
        void IncrementCounter(string name, long amount, IReadOnlyList<MetricTag> tags);

        void ObserveHistogram(string name, double value, IReadOnlyList<MetricTag> tags);
    }
}
