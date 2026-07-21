#nullable enable

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Weave.Accessibility;
using Weave.Contracts;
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
            PlayerPrefs.DeleteKey(_keyPrefix + ".settings.device");
            PlayerPrefs.DeleteKey(_keyPrefix + ".settings.account");
            PlayerPrefs.Save();
        }

        [Test]
        public void PlayerPrefsSettingsRoundTripsAccessibilitySelection()
        {
            var store = new PlayerPrefsSettingsStore(_keyPrefix, "settings.current");
            var settings = new LayeredSettings(store);
            var preferences = new SettingsAccessibilityPreferenceStore(settings);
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

            preferences.SaveAsync(new UserAccessibilitySelection()).GetAwaiter().GetResult();
            Assert.That(preferences.LoadAsync().GetAwaiter().GetResult().IsEmpty, Is.True);
        }

        [Test]
        public void PlayerPrefsSettingsPublishesOneSortedBatchAndRestoresDeviceScope()
        {
            var store = new PlayerPrefsSettingsStore(_keyPrefix, "settings.current");
            var notifications = new List<SettingsChanged>();
            store.Changed += notifications.Add;
            var settings = new LayeredSettings(store);

            settings.Commit(SettingScope.Device, new Dictionary<string, string>
            {
                ["locale"] = "ar",
                ["accessibility.reduce-motion"] = "enabled"
            });
            var restored = new PlayerPrefsSettingsStore(_keyPrefix, "settings.current");

            Assert.That(notifications.Count, Is.EqualTo(1));
            Assert.That(notifications[0].Scope, Is.EqualTo(SettingScope.Device));
            Assert.That(notifications[0].Keys, Is.EqualTo(new[]
            {
                "accessibility.reduce-motion",
                "locale"
            }));
            Assert.That(restored.Read(SettingScope.Device).Values["locale"], Is.EqualTo("ar"));
        }

        [Test]
        public void LegacyAccessibilitySelectionMigratesIntoDeviceSettings()
        {
            var legacy = new DurableAccessibilityPreferenceStore(
                new PlayerPrefsPreferenceStore(_keyPrefix));
            legacy.SaveAsync(new UserAccessibilitySelection(
                reduceMotion: true,
                colorVisionMode: ColorVisionMode.Deuteranopia)).GetAwaiter().GetResult();
            var store = new PlayerPrefsSettingsStore(_keyPrefix, "settings.current");
            var migrated = new MigratingAccessibilityPreferenceStore(
                new SettingsAccessibilityPreferenceStore(new LayeredSettings(store)),
                legacy);

            var selection = migrated.LoadAsync().GetAwaiter().GetResult();
            var device = store.Read(SettingScope.Device);

            Assert.That(selection.ReduceMotion, Is.True);
            Assert.That(selection.ColorVisionMode, Is.EqualTo(ColorVisionMode.Deuteranopia));
            Assert.That(device.Values["accessibility.reduce-motion"], Is.EqualTo("enabled"));
            Assert.That(
                device.Values["accessibility.color-vision-mode"],
                Is.EqualTo(nameof(ColorVisionMode.Deuteranopia)));
        }
    }
}
