#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using Weave.Editor.Core;

namespace Weave.Editor.Csv
{
    public sealed class GraphContentSource : IContentGraphSource
    {
        private const string RecordHeader = "Record";
        private const string ContentIdHeader = "ContentId";
        private const string GraphTypeHeader = "GraphType";
        private const string NodeIdHeader = "NodeId";
        private const string TargetNodeIdHeader = "TargetNodeId";
        private const string EdgeKindHeader = "EdgeKind";
        private const string ValueKeyHeader = "ValueKey";
        private const string ValueHeader = "Value";
        private const string RequiresAcyclicHeader = "RequiresAcyclic";
        private readonly string _content;

        public GraphContentSource(string source, string content)
        {
            Source = string.IsNullOrWhiteSpace(source)
                ? throw new ArgumentException("Graph source name is required.", nameof(source))
                : source;
            content = content ?? throw new ArgumentNullException(nameof(content));
            _content = content.Length > 0 && content[0] == '\uFEFF'
                ? content.Substring(1)
                : content;
        }

        public string Source { get; }

        public static GraphContentSource FromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Graph path is required.", nameof(path));
            }

            try
            {
                using var reader = new StreamReader(path, new UTF8Encoding(false, true), false);
                return new GraphContentSource(path, reader.ReadToEnd());
            }
            catch (Exception exception) when (
                exception is IOException
                || exception is UnauthorizedAccessException
                || exception is DecoderFallbackException)
            {
                throw new ContentSourceReadException(path, "Graph source is not readable UTF-8 text.", exception);
            }
        }

        public IReadOnlyList<ContentGraphDocument> ReadGraphs()
        {
            try
            {
                var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
                {
                    Delimiter = "|",
                    BadDataFound = context => throw new CsvHelperException(context.Context, "Graph source contains malformed data."),
                    DetectColumnCountChanges = true,
                    HasHeaderRecord = true,
                    IgnoreBlankLines = true,
                    MissingFieldFound = null,
                    PrepareHeaderForMatch = context => context.Header.Trim(),
                    TrimOptions = TrimOptions.Trim
                };
                using var textReader = new StringReader(_content);
                using var csv = new CsvReader(textReader, configuration);
                if (!csv.Read() || !csv.ReadHeader())
                {
                    throw new ContentSourceReadException(Source, "Graph source requires a header row.");
                }

                ValidateHeaders(csv.HeaderRecord ?? Array.Empty<string>());
                var drafts = new Dictionary<string, GraphDraft>(StringComparer.Ordinal);
                while (csv.Read())
                {
                    var record = Required(csv, RecordHeader).ToLowerInvariant();
                    var contentId = Required(csv, ContentIdHeader).ToLowerInvariant();
                    var graphType = Required(csv, GraphTypeHeader).ToLowerInvariant();
                    ValidateRecordFields(csv, record);
                    var key = contentId + "\u001f" + graphType;
                    if (!drafts.TryGetValue(key, out var draft))
                    {
                        draft = new GraphDraft(contentId, graphType, Source);
                        drafts.Add(key, draft);
                    }

                    switch (record)
                    {
                        case "graph":
                            draft.SetAcyclic(RequiredBoolean(csv, RequiresAcyclicHeader));
                            break;
                        case "node":
                            draft.AddNode(Required(csv, NodeIdHeader),
                                Optional(csv, ValueKeyHeader), Optional(csv, ValueHeader));
                            break;
                        case "edge":
                            draft.AddEdge(
                                Required(csv, NodeIdHeader),
                                Required(csv, TargetNodeIdHeader),
                                Required(csv, EdgeKindHeader));
                            break;
                        default:
                            throw new ContentSourceReadException(Source,
                                $"Graph record '{record}' is not supported.");
                    }
                }

                return drafts.Values
                    .OrderBy(item => item.ContentId, StringComparer.Ordinal)
                    .ThenBy(item => item.GraphTypeId, StringComparer.Ordinal)
                    .Select(item => item.ToDocument())
                    .ToArray();
            }
            catch (ContentSourceReadException)
            {
                throw;
            }
            catch (Exception exception) when (
                exception is CsvHelperException
                || exception is InvalidOperationException
                || exception is ArgumentException)
            {
                throw new ContentSourceReadException(Source, "Graph syntax or record values are invalid.", exception);
            }
        }

        private void ValidateHeaders(IReadOnlyCollection<string> headers)
        {
            var required = new[]
            {
                RecordHeader, ContentIdHeader, GraphTypeHeader, NodeIdHeader,
                TargetNodeIdHeader, EdgeKindHeader, ValueKeyHeader, ValueHeader,
                RequiresAcyclicHeader
            };
            if (required.Any(header => !headers.Contains(header, StringComparer.Ordinal))
                || headers.Any(header => !required.Contains(header, StringComparer.Ordinal)))
            {
                throw new ContentSourceReadException(Source,
                    "Graph headers do not match the dedicated graph format.");
            }

            var duplicate = headers.GroupBy(header => header, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);
            if (duplicate != null)
            {
                throw new ContentSourceReadException(Source,
                    $"Graph header '{duplicate.Key}' is duplicated.");
            }
        }

        private static string Required(CsvReader csv, string header)
        {
            var value = csv.GetField(header);
            return string.IsNullOrWhiteSpace(value)
                ? throw new ContentSourceReadException(csv.Context.Parser.RawRecord ?? "graph-source",
                    $"Graph field '{header}' is required.")
                : value.Trim();
        }

        private static string Optional(CsvReader csv, string header) =>
            (csv.GetField(header) ?? string.Empty).Trim();

        private static bool RequiredBoolean(CsvReader csv, string header)
        {
            var value = Required(csv, header);
            return bool.TryParse(value, out var parsed)
                ? parsed
                : throw new ContentSourceReadException(csv.Context.Parser.RawRecord ?? "graph-source",
                    $"Graph field '{header}' must be true or false.");
        }

        private static void ValidateRecordFields(CsvReader csv, string record)
        {
            var disallowed = record switch
            {
                "graph" => new[] { NodeIdHeader, TargetNodeIdHeader, EdgeKindHeader, ValueKeyHeader, ValueHeader },
                "node" => new[] { TargetNodeIdHeader, EdgeKindHeader, RequiresAcyclicHeader },
                "edge" => new[] { RequiresAcyclicHeader, ValueKeyHeader, ValueHeader },
                _ => Array.Empty<string>()
            };

            foreach (var header in disallowed)
            {
                if (!string.IsNullOrWhiteSpace(csv.GetField(header)))
                {
                    throw new ContentSourceReadException(csv.Context.Parser.RawRecord ?? "graph-source",
                        $"Graph field '{header}' is not valid for record '{record}'.");
                }
            }
        }

        private sealed class GraphDraft
        {
            private readonly Dictionary<string, Dictionary<string, string>> _nodes =
                new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            private readonly HashSet<string> _declaredNodes = new HashSet<string>(StringComparer.Ordinal);
            private readonly List<ContentGraphEdge> _edges = new List<ContentGraphEdge>();
            private bool _requiresAcyclic;
            private bool _hasGraphRecord;

            public GraphDraft(string contentId, string graphTypeId, string source)
            {
                ContentId = contentId;
                GraphTypeId = graphTypeId;
                Source = source;
            }

            public string ContentId { get; }

            public string GraphTypeId { get; }

            public string Source { get; }

            public void SetAcyclic(bool value)
            {
                if (_hasGraphRecord)
                {
                    throw new ContentSourceReadException(Source,
                        "Graph metadata is declared more than once.");
                }

                _requiresAcyclic = value;
                _hasGraphRecord = true;
            }

            public void AddNode(string id, string valueKey, string value)
            {
                _declaredNodes.Add(id);
                if (string.IsNullOrWhiteSpace(valueKey))
                {
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        throw new ContentSourceReadException(Source,
                            "Graph node values require a ValueKey.");
                    }

                    return;
                }

                if (!_nodes.TryGetValue(id, out var values))
                {
                    values = new Dictionary<string, string>(StringComparer.Ordinal);
                    _nodes.Add(id, values);
                }

                if (!values.TryAdd(valueKey, value))
                {
                    throw new ContentSourceReadException(Source,
                        $"Graph node value '{valueKey}' is duplicated.");
                }
            }

            public void AddEdge(string sourceNodeId, string targetNodeId, string kind) =>
                _edges.Add(new ContentGraphEdge(sourceNodeId, targetNodeId, kind));

            public ContentGraphDocument ToDocument()
            {
                if (!_hasGraphRecord)
                {
                    throw new ContentSourceReadException(Source,
                        $"Graph '{ContentId}' is missing its graph record.");
                }

                var nodes = _declaredNodes.Select(id => new ContentGraphNode(
                    id,
                    _nodes.TryGetValue(id, out var values)
                        ? values
                        : new Dictionary<string, string>(StringComparer.Ordinal)));
                return new ContentGraphDocument(
                    Source,
                    ContentId,
                    GraphTypeId,
                    nodes,
                    _edges,
                    _requiresAcyclic);
            }
        }
    }
}
