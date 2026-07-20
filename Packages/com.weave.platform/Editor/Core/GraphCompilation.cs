#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Weave.Editor.Core
{
    public sealed class ContentGraphNode
    {
        public ContentGraphNode(string id, IReadOnlyDictionary<string, string> values)
        {
            Id = Require(id, nameof(id));
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            var sortedValues = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var value in values)
            {
                sortedValues.Add(value.Key, value.Value);
            }

            Values = new ReadOnlyDictionary<string, string>(sortedValues);
        }

        public string Id { get; }

        public IReadOnlyDictionary<string, string> Values { get; }

        private static string Require(string value, string parameter) =>
            string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Graph node identifier is required.", parameter)
                : value.Trim();
    }

    public sealed class ContentGraphEdge
    {
        public ContentGraphEdge(string sourceNodeId, string targetNodeId, string kind)
        {
            SourceNodeId = Require(sourceNodeId, nameof(sourceNodeId));
            TargetNodeId = Require(targetNodeId, nameof(targetNodeId));
            Kind = Require(kind, nameof(kind));
        }

        public string SourceNodeId { get; }

        public string TargetNodeId { get; }

        public string Kind { get; }

        private static string Require(string value, string parameter) =>
            string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Graph edge value is required.", parameter)
                : value.Trim();
    }

    public sealed class ContentGraphDocument
    {
        public ContentGraphDocument(
            string source,
            string contentId,
            string graphTypeId,
            IEnumerable<ContentGraphNode> nodes,
            IEnumerable<ContentGraphEdge> edges,
            bool requiresAcyclicGraph)
        {
            Source = Require(source, nameof(source));
            ContentId = Require(contentId, nameof(contentId)).ToLowerInvariant();
            GraphTypeId = Require(graphTypeId, nameof(graphTypeId)).ToLowerInvariant();
            Nodes = new ReadOnlyCollection<ContentGraphNode>(
                (nodes ?? throw new ArgumentNullException(nameof(nodes))).ToList());
            Edges = new ReadOnlyCollection<ContentGraphEdge>(
                (edges ?? throw new ArgumentNullException(nameof(edges))).ToList());
            RequiresAcyclicGraph = requiresAcyclicGraph;
        }

        public string Source { get; }

        public string ContentId { get; }

        public string GraphTypeId { get; }

        public IReadOnlyList<ContentGraphNode> Nodes { get; }

        public IReadOnlyList<ContentGraphEdge> Edges { get; }

        public bool RequiresAcyclicGraph { get; }

        private static string Require(string value, string parameter) =>
            string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Graph document value is required.", parameter)
                : value.Trim();
    }

    public sealed class CompiledGraphRecord
    {
        public CompiledGraphRecord(
            string contentId,
            string graphTypeId,
            IEnumerable<ContentGraphNode> nodes,
            IEnumerable<ContentGraphEdge> edges)
        {
            ContentId = contentId;
            GraphTypeId = graphTypeId;
            Nodes = new ReadOnlyCollection<ContentGraphNode>(nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToList());
            Edges = new ReadOnlyCollection<ContentGraphEdge>(edges
                .OrderBy(edge => edge.SourceNodeId, StringComparer.Ordinal)
                .ThenBy(edge => edge.TargetNodeId, StringComparer.Ordinal)
                .ThenBy(edge => edge.Kind, StringComparer.Ordinal)
                .ToList());
        }

        public string ContentId { get; }

        public string GraphTypeId { get; }

        public IReadOnlyList<ContentGraphNode> Nodes { get; }

        public IReadOnlyList<ContentGraphEdge> Edges { get; }
    }

    public sealed class GraphCompilationResult
    {
        public GraphCompilationResult(
            IEnumerable<CompiledGraphRecord> graphs,
            IEnumerable<ContentDiagnostic> diagnostics)
        {
            Graphs = new ReadOnlyCollection<CompiledGraphRecord>(graphs.ToList());
            Diagnostics = new ReadOnlyCollection<ContentDiagnostic>(diagnostics.ToList());
        }

        public bool Succeeded => Diagnostics.All(item => item.Severity != ContentDiagnosticSeverity.Error);

        public IReadOnlyList<CompiledGraphRecord> Graphs { get; }

        public IReadOnlyList<ContentDiagnostic> Diagnostics { get; }
    }

    public sealed class ContentGraphCompiler
    {
        public GraphCompilationResult Compile(IEnumerable<ContentGraphDocument> documents)
        {
            if (documents == null)
            {
                throw new ArgumentNullException(nameof(documents));
            }

            var diagnostics = new List<ContentDiagnostic>();
            var compiled = new List<CompiledGraphRecord>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var document in documents.OrderBy(item => item.ContentId, StringComparer.Ordinal))
            {
                if (!ids.Add(document.ContentId))
                {
                    Add(diagnostics, document, "$contentId", "content.graph.id_duplicate",
                        "Graph content identifier is declared more than once.",
                        "Use a unique stable content identifier for each graph.");
                    continue;
                }

                var nodes = new Dictionary<string, ContentGraphNode>(StringComparer.Ordinal);
                foreach (var node in document.Nodes)
                {
                    if (!nodes.TryAdd(node.Id, node))
                    {
                        Add(diagnostics, document, node.Id, "content.graph.node_duplicate",
                            "Graph node identifier is declared more than once.",
                            "Use a unique node identifier within the graph.");
                    }
                }

                foreach (var edge in document.Edges)
                {
                    if (!nodes.ContainsKey(edge.SourceNodeId) || !nodes.ContainsKey(edge.TargetNodeId))
                    {
                        Add(diagnostics, document, edge.SourceNodeId, "content.graph.edge_unresolved",
                            "Graph edge references a missing node.",
                            "Create the referenced node or correct the edge endpoint.");
                    }
                }

                if (document.RequiresAcyclicGraph)
                {
                    ValidateAcyclic(document, nodes, diagnostics);
                }

                compiled.Add(new CompiledGraphRecord(
                    document.ContentId,
                    document.GraphTypeId,
                    document.Nodes,
                    document.Edges));
            }

            diagnostics.Sort(CompareDiagnostics);
            if (diagnostics.Count != 0)
            {
                return new GraphCompilationResult(Array.Empty<CompiledGraphRecord>(), diagnostics);
            }

            return new GraphCompilationResult(compiled, diagnostics);
        }

        private static void ValidateAcyclic(
            ContentGraphDocument document,
            IReadOnlyDictionary<string, ContentGraphNode> nodes,
            ICollection<ContentDiagnostic> diagnostics)
        {
            var adjacency = nodes.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
            foreach (var edge in document.Edges)
            {
                if (adjacency.TryGetValue(edge.SourceNodeId, out var targets) && nodes.ContainsKey(edge.TargetNodeId))
                {
                    targets.Add(edge.TargetNodeId);
                }
            }

            var states = new Dictionary<string, GraphVisitState>(StringComparer.Ordinal);
            foreach (var node in nodes.Keys.OrderBy(id => id, StringComparer.Ordinal))
            {
                if (Visit(node, adjacency, states))
                {
                    Add(diagnostics, document, node, "content.graph.cycle",
                        "Graph contains a prohibited cycle.",
                        "Remove or redirect an edge so the graph is acyclic.");
                    return;
                }
            }
        }

        private static bool Visit(
            string node,
            IReadOnlyDictionary<string, List<string>> adjacency,
            IDictionary<string, GraphVisitState> states)
        {
            if (states.TryGetValue(node, out var state))
            {
                return state == GraphVisitState.Active;
            }

            states[node] = GraphVisitState.Active;
            foreach (var target in adjacency[node].OrderBy(id => id, StringComparer.Ordinal))
            {
                if (Visit(target, adjacency, states))
                {
                    return true;
                }
            }

            states[node] = GraphVisitState.Complete;
            return false;
        }

        private static void Add(
            ICollection<ContentDiagnostic> diagnostics,
            ContentGraphDocument document,
            string field,
            string code,
            string message,
            string recommendation)
        {
            diagnostics.Add(new ContentDiagnostic(
                code,
                ContentDiagnosticSeverity.Error,
                document.ContentId,
                field,
                document.Source,
                message,
                recommendation));
        }

        private static int CompareDiagnostics(ContentDiagnostic left, ContentDiagnostic right)
        {
            var comparison = string.CompareOrdinal(left.ContentId, right.ContentId);
            if (comparison != 0)
            {
                return comparison;
            }

            comparison = string.CompareOrdinal(left.FieldPath, right.FieldPath);
            return comparison != 0 ? comparison : string.CompareOrdinal(left.Code, right.Code);
        }

        private enum GraphVisitState
        {
            Active,
            Complete
        }
    }
}
