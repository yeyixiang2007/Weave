#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Binding
{
    public interface IReadOnlyObservableSnapshot<out T>
    {
        T Current { get; }

        IDisposable Observe(Action<T> observer, bool publishCurrent = true);
    }

    public sealed class ObservableSnapshot<T> : IReadOnlyObservableSnapshot<T>, IDisposable
    {
        private readonly object _gate = new object();
        private readonly IEqualityComparer<T> _comparer;
        private readonly Dictionary<long, Action<T>> _observers = new Dictionary<long, Action<T>>();
        private T _current;
        private long _observerIdentity;
        private bool _isDisposed;

        public ObservableSnapshot(T initial, IEqualityComparer<T>? comparer = null)
        {
            if (initial is null)
            {
                throw new ArgumentNullException(nameof(initial));
            }

            _current = initial;
            _comparer = comparer ?? EqualityComparer<T>.Default;
        }

        public T Current
        {
            get
            {
                lock (_gate)
                {
                    return _current;
                }
            }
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

            var observation = new Observation(this, identity);
            if (!publishCurrent)
            {
                return observation;
            }

            try
            {
                observer(current);
                return observation;
            }
            catch
            {
                observation.Dispose();
                throw;
            }
        }

        public bool Publish(T snapshot)
        {
            if (snapshot is null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            Action<T>[] observers;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_comparer.Equals(_current, snapshot))
                {
                    return false;
                }

                _current = snapshot;
                observers = new Action<T>[_observers.Count];
                _observers.Values.CopyTo(observers, 0);
            }

            List<Exception>? failures = null;
            foreach (var observer in observers)
            {
                try
                {
                    observer(snapshot);
                }
                catch (Exception exception)
                {
                    failures ??= new List<Exception>();
                    failures.Add(exception);
                }
            }

            if (failures != null)
            {
                throw new AggregateException("Snapshot observers failed.", failures);
            }

            return true;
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
                throw new ObjectDisposedException(nameof(ObservableSnapshot<T>));
            }
        }

        private sealed class Observation : IDisposable
        {
            private ObservableSnapshot<T>? _owner;
            private readonly long _identity;

            public Observation(ObservableSnapshot<T> owner, long identity)
            {
                _owner = owner;
                _identity = identity;
            }

            public void Dispose()
            {
                var owner = System.Threading.Interlocked.Exchange(ref _owner, null);
                owner?.Remove(_identity);
            }
        }
    }
}
