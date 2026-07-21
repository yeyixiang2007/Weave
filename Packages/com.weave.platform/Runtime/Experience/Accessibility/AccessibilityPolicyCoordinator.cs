#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Accessibility
{
    public static class AccessibilityPolicyResolver
    {
        public static AccessibilityPolicy Resolve(AccessibilityDefaults defaults, UserAccessibilitySelection selection)
        {
            if (defaults == null) throw new ArgumentNullException(nameof(defaults));
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            return new AccessibilityPolicy(
                selection.ReduceMotion ?? defaults.ReduceMotion,
                selection.SubtitlesEnabled ?? defaults.SubtitlesEnabled,
                selection.SubtitleSpeakerLabels ?? defaults.SubtitleSpeakerLabels,
                selection.ColorVisionMode ?? defaults.ColorVisionMode,
                selection.Vibration ?? defaults.Vibration);
        }
    }

    public sealed class AccessibilityPolicyCoordinator : IDisposable
    {
        private readonly IAccessibilityPreferenceStore _store;
        private readonly IRemoteAccessibilityDefaults _remoteDefaults;
        private readonly IAccessibilityEventDispatcher _eventDispatcher;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly object _stateGate = new object();
        private UserAccessibilitySelection _selection = new UserAccessibilitySelection();
        private AccessibilityPolicy? _current;
        private Action<AccessibilityPolicy>? _changed;
        private long _publication;
        private bool _disposed;

        public AccessibilityPolicyCoordinator(IAccessibilityPreferenceStore store, IRemoteAccessibilityDefaults remoteDefaults)
            : this(store, remoteDefaults, InlineAccessibilityEventDispatcher.Instance) { }

        public AccessibilityPolicyCoordinator(
            IAccessibilityPreferenceStore store,
            IRemoteAccessibilityDefaults remoteDefaults,
            IAccessibilityEventDispatcher eventDispatcher)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _remoteDefaults = remoteDefaults ?? throw new ArgumentNullException(nameof(remoteDefaults));
            _eventDispatcher = eventDispatcher ?? throw new ArgumentNullException(nameof(eventDispatcher));
            _remoteDefaults.Changed += HandleRemoteDefaultsChanged;
        }

        public event Action<AccessibilityPolicy>? Changed
        {
            add { lock (_stateGate) _changed += value; }
            remove { lock (_stateGate) _changed -= value; }
        }

        public AccessibilityPolicy Current
        {
            get
            {
                lock (_stateGate) return _current ?? throw new InvalidOperationException("Accessibility preferences have not been restored.");
            }
        }

        public UserAccessibilitySelection UserSelection
        {
            get { lock (_stateGate) return _selection; }
        }

        public async Task RestoreAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
            await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                var selection = await _store.LoadAsync(linked.Token).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The accessibility preference store returned no selection.");
                linked.Token.ThrowIfCancellationRequested();
                lock (_stateGate)
                {
                    if (_disposed) return;
                    _selection = selection;
                }
                Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), selection));
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task SetUserSelectionAsync(UserAccessibilitySelection selection, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);
            await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
            try
            {
                await _store.SaveAsync(selection, linked.Token).ConfigureAwait(false);
                linked.Token.ThrowIfCancellationRequested();
                lock (_stateGate)
                {
                    if (_disposed) return;
                    _selection = selection;
                }
                Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), selection));
            }
            finally
            {
                _gate.Release();
            }
        }

        public void RefreshRemoteDefaults()
        {
            ThrowIfDisposed();
            UserAccessibilitySelection selection;
            lock (_stateGate) selection = _selection;
            Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), selection));
        }

        public void Dispose()
        {
            lock (_stateGate)
            {
                if (_disposed) return;
                _disposed = true;
                _publication++;
                _changed = null;
            }
            _remoteDefaults.Changed -= HandleRemoteDefaultsChanged;
            _lifetime.Cancel();
        }

        private void HandleRemoteDefaultsChanged()
        {
            UserAccessibilitySelection selection;
            lock (_stateGate)
            {
                if (_disposed) return;
                selection = _selection;
            }
            Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), selection));
        }

        private void Publish(AccessibilityPolicy policy)
        {
            long publication;
            lock (_stateGate)
            {
                if (_disposed) return;
                _current = policy;
                publication = ++_publication;
            }

            _eventDispatcher.Dispatch(() => Notify(policy, publication));
        }

        private void Notify(AccessibilityPolicy policy, long publication)
        {
            lock (_stateGate)
            {
                if (_disposed || publication != _publication) return;
                _changed?.Invoke(policy);
            }
        }

        private void ThrowIfDisposed()
        {
            lock (_stateGate)
            {
                if (_disposed) throw new ObjectDisposedException(nameof(AccessibilityPolicyCoordinator));
            }
        }
    }

    public sealed class ProtectedUserChoices
    {
        private readonly IReadOnlyDictionary<string, string> _values;

        public ProtectedUserChoices(IReadOnlyDictionary<string, string> values)
        {
            if (values == null) throw new ArgumentNullException(nameof(values));
            var copy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in values)
            {
                if (string.IsNullOrWhiteSpace(pair.Key)) throw new ArgumentException("Protected preference key is required.", nameof(values));
                copy.Add(pair.Key, pair.Value ?? throw new ArgumentException("Protected preference value is required.", nameof(values)));
            }
            _values = copy;
        }

        public IReadOnlyDictionary<string, string> Values => _values;
    }

    public static class RemoteDefaultsPolicy
    {
        public static IReadOnlyDictionary<string, string> Merge(
            IReadOnlyDictionary<string, string> builtInDefaults,
            IReadOnlyDictionary<string, string> remoteDefaults,
            ProtectedUserChoices userChoices)
        {
            if (builtInDefaults == null) throw new ArgumentNullException(nameof(builtInDefaults));
            if (remoteDefaults == null) throw new ArgumentNullException(nameof(remoteDefaults));
            if (userChoices == null) throw new ArgumentNullException(nameof(userChoices));

            var effective = new Dictionary<string, string>(builtInDefaults, StringComparer.Ordinal);
            foreach (var pair in remoteDefaults) effective[pair.Key] = pair.Value;
            foreach (var pair in userChoices.Values) effective[pair.Key] = pair.Value;
            return effective;
        }
    }
}
