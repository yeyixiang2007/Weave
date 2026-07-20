#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;
using Weave.Accessibility;

namespace Weave.Unity.Accessibility
{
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
