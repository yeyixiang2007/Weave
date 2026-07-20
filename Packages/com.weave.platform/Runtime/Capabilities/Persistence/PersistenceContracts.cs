#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Platform.Persistence
{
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
