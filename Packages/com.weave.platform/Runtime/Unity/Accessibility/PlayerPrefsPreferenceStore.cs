#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Weave.Accessibility;
using Weave.Contracts;

namespace Weave.Unity.Accessibility
{
    public sealed class PlayerPrefsSettingsStore : ISettingsStore
    {
        private readonly string _keyPrefix;
        private readonly string _defaultSchema;
        private readonly Dictionary<SettingScope, SettingsSnapshot> _memory =
            new Dictionary<SettingScope, SettingsSnapshot>();

        public PlayerPrefsSettingsStore(string keyPrefix, string defaultSchema)
        {
            _keyPrefix = string.IsNullOrWhiteSpace(keyPrefix)
                ? throw new ArgumentException("A settings key prefix is required.", nameof(keyPrefix))
                : keyPrefix;
            _defaultSchema = string.IsNullOrWhiteSpace(defaultSchema)
                ? throw new ArgumentException("A default settings schema is required.", nameof(defaultSchema))
                : defaultSchema;
            _memory.Add(SettingScope.Session, Empty());
            _memory.Add(SettingScope.RemoteDefault, Empty());
        }

        public event Action<SettingsChanged>? Changed;

        public SettingsSnapshot Read(SettingScope scope)
        {
            if (_memory.TryGetValue(scope, out var memory)) return memory;
            var key = CreateKey(scope);
            if (!PlayerPrefs.HasKey(key)) return Empty();
            var document = JsonUtility.FromJson<SettingsDocument>(PlayerPrefs.GetString(key));
            if (document == null || document.Entries == null || string.IsNullOrWhiteSpace(document.Schema))
                throw new InvalidOperationException("The stored settings document is invalid.");
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in document.Entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.Key) || entry.Value == null
                    || !values.TryAdd(entry.Key, entry.Value))
                    throw new InvalidOperationException("The stored settings document contains an invalid entry.");
            }
            return new SettingsSnapshot(document.Schema, values);
        }

        public void Replace(SettingScope scope, SettingsSnapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            var previous = Read(scope);
            var changedKeys = previous.Values.Keys
                .Concat(snapshot.Values.Keys)
                .Where(key => !previous.Values.TryGetValue(key, out var before)
                    || !snapshot.Values.TryGetValue(key, out var after)
                    || !string.Equals(before, after, StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(key => key, StringComparer.Ordinal)
                .ToArray();

            if (_memory.ContainsKey(scope))
            {
                _memory[scope] = snapshot;
            }
            else
            {
                var entries = snapshot.Values
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => new SettingsEntry { Key = pair.Key, Value = pair.Value })
                    .ToArray();
                PlayerPrefs.SetString(
                    CreateKey(scope),
                    JsonUtility.ToJson(new SettingsDocument { Schema = snapshot.Schema, Entries = entries }));
                PlayerPrefs.Save();
            }

            if (changedKeys.Length != 0) Changed?.Invoke(new SettingsChanged(scope, changedKeys));
        }

        private SettingsSnapshot Empty() =>
            new SettingsSnapshot(_defaultSchema, new Dictionary<string, string>());

        private string CreateKey(SettingScope scope) =>
            _keyPrefix + ".settings." + scope.ToString().ToLowerInvariant();

        [Serializable]
        private sealed class SettingsDocument
        {
            public string Schema = string.Empty;
            public SettingsEntry[] Entries = Array.Empty<SettingsEntry>();
        }

        [Serializable]
        private sealed class SettingsEntry
        {
            public string Key = string.Empty;
            public string Value = string.Empty;
        }
    }

    public sealed class PlayerPrefsPreferenceStore : IDurablePreferenceStore
    {
        private readonly string _keyPrefix;

        public PlayerPrefsPreferenceStore(string keyPrefix)
        {
            _keyPrefix = string.IsNullOrWhiteSpace(keyPrefix)
                ? throw new ArgumentException("A preference key prefix is required.", nameof(keyPrefix))
                : keyPrefix;
        }

        public IReadOnlyDictionary<string, string> ReadNamespace(string preferenceNamespace)
        {
            var key = CreateKey(preferenceNamespace);
            if (!PlayerPrefs.HasKey(key))
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            var document = JsonUtility.FromJson<PreferenceDocument>(PlayerPrefs.GetString(key));
            if (document == null || document.Entries == null)
            {
                throw new InvalidOperationException("The stored preference document is invalid.");
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in document.Entries)
            {
                if (entry == null
                    || string.IsNullOrWhiteSpace(entry.Key)
                    || entry.Value == null
                    || !values.TryAdd(entry.Key, entry.Value))
                {
                    throw new InvalidOperationException("The stored preference document contains an invalid entry.");
                }
            }

            return values;
        }

        public void ReplaceNamespace(
            string preferenceNamespace,
            IReadOnlyDictionary<string, string> values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            var keys = new List<string>(values.Keys);
            keys.Sort(StringComparer.Ordinal);
            var entries = new PreferenceEntry[keys.Count];
            for (var index = 0; index < keys.Count; index++)
            {
                var key = keys[index];
                entries[index] = new PreferenceEntry
                {
                    Key = key,
                    Value = values[key] ?? throw new ArgumentException("A preference value is required.", nameof(values))
                };
            }

            PlayerPrefs.SetString(
                CreateKey(preferenceNamespace),
                JsonUtility.ToJson(new PreferenceDocument { Entries = entries }));
            PlayerPrefs.Save();
        }

        private string CreateKey(string preferenceNamespace)
        {
            if (string.IsNullOrWhiteSpace(preferenceNamespace))
            {
                throw new ArgumentException("A preference namespace is required.", nameof(preferenceNamespace));
            }

            return _keyPrefix + "." + preferenceNamespace;
        }

        [Serializable]
        private sealed class PreferenceDocument
        {
            public PreferenceEntry[] Entries = Array.Empty<PreferenceEntry>();
        }

        [Serializable]
        private sealed class PreferenceEntry
        {
            public string Key = string.Empty;
            public string Value = string.Empty;
        }
    }
}
