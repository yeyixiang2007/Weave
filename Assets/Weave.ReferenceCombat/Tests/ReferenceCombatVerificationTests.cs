#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Application;
using Weave.Contracts;
using Weave.GameData;
using Weave.Kernel;
using Weave.ReferenceCombat.ExtensionProof;
using Weave.ReferenceCombat.Headless;
using Weave.ReferenceCombat.TestKit;
using Weave.Replay;
using Weave.Serialization;
using Weave.Simulation;

namespace Weave.ReferenceCombat.Tests
{
    public sealed class ReferenceCombatVerificationTests
    {
        [Test]
        public void PublishedGenericDefinitionsMaterializeIntoReferenceCombatTypes()
        {
            var bundle = new DefinitionBundle(
                ReferenceCombatEvidence.GameDataVersion,
                new GameDataSchemaVersion("combat-schema"),
                new Definition[]
                {
                    new StructuredDefinition(
                        ReferenceCombatEvidence.CombatId,
                        new ContentId("combat"),
                        new[]
                        {
                            new DefinitionField(0, "80"),
                            new DefinitionField(1, "70"),
                            new DefinitionField(2, ReferenceCombatEvidence.EmberId.Value)
                        }),
                    new StructuredDefinition(
                        ReferenceCombatEvidence.EmberId,
                        new ContentId("status"),
                        new[]
                        {
                            new DefinitionField(0, "3"),
                            new DefinitionField(1, "4"),
                            new DefinitionField(2, "2")
                        })
                });

            var codec = new GameDataBinaryCodec();
            var payload = codec.Encode(bundle);
            var decoded = codec.Load(payload);
            Assert.That(decoded.IsSuccess, Is.True);
            var registry = ReferenceCombatEvidence.CreateContentRegistry(payload, codec);

            Assert.That(registry.Resolve<CombatDefinition>(ReferenceCombatEvidence.CombatId).IsSuccess, Is.True);
            Assert.That(registry.Resolve<StatusEffectDefinition>(ReferenceCombatEvidence.EmberId).IsSuccess, Is.True);
        }

        [Test]
        public void ProductPublishedContentPassesIntegrityAndInitializesCombatValues()
        {
            var registry = ReferenceCombatEvidence.LoadPublishedContent(
                File.ReadAllBytes(ProductContentPath("reference-combat-manifest.json")),
                File.ReadAllBytes(ProductContentPath("reference-combat-definitions.bytes")));
            var combat = registry.Resolve<CombatDefinition>(ReferenceCombatEvidence.CombatId);

            Assert.That(combat.IsSuccess, Is.True);
            Assert.That(combat.Value.HeroHealth, Is.EqualTo(80));
            Assert.That(combat.Value.RivalHealth, Is.EqualTo(70));
        }

        [Test]
        public void FixedEvidenceCarriesPinnedVersionsSeedCommandAndContent()
        {
            var result = ReferenceCombatHeadlessRunner.RunFixedEvidence();

            Assert.That(result.Replay.Header.Version, Is.EqualTo(ReferenceCombatEvidence.Version));
            Assert.That(result.Replay.Header.Seed, Is.EqualTo(ReferenceCombatEvidence.Seed));
            Assert.That(result.Replay.Commands.Single().Metadata.CommandId, Is.EqualTo(ReferenceCombatEvidence.FixedCommand().Metadata.CommandId));
            Assert.That(
                result.State.Events.Any(combatEvent =>
                    combatEvent.Kind == CombatEventKind.StatusApplied
                    && combatEvent.ContentId.Equals(ReferenceCombatEvidence.EmberId)),
                Is.True);
            Assert.That(
                result.State.Events.Any(combatEvent =>
                    combatEvent.Kind == CombatEventKind.StatusExpired
                    && combatEvent.ContentId.Equals(ReferenceCombatEvidence.EmberId)),
                Is.True);
            Assert.That(result.State.Combatants[new EntityId(20)].Health, Is.EqualTo(55));
        }

