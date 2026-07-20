#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Weave.Contracts;

namespace Weave.GameData
{
    public sealed class DefinitionField
    {
        public DefinitionField(int wireKey, string value)
        {
            if (wireKey < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(wireKey));
            }

            WireKey = wireKey;
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public int WireKey { get; }

        public string Value { get; }
    }

    public sealed class StructuredDefinition : Definition
    {
        public StructuredDefinition(
            ContentId id,
            ContentId schemaId,
            IEnumerable<DefinitionField> fields)
            : base(id)
        {
            if (string.IsNullOrWhiteSpace(schemaId.Value))
            {
                throw new ArgumentException("Schema content identifier is required.", nameof(schemaId));
            }

            if (fields == null)
            {
                throw new ArgumentNullException(nameof(fields));
            }

            var sortedFields = new SortedDictionary<int, DefinitionField>();
            foreach (var field in fields)
            {
                if (field == null)
                {
                    throw new ArgumentException("Definition fields cannot contain null values.", nameof(fields));
                }

                if (sortedFields.ContainsKey(field.WireKey))
                {
                    throw new ArgumentException("Definition wire keys must be unique.", nameof(fields));
                }

                sortedFields.Add(field.WireKey, field);
            }

            SchemaId = schemaId;
            Fields = new ReadOnlyCollection<DefinitionField>(new List<DefinitionField>(sortedFields.Values));
        }

        public ContentId SchemaId { get; }

        public IReadOnlyList<DefinitionField> Fields { get; }
    }

    public sealed class GraphNode
    {
        public GraphNode(string id, IEnumerable<KeyValuePair<string, string>> values)
        {
            Id = string.IsNullOrWhiteSpace(id)
                ? throw new ArgumentException("Graph node identifier is required.", nameof(id))
                : id.Trim();
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            var sortedValues = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var value in values)
            {
                if (string.IsNullOrWhiteSpace(value.Key) || value.Value == null)
                {
                    throw new ArgumentException("Graph node values require names and values.", nameof(values));
                }

                sortedValues.Add(value.Key.Trim(), value.Value);
            }

            Values = new ReadOnlyDictionary<string, string>(sortedValues);
        }

        public string Id { get; }

        public IReadOnlyDictionary<string, string> Values { get; }
    }

    public sealed class GraphEdge
    {
        public GraphEdge(string sourceNodeId, string targetNodeId, string kind)
        {
            SourceNodeId = Require(sourceNodeId, nameof(sourceNodeId));
            TargetNodeId = Require(targetNodeId, nameof(targetNodeId));
            Kind = Require(kind, nameof(kind));
        }

        public string SourceNodeId { get; }

        public string TargetNodeId { get; }

        public string Kind { get; }

        private static string Require(string value, string parameter)
        {
            return string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Graph edge values are required.", parameter)
                : value.Trim();
        }
    }

    public sealed class GraphDefinition : Definition
    {
        public GraphDefinition(
            ContentId id,
            ContentId graphTypeId,
            IEnumerable<GraphNode> nodes,
            IEnumerable<GraphEdge> edges)
            : base(id)
        {
            if (string.IsNullOrWhiteSpace(graphTypeId.Value))
            {
                throw new ArgumentException("Graph type identifier is required.", nameof(graphTypeId));
            }

            if (nodes == null)
            {
                throw new ArgumentNullException(nameof(nodes));
            }

            if (edges == null)
            {
                throw new ArgumentNullException(nameof(edges));
            }

            var sortedNodes = new SortedDictionary<string, GraphNode>(StringComparer.Ordinal);
            foreach (var node in nodes)
            {
                if (node == null || !sortedNodes.TryAdd(node.Id, node))
                {
                    throw new ArgumentException("Graph nodes must be non-null and uniquely identified.", nameof(nodes));
                }
            }

            var sortedEdges = new List<GraphEdge>(edges);
            if (sortedEdges.Exists(edge => edge == null))
            {
                throw new ArgumentException("Graph edges cannot contain null values.", nameof(edges));
            }

            sortedEdges.Sort(CompareEdges);
            GraphTypeId = graphTypeId;
            Nodes = new ReadOnlyCollection<GraphNode>(new List<GraphNode>(sortedNodes.Values));
            Edges = new ReadOnlyCollection<GraphEdge>(sortedEdges);
        }

        public ContentId GraphTypeId { get; }

        public IReadOnlyList<GraphNode> Nodes { get; }

        public IReadOnlyList<GraphEdge> Edges { get; }

        private static int CompareEdges(GraphEdge left, GraphEdge right)
        {
            var comparison = string.CompareOrdinal(left.SourceNodeId, right.SourceNodeId);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = string.CompareOrdinal(left.TargetNodeId, right.TargetNodeId);
            return comparison != 0 ? comparison : string.CompareOrdinal(left.Kind, right.Kind);
        }
    }
}
