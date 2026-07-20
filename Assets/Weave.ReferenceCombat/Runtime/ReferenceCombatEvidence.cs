#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;
using Weave.GameData;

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
        public static readonly ContentId CombatId = new ContentId("combat.reference-duel");
        public static readonly ContentId EmberId = new ContentId("status.ember");
        public static readonly ulong Seed = 0xC0FFEEUL;

        public static ContentRegistry CreateContentRegistry(bool reverseInsertion = false)
        {
            var ember = new StatusEffectDefinition(
                EmberId,
                durationTicks: 3,
                maximumStacks: 4,
                periodicDamage: 2,
                triggeredEffect: null,
                modifiers: new[]
                {
                    new DamageModifier(ModifierStage.Override, 19, 0, "ember.override"),
                    new DamageModifier(ModifierStage.Clamp, 21, 0, "ember.ceiling"),
                    new DamageModifier(ModifierStage.PercentMultiply, 1000, 0, "ember.multiply"),
                    new DamageModifier(ModifierStage.PercentAdd, 2500, 0, "ember.percent"),
                    new DamageModifier(ModifierStage.Flat, 3, 0, "ember.flat"),
                    new DamageModifier(ModifierStage.Base, 8, 0, "ember.base")
                });
            var combat = new CombatDefinition(CombatId, heroHealth: 80, rivalHealth: 70, strikeEffect: EmberId);
            Definition[] definitions = reverseInsertion
                ? new Definition[] { combat, ember }
                : new Definition[] { ember, combat };
            return new ContentRegistry(GameDataVersion, definitions);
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
