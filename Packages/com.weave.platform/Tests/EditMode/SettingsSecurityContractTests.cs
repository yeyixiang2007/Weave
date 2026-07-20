#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Serialization;

namespace Weave.Tests
{
    public sealed class SettingsSecurityContractTests
    {
        [Test]
        public void LayeredSettingsUsesUserValuesBeforeRemoteDefaults()
        {
            var store = new MemorySettingsStore();
            store.Replace(SettingScope.RemoteDefault, new SettingsSnapshot("settings.current", new Dictionary<string, string> { ["privacy.analytics"] = "enabled", ["text.scale"] = "normal" }));
            store.Replace(SettingScope.Device, new SettingsSnapshot("settings.current", new Dictionary<string, string> { ["privacy.analytics"] = "disabled" }));
            var settings = new LayeredSettings(store);

            Assert.That(settings.TryGet("privacy.analytics", out var value), Is.True);
            Assert.That(value, Is.EqualTo("disabled"));
        }

        [Test]
        public void SettingsJsonIsDeterministicAndMigrationFailureLeavesSourceUntouched()
        {
            var codec = new SettingsJsonCodec();
            var snapshot = new SettingsSnapshot("settings.current", new Dictionary<string, string> { ["z"] = "last", ["a"] = "first" });
            var bytes = codec.Encode(snapshot);
            Assert.That(codec.Encode(snapshot), Is.EqualTo(bytes));
            Assert.Throws<InvalidOperationException>(() => new SettingsMigrationChain(Array.Empty<ISettingsMigration>()).Migrate(snapshot, "settings.future"));
            Assert.That(snapshot.Schema, Is.EqualTo("settings.current"));
        }

        [Test]
        public void InvalidHashAndSignatureAreRejectedBeforeContentUse()
        {
            var content = new byte[] { 4, 8, 15, 16, 23, 42 };
            var key = new byte[] { 9, 9, 7 };
            var codec = new SettingsJsonCodec();
            var payload = codec.Encode(new SettingsSnapshot("settings.current", new Dictionary<string, string> { ["privacy.analytics"] = "disabled" }));
            using var hmac = new System.Security.Cryptography.HMACSHA256(key);
            var signature = hmac.ComputeHash(payload);
            Assert.That(codec.DecodeVerified(payload, ContentIntegrityVerifier.ComputeHash(payload), signature, key).Values["privacy.analytics"], Is.EqualTo("disabled"));
            Assert.Throws<SettingsJsonCodec.SettingsIntegrityException>(() => codec.DecodeVerified(payload, "bad", signature, key));
            Assert.Throws<SettingsJsonCodec.SettingsIntegrityException>(() => codec.DecodeVerified(payload, ContentIntegrityVerifier.ComputeHash(payload), new byte[32], key));
            Assert.That(ContentIntegrityVerifier.VerifyHash(content, ContentIntegrityVerifier.ComputeHash(content)), Is.True);
        }

        private sealed class MemorySettingsStore : ISettingsStore
        {
            private readonly Dictionary<SettingScope, SettingsSnapshot> _values = new Dictionary<SettingScope, SettingsSnapshot>();
            public event Action<SettingScope, string>? Changed;
            public SettingsSnapshot Read(SettingScope scope) => _values.TryGetValue(scope, out var value) ? value : new SettingsSnapshot("settings.current", new Dictionary<string, string>());
            public void Replace(SettingScope scope, SettingsSnapshot snapshot)
            {
                _values[scope] = snapshot;
                Changed?.Invoke(scope, string.Join(",", snapshot.Values.Keys.OrderBy(key => key, StringComparer.Ordinal)));
            }
        }
    }
}
