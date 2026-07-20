#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Unity.Adapter
{
    public interface IMainThreadDispatcher
    {
        bool HasAccess { get; }

        void VerifyAccess();

        void Post(Action callback);

        void Drain();
    }

    public sealed class MainThreadDispatcher : IMainThreadDispatcher, IDisposable
    {
        private readonly object _gate = new object();
        private readonly Queue<Action> _pending = new Queue<Action>();
        private readonly int _ownerThreadId;
        private bool _isDisposed;

        public MainThreadDispatcher()
        {
            _ownerThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        public bool HasAccess => Thread.CurrentThread.ManagedThreadId == _ownerThreadId;

        public void VerifyAccess()
        {
            if (!HasAccess)
            {
                throw new InvalidOperationException("Unity access is restricted to the owning thread.");
            }
        }

        public void Post(Action callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            lock (_gate)
            {
                ThrowIfDisposed();
                _pending.Enqueue(callback);
            }
        }

        public void Drain()
        {
            VerifyAccess();
            Action[] callbacks;
            lock (_gate)
            {
                ThrowIfDisposed();
                callbacks = _pending.ToArray();
                _pending.Clear();
            }

            foreach (var callback in callbacks)
            {
                callback();
            }
        }

        public void Dispose()
        {
            VerifyAccess();
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                _pending.Clear();
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(MainThreadDispatcher));
            }
        }
    }
}
