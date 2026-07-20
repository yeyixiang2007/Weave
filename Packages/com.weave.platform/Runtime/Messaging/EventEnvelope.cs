#nullable enable

using System;
using Weave.Contracts;

namespace Weave.Messaging
{
    public sealed class EventEnvelope<TEvent>
    {
        public EventEnvelope(
            Guid eventId,
            string typeVersion,
            CorrelationId correlationId,
            TraceId traceId,
            TimeSpan occurredAt,
            string source,
            StableOrderKey orderKey,
            TEvent payload)
        {
            EventId = eventId != Guid.Empty
                ? eventId
                : throw new ArgumentException("Event identifier is required.", nameof(eventId));
            TypeVersion = string.IsNullOrWhiteSpace(typeVersion)
                ? throw new ArgumentException("Event type version is required.", nameof(typeVersion))
                : typeVersion.Trim();
            CorrelationId = correlationId;
            TraceId = traceId;
            OccurredAt = occurredAt;
            Source = string.IsNullOrWhiteSpace(source)
                ? throw new ArgumentException("Event source is required.", nameof(source))
                : source.Trim();
            OrderKey = orderKey.IsDefined
                ? orderKey
                : throw new ArgumentException("A stable event ordering key is required.", nameof(orderKey));
            Payload = payload is null
                ? throw new ArgumentNullException(nameof(payload))
                : payload;
        }

        public Guid EventId { get; }

        public string TypeVersion { get; }

        public CorrelationId CorrelationId { get; }

        public TraceId TraceId { get; }

        public TimeSpan OccurredAt { get; }

        public string Source { get; }

        public StableOrderKey OrderKey { get; }

        public TEvent Payload { get; }
    }
}
