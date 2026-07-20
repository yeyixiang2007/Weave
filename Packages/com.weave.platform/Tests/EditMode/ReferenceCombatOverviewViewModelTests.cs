#nullable enable

using System;
using System.Linq;
using NUnit.Framework;
using Weave.Contracts;
using Weave.ReferenceCombat.UI;
using Weave.ReferenceCombat.TestKit;

namespace Weave.Tests
{
    public sealed class ReferenceCombatOverviewViewModelTests
    {
        [Test]
        public void SelectionPublishesImmutablePresentationSnapshotAndDispatchesIds()
        {
            var attacker = new EntityId(10);
            var target = new EntityId(20);
            var commands = new RecordingCommands();
            using var viewModel = new ReferenceCombatOverviewPageViewModel(attacker, commands);
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            viewModel.Refresh(host.State);
            var beforeSelection = viewModel.Snapshot.Current;

            Assert.That(viewModel.SelectTarget(target), Is.True);
            Assert.That(viewModel.RequestStrike(), Is.True);
            Assert.That(beforeSelection.SelectedTarget, Is.Null);
            Assert.That(beforeSelection.Combatants.Single(combatant => combatant.CombatantId.Equals(target)).IsSelected, Is.False);
            Assert.That(viewModel.Snapshot.Current.SelectedTarget, Is.EqualTo(target));
            Assert.That(commands.Attacker, Is.EqualTo(attacker));
            Assert.That(commands.Target, Is.EqualTo(target));
        }

        [Test]
        public void ViewModelFieldsDoNotRetainUnityObjectsOrMutableDomainEntities()
        {
            var fieldTypes = typeof(ReferenceCombatOverviewPageViewModel)
                .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Select(field => field.FieldType)
                .ToArray();

            Assert.That(fieldTypes.Any(type => IsUnityType(type)), Is.False);
            Assert.That(
                fieldTypes.Any(type => type == typeof(Weave.ReferenceCombat.ReferenceCombatState)),
                Is.False);
            Assert.That(
                fieldTypes.Any(type => type == typeof(Weave.ReferenceCombat.CombatantState)),
                Is.False);
        }

        private static bool IsUnityType(Type type)
        {
            while (type != null)
            {
                if (string.Equals(type.FullName, "UnityEngine.Object", StringComparison.Ordinal))
                {
                    return true;
                }

                type = type.BaseType!;
            }

            return false;
        }

        private sealed class RecordingCommands : IReferenceCombatOverviewCommands
        {
            public EntityId? Attacker { get; private set; }
            public EntityId? Target { get; private set; }

            public void RequestStrike(EntityId attacker, EntityId target)
            {
                Attacker = attacker;
                Target = target;
            }
        }
    }
}
