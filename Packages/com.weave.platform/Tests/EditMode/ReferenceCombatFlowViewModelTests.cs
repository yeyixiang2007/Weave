#nullable enable

using System;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using Weave.Contracts;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.UI;
using Weave.ReferenceCombat.TestKit;

namespace Weave.Tests
{
    public sealed class ReferenceCombatFlowViewModelTests
    {
        [Test]
        public void OverviewRequestsDetailsOnlyForKnownCombatant()
        {
            var attacker = new EntityId(10);
            var target = new EntityId(20);
            var flow = new RecordingFlowActions();
            using var viewModel = new ReferenceCombatOverviewPageViewModel(
                attacker,
                new RecordingCommands(),
                flow);
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            viewModel.Refresh(host.State);

            Assert.That(viewModel.RequestCombatantDetails(target), Is.True);
            Assert.That(viewModel.RequestCombatantDetails(new EntityId(404)), Is.False);
            Assert.That(flow.DetailsCombatant, Is.EqualTo(target));
        }

        [Test]
        public void DetailsPublishesImmutableSnapshotAndRequestsNavigationById()
        {
            var attacker = new EntityId(10);
            var target = new EntityId(20);
            var flow = new RecordingFlowActions();
            using var viewModel = new ReferenceCombatDetailsPageViewModel(attacker, target, flow);
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            viewModel.Refresh(host.State);
            var snapshot = viewModel.Snapshot.Current;

            Assert.That(snapshot.CombatantId, Is.EqualTo(target));
            Assert.That(snapshot.IsAvailable, Is.True);
            Assert.That(snapshot.IsAttacker, Is.False);
            Assert.That(snapshot.CanRequestStrike, Is.True);
            Assert.That(viewModel.RequestStrikeConfirmation(), Is.True);
            Assert.That(flow.ConfirmationAttacker, Is.EqualTo(attacker));
            Assert.That(flow.ConfirmationTarget, Is.EqualTo(target));

            host.Submit(ReferenceCombatEvidence.FixedCommand());
            host.AdvanceFrame(TimeSpan.FromMilliseconds(100));
            viewModel.Refresh(host.State);

            viewModel.RequestBack();
            Assert.That(flow.BackRequestCount, Is.EqualTo(1));
            Assert.That(viewModel.Snapshot.Current.Health, Is.Not.EqualTo(snapshot.Health));
            Assert.That(snapshot.Health, Is.GreaterThan(viewModel.Snapshot.Current.Health));
        }

        [Test]
        public void MissingOrAttackingCombatantCannotRequestStrikeConfirmation()
        {
            var attacker = new EntityId(10);
            var flow = new RecordingFlowActions();
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            using var attackerDetails = new ReferenceCombatDetailsPageViewModel(attacker, attacker, flow);
            using var missingDetails = new ReferenceCombatDetailsPageViewModel(
                attacker,
                new EntityId(404),
                flow);

            attackerDetails.Refresh(host.State);
            missingDetails.Refresh(host.State);

            Assert.That(attackerDetails.Snapshot.Current.CanRequestStrike, Is.False);
            Assert.That(missingDetails.Snapshot.Current.IsAvailable, Is.False);
            Assert.That(attackerDetails.RequestStrikeConfirmation(), Is.False);
            Assert.That(missingDetails.RequestStrikeConfirmation(), Is.False);
            Assert.That(flow.ConfirmationTarget, Is.Null);
        }

        [Test]
        public void ConfirmRequestsApplicationCommandBeforePublishingResult()
        {
            var attacker = new EntityId(10);
            var target = new EntityId(20);
            var commands = new RecordingCommands();
            var flow = new RecordingFlowActions(() => commands.RequestCount);
            using var viewModel = new StrikeConfirmationViewModel(attacker, target, commands, flow);

            Assert.That(viewModel.Confirm(), Is.True);
            Assert.That(viewModel.Confirm(), Is.False);
            Assert.That(viewModel.Cancel(), Is.False);
            Assert.That(commands.RequestCount, Is.EqualTo(1));
            Assert.That(commands.Attacker, Is.EqualTo(attacker));
            Assert.That(commands.Target, Is.EqualTo(target));
            Assert.That(flow.CommandCountWhenCompleted, Is.EqualTo(1));
            Assert.That(flow.Result, Is.EqualTo(new StrikeConfirmationResult(
                attacker,
                target,
                StrikeConfirmationOutcome.Confirmed)));
        }