        [Test]
        public void ContentInsertionOrderDoesNotChangeCanonicalOutcome()
        {
            var forward = ReferenceCombatDomainTestKit.CreateRuleSet(ReferenceCombatEvidence.CreateContentRegistry());
            var reverse = ReferenceCombatDomainTestKit.CreateRuleSet(ReferenceCombatEvidence.CreateContentRegistry(reverseInsertion: true));

            var forwardHash = ReferenceCombatSimulationTestKit.RunToHash(
                new[] { ReferenceCombatEvidence.FixedCommand() },
                new[] { TimeSpan.FromMilliseconds(300) },
                forward);
            var reverseHash = ReferenceCombatSimulationTestKit.RunToHash(
                new[] { ReferenceCombatEvidence.FixedCommand() },
                new[] { TimeSpan.FromMilliseconds(300) },
                reverse);

            Assert.That(reverseHash, Is.EqualTo(forwardHash));
        }

        [Test]
        public void FrameDeltaPartitionDoesNotChangeCanonicalOutcome()
        {
            var combined = ReferenceCombatHeadlessRunner.RunFixedEvidence(
                new[] { TimeSpan.FromMilliseconds(300) });
            var partitioned = ReferenceCombatHeadlessRunner.RunFixedEvidence(
                new[]
                {
                    TimeSpan.FromMilliseconds(40),
                    TimeSpan.FromMilliseconds(60),
                    TimeSpan.FromMilliseconds(90),
                    TimeSpan.FromMilliseconds(110)
                });

            Assert.That(partitioned.StateHash, Is.EqualTo(combined.StateHash));
        }

        [Test]
        public void DuplicateCommandLeavesStateAndEventsUnchanged()
        {
            var ruleSet = ReferenceCombatDomainTestKit.CreateRuleSet();
            var application = ReferenceCombatApplication.Create(
                ruleSet,
                new SimulationSession(ReferenceCombatEvidence.Version, ReferenceCombatEvidence.Seed, TimeSpan.FromMilliseconds(100)));
            var host = application.Host;
            var command = ReferenceCombatEvidence.FixedCommand();

            Assert.That(application.Execute(command).Value.WasDuplicate, Is.False);
            var acceptedHash = host.ComputeStateHash();
            Assert.That(application.Execute(command).Value.WasDuplicate, Is.True);

            Assert.That(host.ComputeStateHash(), Is.EqualTo(acceptedHash));
            Assert.That(host.State.Events.Count, Is.EqualTo(2));
            Assert.That(application.ReplaySink.Commands.Count, Is.EqualTo(1));
        }

        [Test]
        public void ReplayFailureRollsBackAuthoritativeStateAndAllowsRetry()
        {
            var replayError = new Error(
                "replay.fixture.unavailable",
                ErrorCategory.Unavailable,
                "The replay fixture is unavailable.",
                true);
            var application = ReferenceCombatApplication.Create(
                ReferenceCombatDomainTestKit.CreateRuleSet(),
                new SimulationSession(
                    ReferenceCombatEvidence.Version,
                    ReferenceCombatEvidence.Seed,
                    TimeSpan.FromMilliseconds(100)),
                replayCoordinator: new RejectingReplayCoordinator(replayError));
            var originalHash = application.Host.ComputeStateHash();
            var originalEvents = application.Host.State.Events.Count;
            var command = ReferenceCombatEvidence.FixedCommand();

            var rejected = application.Execute(command);
            var retried = application.Execute(command);
            var committedHash = application.Host.ComputeStateHash();
            var duplicate = application.Execute(command);

            Assert.That(rejected.IsSuccess, Is.False);
            Assert.That(rejected.Error, Is.EqualTo(replayError));
            Assert.That(retried.IsSuccess, Is.True);
            Assert.That(committedHash, Is.Not.EqualTo(originalHash));
            Assert.That(application.Host.State.Events.Count, Is.GreaterThan(originalEvents));
            Assert.That(duplicate.IsSuccess, Is.True);
            Assert.That(duplicate.Value.WasDuplicate, Is.True);
            Assert.That(application.Host.ComputeStateHash(), Is.EqualTo(committedHash));
            Assert.That(application.ReplaySink.Commands, Is.Empty);
        }

