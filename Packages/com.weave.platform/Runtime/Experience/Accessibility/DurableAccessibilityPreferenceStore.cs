#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;

namespace Weave.Accessibility
{
    public sealed class MigratingAccessibilityPreferenceStore : IAccessibilityPreferenceStore
    {
        private readonly IAccessibilityPreferenceStore _current;
        private readonly IAccessibilityPreferenceStore _legacy;

        public MigratingAccessibilityPreferenceStore(
            IAccessibilityPreferenceStore current,
            IAccessibilityPreferenceStore legacy)
        {
            _current = current ?? throw new ArgumentNullException(nameof(current));
            _legacy = legacy ?? throw new ArgumentNullException(nameof(legacy));
        }

        public async Task<UserAccessibilitySelection> LoadAsync(
            CancellationToken cancellationToken = default)
        {
            var current = await _current.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!current.IsEmpty)
            {
                return current;
            }

            var legacy = await _legacy.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!legacy.IsEmpty)
            {
                await _current.SaveAsync(legacy, cancellationToken).ConfigureAwait(false);
            }

            return legacy;
        }

        public Task SaveAsync(
            UserAccessibilitySelection selection,
            CancellationToken cancellationToken = default) =>
            _current.SaveAsync(selection, cancellationToken);
    }

    public sealed class SettingsAccessibilityPreferenceStore : IAccessibilityPreferenceStore
    {
        private const string ReduceMotion = "accessibility.reduce-motion";
        private const string SubtitlesEnabled = "accessibility.subtitles-enabled";
        private const string SubtitleSpeakerLabels = "accessibility.subtitle-speaker-labels";
        private const string ColorVisionMode = "accessibility.color-vision-mode";
        private const string Vibration = "accessibility.vibration";
        private readonly LayeredSettings _settings;
        private readonly SettingScope _scope;

        public SettingsAccessibilityPreferenceStore(
            LayeredSettings settings,
            SettingScope scope = SettingScope.Device)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            if (scope == SettingScope.RemoteDefault)
                throw new ArgumentException("Accessibility user choices require a writable settings scope.", nameof(scope));
            _scope = scope;
        }

        public Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new UserAccessibilitySelection(
                ReadBoolean(ReduceMotion),
                ReadBoolean(SubtitlesEnabled),
                ReadBoolean(SubtitleSpeakerLabels),
                ReadEnum<ColorVisionMode>(ColorVisionMode),
                ReadEnum<VibrationPreference>(Vibration)));
        }

        public Task SaveAsync(
            UserAccessibilitySelection selection,
            CancellationToken cancellationToken = default)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            cancellationToken.ThrowIfCancellationRequested();
            var changes = new Dictionary<string, string>(StringComparer.Ordinal);
            Write(changes, ReduceMotion, selection.ReduceMotion);
            Write(changes, SubtitlesEnabled, selection.SubtitlesEnabled);
            Write(changes, SubtitleSpeakerLabels, selection.SubtitleSpeakerLabels);
            Write(changes, ColorVisionMode, selection.ColorVisionMode);
            Write(changes, Vibration, selection.Vibration);
            _settings.Update(_scope, changes, new[]
            {
                ReduceMotion,
                SubtitlesEnabled,
                SubtitleSpeakerLabels,
                ColorVisionMode,
                Vibration
            });
            return Task.CompletedTask;
        }

        private bool? ReadBoolean(string key)
        {
            if (!_settings.TryGet(key, out var value)) return null;
            if (string.Equals(value, "enabled", StringComparison.Ordinal)) return true;
            if (string.Equals(value, "disabled", StringComparison.Ordinal)) return false;
            throw new InvalidOperationException($"Accessibility setting '{key}' is invalid.");
        }

        private T? ReadEnum<T>(string key) where T : struct
        {
            if (!_settings.TryGet(key, out var value)) return null;
            if (Enum.TryParse<T>(value, false, out var parsed) && Enum.IsDefined(typeof(T), parsed)) return parsed;
            throw new InvalidOperationException($"Accessibility setting '{key}' is invalid.");
        }

        private static void Write(IDictionary<string, string> values, string key, bool? value)
        {
            if (value.HasValue) values.Add(key, value.Value ? "enabled" : "disabled");
        }

        private static void Write<T>(IDictionary<string, string> values, string key, T? value) where T : struct
        {
            if (value.HasValue) values.Add(key, value.Value.ToString()!);
        }
    }

    public sealed class DurableAccessibilityPreferenceStore : IAccessibilityPreferenceStore
    {
        private const string PreferenceNamespace = "accessibility.user";
        private const string ReduceMotion = "reduce-motion";
        private const string SubtitlesEnabled = "subtitles-enabled";
        private const string SubtitleSpeakerLabels = "subtitle-speaker-labels";
        private const string ColorVisionMode = "color-vision-mode";
        private const string Vibration = "vibration";
        private readonly IDurablePreferenceStore _store;

        public DurableAccessibilityPreferenceStore(IDurablePreferenceStore store) =>
            _store = store ?? throw new ArgumentNullException(nameof(store));

        public Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = _store.ReadNamespace(PreferenceNamespace)
                ?? throw new InvalidOperationException("The durable preference store returned no values.");
            var selection = new UserAccessibilitySelection(
                ReadBoolean(values, ReduceMotion),
                ReadBoolean(values, SubtitlesEnabled),
                ReadBoolean(values, SubtitleSpeakerLabels),
                ReadEnum<ColorVisionMode>(values, ColorVisionMode),
                ReadEnum<VibrationPreference>(values, Vibration));
            return Task.FromResult(selection);
        }

        public Task SaveAsync(UserAccessibilitySelection selection, CancellationToken cancellationToken = default)
        {
            if (selection == null) throw new ArgumentNullException(nameof(selection));
            cancellationToken.ThrowIfCancellationRequested();
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            Write(values, ReduceMotion, selection.ReduceMotion);
            Write(values, SubtitlesEnabled, selection.SubtitlesEnabled);
            Write(values, SubtitleSpeakerLabels, selection.SubtitleSpeakerLabels);
            Write(values, ColorVisionMode, selection.ColorVisionMode);
            Write(values, Vibration, selection.Vibration);
            _store.ReplaceNamespace(PreferenceNamespace, values);
            return Task.CompletedTask;
        }

        private static bool? ReadBoolean(IReadOnlyDictionary<string, string> values, string key)
        {
            if (!values.TryGetValue(key, out var value)) return null;
            if (string.Equals(value, "enabled", StringComparison.Ordinal)) return true;
            if (string.Equals(value, "disabled", StringComparison.Ordinal)) return false;
            throw new InvalidOperationException($"Accessibility preference '{key}' is invalid.");
        }

        private static T? ReadEnum<T>(IReadOnlyDictionary<string, string> values, string key) where T : struct
        {
            if (!values.TryGetValue(key, out var value)) return null;
            if (Enum.TryParse<T>(value, false, out var parsed) && Enum.IsDefined(typeof(T), parsed)) return parsed;
            throw new InvalidOperationException($"Accessibility preference '{key}' is invalid.");
        }

        private static void Write(IDictionary<string, string> values, string key, bool? value)
        {
            if (value.HasValue) values.Add(key, value.Value ? "enabled" : "disabled");
        }

        private static void Write<T>(IDictionary<string, string> values, string key, T? value) where T : struct
        {
            if (value.HasValue) values.Add(key, value.Value.ToString()!);
        }
    }
}
