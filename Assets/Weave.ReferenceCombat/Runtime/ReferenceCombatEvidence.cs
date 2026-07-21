#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Weave.Contracts;
using Weave.GameData;
using Weave.Serialization;

namespace Weave.ReferenceCombat
{
    public static class ReferenceCombatEvidence
    {
        public static readonly VersionMetadata Version = new VersionMetadata(
            "release.reference",
            "ruleset.reference-combat",
            "gamedata.reference-combat",
            "save.reference-combat",
            "replay.reference-combat");

        public static readonly GameDataVersion GameDataVersion = new GameDataVersion("gamedata.reference-combat");
        public static readonly GameDataSchemaVersion SchemaVersion = new GameDataSchemaVersion("combat-schema");
        public static readonly ContentId CombatId = new ContentId("combat.reference-duel");
        public static readonly ContentId EmberId = new ContentId("status.ember");
        public static readonly ulong Seed = 0xC0FFEEUL;

        public static ContentRegistry CreateContentRegistry(bool reverseInsertion = false)
        {
            return CreateContentRegistry(CreatePublishedBundle(reverseInsertion));
        }

        public static ContentRegistry CreateContentRegistry(
            ReadOnlyMemory<byte> payload,
            IDefinitionLoader loader)
        {
            if (loader == null)
            {
                throw new ArgumentNullException(nameof(loader));
            }

            var decoded = loader.Load(payload);
            if (!decoded.IsSuccess)
            {
                throw new InvalidOperationException(decoded.Error.Code + ": " + decoded.Error.Message);
            }

            return CreateContentRegistry(decoded.Value);
        }

        public static ContentRegistry LoadPublishedContent(
            ReadOnlyMemory<byte> manifestPayload,
            ReadOnlyMemory<byte> definitionsPayload)
        {
            var manifest = new ContentManifestJsonCodec().Decode(manifestPayload);
            var loaded = LoadedContent.Create(
                manifest,
                CreateRuntimeSchema(),
                definitionsPayload,
                new GameDataBinaryCodec(),
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityVersion(1, 0, 0),
                SchemaVersion);
            if (!loaded.IsSuccess)
            {
                throw new InvalidOperationException(loaded.Error.Code + ": " + loaded.Error.Message);
            }

            return CreateContentRegistry(new DefinitionBundle(
                loaded.Value.Registry.Version,
                loaded.Value.Schema.Version,
                loaded.Value.Registry.Definitions));
        }

        private static DefinitionBundle CreatePublishedBundle(bool reverseInsertion = false)
        {
            var combat = new StructuredDefinition(
                CombatId,
                new ContentId("combat"),
                new[]
                {
                    new DefinitionField(0, "80"),
                    new DefinitionField(1, "70"),
                    new DefinitionField(2, EmberId.Value)
                });
            var ember = new StructuredDefinition(
                EmberId,
                new ContentId("status"),
                new[]
                {
                    new DefinitionField(0, "3"),
                    new DefinitionField(1, "4"),
                    new DefinitionField(2, "2"),
                    new DefinitionField(4, "Override|19|0|ember.override;Clamp|21|0|ember.ceiling;PercentMultiply|1000|0|ember.multiply;PercentAdd|2500|0|ember.percent;Flat|3|0|ember.flat;Base|8|0|ember.base")
                });
            var definitions = reverseInsertion
                ? new Definition[] { combat, ember }
                : new Definition[] { ember, combat };
            return new DefinitionBundle(GameDataVersion, SchemaVersion, definitions);
        }

        private static Schema CreateRuntimeSchema() => new Schema(
            new ContentId("schemas.reference-combat"),
            SchemaVersion,
            SchemaCompatibilityPolicy.Exact,
            new[]
            {
                new SchemaField("durationTicks", SchemaValueKind.Integer, true, minimum: 1),
                new SchemaField("heroHealth", SchemaValueKind.Integer, true, minimum: 1),
                new SchemaField("maximumStacks", SchemaValueKind.Integer, true, minimum: 1),
                new SchemaField("modifiers", SchemaValueKind.Text, true),
                new SchemaField("periodicDamage", SchemaValueKind.Integer, true, minimum: 0),
                new SchemaField("rivalHealth", SchemaValueKind.Integer, true, minimum: 1),
                new SchemaField(
                    "strikeEffect",
                    SchemaValueKind.ContentReference,
                    true,
                    referencedSchemaId: new ContentId("status"))
            });

