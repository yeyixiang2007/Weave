#nullable enable

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Contracts;
using Weave.GameData;

namespace Weave.Tests
{
    public sealed class GameDataVerificationTests
    {
        private static readonly GameDataVersion FixtureVersion = new GameDataVersion("combat-fixture");

        [Test]
        public void HandAuthoredDefinitionsAreReadOnlyAndResolvedByContentIdentifier()
        {
            var archer = new CombatantDefinition(new ContentId("combatants.archer"), 18, 5);
            var registry = new ContentRegistry(FixtureVersion, new Definition[] { archer });

            var result = registry.Resolve<CombatantDefinition>(new ContentId("COMBATANTS.ARCHER"));

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(archer));
            Assert.That(result.Value.Health, Is.EqualTo(18));
            Assert.That(result.Value.Attack, Is.EqualTo(5));
        }

        [Test]
        public void RegistryCopiesDefinitionsIntoStableContentOrder()
        {
            var source = new List<Definition>
            {
                new CombatantDefinition(new ContentId("combatants.mage"), 12, 7),
                new CombatantDefinition(new ContentId("combatants.archer"), 18, 5)
            };
            var registry = new ContentRegistry(FixtureVersion, source);

            source.Clear();

            Assert.That(
                registry.Definitions.Select(definition => definition.Id.Value),
                Is.EqualTo(new[] { "combatants.archer", "combatants.mage" }));
        }

        [Test]
        public void MissingGameDataVersionIsRejectedBeforeExecution()
        {
            var result = CreateRegistry().VerifyForExecution(null);

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo(GameDataErrors.VersionMissingCode));
        }

        [Test]
        public void MismatchedGameDataVersionIsRejectedBeforeExecution()
        {
            var result = CreateRegistry().VerifyForExecution(new GameDataVersion("outdated-fixture"));

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo(GameDataErrors.VersionMismatchCode));
            Assert.That(result.Error.IsRecoverable, Is.False);
        }

        [Test]
        public void MatchingGameDataVersionAllowsExecution()
        {
            var result = CreateRegistry().VerifyForExecution(FixtureVersion);

            Assert.That(result.IsSuccess, Is.True);
        }

        [Test]
        public void MissingAndWronglyTypedDefinitionsReturnStableErrors()
        {
            var registry = CreateRegistry();
            var missing = registry.Resolve<CombatantDefinition>(new ContentId("combatants.missing"));
            var wrongType = registry.Resolve<StatusDefinition>(new ContentId("combatants.archer"));

            Assert.That(missing.IsSuccess, Is.False);
            Assert.That(missing.Error.Code, Is.EqualTo(GameDataErrors.DefinitionMissingCode));
            Assert.That(wrongType.IsSuccess, Is.False);
            Assert.That(wrongType.Error.Code, Is.EqualTo(GameDataErrors.DefinitionTypeMismatchCode));
        }

        [Test]
        public void DuplicateContentIdentifiersAreRejected()
        {
            var definitions = new Definition[]
            {
                new CombatantDefinition(new ContentId("combatants.archer"), 18, 5),
                new CombatantDefinition(new ContentId("COMBATANTS.ARCHER"), 20, 6)
            };

            Assert.That(
                () => new ContentRegistry(FixtureVersion, definitions),
                Throws.ArgumentException.With.Property("ParamName").EqualTo("definitions"));
        }

        [Test]
        public void DefaultContentIdentifierCannotCreateDefinition()
        {
            Assert.That(
                () => new CombatantDefinition(default, 18, 5),
                Throws.ArgumentException.With.Property("ParamName").EqualTo("id"));
        }

        private static ContentRegistry CreateRegistry()
        {
            return new ContentRegistry(
                FixtureVersion,
                new Definition[]
                {
                    new CombatantDefinition(new ContentId("combatants.archer"), 18, 5)
                });
        }

        private sealed class CombatantDefinition : Definition
        {
            public CombatantDefinition(ContentId id, int health, int attack)
                : base(id)
            {
                Health = health;
                Attack = attack;
            }

            public int Health { get; }

            public int Attack { get; }
        }

        private sealed class StatusDefinition : Definition
        {
            public StatusDefinition(ContentId id)
                : base(id)
            {
            }
        }
    }
}
