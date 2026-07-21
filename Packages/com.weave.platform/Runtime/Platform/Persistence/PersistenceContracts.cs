#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Platform.Persistence
{
    public enum SaveCategory { Session, Profile, Settings }

    public sealed class SaveSlotDescriptor
    {
        public SaveSlotDescriptor(string slotId, SaveCategory category, string schema, DateTimeOffset updatedUtc, long byteLength)
        {
            SlotId = string.IsNullOrWhiteSpace(slotId) ? throw new ArgumentException("Save slot identifier is required.", nameof(slotId)) : slotId;
            Schema = string.IsNullOrWhiteSpace(schema) ? throw new ArgumentException("Save schema is required.", nameof(schema)) : schema;
            if (byteLength < 0) throw new ArgumentOutOfRangeException(nameof(byteLength));
            Category = category; UpdatedUtc = updatedUtc; ByteLength = byteLength;
        }
        public string SlotId { get; }
        public SaveCategory Category { get; }
        public string Schema { get; }
        public DateTimeOffset UpdatedUtc { get; }
        public long ByteLength { get; }
    }

    public sealed class SaveEnvelope
    {
        public SaveEnvelope(string schema, byte[] payload, string integrity)
            : this(schema, "unspecified", DateTimeOffset.UnixEpoch, payload, integrity) { }

        public SaveEnvelope(string schema, string releaseId, DateTimeOffset createdUtc, byte[] payload, string integrity)
        {
            Schema = string.IsNullOrWhiteSpace(schema) ? throw new ArgumentException("Save schema is required.", nameof(schema)) : schema;
            ReleaseId = string.IsNullOrWhiteSpace(releaseId) ? throw new ArgumentException("Save release is required.", nameof(releaseId)) : releaseId;
            CreatedUtc = createdUtc;
            Payload = payload ?? throw new ArgumentNullException(nameof(payload));
            Integrity = string.IsNullOrWhiteSpace(integrity) ? throw new ArgumentException("Save integrity is required.", nameof(integrity)) : integrity;
        }

        public string Schema { get; }
        public string ReleaseId { get; }
        public DateTimeOffset CreatedUtc { get; }
        public byte[] Payload { get; }
        public string Integrity { get; }
    }

    public interface ISaveCodec<T>
    {
        byte[] Encode(T value);
        T Decode(ReadOnlyMemory<byte> payload);
    }

    public interface ISaveMigration
    {
        string SourceSchema { get; }
        string TargetSchema { get; }
        byte[] Migrate(ReadOnlyMemory<byte> payload);
    }

    public interface ISaveStore
    {
        Task SaveEnvelopeAsync(string slot, SaveEnvelope envelope, CancellationToken cancellationToken = default);
        Task<SaveEnvelope?> LoadEnvelopeAsync(string slot, CancellationToken cancellationToken = default);
        bool Exists(string slot);
    }

    public interface IManagedSaveStore : ISaveStore
    {
        IReadOnlyList<SaveSlotDescriptor> ListSlots();
        Task DeleteAsync(string slot, CancellationToken cancellationToken = default);
        Task<string> BackupAsync(string slot, CancellationToken cancellationToken = default);
        Task<byte[]> ExportAsync(string slot, CancellationToken cancellationToken = default);
        Task ImportAsync(string slot, ReadOnlyMemory<byte> document, CancellationToken cancellationToken = default);
        bool HasRecoveryCopy(string slot);
        Task RestoreRecoveryCopyAsync(string slot, CancellationToken cancellationToken = default);
    }

    public interface ISaveStore<T> : ISaveStore
    {
        Task SaveAsync(string slot, T value, CancellationToken cancellationToken = default);
        Task<T?> LoadAsync(string slot, CancellationToken cancellationToken = default);
    }

    public interface IContentIntegrityValidator
    {
        string Compute(ReadOnlySpan<byte> payload);
        bool IsValid(ReadOnlySpan<byte> payload, string integrity);
    }

    public readonly struct SaveValidation
    {
        private SaveValidation(bool isValid, string code, string message)
        {
            IsValid = isValid;
            Code = code;
            Message = message;
        }

        public bool IsValid { get; }
        public string Code { get; }
        public string Message { get; }

        public static SaveValidation Valid() => new SaveValidation(true, string.Empty, string.Empty);

        public static SaveValidation Invalid(string code, string message)
        {
            if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("Save validation code is required.", nameof(code));
            if (string.IsNullOrWhiteSpace(message)) throw new ArgumentException("Save validation message is required.", nameof(message));
            return new SaveValidation(false, code, message);
        }
    }

    public interface ISaveValidator<in T>
    {
        SaveValidation Validate(T value);
    }

    public sealed class SaveValidationException : InvalidOperationException
    {
        public SaveValidationException(string code, string message)
            : base(message)
        {
            Code = string.IsNullOrWhiteSpace(code)
                ? throw new ArgumentException("Save validation code is required.", nameof(code))
                : code;
        }

        public string Code { get; }
    }

    public sealed class SaveCoordinator<T> : IDisposable
    {
        private readonly ISaveStore<T> _store;
        private readonly ISaveValidator<T> _validator;
        private readonly TimeSpan _minimumWriteInterval;
        private readonly Func<DateTimeOffset> _utcNow;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;
        private readonly SemaphoreSlim _writeLock = new SemaphoreSlim(1, 1);
        private DateTimeOffset? _lastCommittedAt;
        private bool _isDisposed;

        public SaveCoordinator(
            ISaveStore<T> store,
            ISaveValidator<T> validator,
            TimeSpan minimumWriteInterval,
            Func<DateTimeOffset>? utcNow = null,
            Func<TimeSpan, CancellationToken, Task>? delay = null)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            if (minimumWriteInterval < TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(minimumWriteInterval));
            _minimumWriteInterval = minimumWriteInterval;
            _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
            _delay = delay ?? ((duration, cancellationToken) => Task.Delay(duration, cancellationToken));
        }

        public async Task<T?> LoadAsync(string slot, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            var value = await _store.LoadAsync(slot, cancellationToken).ConfigureAwait(false);
            if (value != null)
            {
                EnsureValid(value);
            }

            return value;
        }

        public async Task SaveAsync(string slot, T value, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            EnsureValid(value);
            await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ThrowIfDisposed();
                if (_lastCommittedAt.HasValue)
                {
                    var remaining = _minimumWriteInterval - (_utcNow() - _lastCommittedAt.Value);
                    if (remaining > TimeSpan.Zero)
                    {
                        await _delay(remaining, cancellationToken).ConfigureAwait(false);
                    }
                }

                await _store.SaveAsync(slot, value, cancellationToken).ConfigureAwait(false);
                _lastCommittedAt = _utcNow();
            }
            finally
            {
                _writeLock.Release();
            }
        }

        public void Dispose()
        {
            _isDisposed = true;
        }

        private void EnsureValid(T value)
        {
            var validation = _validator.Validate(value);
            if (!validation.IsValid)
            {
                throw new SaveValidationException(validation.Code, validation.Message);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(SaveCoordinator<T>));
        }
    }

    public sealed class SaveConflictCandidate<T>
    {
        public SaveConflictCandidate(string source, DateTimeOffset createdUtc, T value)
        {
            Source = string.IsNullOrWhiteSpace(source)
                ? throw new ArgumentException("Save conflict source is required.", nameof(source))
                : source;
            CreatedUtc = createdUtc;
            Value = value;
        }

        public string Source { get; }
        public DateTimeOffset CreatedUtc { get; }
        public T Value { get; }
    }

    public enum SaveConflictDisposition
    {
        UseLocal,
        UseRemote,
        RequiresUserDecision
    }

    public readonly struct SaveConflictResolution<T>
    {
        private SaveConflictResolution(SaveConflictDisposition disposition, T value, bool hasValue)
        {
            Disposition = disposition;
            Value = value;
            HasValue = hasValue;
        }

        public SaveConflictDisposition Disposition { get; }
        public T Value { get; }
        public bool HasValue { get; }

        public static SaveConflictResolution<T> UseLocal(T value) =>
            new SaveConflictResolution<T>(SaveConflictDisposition.UseLocal, value, true);

        public static SaveConflictResolution<T> UseRemote(T value) =>
            new SaveConflictResolution<T>(SaveConflictDisposition.UseRemote, value, true);

        public static SaveConflictResolution<T> RequiresUserDecision() =>
            new SaveConflictResolution<T>(SaveConflictDisposition.RequiresUserDecision, default!, false);
    }

    public interface ISaveConflictResolver<T>
    {
        SaveConflictResolution<T> Resolve(
            SaveConflictCandidate<T> local,
            SaveConflictCandidate<T> remote);
    }

    public sealed class NewestSaveConflictResolver<T> : ISaveConflictResolver<T>
    {
        private readonly IEqualityComparer<T> _equalityComparer;

        public NewestSaveConflictResolver(IEqualityComparer<T>? equalityComparer = null)
        {
            _equalityComparer = equalityComparer ?? EqualityComparer<T>.Default;
        }

        public SaveConflictResolution<T> Resolve(
            SaveConflictCandidate<T> local,
            SaveConflictCandidate<T> remote)
        {
            if (local == null) throw new ArgumentNullException(nameof(local));
            if (remote == null) throw new ArgumentNullException(nameof(remote));
            if (local.CreatedUtc > remote.CreatedUtc)
                return SaveConflictResolution<T>.UseLocal(local.Value);
            if (remote.CreatedUtc > local.CreatedUtc)
                return SaveConflictResolution<T>.UseRemote(remote.Value);
            return _equalityComparer.Equals(local.Value, remote.Value)
                ? SaveConflictResolution<T>.UseLocal(local.Value)
                : SaveConflictResolution<T>.RequiresUserDecision();
        }
    }

    public sealed class SaveIntegrityException : InvalidOperationException
    {
        public SaveIntegrityException(string message) : base(message) { }
    }

    public sealed class SaveMigrationException : InvalidOperationException
    {
        public SaveMigrationException(string message, Exception inner) : base(message, inner) { }
    }

    public sealed class SaveMigrationRegistry
    {
        private readonly Dictionary<string, ISaveMigration> _migrations = new Dictionary<string, ISaveMigration>(StringComparer.Ordinal);

        public void Register(ISaveMigration migration)
        {
            if (migration == null) throw new ArgumentNullException(nameof(migration));
            _migrations[migration.SourceSchema] = migration;
        }

        public SaveEnvelope Migrate(SaveEnvelope envelope, string targetSchema, IContentIntegrityValidator validator)
        {
            var current = envelope;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (!string.Equals(current.Schema, targetSchema, StringComparison.Ordinal))
            {
                if (!visited.Add(current.Schema))
                    throw new SaveMigrationException("Save migration contains a schema cycle.", new InvalidOperationException(current.Schema));
                if (!_migrations.TryGetValue(current.Schema, out var migration))
                    throw new SaveMigrationException("No migration is registered for the save schema.", new InvalidOperationException(current.Schema));
                try
                {
                    var payload = migration.Migrate(current.Payload);
                    var integrity = validator.Compute(payload);
                    current = new SaveEnvelope(migration.TargetSchema, current.ReleaseId, current.CreatedUtc, payload, integrity);
                }
                catch (Exception exception) when (!(exception is SaveMigrationException))
                {
                    throw new SaveMigrationException("Save migration failed.", exception);
                }
            }
            return current;
        }
    }
}
