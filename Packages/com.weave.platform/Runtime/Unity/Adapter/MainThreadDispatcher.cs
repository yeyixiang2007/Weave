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

        void Invoke(Action callback);

        T Invoke<T>(Func<T> callback);

        void Drain();
    }

    public sealed class MainThreadDispatcher : IMainThreadDispatcher, IDisposable
    {
        private readonly object _gate = new object();
        private readonly Queue<Action> _pending = new Queue<Action>();
        private readonly int _ownerThreadId;
        private readonly SynchronizationContext? _ownerContext;
        private bool _isDisposed;

        public MainThreadDispatcher()
        {
            _ownerThreadId = Thread.CurrentThread.ManagedThreadId;
            _ownerContext = SynchronizationContext.Current;
        }

        public bool HasAccess => Thread.CurrentThread.ManagedThreadId == _ownerThreadId;

        public void VerifyAccess()
        {
            if (!HasAccess)
            {
                throw new InvalidOperationException(
                    "Unity access is restricted to the owning thread. Current="
                    + Thread.CurrentThread.ManagedThreadId
                    + ", owner="
                    + _ownerThreadId
                    + ".");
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

        public void Invoke(Action callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            if (HasAccess)
            {
                callback();
                return;
            }

            var context = _ownerContext;
            if (context == null)
            {
                throw new InvalidOperationException("The owner thread has no synchronization context.");
            }

            Exception? failure = null;
            using var completed = new ManualResetEventSlim();
            context.Post(_ =>
            {
                try
                {
                    callback();
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
                finally
                {
                    completed.Set();
                }
            }, null);
            completed.Wait();
            if (failure != null)
            {
                throw new AggregateException("Owner-thread invocation failed.", failure);
            }
        }

        public T Invoke<T>(Func<T> callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            T? result = default;
            Action invoke = () => result = callback();
            Invoke(invoke);
            return result!;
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
