#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Platform.Persistence
{
    public sealed class LocalFileSaveStore<T> : IManagedSaveStore
    {
        private readonly string _directory;
        private readonly string _schema;
        private readonly ISaveCodec<T> _codec;
        private readonly IContentIntegrityValidator _validator;
        private readonly SaveMigrationRegistry _migrations;
        private readonly SaveCategory _category;

        public LocalFileSaveStore(string directory, string schema, ISaveCodec<T> codec, IContentIntegrityValidator validator, SaveMigrationRegistry migrations, SaveCategory category = SaveCategory.Profile)
        {
            _directory = directory ?? throw new ArgumentNullException(nameof(directory));
            _schema = string.IsNullOrWhiteSpace(schema) ? throw new ArgumentException("Save schema is required.", nameof(schema)) : schema;
            _codec = codec ?? throw new ArgumentNullException(nameof(codec));
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            _migrations = migrations ?? throw new ArgumentNullException(nameof(migrations));
            _category = category;
        }

        public bool Exists(string slot) => File.Exists(GetPath(slot));

        public IReadOnlyList<SaveSlotDescriptor> ListSlots()
        {
            if (!Directory.Exists(_directory)) return Array.Empty<SaveSlotDescriptor>();
            var slots = new System.Collections.Generic.List<SaveSlotDescriptor>();
            foreach (var path in Directory.EnumerateFiles(_directory, "*.save"))
            {
                try
                {
                    var envelope = SaveEnvelopeCodec.Decode(File.ReadAllBytes(path));
                    var info = new FileInfo(path);
                    slots.Add(new SaveSlotDescriptor(Path.GetFileNameWithoutExtension(path), _category, envelope.Schema, info.LastWriteTimeUtc, info.Length));
                }
                catch (SaveIntegrityException) { }
            }
            slots.Sort((left, right) => string.CompareOrdinal(left.SlotId, right.SlotId));
            return slots.AsReadOnly();
        }

        public Task DeleteAsync(string slot, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = GetPath(slot); if (File.Exists(path)) File.Delete(path); return Task.CompletedTask;
        }

        public async Task<string> BackupAsync(string slot, CancellationToken cancellationToken = default)
        {
            var path = GetPath(slot); if (!File.Exists(path)) throw new FileNotFoundException("Save slot does not exist.", path);
            var backup = path + ".backup." + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var destination = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await source.CopyToAsync(destination, 81920, cancellationToken).ConfigureAwait(false);
            return backup;
        }

        public async Task<byte[]> ExportAsync(string slot, CancellationToken cancellationToken = default)
        {
            var path = GetPath(slot);
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var envelope = SaveEnvelopeCodec.Decode(bytes);
            if (!_validator.IsValid(envelope.Payload, envelope.Integrity)) throw new SaveIntegrityException("Exported save integrity validation failed.");
            return bytes;
        }

        public async Task ImportAsync(string slot, ReadOnlyMemory<byte> document, CancellationToken cancellationToken = default)
        {
            var envelope = SaveEnvelopeCodec.Decode(document.Span);
            if (!_validator.IsValid(envelope.Payload, envelope.Integrity)) throw new SaveIntegrityException("Imported save integrity validation failed.");
            await SaveEnvelopeAsync(slot, envelope, cancellationToken).ConfigureAwait(false);
        }

        public bool HasRecoveryCopy(string slot) => File.Exists(GetPath(slot) + ".recovery");

        public Task RestoreRecoveryCopyAsync(string slot, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = GetPath(slot); var recovery = path + ".recovery";
            if (!File.Exists(recovery)) throw new FileNotFoundException("Save recovery copy does not exist.", recovery);
            var envelope = SaveEnvelopeCodec.Decode(File.ReadAllBytes(recovery));
            if (!_validator.IsValid(envelope.Payload, envelope.Integrity)) throw new SaveIntegrityException("Save recovery integrity validation failed.");
            File.Copy(recovery, path, true);
            return Task.CompletedTask;
        }

        public async Task SaveEnvelopeAsync(string slot, SaveEnvelope envelope, CancellationToken cancellationToken = default)
        {
            if (envelope == null) throw new ArgumentNullException(nameof(envelope));
            if (!_validator.IsValid(envelope.Payload, envelope.Integrity))
                throw new SaveIntegrityException("Save envelope integrity validation failed.");
            var path = GetPath(slot);
            Directory.CreateDirectory(_directory);
            var temporary = path + ".pending";
            try
            {
                await File.WriteAllBytesAsync(temporary, SaveEnvelopeCodec.Encode(envelope), cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                ReplaceFile(temporary, path, path + ".recovery");
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        public async Task<SaveEnvelope?> LoadEnvelopeAsync(string slot, CancellationToken cancellationToken = default)
        {
            var path = GetPath(slot);
            if (!File.Exists(path)) return null;
            SaveEnvelope envelope;
            try { envelope = await ReadValidatedAsync(path, cancellationToken).ConfigureAwait(false); }
            catch (SaveIntegrityException) when (File.Exists(path + ".recovery")) { envelope = await ReadValidatedAsync(path + ".recovery", cancellationToken).ConfigureAwait(false); }
            if (!string.Equals(envelope.Schema, _schema, StringComparison.Ordinal))
            {
                var migrated = _migrations.Migrate(envelope, _schema, _validator);
                await SaveMigratedEnvelopeAsync(path, migrated, cancellationToken).ConfigureAwait(false);
                envelope = migrated;
            }
            return envelope;
        }

        public async Task SaveAsync(string slot, T value, CancellationToken cancellationToken = default)
        {
            var payload = _codec.Encode(value);
            var envelope = new SaveEnvelope(_schema, payload, _validator.Compute(payload));
            var path = GetPath(slot);
            Directory.CreateDirectory(_directory);
            var temporary = path + ".pending";
            var bytes = SaveEnvelopeCodec.Encode(envelope);
            try
            {
                await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                ReplaceFile(temporary, path, path + ".recovery");
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public async Task<T?> LoadAsync(string slot, CancellationToken cancellationToken = default)
        {
            var envelope = await LoadEnvelopeAsync(slot, cancellationToken).ConfigureAwait(false);
            if (envelope == null) return default;
            return _codec.Decode(envelope.Payload);
        }

        private async Task<SaveEnvelope> ReadValidatedAsync(string path, CancellationToken cancellationToken)
        {
            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var envelope = SaveEnvelopeCodec.Decode(bytes);
            if (!_validator.IsValid(envelope.Payload, envelope.Integrity)) throw new SaveIntegrityException("Save integrity validation failed.");
            return envelope;
        }

        private async Task SaveMigratedEnvelopeAsync(string path, SaveEnvelope envelope, CancellationToken cancellationToken)
        {
            var temporary = path + ".migration";
            var preserved = path + ".pre-migration";
            try
            {
                await File.WriteAllBytesAsync(temporary, SaveEnvelopeCodec.Encode(envelope), cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(path) && !File.Exists(preserved)) File.Copy(path, preserved, false);
                ReplaceFile(temporary, path, path + ".recovery");
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

        private string GetPath(string slot)
        {
            if (string.IsNullOrWhiteSpace(slot) || slot.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("Save slot is invalid.", nameof(slot));
            return Path.Combine(_directory, slot + ".save");
        }

        private static void ReplaceFile(string temporary, string destination, string recovery)
        {
            if (File.Exists(destination)) File.Replace(temporary, destination, recovery);
            else File.Move(temporary, destination);
        }
    }

    public static class SaveEnvelopeCodec
    {
        public static byte[] Encode(SaveEnvelope envelope) => SaveEnvelopeAotCodec.Encode(envelope);

        public static SaveEnvelope Decode(ReadOnlySpan<byte> bytes) => SaveEnvelopeAotCodec.Decode(bytes.ToArray());
    }
}
