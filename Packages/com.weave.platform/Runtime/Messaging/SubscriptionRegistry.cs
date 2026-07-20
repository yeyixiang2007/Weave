#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Messaging
{
    internal sealed class SubscriptionRegistry
    {
        private readonly object _gate = new object();
        private readonly Dictionary<Type, object> _sets = new Dictionary<Type, object>();

        public SubscriptionToken Subscribe<TEvent>(
            StableOrderKey handlerKey,
            Action<EventEnvelope<TEvent>, CancellationToken> handler,
            SubscriptionScope owner)
        {
            if (!handlerKey.IsDefined)
            {
                throw new ArgumentException("A stable handler ordering key is required.", nameof(handlerKey));
            }

            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (owner == null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            owner.EnsureActive();
            var set = GetSet<TEvent>();
            HandlerRegistration<TEvent>? registration = null;
            SubscriptionToken? subscription = null;

            subscription = new SubscriptionToken(() =>
            {
                if (registration != null)
                {
                    set.Remove(registration);
                }

                owner.Forget(subscription!);
            });
            registration = new HandlerRegistration<TEvent>(handlerKey, handler, owner);

            try
            {
                set.Add(registration);
                owner.Own(subscription);
                return subscription;
            }
            catch
            {
                subscription.Dispose();
                throw;
            }
        }

        public HandlerRegistration<TEvent>[] Snapshot<TEvent>() => GetSet<TEvent>().Snapshot();

        private HandlerSet<TEvent> GetSet<TEvent>()
        {
            lock (_gate)
            {
                if (_sets.TryGetValue(typeof(TEvent), out var existing))
                {
                    return (HandlerSet<TEvent>)existing;
                }

                var created = new HandlerSet<TEvent>();
                _sets.Add(typeof(TEvent), created);
                return created;
            }
        }
    }

    internal sealed class HandlerSet<TEvent>
    {
        private readonly object _gate = new object();
        private readonly List<HandlerRegistration<TEvent>> _registrations = new List<HandlerRegistration<TEvent>>();

        public void Add(HandlerRegistration<TEvent> registration)
        {
            lock (_gate)
            {
                foreach (var existing in _registrations)
                {
                    if (existing.HandlerKey.Equals(registration.HandlerKey))
                    {
                        throw new InvalidOperationException("A handler with the same stable ordering key is already subscribed for this event type.");
                    }
                }

                _registrations.Add(registration);
                _registrations.Sort((left, right) => left.HandlerKey.CompareTo(right.HandlerKey));
            }
        }

        public void Remove(HandlerRegistration<TEvent> registration)
        {
            lock (_gate)
            {
                _registrations.Remove(registration);
            }
        }

        public HandlerRegistration<TEvent>[] Snapshot()
        {
            lock (_gate)
            {
                return _registrations.ToArray();
            }
        }
    }

    internal sealed class HandlerRegistration<TEvent>
    {
        public HandlerRegistration(
            StableOrderKey handlerKey,
            Action<EventEnvelope<TEvent>, CancellationToken> handler,
            SubscriptionScope owner)
        {
            HandlerKey = handlerKey;
            Handler = handler;
            Owner = owner;
        }

        public StableOrderKey HandlerKey { get; }

        public Action<EventEnvelope<TEvent>, CancellationToken> Handler { get; }

        public SubscriptionScope Owner { get; }
    }
}