        [Test]
        public void ModifierPipelineUsesDeclaredStageOrderAndStableKeys()
        {
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            host.Submit(ReferenceCombatEvidence.FixedCommand());
            var followUp = new StrikeCommand(
                ReferenceCombatDomainTestKit.Metadata("strike.modifier-pipeline"),
                new EntityId(10),
                new EntityId(20),
                99);

            host.Submit(followUp);

            Assert.That(host.State.Combatants[new EntityId(20)].Health, Is.EqualTo(42));
            Assert.That(host.State.Effects.Single().Stacks, Is.EqualTo(2));
        }

        [Test]
        public void RecursiveEffectBudgetRejectsWithoutPartialCommit()
        {
            var recursiveId = new ContentId("status.recursive");
            var content = new ContentRegistry(
                ReferenceCombatEvidence.GameDataVersion,
                new Definition[]
                {
                    new CombatDefinition(ReferenceCombatEvidence.CombatId, 80, 70, recursiveId),
                    new StatusEffectDefinition(recursiveId, 3, 4, 0, recursiveId, Array.Empty<DamageModifier>())
                });
            var ruleSet = ReferenceCombatDomainTestKit.CreateRuleSet(content, operationBudget: 5, recursionBudget: 3);
            var host = ReferenceCombatSimulationTestKit.CreateHost(ruleSet);
            host.Start();
            var originalHash = host.ComputeStateHash();

            var application = host.Submit(ReferenceCombatEvidence.FixedCommand());

            Assert.That(application.Disposition, Is.EqualTo(CommandDisposition.Rejected));
            Assert.That(application.Reason, Is.EqualTo("effect.budget.exhausted"));
            Assert.That(host.ComputeStateHash(), Is.EqualTo(originalHash));
            Assert.That(host.State.Events, Is.Empty);
            Assert.That(ruleSet.LastBudgetDiagnostic.HasValue, Is.True);
            Assert.That(ruleSet.LastBudgetDiagnostic!.Value.EffectId, Is.EqualTo(recursiveId));
            Assert.That(ruleSet.LastBudgetDiagnostic.Value.RecursionDepth, Is.EqualTo(3));
        }

        [Test]
        public void RuntimeHandlerFailureDoesNotRollbackOrRedeliverCommittedEvents()
        {
            var handler = new ThrowingHandler();
            var ruleSet = ReferenceCombatDomainTestKit.CreateRuleSet(handlers: new[] { handler });
            var host = ReferenceCombatSimulationTestKit.CreateHost(ruleSet);
            host.Start();
            host.Submit(ReferenceCombatEvidence.FixedCommand());
            host.AdvanceFrame(TimeSpan.FromMilliseconds(100));
            var delivered = handler.Attempts;
            var hash = host.ComputeStateHash();

            host.AdvanceFrame(TimeSpan.Zero);

            Assert.That(host.State.Combatants[new EntityId(20)].Health, Is.EqualTo(59));
            Assert.That(host.ComputeStateHash(), Is.EqualTo(hash));
            Assert.That(handler.Attempts, Is.EqualTo(delivered));
            Assert.That(ruleSet.RuntimeHandlerFailures.Count, Is.EqualTo(delivered));
        }

        [Test]
        public void BackgroundResultAppearsOnlyAtSynchronizationPoint()
        {
            var ruleSet = ReferenceCombatDomainTestKit.CreateRuleSet();
            var host = ReferenceCombatSimulationTestKit.CreateHost(ruleSet);
            host.Start();
            Task.Run(() => ruleSet.PostRuntimeNote("content.ready", "content.ready")).Wait();

            Assert.That(ruleSet.SynchronizedRuntimeNotes, Is.Empty);
            host.AdvanceFrame(TimeSpan.FromMilliseconds(100));

            Assert.That(ruleSet.SynchronizedRuntimeNotes, Is.EqualTo(new[] { "content.ready" }));
        }

        [Test]
        public void BackgroundResultsMergeByDomainKeyInsteadOfArrivalOrder()
        {
            var ruleSet = ReferenceCombatDomainTestKit.CreateRuleSet();
            var host = ReferenceCombatSimulationTestKit.CreateHost(ruleSet);
            host.Start();

            Task.Run(() => ruleSet.PostRuntimeNote("runtime.zeta", "zeta.ready")).Wait();
            Task.Run(() => ruleSet.PostRuntimeNote("runtime.alpha", "alpha.ready")).Wait();
            Task.Run(() => ruleSet.PostRuntimeNote("runtime.middle", "middle.ready")).Wait();

            host.AdvanceFrame(TimeSpan.FromMilliseconds(100));

            Assert.That(ruleSet.SynchronizedRuntimeNotes, Is.EqualTo(new[]
            {
                "alpha.ready",
                "middle.ready",
                "zeta.ready"
            }));
        }

