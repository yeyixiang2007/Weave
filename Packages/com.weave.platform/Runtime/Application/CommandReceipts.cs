#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Application
{
    public readonly struct CommandExecutionReceipt
    {
        public CommandExecutionReceipt(CommandId commandId, bool wasDuplicate)
        {
            CommandId = commandId;
            WasDuplicate = wasDuplicate;
        }

        public CommandId CommandId { get; }

        public bool WasDuplicate { get; }

        public CommandExecutionReceipt AsDuplicate()
        {
            return new CommandExecutionReceipt(CommandId, true);
        }
    }

    public interface ICommandReceiptStore
    {
        Result<CommandExecutionReceipt?> Find(CommandMetadata metadata);

        Result Save(CommandMetadata metadata, CommandExecutionReceipt receipt);
    }

    public sealed class InMemoryCommandReceiptStore : ICommandReceiptStore, ITransactionParticipant
    {
        private static readonly Error IdentityConflict = new Error(
            "application.command.identity_conflict",
            ErrorCategory.Conflict,
            "Command identity is already associated with different metadata.",
            false);

        private readonly Dictionary<CommandId, Entry> _byCommand = new Dictionary<CommandId, Entry>();
        private readonly Dictionary<string, Entry> _byIdempotencyKey = new Dictionary<string, Entry>(StringComparer.Ordinal);

        public Result<CommandExecutionReceipt?> Find(CommandMetadata metadata)
        {
            if (_byCommand.TryGetValue(metadata.CommandId, out var commandEntry))
            {
                return commandEntry.Matches(metadata)
                    ? Result<CommandExecutionReceipt?>.Success(commandEntry.Receipt)
                    : Result<CommandExecutionReceipt?>.Failure(IdentityConflict);
            }

            var identityKey = CreateIdentityKey(metadata);
            if (_byIdempotencyKey.TryGetValue(identityKey, out var idempotencyEntry))
            {
                return idempotencyEntry.Matches(metadata)
                    ? Result<CommandExecutionReceipt?>.Success(idempotencyEntry.Receipt)
                    : Result<CommandExecutionReceipt?>.Failure(IdentityConflict);
            }

            return Result<CommandExecutionReceipt?>.Success(null);
        }

        public Result Save(CommandMetadata metadata, CommandExecutionReceipt receipt)
        {
            var existing = Find(metadata);
            if (!existing.IsSuccess)
            {
                return Result.Failure(existing.Error);
            }

            if (existing.Value.HasValue)
            {
                return Result.Success();
            }

            var entry = new Entry(metadata, receipt);
            _byCommand.Add(metadata.CommandId, entry);
            _byIdempotencyKey.Add(CreateIdentityKey(metadata), entry);
            return Result.Success();
        }

        public ITransactionCheckpoint CaptureCheckpoint() => new ReceiptCheckpoint(
            new Dictionary<CommandId, Entry>(_byCommand),
            new Dictionary<string, Entry>(_byIdempotencyKey, StringComparer.Ordinal));

        public void RestoreCheckpoint(ITransactionCheckpoint checkpoint)
        {
            if (!(checkpoint is ReceiptCheckpoint receiptCheckpoint))
                throw new ArgumentException("Command receipt checkpoint type is invalid.", nameof(checkpoint));
            _byCommand.Clear();
            foreach (var pair in receiptCheckpoint.ByCommand) _byCommand.Add(pair.Key, pair.Value);
            _byIdempotencyKey.Clear();
            foreach (var pair in receiptCheckpoint.ByIdempotencyKey)
                _byIdempotencyKey.Add(pair.Key, pair.Value);
        }

        private static string CreateIdentityKey(CommandMetadata metadata)
        {
            return metadata.Source + "\n" + metadata.IdempotencyKey;
        }

        private sealed class Entry
        {
            public Entry(CommandMetadata metadata, CommandExecutionReceipt receipt)
            {
                Metadata = metadata;
                Receipt = receipt;
            }

            public CommandMetadata Metadata { get; }

            public CommandExecutionReceipt Receipt { get; }

            public bool Matches(CommandMetadata metadata)
            {
                return Metadata.CommandId.Equals(metadata.CommandId)
                    && string.Equals(Metadata.Source, metadata.Source, StringComparison.Ordinal)
                    && string.Equals(Metadata.IdempotencyKey, metadata.IdempotencyKey, StringComparison.Ordinal);
            }
        }

        private sealed class ReceiptCheckpoint : ITransactionCheckpoint
        {
            public ReceiptCheckpoint(
                IReadOnlyDictionary<CommandId, Entry> byCommand,
                IReadOnlyDictionary<string, Entry> byIdempotencyKey)
            {
                ByCommand = byCommand;
                ByIdempotencyKey = byIdempotencyKey;
            }

            public IReadOnlyDictionary<CommandId, Entry> ByCommand { get; }
            public IReadOnlyDictionary<string, Entry> ByIdempotencyKey { get; }
        }
    }
}
