#nullable enable

using System;
using System.Globalization;

namespace Weave.Modules
{
    public readonly struct SemanticVersion : IEquatable<SemanticVersion>, IComparable<SemanticVersion>
    {
        public SemanticVersion(
            int major,
            int minor,
            int patch,
            string? preRelease = null,
            string? buildMetadata = null)
        {
            if (major < 0 || minor < 0 || patch < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(major), "Version components cannot be negative.");
            }

            if (preRelease != null && !AreIdentifiersValid(preRelease, true))
            {
                throw new ArgumentException("Pre-release identifiers are invalid.", nameof(preRelease));
            }

            if (buildMetadata != null && !AreIdentifiersValid(buildMetadata, false))
            {
                throw new ArgumentException("Build metadata identifiers are invalid.", nameof(buildMetadata));
            }

            Major = major;
            Minor = minor;
            Patch = patch;
            PreRelease = string.IsNullOrWhiteSpace(preRelease) ? null : preRelease;
            BuildMetadata = string.IsNullOrWhiteSpace(buildMetadata) ? null : buildMetadata;
        }

        public int Major { get; }

        public int Minor { get; }

        public int Patch { get; }

        public string? PreRelease { get; }

        public string? BuildMetadata { get; }

        public static SemanticVersion Parse(string value)
        {
            if (!TryParse(value, out var version))
            {
                throw new FormatException($"'{value}' is not a semantic version.");
            }

            return version;
        }

