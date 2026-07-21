#nullable enable

using System;

namespace Weave.Messaging
{
    public readonly struct StableOrderKey : IEquatable<StableOrderKey>, IComparable<StableOrderKey>
    {
        public StableOrderKey(string semanticGroup, string semanticName)
        {
            SemanticGroup = RequireValue(semanticGroup, nameof(semanticGroup));
            SemanticName = RequireValue(semanticName, nameof(semanticName));
        }

        public string SemanticGroup { get; }

        public string SemanticName { get; }

        public bool IsDefined => SemanticGroup != null && SemanticName != null;

        public int CompareTo(StableOrderKey other)
        {
            var groupComparison = string.CompareOrdinal(SemanticGroup, other.SemanticGroup);
            return groupComparison != 0
                ? groupComparison
                : string.CompareOrdinal(SemanticName, other.SemanticName);
        }

        public bool Equals(StableOrderKey other)
        {
            return string.Equals(SemanticGroup, other.SemanticGroup, StringComparison.Ordinal)
                && string.Equals(SemanticName, other.SemanticName, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj) => obj is StableOrderKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = GetStableHashCode(SemanticGroup);
                return (hash * 397) ^ GetStableHashCode(SemanticName);
            }
        }

        public override string ToString() => $"{SemanticGroup}/{SemanticName}";

        private static string RequireValue(string value, string parameterName)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("A semantic ordering value is required.", parameterName)
                : value.Trim();
        }

        private static int GetStableHashCode(string? value)
        {
            if (value == null)
            {
                return 0;
            }

            unchecked
            {
                var hash = 17;
                foreach (var character in value)
                {
                    hash = (hash * 31) + character;
                }

                return hash;
            }
        }
    }
}
