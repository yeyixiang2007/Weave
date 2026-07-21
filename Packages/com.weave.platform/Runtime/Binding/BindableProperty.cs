#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Binding
{
    public sealed class BindableProperty<T> : IBindable<T>, IDisposable
    {
        private readonly object _gate = new object();
        private readonly IEqualityComparer<T> _comparer;
        private readonly Dictionary<long, Action<T>> _observers = new Dictionary<long, Action<T>>();
        private readonly Queue<T> _pendingNotifications = new Queue<T>();
        private T _current;
        private long _version;
        private long _observerIdentity;
        private bool _isDispatching;
        private bool _isDisposed;

        public BindableProperty(T initialValue, IEqualityComparer<T>? comparer = null)
        {
            if (initialValue is null)
            {
                throw new ArgumentNullException(nameof(initialValue));
            }

            _current = initialValue;
            _comparer = comparer ?? EqualityComparer<T>.Default;
        }

        public T Current
        {
            get
            {
                lock (_gate)
                {
                    ThrowIfDisposed();
                    return _current;
                }
            }
        }

        public long Version
        {
            get
            {
                lock (_gate)
                {
                    ThrowIfDisposed();
                    return _version;
                }
            }
        }

        public bool TrySet(T value)
        {
            if (value is null)
            {
                throw new ArgumentNullException(nameof(value));
            }

            lock (_gate)
            {
                ThrowIfDisposed();
                if (_comparer.Equals(_current, value))
                {
                    return false;
                }

                _current = value;
                _version++;
                _pendingNotifications.Enqueue(value);
                if (_isDispatching)
                {
                    return true;
                }

                _isDispatching = true;
            }

            DispatchPendingNotifications();
            return true;
        }

        public IDisposable Observe(Action<T> observer, bool publishCurrent = true)
        {
            if (observer == null)
            {
                throw new ArgumentNullException(nameof(observer));
            }

            long identity;
            T current;
            lock (_gate)
            {
                ThrowIfDisposed();
                identity = ++_observerIdentity;
                _observers.Add(identity, observer);
                current = _current;
            }

            var subscription = new Subscription(this, identity);
            if (!publishCurrent)
            {
                return subscription;
            }

            try
            {
                observer(current);
                return subscription;
            }
            catch
            {
                subscription.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                _observers.Clear();
                _pendingNotifications.Clear();
            }
        }

        private void DispatchPendingNotifications()
        {
            List<Exception>? failures = null;
            while (true)
            {
                T value;
                Action<T>[] observers;
                lock (_gate)
                {
                    if (_pendingNotifications.Count == 0 || _isDisposed)
                    {
                        _isDispatching = false;
                        break;
                    }

                    value = _pendingNotifications.Dequeue();
                    observers = new Action<T>[_observers.Count];
                    _observers.Values.CopyTo(observers, 0);
                }

                foreach (var observer in observers)
                {
                    try
                    {
                        observer(value);
                    }
                    catch (Exception exception)
                    {
                        failures ??= new List<Exception>();
                        failures.Add(exception);
                    }
                }
            }

            if (failures != null)
            {
                throw new AggregateException("Bindable property observers failed.", failures);
            }
        }

        private void Remove(long identity)
        {
            lock (_gate)
            {
                _observers.Remove(identity);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(BindableProperty<T>));
            }
        }

        private sealed class Subscription : IDisposable
        {
            private BindableProperty<T>? _owner;
            private readonly long _identity;

            public Subscription(BindableProperty<T> owner, long identity)
            {
                _owner = owner;
                _identity = identity;
            }

            public void Dispose()
            {
                Interlocked.Exchange(ref _owner, null)?.Remove(_identity);
            }
        }
    }
}