        [Test]
        public void CapturedCombatantRejectsBackgroundMutation()
        {
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            var combatant = host.State.Combatants[new EntityId(20)];
            var originalHealth = combatant.Health;
            var setter = typeof(CombatantState)
                .GetProperty(nameof(CombatantState.Health))!
                .GetSetMethod(true)!;

            var failure = Task.Run(() =>
            {
                try
                {
                    setter.Invoke(combatant, new object[] { 0 });
                    return null;
                }
                catch (TargetInvocationException exception)
                {
                    return exception.InnerException;
                }
            }).GetAwaiter().GetResult();

            Assert.That(failure, Is.TypeOf<InvalidOperationException>());
            Assert.That(combatant.Health, Is.EqualTo(originalHealth));
        }

        [Test]
        public void SnapshotContainsIndependentAuthoritativeStateAndHash()
        {
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            host.Submit(ReferenceCombatEvidence.FixedCommand());
            var snapshot = host.CaptureSnapshot(
                Guid.Parse("195b2f6d-a603-48d5-978a-8f1aa42a0de5"),
                DateTimeOffset.UnixEpoch);

            host.AdvanceFrame(TimeSpan.FromMilliseconds(100));

            Assert.That(snapshot.Snapshot.StateHash, Is.Not.EqualTo(host.ComputeStateHash()));
            Assert.That(snapshot.Snapshot.State.Combatants[new EntityId(20)].Health, Is.EqualTo(61));
            Assert.That(snapshot.Snapshot.State.Events.Count, Is.EqualTo(2));
        }

        [Test]
        public void ReplayRoundTripReachesRecordedHash()
        {
            var evidence = ReferenceCombatHeadlessRunner.RunFixedEvidence();
            var bytes = new ReplayBinaryCodec().Encode(evidence.Replay);
            var replay = ReferenceCombatReplayTestKit.DecodeAndRequireReferenceCompatibility(bytes);

            var hash = ReferenceCombatHeadlessRunner.ReplayAndVerify(
                replay,
                new[] { TimeSpan.FromMilliseconds(120), TimeSpan.FromMilliseconds(180) });

            Assert.That(hash, Is.EqualTo(evidence.StateHash));
        }

        [Test]
        public void GoldenReplayFixtureLoadsFromDiskAndReachesRecordedHash()
        {
            var bytes = File.ReadAllBytes(FixturePath("reference-combat-golden.msgpack"));
            var replay = ReferenceCombatReplayTestKit.DecodeAndRequireReferenceCompatibility(bytes);

            var hash = ReferenceCombatHeadlessRunner.ReplayAndVerify(
                replay,
                new[] { TimeSpan.FromMilliseconds(75), TimeSpan.FromMilliseconds(125), TimeSpan.FromMilliseconds(100) });

            Assert.That(hash, Is.EqualTo(replay.FinalStateHash));
        }

        [Test]
        public void ReplayWithoutGameDataVersionIsRejected()
        {
            var bytes = ReferenceCombatReplayTestKit.WithMissingGameDataVersion(
                ReferenceCombatReplayTestKit.EncodeFixedFixture());

            Assert.That(() => new ReplayBinaryCodec().Decode(bytes), Throws.TypeOf<ReplayCompatibilityException>());
        }

        [Test]
        public void ArchivedReplayVersionIsRejected()
        {
            var bytes = File.ReadAllBytes(FixturePath("reference-combat-archived.msgpack"));

            Assert.That(
                () => new ReplayBinaryCodec().Decode(bytes, ReferenceCombatEvidence.Version),
                Throws.TypeOf<ReplayCompatibilityException>());
        }

