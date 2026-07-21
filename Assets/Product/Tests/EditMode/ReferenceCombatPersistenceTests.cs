#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Platform.Persistence;
using Weave.Product.Composition;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.TestKit;
using Weave.Simulation;
using Weave.Unity.Adapter;

namespace Weave.Product.Tests
{
    public sealed class ReferenceCombatPersistenceTests
    {
        [Test]
        public void CheckpointRestoresAuthoritativeStateAndPersistsLaterChanges()
        {
            var source = CreateApplication();
            source.Execute(ReferenceCombatEvidence.FixedCommand());
            var saved = source.CaptureSaveData();
            var store = new RecordingSaveStore { LoadedValue = saved };
            var restored = CreateApplication();
            using var checkpoints = new ReferenceCombatCheckpointSystem(
                restored,
                new SaveCoordinator<ReferenceCombatSaveData>(
                    store,
                    new ReferenceCombatSaveValidator(),
                    TimeSpan.Zero));

            checkpoints.RestoreAsync(default).GetAwaiter().GetResult();
            var restoredHealth = restored.Host.State.Combatants[new EntityId(20)].Health;
            restored.Execute(new StrikeCommand(
                ReferenceCombatDomainTestKit.Metadata("checkpoint.followup"),
                new EntityId(10),
                new EntityId(20),
                12));
            checkpoints.Execute(new WeaveFrameContext(
                WeaveFramePhase.LatePresentation,
                TimeSpan.Zero));
            checkpoints.FlushAsync().GetAwaiter().GetResult();

            Assert.That(restoredHealth, Is.EqualTo(source.Host.State.Combatants[new EntityId(20)].Health));
            Assert.That(store.Writes, Has.Count.EqualTo(1));
            Assert.That(store.Writes[0].Combatants[1].Health, Is.LessThan(restoredHealth));
            Assert.That(checkpoints.LastFailure, Is.Null);
        }

        [Test]
        public void CorruptedPrimarySaveRecoversReferenceCombatCheckpoint()
        {
            var directory = Path.Combine(
                Path.GetTempPath(),
                "weave-reference-combat-save-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LocalFileSaveStore<ReferenceCombatSaveData>(
                    directory,
                    "reference-combat.session",
                    new ReferenceCombatSaveCodec(),
                    new Sha256ContentIntegrityValidator(),
                    new SaveMigrationRegistry());
                var application = CreateApplication();
                var original = application.CaptureSaveData();
                store.SaveAsync(ReferenceCombatCheckpointSystem.Slot, original).GetAwaiter().GetResult();
                application.Execute(ReferenceCombatEvidence.FixedCommand());
                store.SaveAsync(
                    ReferenceCombatCheckpointSystem.Slot,
                    application.CaptureSaveData()).GetAwaiter().GetResult();
                File.WriteAllBytes(
                    Path.Combine(directory, ReferenceCombatCheckpointSystem.Slot + ".save"),
                    new byte[] { 0x13, 0x37 });

                var recovered = store.LoadAsync(ReferenceCombatCheckpointSystem.Slot).GetAwaiter().GetResult();

                Assert.That(recovered, Is.Not.Null);
                Assert.That(
                    recovered!.Combatants[1].Health,
                    Is.EqualTo(original.Combatants[1].Health));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void SaveCodecRejectsInvalidAndTrailingPayloadData()
        {
            var codec = new ReferenceCombatSaveCodec();
            var encoded = codec.Encode(CreateApplication().CaptureSaveData());
            Array.Resize(ref encoded, encoded.Length + 1);

            Assert.That(
                () => codec.Decode(encoded),
                Throws.TypeOf<InvalidDataException>());
            Assert.That(
                new ReferenceCombatSaveValidator().Validate(new ReferenceCombatSaveData(
                    -1,
                    Array.Empty<SavedCombatant>(),
                    Array.Empty<SavedStatusEffect>())).IsValid,
                Is.False);
        }

        [Test]
        public void RuntimeShutdownWaitsForBackgroundCheckpointWithoutMainThreadDeadlock()
        {
            var application = CreateApplication();
            var checkpoints = new ReferenceCombatCheckpointSystem(
                application,
                new SaveCoordinator<ReferenceCombatSaveData>(
                    new DelayedSaveStore(),
                    new ReferenceCombatSaveValidator(),
                    TimeSpan.Zero));
            application.Execute(ReferenceCombatEvidence.FixedCommand());
            checkpoints.Execute(new WeaveFrameContext(
                WeaveFramePhase.LatePresentation,
                TimeSpan.Zero));

            var disposal = Task.Run(() => checkpoints.Dispose());

            Assert.That(disposal.Wait(TimeSpan.FromSeconds(2)), Is.True);
            Assert.That(disposal.IsFaulted, Is.False);
        }

        private static ReferenceCombatApplication CreateApplication()
        {
            return ReferenceCombatApplication.Create(
                ReferenceCombatDomainTestKit.CreateRuleSet(),
                new SimulationSession(
                    ReferenceCombatEvidence.Version,
                    ReferenceCombatEvidence.Seed,
                    TimeSpan.FromMilliseconds(100)));
        }

        private sealed class RecordingSaveStore : ISaveStore<ReferenceCombatSaveData>
        {
            public List<ReferenceCombatSaveData> Writes { get; } = new List<ReferenceCombatSaveData>();
            public ReferenceCombatSaveData? LoadedValue { get; set; }

            public Task SaveAsync(
                string slot,
                ReferenceCombatSaveData value,
                CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Writes.Add(value);
                LoadedValue = value;
                return Task.CompletedTask;
            }

            public Task<ReferenceCombatSaveData?> LoadAsync(
                string slot,
                CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(LoadedValue);
            }

            public Task SaveEnvelopeAsync(
                string slot,
                SaveEnvelope envelope,
                CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public Task<SaveEnvelope?> LoadEnvelopeAsync(
                string slot,
                CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public bool Exists(string slot) => LoadedValue != null;
        }

        private sealed class DelayedSaveStore : ISaveStore<ReferenceCombatSaveData>
        {
            public async Task SaveAsync(
                string slot,
                ReferenceCombatSaveData value,
                CancellationToken cancellationToken = default)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
            }

            public Task<ReferenceCombatSaveData?> LoadAsync(
                string slot,
                CancellationToken cancellationToken = default) =>
                Task.FromResult<ReferenceCombatSaveData?>(null);

            public Task SaveEnvelopeAsync(
                string slot,
                SaveEnvelope envelope,
                CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public Task<SaveEnvelope?> LoadEnvelopeAsync(
                string slot,
                CancellationToken cancellationToken = default) => throw new NotSupportedException();

            public bool Exists(string slot) => false;
        }
    }
}
