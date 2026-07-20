#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Weave.Contracts;
using Weave.Editor.Core;
using Weave.GameData;
using Weave.Serialization;

namespace Weave.Editor.Build
{
    public sealed class AssetBindingRecord
    {
        public AssetBindingRecord(ContentId contentId, string assetGuid, string addressableKey)
        {
            ContentId = contentId;
            AssetGuid = Require(assetGuid, nameof(assetGuid));
            AddressableKey = Require(addressableKey, nameof(addressableKey));
        }

        public ContentId ContentId { get; }

        public string AssetGuid { get; }

        public string AddressableKey { get; }

        private static string Require(string value, string parameter) =>
            string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Asset binding value is required.", parameter)
                : value.Trim();
    }

    public sealed class ContentArtifactBuildRequest
    {
        public ContentArtifactBuildRequest(
            ContentCompilationResult content,
            GraphCompilationResult graphs,
            IEnumerable<AssetBindingRecord> assetBindings,
            ContentManifestVersion manifestVersion,
            GameDataVersion gameDataVersion,
            GameDataSchemaVersion schemaVersion,
            ContentCompatibility compatibility)
        {
            Content = content ?? throw new ArgumentNullException(nameof(content));
            Graphs = graphs ?? throw new ArgumentNullException(nameof(graphs));
            AssetBindings = new ReadOnlyCollection<AssetBindingRecord>(
                (assetBindings ?? throw new ArgumentNullException(nameof(assetBindings))).ToList());
            ManifestVersion = manifestVersion;
            GameDataVersion = gameDataVersion;
            SchemaVersion = schemaVersion;
            Compatibility = compatibility ?? throw new ArgumentNullException(nameof(compatibility));
        }

        public ContentCompilationResult Content { get; }

        public GraphCompilationResult Graphs { get; }

        public IReadOnlyList<AssetBindingRecord> AssetBindings { get; }

        public ContentManifestVersion ManifestVersion { get; }

        public GameDataVersion GameDataVersion { get; }

        public GameDataSchemaVersion SchemaVersion { get; }

        public ContentCompatibility Compatibility { get; }
    }

    public sealed class ContentArtifact
    {
        private readonly byte[] _bytes;

        public ContentArtifact(string relativePath, byte[] bytes)
        {
            RelativePath = NormalizeRelativePath(relativePath);
            _bytes = bytes == null
                ? throw new ArgumentNullException(nameof(bytes))
                : (byte[])bytes.Clone();
        }

        public string RelativePath { get; }

        public byte[] Bytes => (byte[])_bytes.Clone();

        private static string NormalizeRelativePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
            {
                throw new ArgumentException("Artifact path must be relative.", nameof(path));
            }

            var normalized = path.Replace('\\', '/');
            var segments = normalized.Split('/');
            if (segments.Any(segment => string.IsNullOrWhiteSpace(segment) || segment == "." || segment == ".."))
            {
                throw new ArgumentException("Artifact path contains an invalid segment.", nameof(path));
            }

