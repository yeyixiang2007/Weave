#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Replay;
using Weave.Simulation;

namespace Weave.Tests
{
    public sealed class SimulationReplayVerificationTests
    {
        private static readonly VersionMetadata FixedVersion = new VersionMetadata(
            "release.fixed",
            "rules.duel.fixed",
            "data.duel.fixed",
            "save.fixed",
            "replay.fixed");

        [Test]
        public void FramePartitioningProducesTheSameTicksAndHash()
        {
            var combined = CreateHost();
            var partitioned = CreateHost();
            combined.Start();
            partitioned.Start();

            combined.AdvanceFrame(TimeSpan.FromMilliseconds(250));
            partitioned.AdvanceFrame(TimeSpan.FromMilliseconds(40));
            partitioned.AdvanceFrame(TimeSpan.FromMilliseconds(60));
            partitioned.AdvanceFrame(TimeSpan.FromMilliseconds(150));

            Assert.That(combined.Tick, Is.EqualTo(partitioned.Tick));
            Assert.That(combined.ComputeStateHash(), Is.EqualTo(partitioned.ComputeStateHash()));
            Assert.That(combined.State.Phases, Is.EqualTo(partitioned.State.Phases));
        }

        [Test]
        public void FrameBudgetRetainsAuthoritativeTickDebt()
        {
            var host = CreateHost(frameTickBudget: 2);
            host.Start();

            var delayedFrame = host.AdvanceFrame(TimeSpan.FromMilliseconds(450));
            var recoveryFrame = host.AdvanceFrame(TimeSpan.Zero);

            Assert.That(delayedFrame.AdvancedTicks, Is.EqualTo(2));
            Assert.That(delayedFrame.TickDebt, Is.EqualTo(2));
            Assert.That(recoveryFrame.AdvancedTicks, Is.EqualTo(2));
            Assert.That(recoveryFrame.TickDebt, Is.Zero);
            Assert.That(recoveryFrame.RetainedTime, Is.EqualTo(TimeSpan.FromMilliseconds(50)));
        }

        [Test]
        public void SustainedTickDebtHonorsEveryFrameBudgetAndEventuallyAdvancesEveryTick()
        {
            var host = CreateHost(frameTickBudget: 2);
            host.Start();

            var delayedFrame = host.AdvanceFrame(TimeSpan.FromMilliseconds(950));
            var recoveryFrames = new[]
            {
                host.AdvanceFrame(TimeSpan.Zero),
                host.AdvanceFrame(TimeSpan.Zero),
                host.AdvanceFrame(TimeSpan.Zero),
                host.AdvanceFrame(TimeSpan.Zero)
            };

            Assert.That(delayedFrame.AdvancedTicks, Is.EqualTo(2));
            Assert.That(recoveryFrames.Select(frame => frame.AdvancedTicks), Is.EqualTo(new[] { 2, 2, 2, 1 }));
            Assert.That(recoveryFrames.All(frame => frame.AdvancedTicks <= 2), Is.True);
            Assert.That(host.Tick.Value, Is.EqualTo(9));
            Assert.That(host.TickDebt, Is.Zero);
            Assert.That(recoveryFrames[^1].RetainedTime, Is.EqualTo(TimeSpan.FromMilliseconds(50)));
        }

        [Test]
        public void StableSchedulerIgnoresContainerInsertionOrder()
        {
            var forward = new StableScheduler<string>();
            var reverse = new StableScheduler<string>();
            foreach (var key in new[] { "effect.armor", "effect.bleed", "effect.counter" })
            {
                forward.Schedule(new SimulationTick(4), key, key);
            }

            foreach (var key in new[] { "effect.counter", "effect.bleed", "effect.armor" })
            {
                reverse.Schedule(new SimulationTick(4), key, key);
            }

            Assert.That(forward.TakeDue(new SimulationTick(4)), Is.EqualTo(reverse.TakeDue(new SimulationTick(4))));
        }

        [Test]
        public void DuplicateCommandDoesNotMutateRuleState()
        {
            var host = CreateHost();
            host.Start();
            var command = FixedCommand(7);

            var accepted = host.Submit(command);
            var duplicate = host.Submit(command);

            Assert.That(accepted.Disposition, Is.EqualTo(CommandDisposition.Applied));
            Assert.That(duplicate.Disposition, Is.EqualTo(CommandDisposition.Duplicate));
            Assert.That(host.State.Score, Is.EqualTo(7));
        }

        [Test]
        public void RecursiveEffectWorkStopsAtItsDeclaredBudget()
        {
            var budget = new EffectExecutionBudget(operationLimit: 4, recursionLimit: 3);

            Assert.That(budget.TryConsume(0), Is.True);
            Assert.That(budget.TryConsume(1), Is.True);
            Assert.That(budget.TryConsume(2), Is.True);
            Assert.That(budget.TryConsume(3), Is.False);
            Assert.That(budget.TryConsume(0), Is.False);
            Assert.That(budget.IsExhausted, Is.True);
            Assert.That(budget.ConsumedOperations, Is.EqualTo(3));
        }

