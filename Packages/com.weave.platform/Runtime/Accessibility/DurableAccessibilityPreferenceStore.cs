#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Accessibility
{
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
