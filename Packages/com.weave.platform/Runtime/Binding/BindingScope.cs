#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;

namespace Weave.Binding
{
    public readonly struct BindingSlot : IEquatable<BindingSlot>
    {
        public BindingSlot(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Binding slot is required.", nameof(value))
                : value.Trim();
        }

        public string Value { get; }

        public bool Equals(BindingSlot other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is BindingSlot other && Equals(other);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);

        public override string ToString() => Value ?? string.Empty;
    }

    public sealed class BindingScope : IDisposable
    {
        private readonly object _gate = new object();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private Dictionary<BindingSlot, BindingEntry>? _bindings = new Dictionary<BindingSlot, BindingEntry>();
        private long _bindingIdentity;

        public CancellationToken Lifetime => _lifetime.Token;

        public bool IsDisposed
        {
            get
            {
                lock (_gate)
                {
                    return _bindings == null;
                }
            }
        }

        public IDisposable Bind<T>(
            BindingSlot slot,
            IReadOnlyObservableSnapshot<T> source,
            Action<T> apply,
            bool applyCurrent = true)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }

            lock (_gate)
            {
                ThrowIfDisposed();
            }

            var observation = source.Observe(apply, applyCurrent);
            BindingEntry? replaced;
            long identity;
            lock (_gate)
            {
                if (_bindings == null)
                {
                    observation.Dispose();
                    throw new ObjectDisposedException(nameof(BindingScope));
                }

                identity = ++_bindingIdentity;
                _bindings.TryGetValue(slot, out replaced);
                _bindings[slot] = new BindingEntry(identity, observation);
            }

            replaced?.Dispose();
            return new BindingLease(this, slot, identity);
        }

        public IDisposable Bind<T>(
            BindingSlot slot,
            IReadOnlyBindable<T> source,
            Action<T> apply,
            IBindingScheduler? scheduler = null,
            bool applyCurrent = true)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }

            scheduler ??= ImmediateBindingScheduler.Instance;
            return Register(slot, source.Observe(value =>
                scheduler.Schedule(slot, () => apply(value), Lifetime), applyCurrent));
        }

        public IDisposable Bind<T>(
            BindingSlot slot,
            IReadOnlyBindableList<T> source,
            Action<BindableListChange<T>> apply,
            IBindingScheduler? scheduler = null,
            bool publishCurrent = true)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }

            if (apply == null)
            {
                throw new ArgumentNullException(nameof(apply));
            }

            scheduler ??= ImmediateBindingScheduler.Instance;
            return Register(slot, source.Observe(change =>
                scheduler.Schedule(slot, () => apply(change), Lifetime), publishCurrent));
        }

        public IDisposable Own(BindingSlot slot, IDisposable disposable)
        {
            if (disposable == null)
            {
                throw new ArgumentNullException(nameof(disposable));
            }

            return Register(slot, disposable);
        }

        public bool Unbind(BindingSlot slot)
        {
            BindingEntry? removed;
            lock (_gate)
            {
                if (_bindings == null || !_bindings.TryGetValue(slot, out removed))
                {
                    return false;
                }

                _bindings.Remove(slot);
            }

            removed.Dispose();
            return true;
        }

        public void Dispose()
        {
            BindingEntry[] bindings;
            lock (_gate)
            {
                if (_bindings == null)
                {
                    return;
                }

                bindings = new BindingEntry[_bindings.Count];
                _bindings.Values.CopyTo(bindings, 0);
                _bindings = null;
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

            foreach (var binding in bindings)
            {
                try
                {
                    binding.Dispose();
                }
                catch (Exception exception)
                {
                    failures ??= new List<Exception>();
                    failures.Add(exception);
                }
            }

            _lifetime.Dispose();
            if (failures != null)
            {
                throw new AggregateException("Binding scope cleanup failed.", failures);
            }
        }

        private void Release(BindingSlot slot, long identity)
        {
            BindingEntry? removed = null;
            lock (_gate)
            {
                if (_bindings != null
                    && _bindings.TryGetValue(slot, out var current)
                    && current.Identity == identity)
                {
                    removed = current;
                    _bindings.Remove(slot);
                }
            }

            removed?.Dispose();
        }

        private IDisposable Register(BindingSlot slot, IDisposable observation)
        {
            lock (_gate)
            {
                ThrowIfDisposed();
            }

            BindingEntry? replaced;
            long identity;
            lock (_gate)
            {
                if (_bindings == null)
                {
                    observation.Dispose();
                    throw new ObjectDisposedException(nameof(BindingScope));
                }

                identity = ++_bindingIdentity;
                _bindings.TryGetValue(slot, out replaced);
                _bindings[slot] = new BindingEntry(identity, observation);
            }

            replaced?.Dispose();
            return new BindingLease(this, slot, identity);
        }

        private void ThrowIfDisposed()
        {
            if (_bindings == null)
            {
                throw new ObjectDisposedException(nameof(BindingScope));
            }
        }

        private sealed class BindingEntry : IDisposable
        {
            private IDisposable? _observation;

            public BindingEntry(long identity, IDisposable observation)
            {
                Identity = identity;
                _observation = observation;
            }

            public long Identity { get; }

            public void Dispose()
            {
                Interlocked.Exchange(ref _observation, null)?.Dispose();
            }
        }

        private sealed class BindingLease : IDisposable
        {
            private BindingScope? _owner;
            private readonly BindingSlot _slot;
            private readonly long _identity;

            public BindingLease(BindingScope owner, BindingSlot slot, long identity)
            {
                _owner = owner;
                _slot = slot;
                _identity = identity;
            }

            public void Dispose()
            {
                var owner = Interlocked.Exchange(ref _owner, null);
                owner?.Release(_slot, _identity);
            }
        }
    }
}
