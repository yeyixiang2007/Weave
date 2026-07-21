#nullable enable

using System;
using System.Buffers;
using System.Collections.Generic;
using MessagePack;
using Weave.Contracts;
using Weave.GameData;
using Weave.Kernel;

namespace Weave.Serialization
{
    public sealed class GameDataBinaryCodec : IDefinitionLoader
    {
        private const int MaximumPayloadBytes = 64 * 1024 * 1024;
        private const int MaximumCollectionItems = 1_000_000;
        private const int MaximumMapFields = 64;
        private const string Format = "weave.gamedata.messagepack";
        private const string StructuredKind = "structured";
        private const string GraphKind = "graph";

        public byte[] Encode(DefinitionBundle bundle)
        {
            if (bundle == null)
            {
                throw new ArgumentNullException(nameof(bundle));
            }

            var buffer = new ArrayBufferWriter<byte>();
            var writer = new MessagePackWriter(buffer);
            writer.WriteMapHeader(4);
            writer.Write(0);
            writer.Write(Format);
            writer.Write(1);
            writer.Write(bundle.GameDataVersion.Value);
            writer.Write(2);
            writer.Write(bundle.SchemaVersion.Value);
            writer.Write(3);
            writer.WriteArrayHeader(bundle.Definitions.Count);
            foreach (var definition in bundle.Definitions)
            {
                WriteDefinition(ref writer, definition);
            }

            writer.Flush();
            return buffer.WrittenSpan.ToArray();
        }

