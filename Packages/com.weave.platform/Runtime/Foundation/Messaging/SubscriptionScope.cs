#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Messaging
{
    public sealed class SubscriptionScope : IDisposable
    {
        private readonly object _gate = new object();
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private HashSet<SubscriptionToken>? _subscriptions = new HashSet<SubscriptionToken>();

        public CancellationToken CancellationToken => _cancellation.Token;

        public bool IsDisposed
        {
            get
            {
                lock (_gate)
                {
                    return _subscriptions == null;
                }
            }
        }

        public void Dispose()
        {
            SubscriptionToken[] subscriptions;

            lock (_gate)
            {
                if (_subscriptions == null)
                {
                    return;
                }

                subscriptions = new SubscriptionToken[_subscriptions.Count];
                _subscriptions.CopyTo(subscriptions);
                _subscriptions = null;
            }

            List<Exception>? failures = null;

            try
            {
                _cancellation.Cancel(throwOnFirstException: false);
            }
            catch (AggregateException exception)
            {
                failures = new List<Exception>(exception.InnerExceptions);
            }

            foreach (var subscription in subscriptions)
            {
                try
                {
                    subscription.Dispose();
                }
                catch (Exception exception)
                {
                    failures ??= new List<Exception>();
                    failures.Add(exception);
                }
            }

            _cancellation.Dispose();

            if (failures != null)
            {
                throw new AggregateException("Subscription scope cleanup failed.", failures);
            }
        }

        internal void EnsureActive()
        {
            lock (_gate)
            {
                if (_subscriptions == null)
                {
                    throw new ObjectDisposedException(nameof(SubscriptionScope));
                }
            }
        }

        internal void Own(SubscriptionToken subscription)
        {
            lock (_gate)
            {
                if (_subscriptions == null)
                {
                    subscription.Dispose();
                    throw new ObjectDisposedException(nameof(SubscriptionScope));
                }

                _subscriptions.Add(subscription);
            }
        }

        internal void Forget(SubscriptionToken subscription)
        {
            lock (_gate)
            {
                _subscriptions?.Remove(subscription);
            }
        }
    }
}
