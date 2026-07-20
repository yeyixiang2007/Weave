using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Platform.Persistence
{
    public sealed class LocalFileSaveStore<T> : ISaveStore<T>
    {
        private readonly string _directory;
        private readonly string _schema;
        private readonly ISaveCodec<T> _codec;
        private readonly IContentIntegrityValidator _validator;
        private readonly SaveMigrationRegistry _migrations;

        public LocalFileSaveStore(string directory, string schema, ISaveCodec<T> codec, IContentIntegrityValidator validator, SaveMigrationRegistry migrations)
        {
            _directory = directory ?? throw new ArgumentNullException(nameof(directory));
            _schema = string.IsNullOrWhiteSpace(schema) ? throw new ArgumentException("Save schema is required.", nameof(schema)) : schema;
            _codec = codec ?? throw new ArgumentNullException(nameof(codec));
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            _migrations = migrations ?? throw new ArgumentNullException(nameof(migrations));
        }

        public bool Exists(string slot) => File.Exists(GetPath(slot));

        public async Task SaveEnvelopeAsync(string slot, SaveEnvelope envelope, CancellationToken cancellationToken = default)
        {
            if (envelope == null) throw new ArgumentNullException(nameof(envelope));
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
            try { return await ReadValidatedAsync(path, cancellationToken).ConfigureAwait(false); }
            catch (SaveIntegrityException) when (File.Exists(path + ".recovery")) { return await ReadValidatedAsync(path + ".recovery", cancellationToken).ConfigureAwait(false); }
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
            var path = GetPath(slot);
            if (!File.Exists(path)) return default;
            SaveEnvelope envelope;
            try
            {
                envelope = await ReadValidatedAsync(path, cancellationToken).ConfigureAwait(false);
            }
            catch (SaveIntegrityException)
            {
                var recovery = path + ".recovery";
                if (!File.Exists(recovery)) throw;
                envelope = await ReadValidatedAsync(recovery, cancellationToken).ConfigureAwait(false);
            }
            if (!string.Equals(envelope.Schema, _schema, StringComparison.Ordinal))
            {
                var migrated = _migrations.Migrate(envelope, _schema, _validator);
                if (!_validator.IsValid(migrated.Payload, migrated.Integrity)) throw new SaveIntegrityException("Migrated save integrity validation failed.");
                await SaveMigratedEnvelopeAsync(path, migrated, cancellationToken).ConfigureAwait(false);
                envelope = migrated;
            }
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
        public static byte[] Encode(SaveEnvelope envelope)
        {
            var header = envelope.Schema + "\n" + envelope.ReleaseId + "\n" + envelope.CreatedUtc.ToString("O") + "\n" + envelope.Integrity + "\n";
            return Encoding.UTF8.GetBytes(header + Convert.ToBase64String(envelope.Payload));
        }

        public static SaveEnvelope Decode(ReadOnlySpan<byte> bytes)
        {
            var text = Encoding.UTF8.GetString(bytes.ToArray());
            var first = text.IndexOf('\n');
            var second = first < 0 ? -1 : text.IndexOf('\n', first + 1);
            var third = second < 0 ? -1 : text.IndexOf('\n', second + 1);
            var fourth = third < 0 ? -1 : text.IndexOf('\n', third + 1);
            if (first <= 0 || second <= first || third <= second || fourth <= third) throw new SaveIntegrityException("Save envelope is malformed.");
            try
            {
                var created = DateTimeOffset.Parse(text.Substring(second + 1, third - second - 1), null, System.Globalization.DateTimeStyles.RoundtripKind);
                return new SaveEnvelope(text.Substring(0, first), text.Substring(first + 1, second - first - 1), created, Convert.FromBase64String(text.Substring(fourth + 1)), text.Substring(third + 1, fourth - third - 1));
            }
            catch (Exception exception) { throw new SaveIntegrityException("Save envelope is malformed: " + exception.Message); }
        }
    }
}