        public Result<DefinitionBundle> Load(ReadOnlyMemory<byte> payload)
        {
            if (payload.Length > MaximumPayloadBytes)
            {
                return Result<DefinitionBundle>.Failure(GameDataErrors.BinaryInvalid(
                    "Game data binary exceeds the supported size."));
            }

            try
            {
                var reader = new MessagePackReader(payload);
                var fields = ReadMapCount(ref reader);
                string? format = null;
                string? dataVersion = null;
                string? schemaVersion = null;
                List<Definition>? definitions = null;
                for (var field = 0; field < fields; field++)
                {
                    switch (reader.ReadInt32())
                    {
                        case 0:
                            format = reader.ReadString();
                            break;
                        case 1:
                            dataVersion = reader.ReadString();
                            break;
                        case 2:
                            schemaVersion = reader.ReadString();
                            break;
                        case 3:
                            definitions = ReadDefinitions(ref reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                if (!reader.End
                    || !string.Equals(format, Format, StringComparison.Ordinal)
                    || string.IsNullOrWhiteSpace(dataVersion)
                    || string.IsNullOrWhiteSpace(schemaVersion)
                    || definitions == null)
                {
                    return Result<DefinitionBundle>.Failure(GameDataErrors.BinaryInvalid(
                        "Game data binary is missing required metadata."));
                }

                return Result<DefinitionBundle>.Success(new DefinitionBundle(
                    new GameDataVersion(dataVersion),
                    new GameDataSchemaVersion(schemaVersion),
                    definitions));
            }
            catch (Exception exception) when (
                exception is MessagePackSerializationException
                || exception is System.IO.EndOfStreamException
                || exception is ArgumentException
                || exception is InvalidOperationException
                || exception is OverflowException)
            {
                return Result<DefinitionBundle>.Failure(GameDataErrors.BinaryInvalid(
                    "Game data binary is malformed or incompatible."));
            }
        }

        private static void WriteDefinition(ref MessagePackWriter writer, Definition definition)
        {
            switch (definition)
            {
                case StructuredDefinition structured:
                    WriteStructured(ref writer, structured);
                    break;
                case GraphDefinition graph:
                    WriteGraph(ref writer, graph);
                    break;
                default:
                    throw new ArgumentException(
                        $"Definition type '{definition.GetType().FullName}' has no explicit binary codec.",
                        nameof(definition));
            }
        }

        private static void WriteStructured(ref MessagePackWriter writer, StructuredDefinition definition)
        {
            writer.WriteMapHeader(4);
            writer.Write(0);
            writer.Write(StructuredKind);
            writer.Write(1);
            writer.Write(definition.Id.Value);
            writer.Write(2);
            writer.Write(definition.SchemaId.Value);
            writer.Write(3);
            writer.WriteArrayHeader(definition.Fields.Count);
            foreach (var field in definition.Fields)
            {
                writer.WriteArrayHeader(2);
                writer.Write(field.WireKey);
                writer.Write(field.Value);
            }
        }

        private static void WriteGraph(ref MessagePackWriter writer, GraphDefinition definition)
        {
            writer.WriteMapHeader(5);
            writer.Write(0);
            writer.Write(GraphKind);
            writer.Write(1);
            writer.Write(definition.Id.Value);
            writer.Write(2);
            writer.Write(definition.GraphTypeId.Value);
            writer.Write(4);
            writer.WriteArrayHeader(definition.Nodes.Count);
            foreach (var node in definition.Nodes)
            {
                writer.WriteMapHeader(2);
                writer.Write(0);
                writer.Write(node.Id);
                writer.Write(1);
                writer.WriteMapHeader(node.Values.Count);
                foreach (var value in node.Values)
                {
                    writer.Write(value.Key);
                    writer.Write(value.Value);
                }
            }

            writer.Write(5);
            writer.WriteArrayHeader(definition.Edges.Count);
            foreach (var edge in definition.Edges)
            {
                writer.WriteArrayHeader(3);
                writer.Write(edge.SourceNodeId);
                writer.Write(edge.TargetNodeId);
                writer.Write(edge.Kind);
            }
        }

        private static List<Definition> ReadDefinitions(ref MessagePackReader reader)
        {
            var count = ReadCollectionCount(ref reader);
            var definitions = new List<Definition>(count);
            for (var index = 0; index < count; index++)
            {
                definitions.Add(ReadDefinition(ref reader));
            }

            return definitions;
        }

        private static Definition ReadDefinition(ref MessagePackReader reader)
        {
            var fields = ReadMapCount(ref reader);
            string? kind = null;
            string? id = null;
            string? typeId = null;
            List<DefinitionField>? structuredFields = null;
            List<GraphNode>? nodes = null;
            List<GraphEdge>? edges = null;
            for (var field = 0; field < fields; field++)
            {
                switch (reader.ReadInt32())
                {
                    case 0:
                        kind = reader.ReadString();
                        break;
                    case 1:
                        id = reader.ReadString();
                        break;
                    case 2:
                        typeId = reader.ReadString();
                        break;
                    case 3:
                        structuredFields = ReadFields(ref reader);
                        break;
                    case 4:
                        nodes = ReadNodes(ref reader);
                        break;
                    case 5:
                        edges = ReadEdges(ref reader);
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(typeId))
            {
                throw new MessagePackSerializationException("Definition metadata is incomplete.");
            }

            if (string.Equals(kind, StructuredKind, StringComparison.Ordinal) && structuredFields != null)
            {
                return new StructuredDefinition(
                    new ContentId(id),
                    new ContentId(typeId),
                    structuredFields);
            }

            if (string.Equals(kind, GraphKind, StringComparison.Ordinal) && nodes != null && edges != null)
            {
                return new GraphDefinition(new ContentId(id), new ContentId(typeId), nodes, edges);
            }

            throw new MessagePackSerializationException("Definition kind is unsupported or incomplete.");
        }

        private static List<DefinitionField> ReadFields(ref MessagePackReader reader)
        {
            var count = ReadCollectionCount(ref reader);
            var fields = new List<DefinitionField>(count);
            for (var index = 0; index < count; index++)
            {
                if (reader.ReadArrayHeader() != 2)
                {
                    throw new MessagePackSerializationException("Definition field is malformed.");
                }

                fields.Add(new DefinitionField(reader.ReadInt32(), RequireString(ref reader)));
            }

            return fields;
        }

        private static List<GraphNode> ReadNodes(ref MessagePackReader reader)
        {
            var count = ReadCollectionCount(ref reader);
            var nodes = new List<GraphNode>(count);
            for (var index = 0; index < count; index++)
            {
                var fields = ReadMapCount(ref reader);
                string? id = null;
                List<KeyValuePair<string, string>>? values = null;
                for (var field = 0; field < fields; field++)
                {
                    switch (reader.ReadInt32())
                    {
                        case 0:
                            id = reader.ReadString();
                            break;
                        case 1:
                            values = ReadNodeValues(ref reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                if (string.IsNullOrWhiteSpace(id) || values == null)
                {
                    throw new MessagePackSerializationException("Graph node is incomplete.");
                }

                nodes.Add(new GraphNode(id, values));
            }

            return nodes;
        }

        private static List<KeyValuePair<string, string>> ReadNodeValues(ref MessagePackReader reader)
        {
            var count = ReadCollectionMapCount(ref reader);
            var values = new List<KeyValuePair<string, string>>(count);
            for (var index = 0; index < count; index++)
            {
                values.Add(new KeyValuePair<string, string>(RequireString(ref reader), RequireString(ref reader)));
            }

            return values;
        }

        private static List<GraphEdge> ReadEdges(ref MessagePackReader reader)
        {
            var count = ReadCollectionCount(ref reader);
            var edges = new List<GraphEdge>(count);
            for (var index = 0; index < count; index++)
            {
                if (reader.ReadArrayHeader() != 3)
                {
                    throw new MessagePackSerializationException("Graph edge is malformed.");
                }

                edges.Add(new GraphEdge(
                    RequireString(ref reader),
                    RequireString(ref reader),
                    RequireString(ref reader)));
            }

            return edges;
        }

        private static string RequireString(ref MessagePackReader reader)
        {
            var value = reader.ReadString();
            return string.IsNullOrWhiteSpace(value)
                ? throw new MessagePackSerializationException("A required string is missing.")
                : value;
        }

        private static int ReadCollectionCount(ref MessagePackReader reader)
        {
            var count = reader.ReadArrayHeader();
            return count <= MaximumCollectionItems
                ? count
                : throw new MessagePackSerializationException("Game data collection exceeds the supported size.");
        }

        private static int ReadMapCount(ref MessagePackReader reader)
        {
            var count = reader.ReadMapHeader();
            return count <= MaximumMapFields
                ? count
                : throw new MessagePackSerializationException("Game data object has too many fields.");
        }

        private static int ReadCollectionMapCount(ref MessagePackReader reader)
        {
            var count = reader.ReadMapHeader();
            return count <= MaximumCollectionItems
                ? count
                : throw new MessagePackSerializationException("Game data collection exceeds the supported size.");
        }
    }

    public static class GameDataSerializationPolicy
    {
        public static bool AllowsTypelessSerialization => false;

        public static bool UsesExplicitCodecs => true;
    }
}
