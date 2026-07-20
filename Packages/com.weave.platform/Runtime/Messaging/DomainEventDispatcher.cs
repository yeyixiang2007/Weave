#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Messaging
{
    public sealed class DomainEventDispatcher
    {
        private readonly SubscriptionRegistry _subscriptions = new SubscriptionRegistry();

        public SubscriptionToken Subscribe<TEvent>(
            StableOrderKey handlerKey,
            Action<EventEnvelope<TEvent>, CancellationToken> handler,
            SubscriptionScope owner)
        {
            return _subscriptions.Subscribe(handlerKey, handler, owner);
        }

        public void Dispatch<TEvent>(
            IEnumerable<EventEnvelope<TEvent>> events,
            CancellationToken cancellationToken = default)
        {
            if (events == null)
            {
                throw new ArgumentNullException(nameof(events));
            }

            cancellationToken.ThrowIfCancellationRequested();
            var orderedEvents = new List<EventEnvelope<TEvent>>(events);
            orderedEvents.Sort(CompareEnvelopes);
            var handlers = _subscriptions.Snapshot<TEvent>();

            foreach (var envelope in orderedEvents)
            {
                cancellationToken.ThrowIfCancellationRequested();

                foreach (var registration in handlers)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (registration.Owner.CancellationToken.IsCancellationRequested)
                    {
                        continue;
                    }

                    using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                        cancellationToken,
                        registration.Owner.CancellationToken);

                    try
                    {
                        linkedCancellation.Token.ThrowIfCancellationRequested();
                        registration.Handler(envelope, linkedCancellation.Token);
                    }
                    catch (OperationCanceledException) when (
                        registration.Owner.CancellationToken.IsCancellationRequested
                        && !cancellationToken.IsCancellationRequested)
                    {
                    }
                }
            }
        }

        private static int CompareEnvelopes<TEvent>(EventEnvelope<TEvent> left, EventEnvelope<TEvent> right)
        {
            var keyComparison = left.OrderKey.CompareTo(right.OrderKey);
            return keyComparison != 0
                ? keyComparison
                : left.EventId.CompareTo(right.EventId);
        }
    }
}
