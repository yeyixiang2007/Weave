#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Kernel
{
    public readonly struct TraceContext : IEquatable<TraceContext>
    {
        public TraceContext(Guid traceId, Guid correlationId)
        {
            TraceId = traceId == Guid.Empty
                ? throw new ArgumentException("Trace identifier is required.", nameof(traceId))
                : traceId;
            CorrelationId = correlationId;
        }

        public Guid TraceId { get; }

        public Guid CorrelationId { get; }

        public bool Equals(TraceContext other) =>
            TraceId.Equals(other.TraceId) && CorrelationId.Equals(other.CorrelationId);

        public override bool Equals(object? obj) => obj is TraceContext other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (TraceId.GetHashCode() * 397) ^ CorrelationId.GetHashCode();
            }
        }
    }

    public readonly struct DiagnosticAttribute : IEquatable<DiagnosticAttribute>
    {
        public DiagnosticAttribute(string name, string value)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Diagnostic attribute name is required.", nameof(name))
                : name;
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Name { get; }

        public string Value { get; }

        public bool Equals(DiagnosticAttribute other) =>
            string.Equals(Name, other.Name, StringComparison.Ordinal)
            && string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is DiagnosticAttribute other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return ((Name?.GetHashCode() ?? 0) * 397) ^ (Value?.GetHashCode() ?? 0);
            }
        }
    }

    public sealed class DiagnosticsContext
    {
        private readonly DiagnosticAttribute[] _attributes;

        public DiagnosticsContext(TraceContext trace, IReadOnlyList<DiagnosticAttribute> attributes)
        {
            Trace = trace;
            if (attributes == null)
            {
                throw new ArgumentNullException(nameof(attributes));
            }

            _attributes = new DiagnosticAttribute[attributes.Count];
            for (var index = 0; index < attributes.Count; index++)
            {
                _attributes[index] = attributes[index];
            }
        }

        public TraceContext Trace { get; }

        public IReadOnlyList<DiagnosticAttribute> Attributes => _attributes;
    }
}
