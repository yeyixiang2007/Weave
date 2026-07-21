#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Platform.Persistence;
using Weave.ReferenceCombat;
using Weave.Unity.Adapter;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatSaveCodec : ISaveCodec<ReferenceCombatSaveData>
    {
        private const int PayloadFormat = 1;
        private const int CollectionLimit = 4096;

        public byte[] Encode(ReferenceCombatSaveData value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
            writer.Write(PayloadFormat);
            writer.Write(value.NextEventSequence);
            writer.Write(value.Combatants.Count);
            foreach (var combatant in value.Combatants)
            {
                writer.Write(combatant.Id.Value);
                writer.Write(combatant.Health);
            }

            writer.Write(value.Effects.Count);
            foreach (var effect in value.Effects)
            {
                writer.Write(effect.DefinitionId.Value);
                writer.Write(effect.Source.Value);
                writer.Write(effect.Target.Value);
                writer.Write(effect.Stacks);
                writer.Write(effect.RemainingTicks);
            }

            writer.Flush();
            return stream.ToArray();
        }

        public ReferenceCombatSaveData Decode(ReadOnlyMemory<byte> payload)
        {
            try
            {
                using var stream = new MemoryStream(payload.ToArray(), false);
                using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
                if (reader.ReadInt32() != PayloadFormat)
                    throw new InvalidDataException("Reference combat save payload format is unsupported.");
                var nextEventSequence = reader.ReadInt64();
                var combatantCount = ReadCount(reader, "combatants");
                var combatants = new List<SavedCombatant>(combatantCount);
                for (var index = 0; index < combatantCount; index++)
                {
                    combatants.Add(new SavedCombatant(
                        new EntityId(reader.ReadInt64()),
                        reader.ReadInt32()));
                }

                var effectCount = ReadCount(reader, "effects");
                var effects = new List<SavedStatusEffect>(effectCount);
                for (var index = 0; index < effectCount; index++)
                {
                    effects.Add(new SavedStatusEffect(
                        new ContentId(reader.ReadString()),
                        new EntityId(reader.ReadInt64()),
                        new EntityId(reader.ReadInt64()),
                        reader.ReadInt32(),
                        reader.ReadInt32()));
                }

                if (stream.Position != stream.Length)
                    throw new InvalidDataException("Reference combat save payload has trailing data.");
                return new ReferenceCombatSaveData(nextEventSequence, combatants, effects);
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new InvalidDataException("Reference combat save payload is malformed.", exception);
            }
        }

        private static int ReadCount(BinaryReader reader, string collection)
        {
            var count = reader.ReadInt32();
            if (count < 0 || count > CollectionLimit)
                throw new InvalidDataException("Reference combat save " + collection + " count is outside the supported range.");
            return count;
        }
    }

    public sealed class ReferenceCombatSaveValidator : ISaveValidator<ReferenceCombatSaveData>
    {
        public SaveValidation Validate(ReferenceCombatSaveData value)
        {
            if (value == null)
                return SaveValidation.Invalid("reference-combat.save.missing", "Reference combat save data is required.");
            return value.TryValidate(out var code, out var message)
                ? SaveValidation.Valid()
                : SaveValidation.Invalid(code, message);
        }
    }

    public sealed class ReferenceCombatCheckpointSystem : IWeaveFrameSystem, IDisposable
    {
        public const string Slot = "reference-combat-session";

        private readonly ReferenceCombatApplication _application;
        private readonly SaveCoordinator<ReferenceCombatSaveData> _coordinator;
        private Task _pendingSave = Task.CompletedTask;
        private string? _observedHash;
        private bool _isDisposed;

        public ReferenceCombatCheckpointSystem(
            ReferenceCombatApplication application,
            SaveCoordinator<ReferenceCombatSaveData> coordinator)
        {
            _application = application ?? throw new ArgumentNullException(nameof(application));
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        }

        public WeaveFramePhase Phase => WeaveFramePhase.LatePresentation;

        public Exception? LastFailure { get; private set; }

        public async Task RestoreAsync(CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            var save = await _coordinator.LoadAsync(Slot, cancellationToken);
            if (save != null) _application.RestoreSaveData(save);
            _observedHash = _application.Host.ComputeStateHash();
        }

        public void Execute(WeaveFrameContext context)
        {
            ThrowIfDisposed();
            var currentHash = _application.Host.ComputeStateHash();
            if (string.Equals(currentHash, _observedHash, StringComparison.Ordinal)) return;
            _observedHash = currentHash;
            _pendingSave = SaveAsync(_application.CaptureSaveData());
        }

        public Task FlushAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _pendingSave;
        }

        public void Dispose()
        {
            if (_isDisposed) return;
            _isDisposed = true;
            try
            {
                _pendingSave.GetAwaiter().GetResult();
            }
            finally
            {
                _coordinator.Dispose();
            }
        }

        private async Task SaveAsync(ReferenceCombatSaveData save)
        {
            try
            {
                await _coordinator.SaveAsync(Slot, save).ConfigureAwait(false);
                LastFailure = null;
            }
            catch (Exception exception)
            {
                LastFailure = exception;
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(ReferenceCombatCheckpointSystem));
        }
    }
}
