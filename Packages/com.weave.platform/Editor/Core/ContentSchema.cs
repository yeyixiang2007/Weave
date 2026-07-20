#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Weave.Editor.Core
{
    public enum ContentFieldKind
    {
        Text,
        Integer,
        Decimal,
        Probability,
        Reference
    }

    public sealed class ContentFieldSchema
    {
        public ContentFieldSchema(
            string name,
            int wireKey,
            ContentFieldKind kind,
            bool required = false,
            decimal? minimum = null,
            decimal? maximum = null,
            string? referencedSchema = null,
            bool participatesInAcyclicGraph = false)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Field name is required.", nameof(name))
                : name.Trim();
            WireKey = wireKey >= 0
                ? wireKey
                : throw new ArgumentOutOfRangeException(nameof(wireKey));
            Kind = kind;
            Required = required;
            Minimum = minimum;
            Maximum = maximum;
            ReferencedSchema = string.IsNullOrWhiteSpace(referencedSchema) ? null : referencedSchema!.Trim();
            ParticipatesInAcyclicGraph = participatesInAcyclicGraph;

            if (minimum.HasValue && maximum.HasValue && minimum.Value > maximum.Value)
            {
                throw new ArgumentException("Minimum cannot exceed maximum.", nameof(minimum));
            }

            if ((ReferencedSchema != null || participatesInAcyclicGraph) && kind != ContentFieldKind.Reference)
            {
                throw new ArgumentException("Reference constraints require a reference field.", nameof(kind));
            }
        }

        public string Name { get; }

        public int WireKey { get; }

        public ContentFieldKind Kind { get; }

        public bool Required { get; }

        public decimal? Minimum { get; }

        public decimal? Maximum { get; }

        public string? ReferencedSchema { get; }

        public bool ParticipatesInAcyclicGraph { get; }
    }

    public sealed class ContentTypeSchema
    {
        public ContentTypeSchema(string name, IEnumerable<ContentFieldSchema> fields)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Schema name is required.", nameof(name))
                : name.Trim();
            if (fields == null)
            {
                throw new ArgumentNullException(nameof(fields));
            }

            Fields = new ReadOnlyCollection<ContentFieldSchema>(fields.OrderBy(field => field.WireKey).ToList());
        }

        public string Name { get; }

        public IReadOnlyList<ContentFieldSchema> Fields { get; }
    }

    public sealed class ContentSchemaContract
    {
        public ContentSchemaContract(string toolchainVersion, IEnumerable<ContentTypeSchema> types)
        {
            ToolchainVersion = string.IsNullOrWhiteSpace(toolchainVersion)
                ? throw new ArgumentException("Toolchain version is required.", nameof(toolchainVersion))
                : toolchainVersion.Trim();
            if (types == null)
            {
                throw new ArgumentNullException(nameof(types));
            }

            Types = new ReadOnlyCollection<ContentTypeSchema>(
                types.OrderBy(type => type.Name, StringComparer.Ordinal).ToList());
        }

        public string ToolchainVersion { get; }

        public IReadOnlyList<ContentTypeSchema> Types { get; }
    }
}
