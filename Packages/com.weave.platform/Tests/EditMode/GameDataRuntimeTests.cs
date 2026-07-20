#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Contracts;
using Weave.GameData;

namespace Weave.Tests
{
    public sealed class GameDataRuntimeTests
    {
        private static readonly GameDataVersion DataVersion = new GameDataVersion("combat-content");
        private static readonly GameDataSchemaVersion SchemaVersion = new GameDataSchemaVersion("combat-schema");

        [Test]
        public void RuntimeCollectionsAreCopiedAndReadOnly()
        {
            var fields = new List<SchemaField>
            {
                new SchemaField("health", SchemaValueKind.Integer, true, minimum: 0),
                new SchemaField("attack", SchemaValueKind.Integer, true, minimum: 0)
            };
            var schema = new Schema(
                new ContentId("schemas.combatant"),
                SchemaVersion,
                SchemaCompatibilityPolicy.Exact,
                fields);
            fields.Clear();

            Assert.That(schema.Fields.Select(field => field.Name), Is.EqualTo(new[] { "attack", "health" }));
            Assert.That(
                () => ((IList<SchemaField>)schema.Fields).Add(
                    new SchemaField("speed", SchemaValueKind.Decimal, false)),
                Throws.TypeOf<NotSupportedException>());
        }

        [Test]
        public void DuplicateContentIdentifiersAreRejectedAcrossRuntimeContainers()
        {
            var definitions = new Definition[]
            {
                new RuntimeDefinition(new ContentId("combatants.archer")),
                new RuntimeDefinition(new ContentId("COMBATANTS.ARCHER"))
            };
            var entries = new[]
            {
                CreateEntry("artifacts.combatants", "content/combatants.bin"),
                CreateEntry("ARTIFACTS.COMBATANTS", "content/combatants-copy.bin")
            };

            Assert.That(() => new DefinitionBundle(DataVersion, SchemaVersion, definitions), Throws.ArgumentException);
            Assert.That(() => CreateManifest(entries), Throws.ArgumentException);
        }

        [Test]
        public void CompatibilityIsRejectedBeforeRegistryConstruction()
        {
            var manifest = CreateManifest(new[] { CreateEntry("artifacts.combatants", "content/combatants.bin") });
            var schema = CreateSchema();
            var bundle = new DefinitionBundle(
                DataVersion,
                SchemaVersion,
                new Definition[] { new RuntimeDefinition(new ContentId("combatants.archer")) });

            var clientFailure = LoadedContent.Create(
                manifest,
                schema,
                bundle,
                new CompatibilityVersion(0, 9, 0),
                new CompatibilityVersion(4, 2, 0),
                SchemaVersion);
            var ruleSetFailure = LoadedContent.Create(
                manifest,
                schema,
                bundle,
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityVersion(5, 0, 0),
                SchemaVersion);
            var schemaFailure = LoadedContent.Create(
                manifest,
                schema,
                bundle,
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityVersion(4, 2, 0),
                new GameDataSchemaVersion("unsupported-schema"));

            Assert.That(clientFailure.Error.Code, Is.EqualTo(GameDataErrors.ClientVersionUnsupportedCode));
            Assert.That(ruleSetFailure.Error.Code, Is.EqualTo(GameDataErrors.RuleSetVersionUnsupportedCode));
            Assert.That(schemaFailure.Error.Code, Is.EqualTo(GameDataErrors.SchemaVersionUnsupportedCode));
        }

        [Test]
        public void RuntimeContainersUseStableContentOrder()
        {
            var entry = new ContentManifestEntry(
                new ContentId("artifacts.combatants"),
                ContentArtifactKind.Definitions,
                "content/combatants.bin",
                "ABCDEF",
                64,
                new[]
                {
                    new ContentId("assets.weapon"),
                    new ContentId("assets.portrait")
                });
            var manifest = CreateManifest(new[]
            {
                CreateEntry("artifacts.statuses", "content/statuses.bin"),
                entry
            });
            var bundle = new DefinitionBundle(
                DataVersion,
                SchemaVersion,
                new Definition[]
                {
                    new RuntimeDefinition(new ContentId("combatants.mage")),
                    new RuntimeDefinition(new ContentId("combatants.archer"))
                });

            Assert.That(manifest.Entries.Select(item => item.Id.Value),
                Is.EqualTo(new[] { "artifacts.combatants", "artifacts.statuses" }));
            Assert.That(entry.Dependencies.Select(id => id.Value),
                Is.EqualTo(new[] { "assets.portrait", "assets.weapon" }));
            Assert.That(bundle.Definitions.Select(item => item.Id.Value),
                Is.EqualTo(new[] { "combatants.archer", "combatants.mage" }));
            Assert.That(entry.Hash, Is.EqualTo("abcdef"));
        }

        [Test]
        public void CompatibleBundleCreatesResolvableContent()
        {
            var definition = new RuntimeDefinition(new ContentId("combatants.archer"));
            var loaded = LoadedContent.Create(
                CreateManifest(new[] { CreateEntry("artifacts.combatants", "content/combatants.bin") }),
                CreateSchema(),
                new DefinitionBundle(DataVersion, SchemaVersion, new Definition[] { definition }),
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityVersion(4, 2, 0),
                SchemaVersion);

            Assert.That(loaded.IsSuccess, Is.True);
            Assert.That(loaded.Value.Registry.Resolve<RuntimeDefinition>(definition.Id).Value, Is.SameAs(definition));
        }

        private static Schema CreateSchema()
        {
            return new Schema(
                new ContentId("schemas.combatant"),
                SchemaVersion,
                SchemaCompatibilityPolicy.Exact,
                new[] { new SchemaField("health", SchemaValueKind.Integer, true, minimum: 0) });
        }

        private static ContentManifest CreateManifest(IEnumerable<ContentManifestEntry> entries)
        {
            return new ContentManifest(
                new ContentManifestVersion("combat-manifest"),
                DataVersion,
                new ContentCompatibility(
                    new CompatibilityVersion(1, 0, 0),
                    new CompatibilityRange(
                        new CompatibilityVersion(4, 0, 0),
                        new CompatibilityVersion(5, 0, 0)),
                    SchemaVersion),
                entries);
        }

        private static ContentManifestEntry CreateEntry(string id, string location)
        {
            return new ContentManifestEntry(
                new ContentId(id),
                ContentArtifactKind.Definitions,
                location,
                "abcdef",
                64,
                Array.Empty<ContentId>());
        }

        private sealed class RuntimeDefinition : Definition
        {
            public RuntimeDefinition(ContentId id)
                : base(id)
            {
            }
        }
    }
}