        [Test]
        public void BackgroundResultsEnterOnlyThroughWriterSynchronizationPoint()
        {
            var writer = new SingleWriterGuard();
            var mailbox = new BackgroundResultMailbox<string>();
            Task.Run(() => mailbox.Post("content.loaded", "content.loaded")).Wait();

            var results = mailbox.DrainAtSynchronizationPoint(writer);
            var crossThreadWrite = Task.Run(() => mailbox.DrainAtSynchronizationPoint(writer));

            Assert.That(results, Is.EqualTo(new[] { "content.loaded" }));
            Assert.That(() => crossThreadWrite.GetAwaiter().GetResult(), Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void BackgroundResultsUseStableKeysAcrossThreadArrivalOrders()
        {
            var expected = new[] { "content.alpha", "content.middle", "content.zeta" };
            string? expectedHash = null;
            var arrivalOrders = new[]
            {
                new[] { 2, 0, 1 },
                new[] { 1, 2, 0 },
                new[] { 0, 1, 2 }
            };

            foreach (var arrivalOrder in arrivalOrders)
            {
                var writer = new SingleWriterGuard();
                var mailbox = new BackgroundResultMailbox<string>();
                var gates = expected.Select(_ => new ManualResetEventSlim(false)).ToArray();
                var tasks = expected
                    .Select((value, index) => Task.Run(() =>
                    {
                        gates[index].Wait();
                        mailbox.Post(value, value);
                    }))
                    .ToArray();

                foreach (var index in arrivalOrder)
                {
                    gates[index].Set();
                    tasks[index].Wait();
                }

                var merged = mailbox.DrainAtSynchronizationPoint(writer);
                var hash = StateHash.Compute(Encoding.UTF8.GetBytes(string.Join("\n", merged)));

                Assert.That(merged, Is.EqualTo(expected));
                if (expectedHash == null) expectedHash = hash;
                Assert.That(hash, Is.EqualTo(expectedHash));
                foreach (var gate in gates) gate.Dispose();
            }
        }

        [Test]
        public void RandomStreamCheckpointRestoresStateAndRemovesLateStreams()
        {
            var streams = new DeterministicRandomStreams();
            var primaryName = new RandomStreamName("simulation.primary");
            var primary = streams.GetStream(primaryName, 42);
            primary.NextUInt32();
            var checkpoint = streams.CaptureCheckpoint();
            var expected = primary.NextUInt32();
            streams.GetStream(new RandomStreamName("simulation.late"), 99).NextUInt32();

            streams.RestoreCheckpoint(checkpoint);
            var restored = streams.GetStream(primaryName, 42).NextUInt32();

            Assert.That(restored, Is.EqualTo(expected));
            Assert.That(streams.CaptureStates().Count, Is.EqualTo(1));
        }

        [Test]
        public void SnapshotCopiesStateAndCarriesCanonicalHash()
        {
            var host = CreateHost();
            host.Start();
            host.Submit(FixedCommand(7));

            var snapshot = host.CaptureSnapshot(
                Guid.Parse("1accd746-20da-433c-9be2-20ccec4be621"),
                DateTimeOffset.UnixEpoch);
            host.Submit(new ScoreCommand(FixedCommand(7).Metadata, 11));

            Assert.That(snapshot.Snapshot.State.Score, Is.EqualTo(7));
            Assert.That(snapshot.Snapshot.StateHash, Is.EqualTo(StateHash.Compute(Encoding.UTF8.GetBytes("7|0"))));
            Assert.That(snapshot.Snapshot.Version, Is.EqualTo(FixedVersion));
        }

        [Test]
        public void ReplayRoundTripUsesAnExplicitCommandCodec()
        {
            var registry = new ReplayCommandRegistry();
            registry.Register(new ScoreCommandCodec());
            var envelope = registry.Encode(3, FixedCommand(7));
            var document = new ReplayDocument(
                new ReplaySessionHeader(FixedVersion, 0x71c4UL, TimeSpan.FromMilliseconds(100).Ticks),
                new[] { envelope },
                "state.fixed");

            var bytes = new ReplayBinaryCodec().Encode(document);
            var decoded = new ReplayBinaryCodec().Decode(bytes);
            var command = (ScoreCommand)registry.Decode(decoded.Commands.Single());

            Assert.That(command.Amount, Is.EqualTo(7));
            Assert.That(command.Metadata.CommandId, Is.EqualTo(FixedCommand(7).Metadata.CommandId));
            Assert.That(decoded.Header.Version, Is.EqualTo(FixedVersion));
            Assert.That(decoded.Header.Seed, Is.EqualTo(0x71c4UL));
            Assert.That(new ReplayBinaryCodec().Encode(decoded), Is.EqualTo(bytes));
        }

        [Test]
        public void ReplayRejectsMissingGameDataVersion()
        {
            var bytes = EncodeFixedReplay();
            ReplaceAscii(bytes, "data.duel.fixed", "               ");

            Assert.That(() => new ReplayBinaryCodec().Decode(bytes), Throws.TypeOf<ReplayCompatibilityException>());
        }

        [Test]
        public void ReplayRejectsIncompatibleFixtureVersion()
        {
            var bytes = EncodeFixedReplay();
            var incompatible = new VersionMetadata(
                "release.legacy",
                FixedVersion.RuleSetVersion,
                FixedVersion.GameDataVersion,
                FixedVersion.SaveVersion,
                FixedVersion.ReplayVersion);

            Assert.That(() => new ReplayBinaryCodec().Decode(bytes, incompatible), Throws.TypeOf<ReplayCompatibilityException>());
        }

        [Test]
        public void ReplayUsesRegisteredAotFormatterWithoutDynamicFallback()
        {
            Assert.That(ReplaySerializationPolicy.HasExplicitFormatter(typeof(ReplayDocument)), Is.True);
            Assert.That(ReplaySerializationPolicy.HasExplicitFormatter(typeof(object)), Is.False);
            Assert.That(ReplaySerializationPolicy.AllowsDynamicTypes, Is.False);
        }

        private static SimulationHost<DuelState, ScoreCommand> CreateHost(int frameTickBudget = 8)
        {
            return new SimulationHost<DuelState, ScoreCommand>(
                new DuelRuleSet(),
                new SimulationSession(FixedVersion, 0x71c4UL, TimeSpan.FromMilliseconds(100)),
                frameTickBudget);
        }

        private static ScoreCommand FixedCommand(int amount) => new ScoreCommand(
            new CommandMetadata(
                new CommandId(Guid.Parse("a0fd858d-0a6f-43cb-83d1-b13417576844")),
                new CorrelationId(Guid.Parse("705d93e5-99bb-4103-9102-879437c7ef87")),
                "headless.fixed",
                "score.fixed"),
            amount);

        private static byte[] EncodeFixedReplay()
        {
            var registry = new ReplayCommandRegistry();
            registry.Register(new ScoreCommandCodec());
            return new ReplayBinaryCodec().Encode(new ReplayDocument(
                new ReplaySessionHeader(FixedVersion, 0x71c4UL, TimeSpan.FromMilliseconds(100).Ticks),
                new[] { registry.Encode(0, FixedCommand(7)) },
                "state.fixed"));
        }

        private static void ReplaceAscii(byte[] bytes, string current, string replacement)
        {
            Assert.That(replacement.Length, Is.EqualTo(current.Length));
            var pattern = Encoding.ASCII.GetBytes(current);
            var replacementBytes = Encoding.ASCII.GetBytes(replacement);
            for (var offset = 0; offset <= bytes.Length - pattern.Length; offset++)
            {
                if (!bytes.Skip(offset).Take(pattern.Length).SequenceEqual(pattern))
                {
                    continue;
                }

                Array.Copy(replacementBytes, 0, bytes, offset, replacementBytes.Length);
                return;
            }

            Assert.Fail("Fixture field was not found.");
        }

        private sealed class DuelState
        {
            public int Score { get; set; }

            public int CompletedTicks { get; set; }

            public List<TickPhase> Phases { get; } = new List<TickPhase>();
        }

        private sealed class ScoreCommand : ICommand
        {
            public ScoreCommand(CommandMetadata metadata, int amount)
            {
                Metadata = metadata;
                Amount = amount;
            }

            public CommandMetadata Metadata { get; }

            public int Amount { get; }
        }

        private sealed class DuelRuleSet : ISimulationRuleSet<DuelState, ScoreCommand>
        {
            public DuelState CreateState(SimulationSession session) => new DuelState();

            public void Start(DuelState state, SimulationContext context)
            {
            }

            public void Stop(DuelState state, SimulationContext context)
            {
            }

            public CommandApplication ApplyCommand(DuelState state, ScoreCommand command, SimulationContext context)
            {
                state.Score += command.Amount;
                return CommandApplication.Applied();
            }

            public void AdvancePhase(DuelState state, TickPhase phase, SimulationContext context)
            {
                state.Phases.Add(phase);
                if (phase == TickPhase.StateCommit)
                {
                    state.CompletedTicks++;
                }
            }

            public byte[] EncodeCanonicalState(DuelState state) => Encoding.UTF8.GetBytes(
                state.Score.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "|"
                + state.CompletedTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));

            public DuelState CopyStateForSnapshot(DuelState state) => new DuelState
            {
                Score = state.Score,
                CompletedTicks = state.CompletedTicks
            };
        }

        private sealed class ScoreCommandCodec : ReplayCommandCodec<ScoreCommand>
        {
            public ScoreCommandCodec()
                : base("duel.score", "duel.score.fixed")
            {
            }

            protected override byte[] EncodePayload(ScoreCommand command) => Encoding.ASCII.GetBytes(
                command.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));

            protected override ScoreCommand DecodePayload(CommandMetadata metadata, byte[] payload) => new ScoreCommand(
                metadata,
                int.Parse(Encoding.ASCII.GetString(payload), System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
