#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Accessibility
{
    public enum ColorVisionMode
    {
        Standard,
        Protanopia,
        Deuteranopia,
        Tritanopia,
        Monochrome
    }

    public enum VibrationPreference
    {
        Disabled,
        Reduced,
        Full
    }

    public sealed class AccessibilityDefaults
    {
        public AccessibilityDefaults(
            bool reduceMotion,
            bool subtitlesEnabled,
            bool subtitleSpeakerLabels,
            ColorVisionMode colorVisionMode,
            VibrationPreference vibration)
        {
            ReduceMotion = reduceMotion;
            SubtitlesEnabled = subtitlesEnabled;
            SubtitleSpeakerLabels = subtitleSpeakerLabels;
            ColorVisionMode = colorVisionMode;
            Vibration = vibration;
        }

        public bool ReduceMotion { get; }
        public bool SubtitlesEnabled { get; }
        public bool SubtitleSpeakerLabels { get; }
        public ColorVisionMode ColorVisionMode { get; }
        public VibrationPreference Vibration { get; }
    }

    public sealed class UserAccessibilitySelection
    {
        public UserAccessibilitySelection(
            bool? reduceMotion = null,
            bool? subtitlesEnabled = null,
            bool? subtitleSpeakerLabels = null,
            ColorVisionMode? colorVisionMode = null,
            VibrationPreference? vibration = null)
        {
            ReduceMotion = reduceMotion;
            SubtitlesEnabled = subtitlesEnabled;
            SubtitleSpeakerLabels = subtitleSpeakerLabels;
            ColorVisionMode = colorVisionMode;
            Vibration = vibration;
        }

        public bool? ReduceMotion { get; }
        public bool? SubtitlesEnabled { get; }
        public bool? SubtitleSpeakerLabels { get; }
        public ColorVisionMode? ColorVisionMode { get; }
        public VibrationPreference? Vibration { get; }
        public bool IsEmpty => ReduceMotion == null && SubtitlesEnabled == null && SubtitleSpeakerLabels == null && ColorVisionMode == null && Vibration == null;
    }

    public sealed class AccessibilityPolicy
    {
        public AccessibilityPolicy(
            bool reduceMotion,
            bool subtitlesEnabled,
            bool subtitleSpeakerLabels,
            ColorVisionMode colorVisionMode,
            VibrationPreference vibration)
        {
            ReduceMotion = reduceMotion;
            SubtitlesEnabled = subtitlesEnabled;
            SubtitleSpeakerLabels = subtitleSpeakerLabels;
            ColorVisionMode = colorVisionMode;
            Vibration = vibration;
        }

        public bool ReduceMotion { get; }
        public bool SubtitlesEnabled { get; }
        public bool SubtitleSpeakerLabels { get; }
        public ColorVisionMode ColorVisionMode { get; }
        public VibrationPreference Vibration { get; }
    }

    public interface IRemoteAccessibilityDefaults
    {
        AccessibilityDefaults Read();
        event Action? Changed;
    }

    public interface IAccessibilityPreferenceStore
    {
        Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default);
        Task SaveAsync(UserAccessibilitySelection selection, CancellationToken cancellationToken = default);
    }

    public interface IAccessibilityEventDispatcher
    {
        void Dispatch(Action notification);
    }

    public interface IDurablePreferenceStore
    {
        IReadOnlyDictionary<string, string> ReadNamespace(string preferenceNamespace);
        void ReplaceNamespace(string preferenceNamespace, IReadOnlyDictionary<string, string> values);
    }
}
