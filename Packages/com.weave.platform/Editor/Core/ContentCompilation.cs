#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace Weave.Editor.Core
{
    public sealed class ContentCompilationRequest
    {
        public ContentCompilationRequest(
            ContentSchemaContract schema,
            IEnumerable<IContentRowSource> sources,
            ContentSchemaContract? previousSchema = null)
        {
            Schema = schema ?? throw new ArgumentNullException(nameof(schema));
            Sources = sources == null
                ? throw new ArgumentNullException(nameof(sources))
                : new ReadOnlyCollection<IContentRowSource>(sources.ToList());
            PreviousSchema = previousSchema;
        }

        public ContentSchemaContract Schema { get; }

        public IReadOnlyList<IContentRowSource> Sources { get; }

        public ContentSchemaContract? PreviousSchema { get; }
    }

    public sealed class CompiledContentRecord
    {
        public CompiledContentRecord(
            string contentId,
            string schema,
            IReadOnlyDictionary<int, string> fields)
        {
            ContentId = contentId;
            Schema = schema;
            var sortedFields = new SortedDictionary<int, string>();
            foreach (var field in fields)
            {
                sortedFields.Add(field.Key, field.Value);
            }

            Fields = new ReadOnlyDictionary<int, string>(sortedFields);
        }

        public string ContentId { get; }

        public string Schema { get; }

        public IReadOnlyDictionary<int, string> Fields { get; }
    }

    public sealed class ContentDependency
    {
        public ContentDependency(string sourceId, string field, string targetId)
        {
            SourceId = sourceId;
            Field = field;
            TargetId = targetId;
        }

        public string SourceId { get; }

        public string Field { get; }

        public string TargetId { get; }
    }

    public sealed class ContentCompilationResult
    {
        public ContentCompilationResult(
            IEnumerable<CompiledContentRecord> records,
            IEnumerable<ContentDependency> dependencies,
            IEnumerable<ContentDiagnostic> diagnostics)
        {
            Records = new ReadOnlyCollection<CompiledContentRecord>(records.ToList());
            Dependencies = new ReadOnlyCollection<ContentDependency>(dependencies.ToList());
            Diagnostics = new ReadOnlyCollection<ContentDiagnostic>(diagnostics.ToList());
        }

        public bool Succeeded => Diagnostics.All(diagnostic => diagnostic.Severity != ContentDiagnosticSeverity.Error);

        public IReadOnlyList<CompiledContentRecord> Records { get; }

        public IReadOnlyList<ContentDependency> Dependencies { get; }

        public IReadOnlyList<ContentDiagnostic> Diagnostics { get; }
    }

    public sealed class ContentCompiler
    {
        private const string SchemaSource = "schema-contract";
        private const string SchemaContentId = "schema";

        public ContentCompilationResult Compile(ContentCompilationRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var diagnostics = new List<ContentDiagnostic>();
            var schemas = BuildSchemaIndex(request.Schema, diagnostics);
            ValidateCompatibility(request.Schema, request.PreviousSchema, diagnostics);
            var rows = ReadRows(request.Sources, diagnostics);
            var indexedRows = BuildRowIndex(rows, diagnostics);
            var records = new List<CompiledContentRecord>();
            var dependencies = new List<ContentDependency>();

            foreach (var row in rows.OrderBy(item => NormalizeId(item.ContentId), StringComparer.Ordinal))
            {
                if (!schemas.TryGetValue(row.Schema, out var schema))
                {
                    Add(diagnostics, "content.schema.unknown", row, "$schema",
                        $"Schema '{row.Schema}' is not registered.", "Register the schema or correct the schema name.");
                    continue;
                }

                var fields = ValidateRow(row, schema, indexedRows, dependencies, diagnostics);
                records.Add(new CompiledContentRecord(NormalizeId(row.ContentId), schema.Name, fields));
            }

            ValidateCycles(rows, schemas, diagnostics);
            diagnostics.Sort(CompareDiagnostics);

            if (diagnostics.Any(diagnostic => diagnostic.Severity == ContentDiagnosticSeverity.Error))
            {
                return new ContentCompilationResult(
                    Array.Empty<CompiledContentRecord>(),
                    Array.Empty<ContentDependency>(),
                    diagnostics);
            }

            records.Sort((left, right) => string.CompareOrdinal(left.ContentId, right.ContentId));
            dependencies.Sort(CompareDependencies);
            return new ContentCompilationResult(records, dependencies, diagnostics);
        }

        private static Dictionary<string, ContentTypeSchema> BuildSchemaIndex(
            ContentSchemaContract contract,
            ICollection<ContentDiagnostic> diagnostics)
        {
            var schemas = new Dictionary<string, ContentTypeSchema>(StringComparer.Ordinal);
            foreach (var schema in contract.Types)
            {
                if (!schemas.TryAdd(schema.Name, schema))
                {
                    AddSchema(diagnostics, "content.schema.duplicate", schema.Name,
                        $"Schema '{schema.Name}' is registered more than once.",
                        "Keep a single schema contract for this name.");
                }

                foreach (var duplicateName in schema.Fields.GroupBy(field => field.Name, StringComparer.Ordinal)
                             .Where(group => group.Count() > 1))
                {
                    AddSchema(diagnostics, "content.schema.field_duplicate", $"{schema.Name}.{duplicateName.Key}",
                        $"Field '{duplicateName.Key}' is declared more than once.",
                        "Keep a single declaration for this field.");
                }

                foreach (var duplicateKey in schema.Fields.GroupBy(field => field.WireKey).Where(group => group.Count() > 1))
                {
                    AddSchema(diagnostics, "content.schema.wire_key_duplicate", schema.Name,
                        $"Wire key '{duplicateKey.Key.ToString(CultureInfo.InvariantCulture)}' is reused.",
                        "Assign a permanent unique wire key to every field.");
                }

                foreach (var field in schema.Fields)
                {
                    if (!Enum.IsDefined(typeof(ContentFieldKind), field.Kind))
                    {
                        AddSchema(diagnostics, "content.schema.field_kind_invalid", $"{schema.Name}.{field.Name}",
                            "The field kind is not defined by the content protocol.",
                            "Use a supported field kind or update the explicit protocol.");
                    }
                }
            }

            return schemas;
        }

        private static void ValidateCompatibility(
            ContentSchemaContract current,
            ContentSchemaContract? previous,
            ICollection<ContentDiagnostic> diagnostics)
        {
            if (previous == null)
            {
                return;
            }

            var currentTypes = current.Types
                .GroupBy(type => type.Name, StringComparer.Ordinal)
                .Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
            foreach (var oldType in previous.Types)
            {
                if (!currentTypes.TryGetValue(oldType.Name, out var currentType))
                {
                    continue;
                }

                var currentByKey = currentType.Fields
                    .GroupBy(field => field.WireKey)
                    .Where(group => group.Count() == 1)
                    .ToDictionary(group => group.Key, group => group.Single());
                var currentByName = currentType.Fields
                    .GroupBy(field => field.Name, StringComparer.Ordinal)
                    .Where(group => group.Count() == 1)
                    .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
                foreach (var oldField in oldType.Fields)
                {
                    if (currentByKey.TryGetValue(oldField.WireKey, out var currentField)
                        && !string.Equals(oldField.Name, currentField.Name, StringComparison.Ordinal))
                    {
                        AddSchema(diagnostics, "content.schema.wire_key_reused", currentType.Name,
                            $"Wire key '{oldField.WireKey.ToString(CultureInfo.InvariantCulture)}' changed from '{oldField.Name}' to '{currentField.Name}'.",
                            "Reserve removed wire keys and assign a new key to new fields.");
                    }

                    if (currentByName.TryGetValue(oldField.Name, out var renamedField)
                        && renamedField.WireKey != oldField.WireKey)
                    {
                        AddSchema(diagnostics, "content.schema.wire_key_changed", currentType.Name,
                            $"Field '{oldField.Name}' changed wire key from '{oldField.WireKey.ToString(CultureInfo.InvariantCulture)}' to '{renamedField.WireKey.ToString(CultureInfo.InvariantCulture)}'.",
                            "Keep the historical wire key or add an explicit migration.");
                    }

                    if (currentByName.TryGetValue(oldField.Name, out var changedField)
                        && changedField.Kind != oldField.Kind)
                    {
                        AddSchema(diagnostics, "content.schema.kind_changed", currentType.Name,
                            $"Field '{oldField.Name}' changed value kind.",
                            "Keep the historical value kind or add an explicit migration.");
                    }
                }
            }
        }

        private static List<ContentSourceRow> ReadRows(
            IEnumerable<IContentRowSource> sources,
            ICollection<ContentDiagnostic> diagnostics)
        {
            var rows = new List<ContentSourceRow>();
            foreach (var source in sources)
            {
                if (source == null)
                {
                    diagnostics.Add(new ContentDiagnostic(
                        "content.source.missing",
                        ContentDiagnosticSeverity.Error,
                        "source",
                        "$source",
                        "source-provider",
                        "A source provider is missing.",
                        "Register a valid structured content row source."));
                    continue;
                }

                try
                {
                    rows.AddRange(source.ReadRows());
                }
                catch (ContentSourceReadException exception)
                {
                    diagnostics.Add(new ContentDiagnostic(
                        "content.source.invalid",
                        ContentDiagnosticSeverity.Error,
                        "source",
                        "$source",
                        exception.SourceName,
                        exception.Message,
                        "Correct the source encoding, header, or record syntax."));
                }
            }

            return rows;
        }

        private static Dictionary<string, ContentSourceRow> BuildRowIndex(
            IEnumerable<ContentSourceRow> rows,
            ICollection<ContentDiagnostic> diagnostics)
        {
            var index = new Dictionary<string, ContentSourceRow>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var id = NormalizeId(row.ContentId);
                if (!index.TryAdd(id, row))
                {
                    Add(diagnostics, "content.id.duplicate", row, "$contentId",
                        $"Content identifier '{id}' is declared more than once.",
                        "Use one stable content identifier per definition.");
                }
            }

            return index;
        }

        private static IReadOnlyDictionary<int, string> ValidateRow(
            ContentSourceRow row,
            ContentTypeSchema schema,
            IReadOnlyDictionary<string, ContentSourceRow> rows,
            ICollection<ContentDependency> dependencies,
            ICollection<ContentDiagnostic> diagnostics)
        {
            var output = new SortedDictionary<int, string>();
            var fields = schema.Fields
                .GroupBy(field => field.Name, StringComparer.Ordinal)
                .Where(group => group.Count() == 1)
                .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
            if (fields.Count != schema.Fields.Count
                || schema.Fields.GroupBy(field => field.WireKey).Any(group => group.Count() > 1))
            {
                return new SortedDictionary<int, string>();
            }

            foreach (var unexpected in row.Values.Keys.Where(key => !fields.ContainsKey(key)).OrderBy(key => key, StringComparer.Ordinal))
            {
                Add(diagnostics, "content.field.unknown", row, unexpected,
                    $"Field '{unexpected}' is not declared by schema '{schema.Name}'.",
                    "Remove the field or add it to the schema contract.");
            }

            foreach (var value in row.Values.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var trimmed = value.Value.Trim();
                if ((trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
                    || (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal)))
                {
                    Add(diagnostics, "content.field.embedded_object", row, value.Key,
                        "CSV cells cannot contain serialized objects or arrays.",
                        "Normalize repeated data into a child table or use a dedicated graph format.");
                }
                else if (trimmed.StartsWith("=", StringComparison.Ordinal))
                {
                    Add(diagnostics, "content.field.expression_forbidden", row, value.Key,
                        "CSV cells cannot contain executable expressions.",
                        "Store an explicit value or model the rule in a typed definition.");
                }
            }

            foreach (var field in schema.Fields)
            {
                if (!Enum.IsDefined(typeof(ContentFieldKind), field.Kind))
                {
                    continue;
                }

                row.TryGetValue(field.Name, out var rawValue);
                var value = rawValue?.Trim() ?? string.Empty;
                if (value.Length == 0)
                {
                    if (field.Required)
                    {
                        Add(diagnostics, "content.field.required", row, field.Name,
                            $"Required field '{field.Name}' is empty.",
                            "Provide a value for the required field.");
                    }

                    continue;
                }

                if (!TryNormalize(field, value, out var normalized, out var failure))
                {
                    Add(diagnostics, failure.Code, row, field.Name, failure.Message, failure.Recommendation);
                    continue;
                }

                output[field.WireKey] = normalized;
                if (field.Kind == ContentFieldKind.Reference)
                {
                    var targetId = NormalizeId(value);
                    if (!rows.TryGetValue(targetId, out var target))
                    {
                        Add(diagnostics, "content.reference.missing", row, field.Name,
                            $"Referenced content '{targetId}' does not exist.",
                            "Create the referenced content or correct the reference.");
                    }
                    else if (field.ReferencedSchema != null
                             && !string.Equals(target.Schema, field.ReferencedSchema, StringComparison.Ordinal))
                    {
                        Add(diagnostics, "content.reference.schema_mismatch", row, field.Name,
                            $"Referenced content '{targetId}' uses schema '{target.Schema}'.",
                            $"Reference content using schema '{field.ReferencedSchema}'.");
                    }
                    else
                    {
                        dependencies.Add(new ContentDependency(NormalizeId(row.ContentId), field.Name, targetId));
                    }
                }
            }

            return output;
        }

        private static bool TryNormalize(
            ContentFieldSchema field,
            string value,
            out string normalized,
            out ValidationFailure failure)
        {
            normalized = value;
            failure = default;
            switch (field.Kind)
            {
                case ContentFieldKind.Text:
                    return true;
                case ContentFieldKind.Reference:
                    normalized = NormalizeId(value);
                    return true;
                case ContentFieldKind.Integer:
                    if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                    {
                        failure = ValidationFailure.InvalidNumber(field.Name);
                        return false;
                    }

                    normalized = integer.ToString(CultureInfo.InvariantCulture);
                    return InRange(field, integer, out failure);
                case ContentFieldKind.Decimal:
                case ContentFieldKind.Probability:
                    if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number))
                    {
                        failure = ValidationFailure.InvalidNumber(field.Name);
                        return false;
                    }

                    if (field.Kind == ContentFieldKind.Probability && (number < decimal.Zero || number > decimal.One))
                    {
                        failure = new ValidationFailure(
                            "content.probability.out_of_range",
                            $"Probability field '{field.Name}' must be between zero and one.",
                            "Provide an inclusive probability between zero and one using invariant culture.");
                        return false;
                    }

                    normalized = number.ToString(CultureInfo.InvariantCulture);
                    return InRange(field, number, out failure);
                default:
                    throw new ArgumentOutOfRangeException(nameof(field.Kind));
            }
        }

        private static bool InRange(
            ContentFieldSchema field,
            decimal value,
            out ValidationFailure failure)
        {
            if ((field.Minimum.HasValue && value < field.Minimum.Value)
                || (field.Maximum.HasValue && value > field.Maximum.Value))
            {
                failure = new ValidationFailure(
                    "content.number.out_of_range",
                    $"Numeric field '{field.Name}' is outside its allowed range.",
                    "Provide a value within the schema range.");
                return false;
            }

            failure = default;
            return true;
        }

        private static void ValidateCycles(
            IEnumerable<ContentSourceRow> rows,
            IReadOnlyDictionary<string, ContentTypeSchema> schemas,
            ICollection<ContentDiagnostic> diagnostics)
        {
            var graph = new Dictionary<string, List<GraphEdge>>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                if (!schemas.TryGetValue(row.Schema, out var schema))
                {
                    continue;
                }

                foreach (var field in schema.Fields.Where(candidate => candidate.ParticipatesInAcyclicGraph))
                {
                    if (row.TryGetValue(field.Name, out var target) && !string.IsNullOrWhiteSpace(target))
                    {
                        var id = NormalizeId(row.ContentId);
                        if (!graph.TryGetValue(id, out var edges))
                        {
                            edges = new List<GraphEdge>();
                            graph.Add(id, edges);
                        }

                        edges.Add(new GraphEdge(row, field.Name, NormalizeId(target)));
                    }
                }
            }

            var states = new Dictionary<string, VisitState>(StringComparer.Ordinal);
            var reported = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in graph.Keys.OrderBy(value => value, StringComparer.Ordinal))
            {
                Visit(id, graph, states, reported, diagnostics);
            }
        }

        private static void Visit(
            string id,
            IReadOnlyDictionary<string, List<GraphEdge>> graph,
            IDictionary<string, VisitState> states,
            ISet<string> reported,
            ICollection<ContentDiagnostic> diagnostics)
        {
            if (states.TryGetValue(id, out var state))
            {
                return;
            }

            states[id] = VisitState.Active;
            if (graph.TryGetValue(id, out var edges))
            {
                foreach (var edge in edges.OrderBy(item => item.TargetId, StringComparer.Ordinal))
                {
                    if (states.TryGetValue(edge.TargetId, out var targetState) && targetState == VisitState.Active)
                    {
                        var key = $"{NormalizeId(edge.Row.ContentId)}:{edge.Field}";
                        if (reported.Add(key))
                        {
                            Add(diagnostics, "content.graph.cycle", edge.Row, edge.Field,
                                $"Reference to '{edge.TargetId}' closes a prohibited cycle.",
                                "Remove or redirect the reference so the graph is acyclic.");
                        }
                    }
                    else if (!states.ContainsKey(edge.TargetId))
                    {
                        Visit(edge.TargetId, graph, states, reported, diagnostics);
                    }
                }
            }

            states[id] = VisitState.Complete;
        }

        private static string NormalizeId(string value) => value.Trim().ToLowerInvariant();

        private static void Add(
            ICollection<ContentDiagnostic> diagnostics,
            string code,
            ContentSourceRow row,
            string field,
            string message,
            string recommendation)
        {
            diagnostics.Add(new ContentDiagnostic(
                code,
                ContentDiagnosticSeverity.Error,
                NormalizeId(row.ContentId),
                field,
                row.Source,
                message,
                recommendation));
        }

        private static void AddSchema(
            ICollection<ContentDiagnostic> diagnostics,
            string code,
            string field,
            string message,
            string recommendation)
        {
            diagnostics.Add(new ContentDiagnostic(
                code,
                ContentDiagnosticSeverity.Error,
                SchemaContentId,
                field,
                SchemaSource,
                message,
                recommendation));
        }

        private static int CompareDiagnostics(ContentDiagnostic left, ContentDiagnostic right)
        {
            var value = string.CompareOrdinal(left.ContentId, right.ContentId);
            if (value != 0)
            {
                return value;
            }

            value = string.CompareOrdinal(left.FieldPath, right.FieldPath);
            return value != 0 ? value : string.CompareOrdinal(left.Code, right.Code);
        }

        private static int CompareDependencies(ContentDependency left, ContentDependency right)
        {
            var value = string.CompareOrdinal(left.SourceId, right.SourceId);
            if (value != 0)
            {
                return value;
            }

            value = string.CompareOrdinal(left.Field, right.Field);
            return value != 0 ? value : string.CompareOrdinal(left.TargetId, right.TargetId);
        }

        private readonly struct ValidationFailure
        {
            public ValidationFailure(string code, string message, string recommendation)
            {
                Code = code;
                Message = message;
                Recommendation = recommendation;
            }

            public string Code { get; }

            public string Message { get; }

            public string Recommendation { get; }

            public static ValidationFailure InvalidNumber(string field) => new ValidationFailure(
                "content.number.invalid",
                $"Numeric field '{field}' is not an invariant number.",
                "Use an invariant integer or decimal representation.");
        }

        private readonly struct GraphEdge
        {
            public GraphEdge(ContentSourceRow row, string field, string targetId)
            {
                Row = row;
                Field = field;
                TargetId = targetId;
            }

            public ContentSourceRow Row { get; }

            public string Field { get; }

            public string TargetId { get; }
        }

        private enum VisitState
        {
            Active,
            Complete
        }
    }
}
