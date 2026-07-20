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
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private UserAccessibilitySelection _selection = new UserAccessibilitySelection();
        private AccessibilityPolicy? _current;
        private bool _disposed;

        public AccessibilityPolicyCoordinator(IAccessibilityPreferenceStore store, IRemoteAccessibilityDefaults remoteDefaults)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _remoteDefaults = remoteDefaults ?? throw new ArgumentNullException(nameof(remoteDefaults));
            _remoteDefaults.Changed += HandleRemoteDefaultsChanged;
        }

        public event Action<AccessibilityPolicy>? Changed;
        public AccessibilityPolicy Current => _current ?? throw new InvalidOperationException("Accessibility preferences have not been restored.");
        public UserAccessibilitySelection UserSelection => _selection;

        public async Task RestoreAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                _selection = await _store.LoadAsync(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The accessibility preference store returned no selection.");
                Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), _selection));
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
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await _store.SaveAsync(selection, cancellationToken).ConfigureAwait(false);
                _selection = selection;
                Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), _selection));
            }
            finally
            {
                _gate.Release();
            }
        }

        public void RefreshRemoteDefaults()
        {
            ThrowIfDisposed();
            Publish(AccessibilityPolicyResolver.Resolve(_remoteDefaults.Read(), _selection));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _remoteDefaults.Changed -= HandleRemoteDefaultsChanged;
            _gate.Dispose();
        }

        private void HandleRemoteDefaultsChanged()
        {
            if (!_disposed) RefreshRemoteDefaults();
        }

        private void Publish(AccessibilityPolicy policy)
        {
            _current = policy;
            Changed?.Invoke(policy);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(AccessibilityPolicyCoordinator));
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
