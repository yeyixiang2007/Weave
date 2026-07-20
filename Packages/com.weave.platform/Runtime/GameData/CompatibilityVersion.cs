#nullable enable

using System;
using System.Globalization;

namespace Weave.GameData
{
    public readonly struct CompatibilityVersion : IEquatable<CompatibilityVersion>, IComparable<CompatibilityVersion>
    {
        public CompatibilityVersion(int major, int minor, int patch)
        {
            if (major < 0 || minor < 0 || patch < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(major), "Version components cannot be negative.");
            }

            Major = major;
            Minor = minor;
            Patch = patch;
        }

        public int Major { get; }

        public int Minor { get; }

        public int Patch { get; }

        public int CompareTo(CompatibilityVersion other)
        {
            var comparison = Major.CompareTo(other.Major);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = Minor.CompareTo(other.Minor);
            return comparison != 0 ? comparison : Patch.CompareTo(other.Patch);
        }

        public bool Equals(CompatibilityVersion other) =>
            Major == other.Major && Minor == other.Minor && Patch == other.Patch;

        public override bool Equals(object? obj) => obj is CompatibilityVersion other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Major;
                hash = (hash * 397) ^ Minor;
                return (hash * 397) ^ Patch;
            }
        }

        public override string ToString() => string.Concat(
            Major.ToString(CultureInfo.InvariantCulture), ".",
            Minor.ToString(CultureInfo.InvariantCulture), ".",
            Patch.ToString(CultureInfo.InvariantCulture));

        public static bool operator <(CompatibilityVersion left, CompatibilityVersion right) => left.CompareTo(right) < 0;

        public static bool operator >(CompatibilityVersion left, CompatibilityVersion right) => left.CompareTo(right) > 0;

        public static bool operator <=(CompatibilityVersion left, CompatibilityVersion right) => left.CompareTo(right) <= 0;

        public static bool operator >=(CompatibilityVersion left, CompatibilityVersion right) => left.CompareTo(right) >= 0;

        public static bool operator ==(CompatibilityVersion left, CompatibilityVersion right) => left.Equals(right);

        public static bool operator !=(CompatibilityVersion left, CompatibilityVersion right) => !left.Equals(right);
    }

    public readonly struct CompatibilityRange : IEquatable<CompatibilityRange>
    {
        public CompatibilityRange(CompatibilityVersion minimumInclusive, CompatibilityVersion maximumExclusive)
        {
            if (maximumExclusive <= minimumInclusive)
            {
                throw new ArgumentException("The maximum version must be greater than the minimum version.", nameof(maximumExclusive));
            }

            MinimumInclusive = minimumInclusive;
            MaximumExclusive = maximumExclusive;
        }

        public CompatibilityVersion MinimumInclusive { get; }

        public CompatibilityVersion MaximumExclusive { get; }

        public bool Accepts(CompatibilityVersion version) =>
            version >= MinimumInclusive && version < MaximumExclusive;

        public bool Equals(CompatibilityRange other) =>
            MinimumInclusive.Equals(other.MinimumInclusive) && MaximumExclusive.Equals(other.MaximumExclusive);

        public override bool Equals(object? obj) => obj is CompatibilityRange other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (MinimumInclusive.GetHashCode() * 397) ^ MaximumExclusive.GetHashCode();
            }
        }

        public override string ToString() => $">={MinimumInclusive}, <{MaximumExclusive}";
    }
}
