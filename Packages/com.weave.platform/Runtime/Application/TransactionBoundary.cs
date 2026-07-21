#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Weave.Kernel;

namespace Weave.Application
{
    public interface ITransactionBoundary
    {
        Result Execute(Func<Result> operation, CancellationToken cancellationToken = default);
    }

    public interface ITransactionCheckpoint
    {
    }

    public interface ITransactionParticipant
    {
        ITransactionCheckpoint CaptureCheckpoint();
        void RestoreCheckpoint(ITransactionCheckpoint checkpoint);
    }

    public sealed class CheckpointTransactionBoundary : ITransactionBoundary
    {
        private readonly IReadOnlyList<ITransactionParticipant> _participants;

        public CheckpointTransactionBoundary(IEnumerable<ITransactionParticipant> participants)
        {
            if (participants == null) throw new ArgumentNullException(nameof(participants));
            var supplied = participants.ToArray();
            if (supplied.Any(participant => participant == null))
                throw new ArgumentException("Transaction participants cannot contain null values.", nameof(participants));
            _participants = supplied;
        }

        public Result Execute(Func<Result> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            cancellationToken.ThrowIfCancellationRequested();
            var checkpoints = new ITransactionCheckpoint[_participants.Count];
            for (var index = 0; index < _participants.Count; index++)
            {
                checkpoints[index] = _participants[index].CaptureCheckpoint()
                    ?? throw new InvalidOperationException("A transaction participant returned no checkpoint.");
            }

            Result result;
            try
            {
                result = operation();
            }
            catch
            {
                Restore(checkpoints);
                throw;
            }

            if (!result.IsSuccess)
            {
                Restore(checkpoints);
            }

            return result;
        }

        private void Restore(IReadOnlyList<ITransactionCheckpoint> checkpoints)
        {
            for (var index = _participants.Count - 1; index >= 0; index--)
            {
                _participants[index].RestoreCheckpoint(checkpoints[index]);
            }
        }
    }

    public sealed class DirectTransactionBoundary : ITransactionBoundary
    {
        public Result Execute(Func<Result> operation, CancellationToken cancellationToken = default)
        {
            if (operation == null)
            {
                throw new ArgumentNullException(nameof(operation));
            }

            cancellationToken.ThrowIfCancellationRequested();
            return operation();
        }
    }
}
