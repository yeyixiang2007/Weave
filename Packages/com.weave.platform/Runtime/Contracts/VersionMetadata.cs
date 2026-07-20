#nullable enable

using System;

namespace Weave.Contracts
{
    public readonly struct VersionMetadata : IEquatable<VersionMetadata>
    {
        public VersionMetadata(
            string releaseVersion,
            string ruleSetVersion,
            string gameDataVersion,
            string saveVersion,
            string replayVersion)
        {
            ReleaseVersion = RequireVersion(releaseVersion, nameof(releaseVersion));
            RuleSetVersion = RequireVersion(ruleSetVersion, nameof(ruleSetVersion));
            GameDataVersion = RequireVersion(gameDataVersion, nameof(gameDataVersion));
            SaveVersion = RequireVersion(saveVersion, nameof(saveVersion));
            ReplayVersion = RequireVersion(replayVersion, nameof(replayVersion));
        }

        public string ReleaseVersion { get; }

        public string RuleSetVersion { get; }

        public string GameDataVersion { get; }

        public string SaveVersion { get; }

        public string ReplayVersion { get; }

        public bool Equals(VersionMetadata other) =>
            string.Equals(ReleaseVersion, other.ReleaseVersion, StringComparison.Ordinal)
            && string.Equals(RuleSetVersion, other.RuleSetVersion, StringComparison.Ordinal)
            && string.Equals(GameDataVersion, other.GameDataVersion, StringComparison.Ordinal)
            && string.Equals(SaveVersion, other.SaveVersion, StringComparison.Ordinal)
            && string.Equals(ReplayVersion, other.ReplayVersion, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is VersionMetadata other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                var hash = ReleaseVersion?.GetHashCode() ?? 0;
                hash = (hash * 397) ^ (RuleSetVersion?.GetHashCode() ?? 0);
                hash = (hash * 397) ^ (GameDataVersion?.GetHashCode() ?? 0);
                hash = (hash * 397) ^ (SaveVersion?.GetHashCode() ?? 0);
                hash = (hash * 397) ^ (ReplayVersion?.GetHashCode() ?? 0);
                return hash;
            }
        }

        private static string RequireVersion(string value, string parameterName)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Version value is required.", parameterName)
                : value;
        }
    }
}
