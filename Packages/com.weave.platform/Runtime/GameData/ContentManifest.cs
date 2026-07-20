#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.GameData
{
    public readonly struct ContentManifestVersion : IEquatable<ContentManifestVersion>, IComparable<ContentManifestVersion>
    {
        public ContentManifestVersion(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Content manifest version is required.", nameof(value))
                : value.Trim();
        }

        public string Value { get; }

        public bool IsSpecified => !string.IsNullOrWhiteSpace(Value);

        public int CompareTo(ContentManifestVersion other) => string.CompareOrdinal(Value, other.Value);

        public bool Equals(ContentManifestVersion other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is ContentManifestVersion other && Equals(other);

        public override int GetHashCode() => StableTextHash.Create(Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(ContentManifestVersion left, ContentManifestVersion right) => left.Equals(right);

        public static bool operator !=(ContentManifestVersion left, ContentManifestVersion right) => !left.Equals(right);
    }

    public enum ContentArtifactKind
    {
        Definitions,
        Graph,
        AssetBinding
    }

    public sealed class ContentManifestEntry
    {
        public ContentManifestEntry(
            ContentId id,
            ContentArtifactKind kind,
            string location,
            string hash,
            long byteLength,
            IEnumerable<ContentId> dependencies)
        {
            if (string.IsNullOrWhiteSpace(id.Value))
            {
                throw new ArgumentException("Artifact content identifier is required.", nameof(id));
            }

            if (!IsSafeRelativePath(location))
            {
                throw new ArgumentException("Artifact location must be a safe relative path.", nameof(location));
            }

            if (string.IsNullOrWhiteSpace(hash))
            {
                throw new ArgumentException("Artifact hash is required.", nameof(hash));
            }

            if (byteLength < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(byteLength), "Artifact byte length cannot be negative.");
            }

            if (dependencies == null)
            {
                throw new ArgumentNullException(nameof(dependencies));
            }

            var sortedDependencies = new SortedSet<ContentId>();
            foreach (var dependency in dependencies)
            {
                if (string.IsNullOrWhiteSpace(dependency.Value))
                {
                    throw new ArgumentException("Artifact dependencies require content identifiers.", nameof(dependencies));
                }

                if (!sortedDependencies.Add(dependency))
                {
                    throw new ArgumentException($"Artifact dependency '{dependency}' is declared more than once.", nameof(dependencies));
                }
            }

            Id = id;
            Kind = kind;
            Location = location.Trim().Replace('\\', '/');
            Hash = hash.Trim().ToLowerInvariant();
            ByteLength = byteLength;
            Dependencies = new ReadOnlyCollection<ContentId>(new List<ContentId>(sortedDependencies));
        }

        public ContentId Id { get; }

        public ContentArtifactKind Kind { get; }

        public string Location { get; }

        public string Hash { get; }

        public long ByteLength { get; }

        public IReadOnlyList<ContentId> Dependencies { get; }

        private static bool IsSafeRelativePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value))
            {
                return false;
            }

            var normalized = value.Replace('\\', '/');
            var segments = normalized.Split('/');
            return segments.All(segment => !string.IsNullOrWhiteSpace(segment)
                && segment != "."
                && segment != ".."
                && segment.TrimEnd('.', ' ').Length == segment.Length);
        }
    }

    public sealed class ContentCompatibility
    {
        public ContentCompatibility(
            CompatibilityVersion minimumClientVersion,
            CompatibilityRange supportedRuleSetVersions,
            GameDataSchemaVersion requiredSchemaVersion)
        {
            if (!requiredSchemaVersion.IsSpecified)
            {
                throw new ArgumentException("Required schema version is missing.", nameof(requiredSchemaVersion));
            }

            MinimumClientVersion = minimumClientVersion;
            SupportedRuleSetVersions = supportedRuleSetVersions;
            RequiredSchemaVersion = requiredSchemaVersion;
        }

        public CompatibilityVersion MinimumClientVersion { get; }

        public CompatibilityRange SupportedRuleSetVersions { get; }

        public GameDataSchemaVersion RequiredSchemaVersion { get; }

        public Result Verify(
            CompatibilityVersion clientVersion,
            CompatibilityVersion ruleSetVersion,
            GameDataSchemaVersion supportedSchemaVersion)
        {
            if (clientVersion < MinimumClientVersion)
            {
                return Result.Failure(GameDataErrors.ClientVersionUnsupported(clientVersion, MinimumClientVersion));
            }

            if (!SupportedRuleSetVersions.Accepts(ruleSetVersion))
            {
                return Result.Failure(GameDataErrors.RuleSetVersionUnsupported(ruleSetVersion, SupportedRuleSetVersions));
            }

            return supportedSchemaVersion == RequiredSchemaVersion
                ? Result.Success()
                : Result.Failure(GameDataErrors.SchemaVersionUnsupported(supportedSchemaVersion, RequiredSchemaVersion));
        }
    }

    public sealed class ContentManifest
    {
        private readonly IReadOnlyDictionary<ContentId, ContentManifestEntry> _entriesById;

        public ContentManifest(
            ContentManifestVersion version,
            GameDataVersion gameDataVersion,
            ContentCompatibility compatibility,
            IEnumerable<ContentManifestEntry> entries)
        {
            if (!version.IsSpecified)
            {
                throw new ArgumentException("Content manifest version is required.", nameof(version));
            }

            if (!gameDataVersion.IsSpecified)
            {
                throw new ArgumentException("Game data version is required.", nameof(gameDataVersion));
            }

            Compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));
            if (entries == null)
            {
                throw new ArgumentNullException(nameof(entries));
            }

            var sortedEntries = new SortedDictionary<ContentId, ContentManifestEntry>();
            foreach (var entry in entries)
            {
                if (entry == null)
                {
                    throw new ArgumentException("Content manifest entries cannot contain null values.", nameof(entries));
                }

                if (sortedEntries.ContainsKey(entry.Id))
                {
                    throw new ArgumentException($"Content manifest entry '{entry.Id}' is declared more than once.", nameof(entries));
                }

                sortedEntries.Add(entry.Id, entry);
            }

            Version = version;
            GameDataVersion = gameDataVersion;
            _entriesById = new ReadOnlyDictionary<ContentId, ContentManifestEntry>(sortedEntries);
            Entries = new ReadOnlyCollection<ContentManifestEntry>(new List<ContentManifestEntry>(sortedEntries.Values));
        }

        public ContentManifestVersion Version { get; }

        public GameDataVersion GameDataVersion { get; }

        public ContentCompatibility Compatibility { get; }

        public IReadOnlyList<ContentManifestEntry> Entries { get; }

        public Result VerifyCompatibility(
            CompatibilityVersion clientVersion,
            CompatibilityVersion ruleSetVersion,
            GameDataSchemaVersion supportedSchemaVersion) =>
            Compatibility.Verify(clientVersion, ruleSetVersion, supportedSchemaVersion);

        public bool TryGet(ContentId id, out ContentManifestEntry entry)
        {
            if (_entriesById.TryGetValue(id, out var registered))
            {
                entry = registered;
                return true;
            }

            entry = null!;
            return false;
        }
    }
}