        public static bool TryParse(string? value, out SemanticVersion version)
        {
            version = default;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var buildIndex = value.IndexOf('+');
            var withoutBuild = buildIndex >= 0 ? value.Substring(0, buildIndex) : value;
            var buildMetadata = buildIndex >= 0 ? value.Substring(buildIndex + 1) : null;
            var preReleaseIndex = withoutBuild.IndexOf('-');
            var core = preReleaseIndex >= 0 ? withoutBuild.Substring(0, preReleaseIndex) : withoutBuild;
            var preRelease = preReleaseIndex >= 0 ? withoutBuild.Substring(preReleaseIndex + 1) : null;
            var components = core.Split('.');
            if (components.Length != 3
                || !int.TryParse(components[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
                || !int.TryParse(components[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
                || !int.TryParse(components[2], NumberStyles.None, CultureInfo.InvariantCulture, out var patch)
                || major < 0
                || minor < 0
                || patch < 0
                || HasLeadingZero(components[0])
                || HasLeadingZero(components[1])
                || HasLeadingZero(components[2])
                || (preReleaseIndex >= 0 && !AreIdentifiersValid(preRelease, true))
                || (buildIndex >= 0 && !AreIdentifiersValid(buildMetadata, false)))
            {
                return false;
            }

            version = new SemanticVersion(major, minor, patch, preRelease, buildMetadata);
            return true;
        }

        public int CompareTo(SemanticVersion other)
        {
            var comparison = Major.CompareTo(other.Major);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = Minor.CompareTo(other.Minor);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = Patch.CompareTo(other.Patch);
            if (comparison != 0)
            {
                return comparison;
            }

            return ComparePreRelease(PreRelease, other.PreRelease);
        }

        public bool Equals(SemanticVersion other)
        {
            return Major == other.Major
                && Minor == other.Minor
                && Patch == other.Patch
                && string.Equals(PreRelease, other.PreRelease, StringComparison.Ordinal)
                && string.Equals(BuildMetadata, other.BuildMetadata, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj) => obj is SemanticVersion other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = Major;
                hash = (hash * 397) ^ Minor;
                hash = (hash * 397) ^ Patch;
                hash = (hash * 397) ^ (PreRelease?.GetHashCode() ?? 0);
                hash = (hash * 397) ^ (BuildMetadata?.GetHashCode() ?? 0);
                return hash;
            }
        }

        public override string ToString()
        {
            var core = string.Concat(
                Major.ToString(CultureInfo.InvariantCulture), ".",
                Minor.ToString(CultureInfo.InvariantCulture), ".",
                Patch.ToString(CultureInfo.InvariantCulture));
            var withPreRelease = PreRelease == null ? core : string.Concat(core, "-", PreRelease);
            return BuildMetadata == null ? withPreRelease : string.Concat(withPreRelease, "+", BuildMetadata);
        }

        public static bool operator <(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) < 0;

        public static bool operator >(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) > 0;

        public static bool operator <=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) <= 0;

        public static bool operator >=(SemanticVersion left, SemanticVersion right) => left.CompareTo(right) >= 0;

        public static bool operator ==(SemanticVersion left, SemanticVersion right) => left.Equals(right);

        public static bool operator !=(SemanticVersion left, SemanticVersion right) => !left.Equals(right);

        private static bool HasLeadingZero(string value) => value.Length > 1 && value[0] == '0';

        private static bool AreIdentifiersValid(string? value, bool rejectNumericLeadingZero)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            foreach (var identifier in value.Split('.'))
            {
                if (identifier.Length == 0)
                {
                    return false;
                }

                var isNumeric = true;
                foreach (var character in identifier)
                {
                    var isDigit = character >= '0' && character <= '9';
                    var isLetter = (character >= 'a' && character <= 'z')
                        || (character >= 'A' && character <= 'Z');
                    if (!isDigit && !isLetter && character != '-')
                    {
                        return false;
                    }

                    isNumeric &= isDigit;
                }

                if (rejectNumericLeadingZero && isNumeric && HasLeadingZero(identifier))
                {
                    return false;
                }
            }

            return true;
        }

        private static int ComparePreRelease(string? left, string? right)
        {
            if (left == null)
            {
                return right == null ? 0 : 1;
            }

            if (right == null)
            {
                return -1;
            }

            var leftIdentifiers = left.Split('.');
            var rightIdentifiers = right.Split('.');
            var sharedLength = Math.Min(leftIdentifiers.Length, rightIdentifiers.Length);
            for (var index = 0; index < sharedLength; index++)
            {
                var leftIsNumber = int.TryParse(leftIdentifiers[index], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNumber);
                var rightIsNumber = int.TryParse(rightIdentifiers[index], NumberStyles.None, CultureInfo.InvariantCulture, out var rightNumber);
                int comparison;
                if (leftIsNumber && rightIsNumber)
                {
                    comparison = leftNumber.CompareTo(rightNumber);
                }
                else if (leftIsNumber)
                {
                    comparison = -1;
                }
                else if (rightIsNumber)
                {
                    comparison = 1;
                }
                else
                {
                    comparison = string.CompareOrdinal(leftIdentifiers[index], rightIdentifiers[index]);
                }

                if (comparison != 0)
                {
                    return comparison;
                }
            }

            return leftIdentifiers.Length.CompareTo(rightIdentifiers.Length);
        }
    }

    public readonly struct VersionRequirement : IEquatable<VersionRequirement>
    {
        public VersionRequirement(SemanticVersion minimumInclusive, SemanticVersion? maximumExclusive = null)
        {
            if (maximumExclusive.HasValue && maximumExclusive.Value <= minimumInclusive)
            {
                throw new ArgumentException("The maximum version must be greater than the minimum version.", nameof(maximumExclusive));
            }

            MinimumInclusive = minimumInclusive;
            MaximumExclusive = maximumExclusive;
        }

        public SemanticVersion MinimumInclusive { get; }

        public SemanticVersion? MaximumExclusive { get; }

        public bool Accepts(SemanticVersion version)
        {
            return version >= MinimumInclusive
                && (!MaximumExclusive.HasValue || version < MaximumExclusive.Value);
        }

        public bool Equals(VersionRequirement other)
        {
            return MinimumInclusive.Equals(other.MinimumInclusive)
                && Nullable.Equals(MaximumExclusive, other.MaximumExclusive);
        }

        public override bool Equals(object? obj) => obj is VersionRequirement other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (MinimumInclusive.GetHashCode() * 397) ^ (MaximumExclusive?.GetHashCode() ?? 0);
            }
        }

        public override string ToString()
        {
            return MaximumExclusive.HasValue
                ? $">={MinimumInclusive}, <{MaximumExclusive.Value}"
                : $">={MinimumInclusive}";
        }
    }
}
