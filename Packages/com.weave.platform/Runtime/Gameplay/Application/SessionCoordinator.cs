#nullable enable

using System;
using System.Threading;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Application
{
    public sealed class SessionCoordinator
    {
        private readonly object _gate = new object();
        private readonly ICommandDispatcher _commands;
        private readonly ITransactionBoundary _transactions;
        private readonly IReplayCoordinator _replay;
        private readonly ICommandReceiptStore _receipts;

        public SessionCoordinator(
            ICommandDispatcher commands,
            ITransactionBoundary transactions,
            IReplayCoordinator replay,
            ICommandReceiptStore receipts)
        {
            _commands = commands ?? throw new ArgumentNullException(nameof(commands));
            _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));
            _replay = replay ?? throw new ArgumentNullException(nameof(replay));
            _receipts = receipts ?? throw new ArgumentNullException(nameof(receipts));
        }

        public Result<CommandExecutionReceipt> Execute<TCommand>(
            TCommand command,
            CancellationToken cancellationToken = default)
            where TCommand : ICommand
        {
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (_gate)
            {
                var existing = _receipts.Find(command.Metadata);
                if (!existing.IsSuccess)
                {
                    return Result<CommandExecutionReceipt>.Failure(existing.Error);
                }

                if (existing.Value.HasValue)
                {
                    return Result<CommandExecutionReceipt>.Success(existing.Value.Value.AsDuplicate());
                }

                var receipt = new CommandExecutionReceipt(command.Metadata.CommandId, false);
                var transaction = _transactions.Execute(
                    () => ExecuteWithinTransaction(command, receipt, cancellationToken),
                    cancellationToken);
                return transaction.IsSuccess
                    ? Result<CommandExecutionReceipt>.Success(receipt)
                    : Result<CommandExecutionReceipt>.Failure(transaction.Error);
            }
        }

        private Result ExecuteWithinTransaction<TCommand>(
            TCommand command,
            CommandExecutionReceipt receipt,
            CancellationToken cancellationToken)
            where TCommand : ICommand
        {
            var handled = _commands.Dispatch(command, cancellationToken);
            if (!handled.IsSuccess)
            {
                return handled;
            }

            var recorded = _replay.Record(command, cancellationToken);
            if (!recorded.IsSuccess)
            {
                return recorded;
            }

            return _receipts.Save(command.Metadata, receipt);
        }
    }
}
