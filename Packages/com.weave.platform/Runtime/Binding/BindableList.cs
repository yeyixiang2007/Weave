#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;

namespace Weave.Binding
{
    public sealed class BindableList<T> : IReadOnlyBindableList<T>, IDisposable
    {
        private readonly object _gate = new object();
        private readonly List<T> _items;
        private readonly Dictionary<long, Action<BindableListChange<T>>> _observers =
            new Dictionary<long, Action<BindableListChange<T>>>();
        private readonly Queue<BindableListChange<T>> _pendingNotifications =
            new Queue<BindableListChange<T>>();
        private IReadOnlyList<T> _snapshot;
        private long _version;
        private long _observerIdentity;
        private bool _isDispatching;
        private bool _isDisposed;

        public BindableList(IEnumerable<T>? initialItems = null)
        {
            _items = initialItems == null ? new List<T>() : new List<T>(initialItems);
            _snapshot = CreateSnapshot(_items);
        }

        public IReadOnlyList<T> Snapshot
        {
            get
            {
                lock (_gate)
                {
                    ThrowIfDisposed();
                    return _snapshot;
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

        public void Add(T item)
        {
            bool dispatch;
            lock (_gate)
            {
                ThrowIfDisposed();
                var index = _items.Count;
                _items.Add(item);
                _snapshot = CreateSnapshot(_items);
                dispatch = Enqueue(new BindableListChange<T>(BindableListChangeKind.Add, index, -1, default!, item, ++_version, null));
            }

            if (dispatch) DispatchPendingNotifications();
        }

        public T RemoveAt(int index)
        {
            T removed;
            bool dispatch;
            lock (_gate)
            {
                ThrowIfDisposed();
                ValidateIndex(index);
                removed = _items[index];
                _items.RemoveAt(index);
                _snapshot = CreateSnapshot(_items);
                dispatch = Enqueue(new BindableListChange<T>(BindableListChangeKind.Remove, index, -1, removed, default!, ++_version, null));
            }

            if (dispatch) DispatchPendingNotifications();
            return removed;
        }

        public bool Remove(T item)
        {
            bool dispatch;
            lock (_gate)
            {
                ThrowIfDisposed();
                var index = _items.IndexOf(item);
                if (index < 0)
                {
                    return false;
                }

                var removed = _items[index];
                _items.RemoveAt(index);
                _snapshot = CreateSnapshot(_items);
                dispatch = Enqueue(new BindableListChange<T>(BindableListChangeKind.Remove, index, -1, removed, default!, ++_version, null));
            }

            if (dispatch) DispatchPendingNotifications();
            return true;
        }

        public void Move(int oldIndex, int newIndex)
        {
            bool dispatch;
            lock (_gate)
            {
                ThrowIfDisposed();
                ValidateIndex(oldIndex);
                ValidateIndex(newIndex);
                if (oldIndex == newIndex)
                {
                    return;
                }

                var item = _items[oldIndex];
                _items.RemoveAt(oldIndex);
                _items.Insert(newIndex, item);
                _snapshot = CreateSnapshot(_items);
                dispatch = Enqueue(new BindableListChange<T>(BindableListChangeKind.Move, newIndex, oldIndex, item, item, ++_version, null));
            }

            if (dispatch) DispatchPendingNotifications();
        }

        public T Replace(int index, T item)
        {
            T previous;
            bool dispatch;
            lock (_gate)
            {
                ThrowIfDisposed();
                ValidateIndex(index);
                previous = _items[index];
                _items[index] = item;
                _snapshot = CreateSnapshot(_items);
                dispatch = Enqueue(new BindableListChange<T>(BindableListChangeKind.Replace, index, -1, previous, item, ++_version, null));
            }

            if (dispatch) DispatchPendingNotifications();
            return previous;
        }

        public void Reset(IEnumerable<T> items)
        {
            if (items == null)
            {
                throw new ArgumentNullException(nameof(items));
            }

            bool dispatch;
            lock (_gate)
            {
                ThrowIfDisposed();
                _items.Clear();
                _items.AddRange(items);
                _snapshot = CreateSnapshot(_items);
                dispatch = Enqueue(new BindableListChange<T>(
                    BindableListChangeKind.Reset,
                    -1,
                    -1,
                    default!,
                    default!,
                    ++_version,
                    _snapshot));
            }

            if (dispatch) DispatchPendingNotifications();
        }

        public IDisposable Observe(Action<BindableListChange<T>> observer, bool publishCurrent = false)
        {
            if (observer == null)
            {
                throw new ArgumentNullException(nameof(observer));
            }

            long identity;
            BindableListChange<T>? current = null;
            lock (_gate)
            {
                ThrowIfDisposed();
                identity = ++_observerIdentity;
                _observers.Add(identity, observer);
                if (publishCurrent)
                {
                    current = new BindableListChange<T>(
                        BindableListChangeKind.Reset,
                        -1,
                        -1,
                        default!,
                        default!,
                        _version,
                        _snapshot);
                }
            }

            var subscription = new Subscription(this, identity);
            if (current == null)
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

        private bool Enqueue(BindableListChange<T> change)
        {
            _pendingNotifications.Enqueue(change);
            if (_isDispatching)
            {
                return false;
            }

            _isDispatching = true;
            return true;
        }

        private void DispatchPendingNotifications()
        {
            List<Exception>? failures = null;
            while (true)
            {
                BindableListChange<T> change;
                Action<BindableListChange<T>>[] observers;
                lock (_gate)
                {
                    if (_pendingNotifications.Count == 0 || _isDisposed)
                    {
                        _isDispatching = false;
                        break;
                    }

                    change = _pendingNotifications.Dequeue();
                    observers = new Action<BindableListChange<T>>[_observers.Count];
                    _observers.Values.CopyTo(observers, 0);
                }

                foreach (var observer in observers)
                {
                    try
                    {
                        observer(change);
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
                throw new AggregateException("Bindable list observers failed.", failures);
            }
        }

        private static IReadOnlyList<T> CreateSnapshot(IEnumerable<T> items)
        {
            return new ReadOnlyCollection<T>(new List<T>(items));
        }

        private void ValidateIndex(int index)
        {
            if (index < 0 || index >= _items.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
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
                throw new ObjectDisposedException(nameof(BindableList<T>));
            }
        }

        private sealed class Subscription : IDisposable
        {
            private BindableList<T>? _owner;
            private readonly long _identity;

            public Subscription(BindableList<T> owner, long identity)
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
