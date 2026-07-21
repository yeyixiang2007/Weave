#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Weave.Binding;

namespace Weave.Unity.Adapter
{
    public sealed class OwnerThreadBindingScheduler : IBindingScheduler, IDisposable
    {
        private readonly object _gate = new object();
        private readonly IMainThreadDispatcher _dispatcher;
        private readonly Dictionary<BindingSlot, PendingWork> _pending = new Dictionary<BindingSlot, PendingWork>();
        private bool _isDisposed;

        public OwnerThreadBindingScheduler(IMainThreadDispatcher dispatcher)
        {
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        }

        public IDisposable Schedule(BindingSlot slot, Action callback, CancellationToken cancellationToken = default)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            PendingWork work;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_pending.TryGetValue(slot, out work!))
                {
                    work.Replace(callback, cancellationToken);
                    return work;
                }

                work = new PendingWork(this, slot, callback, cancellationToken);
                _pending.Add(slot, work);
            }

            try
            {
                _dispatcher.Post(work.Run);
            }
            catch
            {
                Remove(slot, work);
                throw;
            }

            return work;
        }

        public void Dispose()
        {
            PendingWork[] pending;
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                pending = new PendingWork[_pending.Count];
                _pending.Values.CopyTo(pending, 0);
                _pending.Clear();
            }

            foreach (var work in pending)
            {
                work.Dispose();
            }
        }

        private void Remove(BindingSlot slot, PendingWork work)
        {
            lock (_gate)
            {
                if (_pending.TryGetValue(slot, out var current) && ReferenceEquals(current, work))
                {
                    _pending.Remove(slot);
                }
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(OwnerThreadBindingScheduler));
            }
        }

        private sealed class PendingWork : IDisposable
        {
            private readonly OwnerThreadBindingScheduler _owner;
            private readonly BindingSlot _slot;
            private Action? _callback;
            private CancellationToken _cancellationToken;

            public PendingWork(OwnerThreadBindingScheduler owner, BindingSlot slot, Action callback, CancellationToken cancellationToken)
            {
                _owner = owner;
                _slot = slot;
                _callback = callback;
                _cancellationToken = cancellationToken;
            }

            public void Replace(Action callback, CancellationToken cancellationToken)
            {
                Interlocked.Exchange(ref _callback, callback);
                _cancellationToken = cancellationToken;
            }

            public void Run()
            {
                var callback = Interlocked.Exchange(ref _callback, null);
                _owner.Remove(_slot, this);
                if (callback != null && !_cancellationToken.IsCancellationRequested)
                {
                    callback();
                }
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _callback, null);
                _owner.Remove(_slot, this);
            }
        }
    }
}
