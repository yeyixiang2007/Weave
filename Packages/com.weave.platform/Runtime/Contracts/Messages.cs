#nullable enable

using System;

namespace Weave.Contracts
{
    public readonly struct CommandMetadata
    {
        public CommandMetadata(
            CommandId commandId,
            CorrelationId correlationId,
            string source,
            string idempotencyKey)
        {
            CommandId = commandId;
            CorrelationId = correlationId;
            Source = string.IsNullOrWhiteSpace(source)
                ? throw new ArgumentException("Command source is required.", nameof(source))
                : source;
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey)
                ? throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey))
                : idempotencyKey;
        }

        public CommandId CommandId { get; }

        public CorrelationId CorrelationId { get; }

        public string Source { get; }

        public string IdempotencyKey { get; }
    }

    public interface ICommand
    {
        CommandMetadata Metadata { get; }
    }

    public interface IQuery<TResult>
    {
    }

    public interface ITypedEvent
    {
    }
}