        [Test]
        public void CancelPublishesResultWithoutRequestingApplicationCommand()
        {
            var attacker = new EntityId(10);
            var target = new EntityId(20);
            var commands = new RecordingCommands();
            var flow = new RecordingFlowActions();
            using var viewModel = new StrikeConfirmationViewModel(attacker, target, commands, flow);

            Assert.That(viewModel.Cancel(), Is.True);
            Assert.That(viewModel.Cancel(), Is.False);
            Assert.That(commands.RequestCount, Is.Zero);
            Assert.That(flow.Result, Is.EqualTo(new StrikeConfirmationResult(
                attacker,
                target,
                StrikeConfirmationOutcome.Cancelled)));
        }

        [Test]
        public void FlowViewModelsDoNotRetainUnityObjectsOrMutableDomainEntities()
        {
            var viewModelTypes = new[]
            {
                typeof(ReferenceCombatOverviewPageViewModel),
                typeof(ReferenceCombatDetailsPageViewModel),
                typeof(StrikeConfirmationViewModel)
            };

            foreach (var viewModelType in viewModelTypes)
            {
                var fieldTypes = viewModelType
                    .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Select(field => field.FieldType)
                    .ToArray();
                Assert.That(fieldTypes.Any(IsUnityType), Is.False, viewModelType.FullName);
                Assert.That(fieldTypes.Contains(typeof(ReferenceCombatState)), Is.False, viewModelType.FullName);
                Assert.That(fieldTypes.Contains(typeof(CombatantState)), Is.False, viewModelType.FullName);
            }
        }

        [Test]
        public void DisposedFlowViewModelsAreCollectible()
        {
            var references = CreateDisposedViewModelReferences();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.That(references.All(reference => !reference.IsAlive), Is.True);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] CreateDisposedViewModelReferences()
        {
            var flow = new RecordingFlowActions();
            var commands = new RecordingCommands();
            var details = new ReferenceCombatDetailsPageViewModel(
                new EntityId(10),
                new EntityId(20),
                flow);
            var confirmation = new StrikeConfirmationViewModel(
                new EntityId(10),
                new EntityId(20),
                commands,
                flow);
            var references = new[]
            {
                new WeakReference(details),
                new WeakReference(confirmation)
            };
            details.Dispose();
            confirmation.Dispose();
            return references;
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

            public int RequestCount { get; private set; }

            public void RequestStrike(EntityId attacker, EntityId target)
            {
                Attacker = attacker;
                Target = target;
                RequestCount++;
            }
        }

        private sealed class RecordingFlowActions : IReferenceCombatFlowActions
        {
            private readonly Func<int>? _readCommandCount;

            public RecordingFlowActions(Func<int>? readCommandCount = null)
            {
                _readCommandCount = readCommandCount;
            }

            public EntityId? DetailsCombatant { get; private set; }

            public int BackRequestCount { get; private set; }

            public EntityId? ConfirmationAttacker { get; private set; }

            public EntityId? ConfirmationTarget { get; private set; }

            public StrikeConfirmationResult? Result { get; private set; }

            public int? CommandCountWhenCompleted { get; private set; }

            public void RequestCombatantDetails(EntityId combatantId)
            {
                DetailsCombatant = combatantId;
            }

            public void RequestDetailsBack()
            {
                BackRequestCount++;
            }

            public void RequestStrikeConfirmation(EntityId attacker, EntityId target)
            {
                ConfirmationAttacker = attacker;
                ConfirmationTarget = target;
            }

            public void CompleteStrikeConfirmation(StrikeConfirmationResult result)
            {
                Result = result;
                CommandCountWhenCompleted = _readCommandCount?.Invoke();
            }
        }
    }
}
