#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Weave.Messaging;

namespace Weave.Unity.SceneFlow
{
    public sealed class SceneScope : IDisposable
    {
        private readonly object _gate = new object();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private List<IDisposable>? _ownedResources = new List<IDisposable>();

        public SubscriptionScope Subscriptions { get; } = new SubscriptionScope();

        public CancellationToken CancellationToken => _lifetime.Token;

        public bool IsDisposed
        {
            get
            {
                lock (_gate)
                {
                    return _ownedResources == null;
                }
            }
        }

        public T Own<T>(T resource) where T : IDisposable
        {
            if (resource == null)
            {
                throw new ArgumentNullException(nameof(resource));
            }

            lock (_gate)
            {
                if (_ownedResources != null)
                {
                    _ownedResources.Add(resource);
                    return resource;
                }
            }

            resource.Dispose();
            throw new ObjectDisposedException(nameof(SceneScope));
        }

        public bool TryInvoke(Action callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            lock (_gate)
            {
                if (_ownedResources == null)
                {
                    return false;
                }

                callback();
                return true;
            }
        }

        public void Dispose()
        {
            List<IDisposable> resources;
            lock (_gate)
            {
                if (_ownedResources == null)
                {
                    return;
                }

                resources = _ownedResources;
                _ownedResources = null;
            }

            List<Exception>? failures = null;
            try
            {
                _lifetime.Cancel(throwOnFirstException: false);
            }
            catch (AggregateException exception)
            {
                failures = new List<Exception>(exception.InnerExceptions);
            }

            TryDispose(Subscriptions, ref failures);
            for (var index = resources.Count - 1; index >= 0; index--)
            {
                TryDispose(resources[index], ref failures);
            }

            _lifetime.Dispose();
            if (failures != null)
            {
                throw new AggregateException("Scene scope cleanup failed.", failures);
            }
        }

        private static void TryDispose(IDisposable resource, ref List<Exception>? failures)
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception exception)
            {
                failures ??= new List<Exception>();
                failures.Add(exception);
            }
        }
    }
}
