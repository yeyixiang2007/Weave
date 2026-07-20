#nullable enable

using System;

namespace Weave.Contracts
{
    public readonly struct MessageEnvelope<TMessage>
    {
        public MessageEnvelope(
            Guid messageId,
            string messageType,
            string messageVersion,
            CorrelationId correlationId,
            TraceId traceId,
            DateTimeOffset timestamp,
            string source,
            TMessage message)
        {
            MessageId = messageId == Guid.Empty
                ? throw new ArgumentException("Message identifier is required.", nameof(messageId))
                : messageId;
            MessageType = string.IsNullOrWhiteSpace(messageType)
                ? throw new ArgumentException("Message type is required.", nameof(messageType))
                : messageType;
            MessageVersion = string.IsNullOrWhiteSpace(messageVersion)
                ? throw new ArgumentException("Message version is required.", nameof(messageVersion))
                : messageVersion;
            CorrelationId = correlationId;
            TraceId = traceId;
            Timestamp = timestamp;
            Source = string.IsNullOrWhiteSpace(source)
                ? throw new ArgumentException("Message source is required.", nameof(source))
                : source;
            if (message is null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            Message = message;
        }

        public Guid MessageId { get; }

        public string MessageType { get; }

        public string MessageVersion { get; }

        public CorrelationId CorrelationId { get; }

        public TraceId TraceId { get; }

        public DateTimeOffset Timestamp { get; }

        public string Source { get; }

        public TMessage Message { get; }
    }
}
