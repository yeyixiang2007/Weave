#nullable enable

using System;
using NUnit.Framework;
using UnityEngine;
using Weave.Accessibility;
using Weave.Unity.Accessibility;

namespace Weave.Product.Tests
{
    public sealed class PlayerPrefsAccessibilityPreferenceTests
    {
        private string _keyPrefix = string.Empty;

        [SetUp]
        public void CreateIsolatedPreferenceNamespace()
        {
            _keyPrefix = "weave.accessibility.test." + Guid.NewGuid().ToString("N");
        }

        [TearDown]
        public void RemoveIsolatedPreferenceNamespace()
        {
            PlayerPrefs.DeleteKey(_keyPrefix + ".accessibility.user");
            PlayerPrefs.Save();
        }

        [Test]
        public void PlayerPrefsAdapterRoundTripsDurableAccessibilitySelection()
        {
            var preferences = new DurableAccessibilityPreferenceStore(
                new PlayerPrefsPreferenceStore(_keyPrefix));
            var selection = new UserAccessibilitySelection(
                reduceMotion: true,
                subtitlesEnabled: true,
                subtitleSpeakerLabels: true,
                colorVisionMode: ColorVisionMode.Tritanopia,
                vibration: VibrationPreference.Reduced);

            preferences.SaveAsync(selection).GetAwaiter().GetResult();
            var restored = preferences.LoadAsync().GetAwaiter().GetResult();

            Assert.That(restored.ReduceMotion, Is.True);
            Assert.That(restored.SubtitlesEnabled, Is.True);
            Assert.That(restored.SubtitleSpeakerLabels, Is.True);
            Assert.That(restored.ColorVisionMode, Is.EqualTo(ColorVisionMode.Tritanopia));
            Assert.That(restored.Vibration, Is.EqualTo(VibrationPreference.Reduced));
        }
    }
}