            return normalized;
        }
    }

    public sealed class ContentArtifactBuildResult
    {
        public ContentArtifactBuildResult(ContentManifest manifest, IEnumerable<ContentArtifact> artifacts)
        {
            Manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
            var supplied = (artifacts ?? throw new ArgumentNullException(nameof(artifacts))).ToList();
            if (supplied.Any(item => item == null))
            {
                throw new ArgumentException("Artifacts cannot contain null values.", nameof(artifacts));
            }

            var sorted = supplied.OrderBy(item => item.RelativePath, StringComparer.Ordinal).ToList();
            if (sorted.GroupBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase).Any(group => group.Count() != 1))
            {
                throw new ArgumentException("Artifacts require unique portable paths.", nameof(artifacts));
            }

            var byPath = sorted.ToDictionary(item => item.RelativePath, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in Manifest.Entries)
            {
                if (!byPath.TryGetValue(entry.Location, out var artifact))
                {
                    throw new ArgumentException(
                        $"Manifest entry '{entry.Id}' has no matching artifact.", nameof(artifacts));
                }

                if (artifact.Bytes.LongLength != entry.ByteLength
                    || !string.Equals(ComputeHash(artifact.Bytes), entry.Hash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        $"Manifest entry '{entry.Id}' does not match its artifact bytes.", nameof(artifacts));
                }
            }

            var declaredLocations = new HashSet<string>(
                Manifest.Entries.Select(entry => entry.Location), StringComparer.OrdinalIgnoreCase);
            foreach (var artifact in sorted)
            {
                if (!string.Equals(artifact.RelativePath, "content-manifest.json", StringComparison.OrdinalIgnoreCase)
                    && !declaredLocations.Contains(artifact.RelativePath))
                {
                    throw new ArgumentException(
                        $"Artifact '{artifact.RelativePath}' is not declared by the manifest.", nameof(artifacts));
                }
            }

            Artifacts = new ReadOnlyCollection<ContentArtifact>(sorted);
        }

        public ContentManifest Manifest { get; }

        public IReadOnlyList<ContentArtifact> Artifacts { get; }

        private static string ComputeHash(byte[] bytes)
        {
            using var algorithm = SHA256.Create();
            var hash = algorithm.ComputeHash(bytes);
            var builder = new StringBuilder(hash.Length * 2);
            foreach (var value in hash)
            {
                builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }

    public sealed class ContentArtifactBuilder
    {
        private const string DefinitionsPath = "definitions.msgpack";
        private const string AssetBindingsPath = "asset-bindings.json";
        private const string ManifestPath = "content-manifest.json";
        private readonly GameDataBinaryCodec _binaryCodec = new GameDataBinaryCodec();
        private readonly ContentManifestJsonCodec _manifestCodec = new ContentManifestJsonCodec();

        public ContentArtifactBuildResult Build(ContentArtifactBuildRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!request.Content.Succeeded || !request.Graphs.Succeeded)
            {
                throw new ContentBuildRejectedException("Invalid content cannot produce publishable artifacts.");
            }

            ValidateBindings(request.AssetBindings);

            var definitions = BuildDefinitions(request.Content, request.Graphs);
            var bundle = new DefinitionBundle(request.GameDataVersion, request.SchemaVersion, definitions);
            var definitionBytes = _binaryCodec.Encode(bundle);
            var bindingBytes = EncodeBindings(request.AssetBindings);
            var entries = new List<ContentManifestEntry>
            {
                CreateEntry(
                    "artifacts.definitions",
                    ContentArtifactKind.Definitions,
                    DefinitionsPath,
                    definitionBytes,
                    request.Content.Dependencies.Select(item => new ContentId(item.TargetId)))
            };
            var artifacts = new List<ContentArtifact>
            {
                new ContentArtifact(DefinitionsPath, definitionBytes)
            };
            if (request.AssetBindings.Count != 0)
            {
                entries.Add(CreateEntry(
                    "artifacts.asset-bindings",
                    ContentArtifactKind.AssetBinding,
                    AssetBindingsPath,
                    bindingBytes,
                    request.AssetBindings.Select(item => item.ContentId)));
                artifacts.Add(new ContentArtifact(AssetBindingsPath, bindingBytes));
            }

            var manifest = new ContentManifest(
                request.ManifestVersion,
                request.GameDataVersion,
                request.Compatibility,
                entries);
            artifacts.Add(new ContentArtifact(ManifestPath, _manifestCodec.Encode(manifest)));
            return new ContentArtifactBuildResult(manifest, artifacts);
        }

        private static IReadOnlyList<Definition> BuildDefinitions(
            ContentCompilationResult content,
            GraphCompilationResult graphs)
        {
            var definitions = new List<Definition>();
            definitions.AddRange(content.Records.Select(record => new StructuredDefinition(
                new ContentId(record.ContentId),
                new ContentId(record.Schema),
                record.Fields.Select(field => new DefinitionField(field.Key, field.Value)))));
            definitions.AddRange(graphs.Graphs.Select(graph => new GraphDefinition(
                new ContentId(graph.ContentId),
                new ContentId(graph.GraphTypeId),
                graph.Nodes.Select(node => new GraphNode(node.Id, node.Values)),
                graph.Edges.Select(edge => new GraphEdge(edge.SourceNodeId, edge.TargetNodeId, edge.Kind)))));
            definitions.Sort((left, right) => left.Id.CompareTo(right.Id));
            return definitions;
        }

        private static byte[] EncodeBindings(IEnumerable<AssetBindingRecord> bindings)
        {
            var builder = new StringBuilder();
            using (var textWriter = new StringWriter(builder, CultureInfo.InvariantCulture))
            using (var writer = new JsonTextWriter(textWriter))
            {
                writer.Formatting = Formatting.None;
                writer.WriteStartObject();
                writer.WritePropertyName("bindings");
                writer.WriteStartArray();
                foreach (var binding in bindings.OrderBy(item => item.ContentId))
                {
                    writer.WriteStartObject();
                    writer.WritePropertyName("contentId");
                    writer.WriteValue(binding.ContentId.Value);
                    writer.WritePropertyName("assetGuid");
                    writer.WriteValue(binding.AssetGuid);
                    writer.WritePropertyName("addressableKey");
                    writer.WriteValue(binding.AddressableKey);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            return new UTF8Encoding(false, true).GetBytes(builder.ToString());
        }

        private static void ValidateBindings(IEnumerable<AssetBindingRecord> bindings)
        {
            var contentIds = new HashSet<ContentId>();
            var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var addressableKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in bindings)
            {
                if (binding == null
                    || !contentIds.Add(binding.ContentId)
                    || !guids.Add(binding.AssetGuid)
                    || !addressableKeys.Add(binding.AddressableKey))
                {
                    throw new ContentBuildRejectedException("Asset bindings must be non-null and uniquely addressable.");
                }
            }
        }

        private static ContentManifestEntry CreateEntry(
            string id,
            ContentArtifactKind kind,
            string path,
            byte[] bytes,
            IEnumerable<ContentId> dependencies)
        {
            return new ContentManifestEntry(
                new ContentId(id),
                kind,
                path,
                ComputeHash(bytes),
                bytes.LongLength,
                dependencies.Distinct().OrderBy(item => item));
        }

        private static string ComputeHash(byte[] bytes)
        {
            using var algorithm = SHA256.Create();
            var hash = algorithm.ComputeHash(bytes);
            var builder = new StringBuilder(hash.Length * 2);
            foreach (var value in hash)
            {
                builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }

    public sealed class ContentBuildRejectedException : Exception
    {
        public ContentBuildRejectedException(string message)
            : base(message)
        {
        }
    }
}