        // Explicit product-owned materialization from the generic published contract.
        public static ContentRegistry CreateContentRegistry(DefinitionBundle bundle)
        {
            if (bundle == null)
            {
                throw new ArgumentNullException(nameof(bundle));
            }

            var combat = RequireStructured(bundle, CombatId, "combat");
            var ember = RequireStructured(bundle, EmberId, "status");
            var combatFields = Fields(combat);
            var emberFields = Fields(ember);
            var triggered = emberFields.TryGetValue(3, out var triggeredText)
                && !string.IsNullOrWhiteSpace(triggeredText)
                ? new ContentId(triggeredText)
                : (ContentId?)null;
            var modifiers = emberFields.TryGetValue(4, out var modifierText)
                ? ParseModifiers(modifierText)
                : Array.Empty<DamageModifier>();

            return new ContentRegistry(bundle.GameDataVersion, new Definition[]
            {
                new CombatDefinition(
                    CombatId,
                    ParseInt(combatFields, 0, "heroHealth"),
                    ParseInt(combatFields, 1, "rivalHealth"),
                    new ContentId(Required(combatFields, 2, "strikeEffect"))),
                new StatusEffectDefinition(
                    EmberId,
                    ParseInt(emberFields, 0, "durationTicks"),
                    ParseInt(emberFields, 1, "maximumStacks"),
                    ParseInt(emberFields, 2, "periodicDamage"),
                    triggered,
                    modifiers)
            });
        }

        private static StructuredDefinition RequireStructured(DefinitionBundle bundle, ContentId id, string schema)
        {
            var definition = bundle.Definitions.SingleOrDefault(item => item.Id.Equals(id)) as StructuredDefinition;
            if (definition == null || !string.Equals(definition.SchemaId.Value, schema, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Structured definition '{id}' with schema '{schema}' is required.");
            }

            return definition;
        }

        private static Dictionary<int, string> Fields(StructuredDefinition definition) =>
            definition.Fields.ToDictionary(field => field.WireKey, field => field.Value);

        private static int ParseInt(IReadOnlyDictionary<int, string> fields, int wireKey, string fieldName) =>
            int.TryParse(Required(fields, wireKey, fieldName), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                ? value
                : throw new InvalidOperationException($"Field '{fieldName}' must be an invariant integer.");

        private static string Required(IReadOnlyDictionary<int, string> fields, int wireKey, string fieldName) =>
            fields.TryGetValue(wireKey, out var value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : throw new InvalidOperationException($"Field '{fieldName}' is required.");

        private static IReadOnlyList<DamageModifier> ParseModifiers(string value)
        {
            var modifiers = new List<DamageModifier>();
            foreach (var item in value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = item.Split('|');
                if (parts.Length != 4 || !Enum.TryParse(parts[0], false, out ModifierStage stage)
                    || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var amount)
                    || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var priority))
                {
                    throw new InvalidOperationException("Status modifiers must use stage|value|priority|key format.");
                }

                modifiers.Add(new DamageModifier(stage, amount, priority, parts[3]));
            }

            return modifiers;
        }

        public static StrikeCommand FixedCommand() => new StrikeCommand(
            new CommandMetadata(
                new CommandId(Guid.Parse("ce6bc185-0df3-4e22-b196-487920e28a90")),
                new CorrelationId(Guid.Parse("f7da0f51-c231-47f3-850e-3f051eb289c2")),
                "headless.reference-combat",
                "strike.reference-combat"),
            new EntityId(10),
            new EntityId(20),
            9);
    }
}
