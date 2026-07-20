#nullable enable

using System;

namespace Weave.GameData
{
    public readonly struct GameDataVersion : IEquatable<GameDataVersion>, IComparable<GameDataVersion>
    {
        public GameDataVersion(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Game data version is required.", nameof(value))
                : value.Trim();
        }

        public string Value { get; }

        public bool IsSpecified => !string.IsNullOrWhiteSpace(Value);

        public int CompareTo(GameDataVersion other) => string.CompareOrdinal(Value, other.Value);

        public bool Equals(GameDataVersion other) =>
            string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is GameDataVersion other && Equals(other);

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

        public static bool operator ==(GameDataVersion left, GameDataVersion right) => left.Equals(right);

        public static bool operator !=(GameDataVersion left, GameDataVersion right) => !left.Equals(right);
    }
}
