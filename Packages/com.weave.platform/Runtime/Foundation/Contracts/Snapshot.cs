#nullable enable

using System;

namespace Weave.Contracts
{
    public interface ISnapshot
    {
        Guid SnapshotId { get; }

        VersionMetadata Version { get; }

        DateTimeOffset CapturedAt { get; }

        string StateHash { get; }
    }

    public readonly struct Snapshot<TState> : ISnapshot
    {
        public Snapshot(
            Guid snapshotId,
            VersionMetadata version,
            DateTimeOffset capturedAt,
            string stateHash,
            TState state)
        {
            SnapshotId = snapshotId == Guid.Empty
                ? throw new ArgumentException("Snapshot identifier is required.", nameof(snapshotId))
                : snapshotId;
            Version = version;
            CapturedAt = capturedAt;
            StateHash = string.IsNullOrWhiteSpace(stateHash)
                ? throw new ArgumentException("Snapshot state hash is required.", nameof(stateHash))
                : stateHash;
            if (state is null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            State = state;
        }

        public Guid SnapshotId { get; }

        public VersionMetadata Version { get; }

        public DateTimeOffset CapturedAt { get; }

        public string StateHash { get; }

        public TState State { get; }
    }
}
