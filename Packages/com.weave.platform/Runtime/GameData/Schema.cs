#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Weave.Contracts;

namespace Weave.GameData
{
    public readonly struct GameDataSchemaVersion : IEquatable<GameDataSchemaVersion>, IComparable<GameDataSchemaVersion>
    {
        public GameDataSchemaVersion(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Game data schema version is required.", nameof(value))
                : value.Trim();
        }

        public string Value { get; }

        public bool IsSpecified => !string.IsNullOrWhiteSpace(Value);

        public int CompareTo(GameDataSchemaVersion other) => string.CompareOrdinal(Value, other.Value);

        public bool Equals(GameDataSchemaVersion other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is GameDataSchemaVersion other && Equals(other);

        public override int GetHashCode() => StableTextHash.Create(Value);

        public override string ToString() => Value ?? string.Empty;

        public static bool operator ==(GameDataSchemaVersion left, GameDataSchemaVersion right) => left.Equals(right);

        public static bool operator !=(GameDataSchemaVersion left, GameDataSchemaVersion right) => !left.Equals(right);
    }

    public enum SchemaValueKind
    {
        Boolean,
        Integer,
        Decimal,
        Text,
        ContentReference,
        AssetReference
    }

    public enum SchemaCompatibilityPolicy
    {
        Exact,
        Additive
    }

    public sealed class SchemaField
    {
        public SchemaField(
            string name,
            SchemaValueKind valueKind,
            bool isRequired,
            string? defaultValue = null,
            decimal? minimum = null,
            decimal? maximum = null,
            ContentId? referencedSchemaId = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Schema field name is required.", nameof(name));
            }

            if (minimum.HasValue && maximum.HasValue && maximum.Value < minimum.Value)
            {
                throw new ArgumentException("Schema field maximum cannot be less than its minimum.", nameof(maximum));
            }

            if (valueKind == SchemaValueKind.ContentReference && !referencedSchemaId.HasValue)
            {
                throw new ArgumentException("A content reference field requires a referenced schema.", nameof(referencedSchemaId));
            }

            if (valueKind != SchemaValueKind.ContentReference && referencedSchemaId.HasValue)
            {
                throw new ArgumentException("Only content reference fields can name a referenced schema.", nameof(referencedSchemaId));
            }

            Name = name.Trim();
            ValueKind = valueKind;
            IsRequired = isRequired;
            DefaultValue = defaultValue;
            Minimum = minimum;
            Maximum = maximum;
            ReferencedSchemaId = referencedSchemaId;
        }

        public string Name { get; }

        public SchemaValueKind ValueKind { get; }

        public bool IsRequired { get; }

        public string? DefaultValue { get; }

        public decimal? Minimum { get; }

        public decimal? Maximum { get; }

        public ContentId? ReferencedSchemaId { get; }
    }

    public sealed class Schema
    {
        public Schema(
            ContentId id,
            GameDataSchemaVersion version,
            SchemaCompatibilityPolicy compatibilityPolicy,
            IEnumerable<SchemaField> fields)
        {
            if (string.IsNullOrWhiteSpace(id.Value))
            {
                throw new ArgumentException("Schema content identifier is required.", nameof(id));
            }

            if (!version.IsSpecified)
            {
                throw new ArgumentException("Game data schema version is required.", nameof(version));
            }

            if (fields == null)
            {
                throw new ArgumentNullException(nameof(fields));
            }

            var sortedFields = new SortedDictionary<string, SchemaField>(StringComparer.Ordinal);
            foreach (var field in fields)
            {
                if (field == null)
                {
                    throw new ArgumentException("Schema fields cannot contain null values.", nameof(fields));
                }

                if (sortedFields.ContainsKey(field.Name))
                {
                    throw new ArgumentException($"Schema field '{field.Name}' is declared more than once.", nameof(fields));
                }

                sortedFields.Add(field.Name, field);
            }

            Id = id;
            Version = version;
            CompatibilityPolicy = compatibilityPolicy;
            Fields = new ReadOnlyCollection<SchemaField>(new List<SchemaField>(sortedFields.Values));
        }

        public ContentId Id { get; }

        public GameDataSchemaVersion Version { get; }

        public SchemaCompatibilityPolicy CompatibilityPolicy { get; }

        public IReadOnlyList<SchemaField> Fields { get; }
    }

    internal static class StableTextHash
    {
        public static int Create(string? value)
        {
            if (value == null)
            {
                return 0;
            }

            unchecked
            {
                var hash = 17;
                foreach (var character in value)
                {
                    hash = (hash * 31) + character;
                }

                return hash;
            }
        }
    }
}