        [Test]
        public void SavedRecursiveSeedReproducesBudgetRejection()
        {
            var seedLine = File.ReadLines(FixturePath("recursive-budget.seed"))
                .Single(line => line.StartsWith("seed=", StringComparison.Ordinal));
            var seed = ulong.Parse(seedLine.Substring("seed=".Length), CultureInfo.InvariantCulture);
            var recursiveId = new ContentId("status.recursive.fixture");
            var content = new ContentRegistry(
                ReferenceCombatEvidence.GameDataVersion,
                new Definition[]
                {
                    new CombatDefinition(ReferenceCombatEvidence.CombatId, 80, 70, recursiveId),
                    new StatusEffectDefinition(recursiveId, 3, 4, 0, recursiveId, Array.Empty<DamageModifier>())
                });
            var ruleSet = ReferenceCombatDomainTestKit.CreateRuleSet(content, operationBudget: 5, recursionBudget: 3);
            var host = new SimulationHost<ReferenceCombatState, ReferenceCombatCommand>(
                ruleSet,
                new SimulationSession(ReferenceCombatEvidence.Version, seed, TimeSpan.FromMilliseconds(100)),
                8);
            host.Start();
            var originalHash = host.ComputeStateHash();

            var application = host.Submit(ReferenceCombatEvidence.FixedCommand());

            Assert.That(application.Disposition, Is.EqualTo(CommandDisposition.Rejected));
            Assert.That(host.ComputeStateHash(), Is.EqualTo(originalHash));
        }

        [Test]
        public void SeedMinimizerPreservesTheFailurePredicate()
        {
            var minimized = ReferenceCombatSeedExplorer.Minimize(0xC0FFEEUL, seed => (seed & 0x20UL) != 0);

            Assert.That(minimized, Is.EqualTo(0x20UL));
        }

        [Test]
        public void SeedExplorerMinimizesAndSavesFailureFixture()
        {
            var fixturePath = Path.Combine(Path.GetTempPath(), "weave-reference-combat-seed.fixture");
            var failure = ReferenceCombatSeedExplorer.PreserveMinimalFailure(
                0xC0FFEEUL,
                seed => (seed & 0x20UL) == 0
                    ? (SeedFailure?)null
                    : new SeedFailure(seed, "effect.budget.exhausted", "authoritative state unchanged"),
                fixturePath);

            Assert.That(failure.Seed, Is.EqualTo(0x20UL));
            Assert.That(File.ReadAllLines(fixturePath), Does.Contain("seed=32"));
            File.Delete(fixturePath);
        }

        [Test]
        public void IndependentRuleSetRunsWithoutCombatStatusEffectTypes()
        {
            var host = new SimulationHost<BeaconState, IgniteBeaconCommand>(
                new BeaconRuleSet(),
                new SimulationSession(ReferenceCombatEvidence.Version, ReferenceCombatEvidence.Seed, TimeSpan.FromMilliseconds(100)),
                8);
            host.Start();
            var command = new IgniteBeaconCommand(
                ReferenceCombatDomainTestKit.Metadata("beacon.ignite"),
                "north-gate");

            Assert.That(host.Submit(command).Disposition, Is.EqualTo(CommandDisposition.Applied));
            Assert.That(host.State.LitBeacon, Is.EqualTo("north-gate"));
        }

        private sealed class ThrowingHandler : ICombatEventHandler
        {
            public string StableKey => "presentation.throwing";

            public int Attempts { get; private set; }

            public void Handle(CombatEvent combatEvent)
            {
                Attempts++;
                throw new InvalidOperationException("presentation unavailable");
            }
        }

        private sealed class RejectingReplayCoordinator : IReplayCoordinator
        {
            private readonly Error _error;
            private bool _rejectNext = true;

            public RejectingReplayCoordinator(Error error)
            {
                _error = error;
            }

            public Result Record(ICommand command, System.Threading.CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!_rejectNext) return Result.Success();
                _rejectNext = false;
                return Result.Failure(_error);
            }
        }

        private static string FixturePath(string fileName)
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(
                    directory.FullName,
                    "Assets",
                    "Weave.ReferenceCombat",
                    "Tests",
                    "Fixtures",
                    fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException("Reference combat fixture was not found.", fileName);
        }

        private static string ProductContentPath(string fileName)
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(
                    directory.FullName,
                    "Assets",
                    "Product",
                    "Resources",
                    "ReferenceCombat",
                    fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException("Reference combat product content was not found.", fileName);
        }
    }
}
