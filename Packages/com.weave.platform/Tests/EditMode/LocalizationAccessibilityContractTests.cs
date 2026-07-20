#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Accessibility;
using Weave.Localization;

namespace Weave.Tests
{
    public sealed class LocalizationAccessibilityContractTests
    {
        private static readonly LocaleId English = new LocaleId("en");
        private static readonly LocaleId Arabic = new LocaleId("ar");
        private static readonly LocalizationKey Narrative = new LocalizationKey("combat.narrative");

        [Test]
        public void ReplacingLocalizationAdapterPublishesNewLongRtlTextProfile()
        {
            var original = CreateAdapter(English, "A calm harbor");
            var arabicNarrative = string.Concat(new string('م', 180), " {place}");
            var replacement = CreateAdapter(Arabic, arabicNarrative);
            var session = new LocalizationSession(original, English);
            var changes = 0;
            session.Changed += () => changes++;

            session.ReplaceAdapter(replacement);
            var resolved = session.Resolve(new LocalizationRequest(
                Narrative,
                new[] { new LocalizationArgument("place", "الميناء") }));

            Assert.That(changes, Is.EqualTo(1));
            Assert.That(session.Locale, Is.EqualTo(Arabic));
            Assert.That(resolved.Value.Length, Is.GreaterThan(180));
            Assert.That(resolved.Profile.WritingDirection, Is.EqualTo(WritingDirection.RightToLeft));
            Assert.That(resolved.Profile.RequiresContextualShaping, Is.True);
            Assert.That(resolved.Profile.Wrapping, Is.EqualTo(TextWrappingPreference.Word));
        }

        [Test]
        public async Task UserReducedMotionChoiceSurvivesRemoteDefaultChanges()
        {
            var store = new MemoryPreferenceStore(new UserAccessibilitySelection(reduceMotion: true));
            var remote = new MutableRemoteDefaults(new AccessibilityDefaults(
                reduceMotion: false,
                subtitlesEnabled: false,
                subtitleSpeakerLabels: false,
                colorVisionMode: ColorVisionMode.Standard,
                vibration: VibrationPreference.Full));
            using var coordinator = new AccessibilityPolicyCoordinator(store, remote);

            await coordinator.RestoreAsync();
            remote.Replace(new AccessibilityDefaults(
                reduceMotion: false,
                subtitlesEnabled: true,
                subtitleSpeakerLabels: true,
                colorVisionMode: ColorVisionMode.Deuteranopia,
                vibration: VibrationPreference.Reduced));

            Assert.That(coordinator.Current.ReduceMotion, Is.True);
            Assert.That(coordinator.Current.SubtitlesEnabled, Is.True);
            Assert.That(coordinator.Current.SubtitleSpeakerLabels, Is.True);
            Assert.That(coordinator.Current.ColorVisionMode, Is.EqualTo(ColorVisionMode.Deuteranopia));
        }

        [Test]
        public void CancelledAccessibilityRestoreDoesNotPublishPolicy()
        {
            var store = new MemoryPreferenceStore(new UserAccessibilitySelection());
            var remote = new MutableRemoteDefaults(DefaultAccessibility());
            using var coordinator = new AccessibilityPolicyCoordinator(store, remote);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Assert.That(
                () => coordinator.RestoreAsync(cancellation.Token).GetAwaiter().GetResult(),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(() => _ = coordinator.Current, Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void DisposedAccessibilityCoordinatorStopsRemotePolicyCallbacks()
        {
            var remote = new MutableRemoteDefaults(DefaultAccessibility());
            var coordinator = new AccessibilityPolicyCoordinator(
                new MemoryPreferenceStore(new UserAccessibilitySelection()),
                remote);
            var changes = 0;
            coordinator.Changed += _ => changes++;
            coordinator.RestoreAsync().GetAwaiter().GetResult();

            coordinator.Dispose();
            remote.Replace(DefaultAccessibility());

            Assert.That(changes, Is.EqualTo(1));
        }

        private static DictionaryLocalizationAdapter CreateAdapter(LocaleId locale, string narrative)
        {
            var rtl = locale.Equals(Arabic);
            var profile = new LocaleTextProfile(
                locale,
                rtl ? WritingDirection.RightToLeft : WritingDirection.LeftToRight,
                new[] { new FontResourceId(rtl ? "fonts.arabic" : "fonts.latin") },
                wrapping: TextWrappingPreference.Word,
                expectedExpansion: rtl ? 1.6f : 1f,
                requiresContextualShaping: rtl);
            return new DictionaryLocalizationAdapter(
                locale,
                new[] { profile },
                new[] { new LocalizationEntry(locale, Narrative, narrative) });
        }

        private static AccessibilityDefaults DefaultAccessibility() => new AccessibilityDefaults(
            reduceMotion: false,
            subtitlesEnabled: false,
            subtitleSpeakerLabels: false,
            colorVisionMode: ColorVisionMode.Standard,
            vibration: VibrationPreference.Full);

        private sealed class MemoryPreferenceStore : IAccessibilityPreferenceStore
        {
            private UserAccessibilitySelection _selection;

            public MemoryPreferenceStore(UserAccessibilitySelection selection) => _selection = selection;

            public Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(_selection);
            }

            public Task SaveAsync(UserAccessibilitySelection selection, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _selection = selection;
                return Task.CompletedTask;
            }
        }

        private sealed class MutableRemoteDefaults : IRemoteAccessibilityDefaults
        {
            private AccessibilityDefaults _current;

            public MutableRemoteDefaults(AccessibilityDefaults current) => _current = current;
            public event Action? Changed;
            public AccessibilityDefaults Read() => _current;

            public void Replace(AccessibilityDefaults current)
            {
                _current = current;
                Changed?.Invoke();
            }
        }
    }
}
