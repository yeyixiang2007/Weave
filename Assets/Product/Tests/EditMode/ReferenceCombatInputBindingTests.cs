#nullable enable

using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.InputSystem;
using Weave.Contracts;
using Weave.Product.Composition;
using Weave.Unity.Input;

namespace Weave.Product.Tests
{
    public sealed class ReferenceCombatInputBindingTests
    {
        [Test]
        public void DeviceBindingOverridesPersistRestoreAndReset()
        {
            var store = new MemorySettingsStore();
            var settings = new LayeredSettings(store);
            using var originalMap = CreateMap();
            using (var bindings = new ReferenceCombatInputBindingService(settings))
            {
                bindings.Initialize(originalMap);
                bindings.ApplyStrikeOverride(InputDeviceKind.KeyboardAndMouse, "<Keyboard>/enter");
                bindings.ApplyStrikeOverride(InputDeviceKind.Gamepad, "<Gamepad>/rightShoulder");
                Assert.That(bindings.EffectiveStrikePath(InputDeviceKind.KeyboardAndMouse), Is.EqualTo("<Keyboard>/enter"));
                Assert.That(bindings.EffectiveStrikePath(InputDeviceKind.Gamepad), Is.EqualTo("<Gamepad>/rightShoulder"));
            }

            using var restoredMap = CreateMap();
            using var restored = new ReferenceCombatInputBindingService(settings);
            restored.Initialize(restoredMap);

            Assert.That(restored.EffectiveStrikePath(InputDeviceKind.KeyboardAndMouse), Is.EqualTo("<Keyboard>/enter"));
            Assert.That(restored.EffectiveStrikePath(InputDeviceKind.Gamepad), Is.EqualTo("<Gamepad>/rightShoulder"));
            restored.ResetOverrides();
            Assert.That(restored.EffectiveStrikePath(InputDeviceKind.KeyboardAndMouse), Is.EqualTo("<Keyboard>/space"));
            Assert.That(restored.EffectiveStrikePath(InputDeviceKind.Gamepad), Is.EqualTo("<Gamepad>/buttonSouth"));
            Assert.That(settings.TryGet(ReferenceCombatInputBindingService.OverridesSetting, out _), Is.False);
        }

        [Test]
        public void MalformedBindingDocumentFallsBackToDefaults()
        {
            var store = new MemorySettingsStore();
            var settings = new LayeredSettings(store);
            settings.Set(
                SettingScope.Device,
                ReferenceCombatInputBindingService.OverridesSetting,
                "not an input binding document");
            using var map = CreateMap();
            using var bindings = new ReferenceCombatInputBindingService(settings);

            bindings.Initialize(map);

            Assert.That(bindings.LastRestoreFailure, Is.Not.Null);
            Assert.That(bindings.EffectiveStrikePath(InputDeviceKind.KeyboardAndMouse), Is.EqualTo("<Keyboard>/space"));
            Assert.That(settings.TryGet(ReferenceCombatInputBindingService.OverridesSetting, out _), Is.False);
        }

        private static InputActionMap CreateMap()
        {
            return ReferenceCombatInputBindingService.CreateActionMap();
        }

        private sealed class MemorySettingsStore : ISettingsStore
        {
            private readonly Dictionary<SettingScope, SettingsSnapshot> _snapshots =
                new Dictionary<SettingScope, SettingsSnapshot>();

            public event Action<SettingsChanged>? Changed;

            public SettingsSnapshot Read(SettingScope scope)
            {
                return _snapshots.TryGetValue(scope, out var snapshot)
                    ? snapshot
                    : new SettingsSnapshot("settings.reference-combat", new Dictionary<string, string>());
            }

            public void Replace(SettingScope scope, SettingsSnapshot snapshot)
            {
                _snapshots[scope] = snapshot;
                Changed?.Invoke(new SettingsChanged(scope, snapshot.Values.Keys));
            }
        }
    }
}
