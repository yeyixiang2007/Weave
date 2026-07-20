#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Weave.Contracts;
using Weave.GameData;
using Weave.Replay;
using Weave.Simulation;

namespace Weave.ReferenceCombat.TestKit
{
    public static class ReferenceCombatDomainTestKit
    {
        public static ReferenceCombatRuleSet CreateRuleSet(
            ContentRegistry? content = null,
            IReadOnlyList<ICombatEventHandler>? handlers = null,
            int operationBudget = 16,
            int recursionBudget = 8) => new ReferenceCombatRuleSet(
                content ?? ReferenceCombatEvidence.CreateContentRegistry(),
                ReferenceCombatEvidence.CombatId,
                operationBudget,
                recursionBudget,
                handlers);

        public static ApplyStatusCommand StatusCommand(ContentId effectId, string identity = "status.test") =>
            new ApplyStatusCommand(
                Metadata(identity),
                new EntityId(10),
                new EntityId(20),
                effectId);

        public static CommandMetadata Metadata(string identity)
        {
            var bytes = System.Security.Cryptography.SHA256.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity));
            var commandBytes = new byte[16];
            var correlationBytes = new byte[16];
            Array.Copy(bytes, commandBytes, commandBytes.Length);
            Array.Copy(bytes, commandBytes.Length, correlationBytes, 0, correlationBytes.Length);
            return new CommandMetadata(
                new CommandId(new Guid(commandBytes)),
                new CorrelationId(new Guid(correlationBytes)),
                "testkit.reference-combat",
                identity);
        }
    }

    public static class ReferenceCombatSimulationTestKit
    {
        public static SimulationHost<ReferenceCombatState, ReferenceCombatCommand> CreateHost(
            ReferenceCombatRuleSet? ruleSet = null,
            VersionMetadata? version = null,
            ulong? seed = null,
            int frameBudget = 32)
        {
            return new SimulationHost<ReferenceCombatState, ReferenceCombatCommand>(
                ruleSet ?? ReferenceCombatDomainTestKit.CreateRuleSet(),
                new SimulationSession(
                    version ?? ReferenceCombatEvidence.Version,
                    seed ?? ReferenceCombatEvidence.Seed,
                    TimeSpan.FromMilliseconds(100)),
                frameBudget);
        }

        public static string RunToHash(
            IEnumerable<ReferenceCombatCommand> commands,
            IEnumerable<TimeSpan> deltas,
            ReferenceCombatRuleSet? ruleSet = null)
        {
            var host = CreateHost(ruleSet);
            host.Start();
            foreach (var command in commands)
            {
                host.Submit(command);
            }

            foreach (var delta in deltas)
            {
                host.AdvanceFrame(delta);
            }

            return host.ComputeStateHash();
        }
    }

    public static class ReferenceCombatReplayTestKit
    {
        public static byte[] EncodeFixedFixture()
        {
            var result = Headless.ReferenceCombatHeadlessRunner.RunFixedEvidence();
            return new ReplayBinaryCodec().Encode(result.Replay);
        }

        public static ReplayDocument DecodeAndRequireReferenceCompatibility(byte[] bytes)
        {
            return new ReplayBinaryCodec().Decode(bytes, ReferenceCombatEvidence.Version);
        }

        public static byte[] WithMissingGameDataVersion(byte[] replayBytes)
        {
            var copy = (byte[])replayBytes.Clone();
            ReplaceAscii(copy, ReferenceCombatEvidence.Version.GameDataVersion, new string(' ', ReferenceCombatEvidence.Version.GameDataVersion.Length));
            return copy;
        }

        public static byte[] EncodeArchivedVersionFixture()
        {
            var current = new ReplayBinaryCodec().Decode(EncodeFixedFixture());
            var archivedVersion = new VersionMetadata(
                "release.archived",
                current.Header.Version.RuleSetVersion,
                current.Header.Version.GameDataVersion,
                current.Header.Version.SaveVersion,
                "replay.archived");
            return new ReplayBinaryCodec().Encode(new ReplayDocument(
                new ReplaySessionHeader(archivedVersion, current.Header.Seed, current.Header.TickIntervalTicks),
                current.Commands,
                current.FinalStateHash));
        }

        private static void ReplaceAscii(byte[] bytes, string current, string replacement)
        {
            var pattern = System.Text.Encoding.ASCII.GetBytes(current);
            var replacementBytes = System.Text.Encoding.ASCII.GetBytes(replacement);
            for (var offset = 0; offset <= bytes.Length - pattern.Length; offset++)
            {
                if (!bytes.Skip(offset).Take(pattern.Length).SequenceEqual(pattern))
                {
                    continue;
                }

                Array.Copy(replacementBytes, 0, bytes, offset, replacementBytes.Length);
                return;
            }

            throw new InvalidOperationException("Replay field was not found.");
        }
    }
}
