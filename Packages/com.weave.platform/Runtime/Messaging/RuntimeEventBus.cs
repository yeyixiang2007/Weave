#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Messaging
{
    public sealed class RuntimeEventBus
    {
        private readonly SubscriptionRegistry _subscriptions = new SubscriptionRegistry();

        public SubscriptionToken Subscribe<TEvent>(
            StableOrderKey handlerKey,
            Action<EventEnvelope<TEvent>, CancellationToken> handler,
            SubscriptionScope owner)
        {
            return _subscriptions.Subscribe(handlerKey, handler, owner);
        }

        public void Publish<TEvent>(
            EventEnvelope<TEvent> envelope,
            CancellationToken cancellationToken = default)
        {
            if (envelope == null)
            {
                throw new ArgumentNullException(nameof(envelope));
            }

            cancellationToken.ThrowIfCancellationRequested();
            var handlers = _subscriptions.Snapshot<TEvent>();
            List<EventHandlerFailure>? failures = null;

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
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    failures ??= new List<EventHandlerFailure>();
                    failures.Add(new EventHandlerFailure(registration.HandlerKey, exception));
                }
            }

            if (failures != null)
            {
                throw new EventDispatchException(typeof(TEvent), failures);
            }
        }
    }
}
