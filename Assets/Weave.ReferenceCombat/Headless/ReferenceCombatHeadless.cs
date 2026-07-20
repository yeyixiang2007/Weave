#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Weave.Contracts;
using Weave.Replay;
using Weave.Simulation;

namespace Weave.ReferenceCombat.Headless
{
    public sealed class HeadlessCombatResult
    {
        public HeadlessCombatResult(string stateHash, ReferenceCombatState state, ReplayDocument replay)
        {
            StateHash = stateHash;
            State = state;
            Replay = replay;
        }

        public string StateHash { get; }

        public ReferenceCombatState State { get; }

        public ReplayDocument Replay { get; }
    }

    public static class ReferenceCombatHeadlessRunner
    {
        public static HeadlessCombatResult RunFixedEvidence(IReadOnlyList<TimeSpan>? frameDeltas = null)
        {
            var session = new SimulationSession(
                ReferenceCombatEvidence.Version,
                ReferenceCombatEvidence.Seed,
                TimeSpan.FromMilliseconds(100));
            var ruleSet = new ReferenceCombatRuleSet(
                ReferenceCombatEvidence.CreateContentRegistry(),
                ReferenceCombatEvidence.CombatId,
                effectOperationBudget: 16,
                effectRecursionBudget: 8);
            var application = ReferenceCombatApplication.Create(ruleSet, session);
            var host = application.Host;
            var command = ReferenceCombatEvidence.FixedCommand();
            var receipt = application.Execute(command);
            if (!receipt.IsSuccess)
            {
                throw new InvalidOperationException("Fixed command was not applied: " + receipt.Error.Message);
            }

            foreach (var delta in frameDeltas ?? new[] { TimeSpan.FromMilliseconds(300) })
            {
                host.AdvanceFrame(delta);
            }

            var hash = host.ComputeStateHash();
            var replay = new ReplayDocument(
                new ReplaySessionHeader(session.Version, session.Seed, session.TickInterval.Ticks),
                application.ReplaySink.Commands,
                hash);
            return new HeadlessCombatResult(hash, host.State.Copy(), replay);
        }

        public static string ReplayAndVerify(ReplayDocument replay, IReadOnlyList<TimeSpan> frameDeltas)
        {
            if (replay == null)
            {
                throw new ArgumentNullException(nameof(replay));
            }

            var registry = CreateReplayRegistry();
            var session = new SimulationSession(
                replay.Header.Version,
                replay.Header.Seed,
                TimeSpan.FromTicks(replay.Header.TickIntervalTicks));
            var ruleSet = new ReferenceCombatRuleSet(
                ReferenceCombatEvidence.CreateContentRegistry(),
                ReferenceCombatEvidence.CombatId,
                effectOperationBudget: 16,
                effectRecursionBudget: 8);
            var application = ReferenceCombatApplication.Create(ruleSet, session);
            var host = application.Host;
            foreach (var envelope in replay.Commands)
            {
                while (host.Tick.Value < envelope.Tick)
                {
                    host.AdvanceFrame(session.TickInterval);
                }

                var command = (ReferenceCombatCommand)registry.Decode(envelope);
                var receipt = command is StrikeCommand strike
                    ? application.Execute(strike)
                    : application.Execute((ApplyStatusCommand)command);
                if (!receipt.IsSuccess)
                {
                    throw new ReplayCompatibilityException("Replay command was rejected: " + receipt.Error.Message);
                }
            }

            foreach (var delta in frameDeltas)
            {
                host.AdvanceFrame(delta);
            }

            var hash = host.ComputeStateHash();
            if (!string.Equals(hash, replay.FinalStateHash, StringComparison.Ordinal))
            {
                throw new ReplayCompatibilityException("Replay final state hash does not match.");
            }

            return hash;
        }

        public static ReplayCommandRegistry CreateReplayRegistry()
        {
            var registry = new ReplayCommandRegistry();
            registry.Register(new StrikeCommandCodec());
            registry.Register(new ApplyStatusCommandCodec());
            return registry;
        }
    }

    public readonly struct SeedFailure
    {
        public SeedFailure(ulong seed, string invariant, string detail)
        {
            Seed = seed;
            Invariant = invariant;
            Detail = detail;
        }

        public ulong Seed { get; }

        public string Invariant { get; }

        public string Detail { get; }
    }

    public static class ReferenceCombatSeedExplorer
    {
        public static IReadOnlyList<SeedFailure> Explore(
            IEnumerable<ulong> seeds,
            Func<ulong, SeedFailure?> evaluate)
        {
            if (seeds == null)
            {
                throw new ArgumentNullException(nameof(seeds));
            }

            if (evaluate == null)
            {
                throw new ArgumentNullException(nameof(evaluate));
            }

            var failures = new List<SeedFailure>();
            foreach (var seed in seeds.OrderBy(value => value))
            {
                var failure = evaluate(seed);
                if (failure.HasValue)
                {
                    failures.Add(failure.Value);
                }
            }

            return failures;
        }

        public static ulong Minimize(ulong failingSeed, Func<ulong, bool> stillFails)
        {
            if (stillFails == null)
            {
                throw new ArgumentNullException(nameof(stillFails));
            }

            if (!stillFails(failingSeed))
            {
                throw new ArgumentException("Seed does not reproduce the failure.", nameof(failingSeed));
            }

            var candidate = failingSeed;
            for (var bit = 63; bit >= 0; bit--)
            {
                var smaller = candidate & ~(1UL << bit);
                if (stillFails(smaller))
                {
                    candidate = smaller;
                }
            }

            return candidate;
        }

        public static void SaveFixture(string path, SeedFailure failure)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Fixture path is required.", nameof(path));
            }

            var contents = string.Join("\n", new[]
            {
                "seed=" + failure.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "invariant=" + Escape(failure.Invariant),
                "detail=" + Escape(failure.Detail),
                string.Empty
            });
            File.WriteAllText(path, contents, new UTF8Encoding(false));
        }

        public static SeedFailure PreserveMinimalFailure(
            ulong failingSeed,
            Func<ulong, SeedFailure?> evaluate,
            string fixturePath)
        {
            if (evaluate == null)
            {
                throw new ArgumentNullException(nameof(evaluate));
            }

            var initialFailure = evaluate(failingSeed);
            if (!initialFailure.HasValue)
            {
                throw new ArgumentException("Seed does not reproduce the failure.", nameof(failingSeed));
            }

            var minimizedSeed = Minimize(failingSeed, seed => evaluate(seed).HasValue);
            var minimizedFailure = evaluate(minimizedSeed);
            if (!minimizedFailure.HasValue)
            {
                throw new InvalidOperationException("Minimized Seed no longer reproduces the failure.");
            }

            SaveFixture(fixturePath, minimizedFailure.Value);
            return minimizedFailure.Value;
        }

        private static string Escape(string value) => (value ?? string.Empty).Replace("\r", " ").Replace("\n", " ");
    }
}
