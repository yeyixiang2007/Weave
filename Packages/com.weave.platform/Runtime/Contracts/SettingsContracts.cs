#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Weave.Contracts
{
    public enum SettingScope
    {
        Device,
        Account,
        Session,
        RemoteDefault
    }

    public readonly struct SettingValue
    {
        public SettingValue(string value)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Value { get; }
    }

    public sealed class SettingsSnapshot
    {
        private readonly IReadOnlyDictionary<string, string> _values;

        public SettingsSnapshot(string schema, IDictionary<string, string> values)
        {
            Schema = string.IsNullOrWhiteSpace(schema) ? throw new ArgumentException("Settings schema is required.", nameof(schema)) : schema;
            if (values == null) throw new ArgumentNullException(nameof(values));
            var copy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var value in values)
            {
                if (string.IsNullOrWhiteSpace(value.Key)) throw new ArgumentException("Setting key is required.", nameof(values));
                copy.Add(value.Key, value.Value ?? throw new ArgumentException("Setting value is required.", nameof(values)));
            }
            _values = copy;
        }

        public string Schema { get; }
        public IReadOnlyDictionary<string, string> Values => _values;
    }

    public interface ISettingsStore
    {
        SettingsSnapshot Read(SettingScope scope);
        void Replace(SettingScope scope, SettingsSnapshot snapshot);
        event Action<SettingScope, string>? Changed;
    }

    public interface ISettingsMigration
    {
        string SourceSchema { get; }
        string TargetSchema { get; }
        SettingsSnapshot Migrate(SettingsSnapshot source);
    }

    public sealed class SettingsMigrationChain
    {
        private readonly IReadOnlyDictionary<string, ISettingsMigration> _migrations;

        public SettingsMigrationChain(IEnumerable<ISettingsMigration> migrations)
        {
            if (migrations == null) throw new ArgumentNullException(nameof(migrations));
            var map = new Dictionary<string, ISettingsMigration>(StringComparer.Ordinal);
            foreach (var migration in migrations)
            {
                if (migration == null) throw new ArgumentException("Settings migration is required.", nameof(migrations));
                if (string.IsNullOrWhiteSpace(migration.SourceSchema) || string.IsNullOrWhiteSpace(migration.TargetSchema))
                    throw new ArgumentException("Settings migration schemas are required.", nameof(migrations));
                if (!map.TryAdd(migration.SourceSchema, migration))
                    throw new ArgumentException("Settings migration source schemas must be unique.", nameof(migrations));
            }
            _migrations = map;
        }

        public SettingsSnapshot Migrate(SettingsSnapshot source, string targetSchema)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            var current = source;
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (!string.Equals(current.Schema, targetSchema, StringComparison.Ordinal))
            {
                if (!visited.Add(current.Schema) || !_migrations.TryGetValue(current.Schema, out var migration))
                    throw new InvalidOperationException($"No settings migration reaches schema '{targetSchema}' from '{current.Schema}'.");
                current = migration.Migrate(current) ?? throw new InvalidOperationException("Settings migration returned no snapshot.");
                if (!string.Equals(current.Schema, migration.TargetSchema, StringComparison.Ordinal))
                    throw new InvalidOperationException("Settings migration returned an unexpected schema.");
            }
            return current;
        }
    }

    public sealed class LayeredSettings
    {
        private readonly ISettingsStore _store;
        private readonly SettingScope[] _precedence = { SettingScope.Session, SettingScope.Account, SettingScope.Device, SettingScope.RemoteDefault };

        public LayeredSettings(ISettingsStore store) => _store = store ?? throw new ArgumentNullException(nameof(store));

        public bool TryGet(string key, out string value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Setting key is required.", nameof(key));
            foreach (var scope in _precedence)
            {
                var values = _store.Read(scope).Values;
                if (values.TryGetValue(key, out value!)) return true;
            }
            value = string.Empty;
            return false;
        }

        public void Set(SettingScope scope, string key, string value)
        {
            if (scope == SettingScope.RemoteDefault) throw new InvalidOperationException("Remote defaults are read-only.");
            var current = _store.Read(scope);
            var values = current.Values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            values[key] = value ?? throw new ArgumentNullException(nameof(value));
            _store.Replace(scope, new SettingsSnapshot(current.Schema, values));
        }

        public void Commit(SettingScope scope, IReadOnlyDictionary<string, string> changes)
        {
            if (scope == SettingScope.RemoteDefault) throw new InvalidOperationException("Remote defaults are read-only.");
            if (changes == null) throw new ArgumentNullException(nameof(changes));
            var current = _store.Read(scope);
            var values = current.Values.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            foreach (var change in changes)
            {
                if (string.IsNullOrWhiteSpace(change.Key)) throw new ArgumentException("Setting key is required.", nameof(changes));
                values[change.Key] = change.Value ?? throw new ArgumentException("Setting value is required.", nameof(changes));
            }
            _store.Replace(scope, new SettingsSnapshot(current.Schema, values));
        }
    }
}
