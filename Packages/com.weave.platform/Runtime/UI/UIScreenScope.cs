#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.UI
{
    public sealed class UIScreenScope : IDisposable
    {
        private readonly object _gate = new object();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly CancellationToken _cancellationToken;
        private List<IDisposable>? _ownedResources = new List<IDisposable>();

        public UIScreenScope()
        {
            _cancellationToken = _lifetime.Token;
        }

        public CancellationToken CancellationToken => _cancellationToken;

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
            throw new ObjectDisposedException(nameof(UIScreenScope));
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

            for (var index = resources.Count - 1; index >= 0; index--)
            {
                TryDispose(resources[index], ref failures);
            }

            _lifetime.Dispose();
            if (failures != null)
            {
                throw new AggregateException("Screen scope cleanup failed.", failures);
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
