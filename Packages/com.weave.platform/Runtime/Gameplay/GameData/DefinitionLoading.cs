#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.GameData
{
    public interface IDefinitionLoader
    {
        Result<DefinitionBundle> Load(ReadOnlyMemory<byte> payload);
    }

    public sealed class DefinitionBundle
    {
        public DefinitionBundle(
            GameDataVersion gameDataVersion,
            GameDataSchemaVersion schemaVersion,
            IEnumerable<Definition> definitions)
        {
            if (!gameDataVersion.IsSpecified)
            {
                throw new ArgumentException("Game data version is required.", nameof(gameDataVersion));
            }

            if (!schemaVersion.IsSpecified)
            {
                throw new ArgumentException("Game data schema version is required.", nameof(schemaVersion));
            }

            if (definitions == null)
            {
                throw new ArgumentNullException(nameof(definitions));
            }

            var sortedDefinitions = new SortedDictionary<ContentId, Definition>();
            foreach (var definition in definitions)
            {
                if (definition == null)
                {
                    throw new ArgumentException("Definitions cannot contain null values.", nameof(definitions));
                }

                if (sortedDefinitions.ContainsKey(definition.Id))
                {
                    throw new ArgumentException($"Definition '{definition.Id}' is declared more than once.", nameof(definitions));
                }

                sortedDefinitions.Add(definition.Id, definition);
            }

            GameDataVersion = gameDataVersion;
            SchemaVersion = schemaVersion;
            Definitions = new ReadOnlyCollection<Definition>(new List<Definition>(sortedDefinitions.Values));
        }

        public GameDataVersion GameDataVersion { get; }

        public GameDataSchemaVersion SchemaVersion { get; }

        public IReadOnlyList<Definition> Definitions { get; }
    }

    public sealed class LoadedContent
    {
        private LoadedContent(ContentManifest manifest, Schema schema, ContentRegistry registry)
        {
            Manifest = manifest;
            Schema = schema;
            Registry = registry;
        }

        public ContentManifest Manifest { get; }

        public Schema Schema { get; }

        public ContentRegistry Registry { get; }

        public static Result<LoadedContent> Create(
            ContentManifest manifest,
            Schema schema,
            DefinitionBundle bundle,
            CompatibilityVersion clientVersion,
            CompatibilityVersion ruleSetVersion,
            GameDataSchemaVersion supportedSchemaVersion)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException(nameof(manifest));
            }

            if (schema == null)
            {
                throw new ArgumentNullException(nameof(schema));
            }

            if (bundle == null)
            {
                throw new ArgumentNullException(nameof(bundle));
            }

            var compatibility = manifest.VerifyCompatibility(clientVersion, ruleSetVersion, supportedSchemaVersion);
            if (!compatibility.IsSuccess)
            {
                return Result<LoadedContent>.Failure(compatibility.Error);
            }

            if (schema.Version != manifest.Compatibility.RequiredSchemaVersion
                || bundle.SchemaVersion != schema.Version)
            {
                return Result<LoadedContent>.Failure(GameDataErrors.SchemaVersionMismatch(
                    bundle.SchemaVersion,
                    schema.Version,
                    manifest.Compatibility.RequiredSchemaVersion));
            }

            if (bundle.GameDataVersion != manifest.GameDataVersion)
            {
                return Result<LoadedContent>.Failure(GameDataErrors.BundleVersionMismatch(
                    bundle.GameDataVersion,
                    manifest.GameDataVersion));
            }

            var registry = new ContentRegistry(bundle.GameDataVersion, bundle.Definitions);
            return Result<LoadedContent>.Success(new LoadedContent(manifest, schema, registry));
        }

        public static Result<LoadedContent> Create(
            ContentManifest manifest,
            Schema schema,
            ReadOnlyMemory<byte> definitionsPayload,
            IDefinitionLoader loader,
            CompatibilityVersion clientVersion,
            CompatibilityVersion ruleSetVersion,
            GameDataSchemaVersion supportedSchemaVersion)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException(nameof(manifest));
            }

            if (schema == null)
            {
                throw new ArgumentNullException(nameof(schema));
            }

            if (loader == null)
            {
                throw new ArgumentNullException(nameof(loader));
            }

            var definitionEntries = manifest.Entries
                .Where(entry => entry.Kind == ContentArtifactKind.Definitions)
                .ToArray();
            if (definitionEntries.Length != 1)
            {
                return Result<LoadedContent>.Failure(GameDataErrors.BinaryInvalid(
                    "The content manifest must contain exactly one definitions artifact."));
            }

            var entry = definitionEntries[0];
            if (definitionsPayload.Length != entry.ByteLength)
            {
                return Result<LoadedContent>.Failure(GameDataErrors.BinaryInvalid(
                    "The definitions artifact length does not match its manifest entry."));
            }

            if (!string.Equals(ComputeHash(definitionsPayload.Span), entry.Hash, StringComparison.OrdinalIgnoreCase))
            {
                return Result<LoadedContent>.Failure(GameDataErrors.BinaryInvalid(
                    "The definitions artifact hash does not match its manifest entry."));
            }

            var bundle = loader.Load(definitionsPayload);
            return bundle.IsSuccess
                ? Create(manifest, schema, bundle.Value, clientVersion, ruleSetVersion, supportedSchemaVersion)
                : Result<LoadedContent>.Failure(bundle.Error);
        }

        private static string ComputeHash(ReadOnlySpan<byte> payload)
        {
            using var algorithm = SHA256.Create();
            var hash = algorithm.ComputeHash(payload.ToArray());
            var builder = new StringBuilder(hash.Length * 2);
            foreach (var value in hash)
            {
                builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }
    }
}
