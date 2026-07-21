#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using Weave.Contracts;
using Weave.Editor.Core;
using Weave.Simulation.StatusEffects;

namespace Weave.Editor.Build
{
    /// <summary>Compiles the Git-owned Status.csv, StatusTrigger.csv and StatusModifier.csv tables.</summary>
    public sealed class StatusEffectContentCompiler
    {
        public StatusEffectContentCompilationResult Compile(
            IEnumerable<IContentRowSource> sources,
            IEnumerable<ContentGraphDocument> graphs,
            IEnumerable<ContentId> registeredOperations)
        {
            if (sources == null) throw new ArgumentNullException(nameof(sources));
            if (graphs == null) throw new ArgumentNullException(nameof(graphs));
            if (registeredOperations == null) throw new ArgumentNullException(nameof(registeredOperations));

            var diagnostics = new List<ContentDiagnostic>();
            var statuses = new Dictionary<string, ContentSourceRow>(StringComparer.Ordinal);
            var triggers = new List<ContentSourceRow>();
            var modifiers = new List<ContentSourceRow>();
            foreach (var source in sources)
            {
                foreach (var row in source.ReadRows())
                {
                    var table = TableName(row.Source);
                    if (table == "status") AddUnique(statuses, row, diagnostics);
                    else if (table == "statustrigger") triggers.Add(row);
                    else if (table == "statusmodifier") modifiers.Add(row);
                }
            }

            var graphIndex = graphs.ToDictionary(item => item.ContentId, StringComparer.Ordinal);
            var operationIds = new HashSet<ContentId>(registeredOperations);
            var definitions = new Dictionary<string, StatusEffectDefinition>(StringComparer.Ordinal);
            foreach (var pair in statuses.OrderBy(item => item.Key, StringComparer.Ordinal))
            {
                var row = pair.Value;
                try
                {
                    definitions.Add(pair.Key, new StatusEffectDefinition(
                        new ContentId(pair.Key), ParseEnum<StatusLifetimeKind>(row, "Lifetime"), Number(row, "DurationTicks"),
                        Number(row, "IntervalTicks"), ParseEnum<StatusStackingPolicy>(row, "Stacking"), Number(row, "MaximumStacks"),
                        Array.Empty<StatusModifier>(), Array.Empty<StatusTriggerDefinition>(),
                        Tags(row, "Tags"), Optional(row, "ConflictGroup"), Tags(row, "DispelTags"), Tags(row, "ImmunityTags")));
                }
                catch (Exception exception) when (exception is ArgumentException || exception is FormatException || exception is OverflowException)
                {
                    Add(diagnostics, "status.schema.invalid", row, "$status", exception.Message, "Correct the lifecycle and stacking fields.");
                }
            }

            var modifierMap = definitions.Keys.ToDictionary(id => id, _ => new List<StatusModifier>(), StringComparer.Ordinal);
            foreach (var row in modifiers.OrderBy(item => item.ContentId, StringComparer.Ordinal))
            {
                var statusId = Required(row, "StatusId").ToLowerInvariant();
                if (!modifierMap.TryGetValue(statusId, out var target)) { Add(diagnostics, "status.reference.missing", row, "StatusId", "Modifier references an unknown status.", "Create the status or correct StatusId."); continue; }
                try { target.Add(new StatusModifier(new ContentId(Required(row, "StatId")), ParseEnum<StatusModifierOperation>(row, "Operation"), Number(row, "Value"), Number(row, "Stage"), Number(row, "Priority"), row.ContentId)); }
                catch (Exception exception) when (exception is ArgumentException || exception is FormatException || exception is OverflowException) { Add(diagnostics, "status.modifier.invalid", row, "$modifier", exception.Message, "Correct the modifier values and operation."); }
            }

            var triggerMap = definitions.Keys.ToDictionary(id => id, _ => new List<StatusTriggerDefinition>(), StringComparer.Ordinal);
            foreach (var row in triggers.OrderBy(item => item.ContentId, StringComparer.Ordinal))
            {
                var statusId = Required(row, "StatusId").ToLowerInvariant();
                if (!triggerMap.TryGetValue(statusId, out var target)) { Add(diagnostics, "status.reference.missing", row, "StatusId", "Trigger references an unknown status.", "Create the status or correct StatusId."); continue; }
                var graphId = Required(row, "EffectGraphId").ToLowerInvariant();
                if (!graphIndex.TryGetValue(graphId, out var graph)) { Add(diagnostics, "status.graph.missing", row, "EffectGraphId", "Trigger references a missing EffectGraph.", "Add the graph or correct EffectGraphId."); continue; }
                ValidateGraph(row, graph, operationIds, diagnostics);
                try { target.Add(new StatusTriggerDefinition(ParseEnum<StatusSignalKind>(row, "Signal"), OptionalId(row, "CustomSignalId"), Number(row, "Priority"), Actions(graph), OptionalEnum<StatusTriggerCondition>(row, "Condition", StatusTriggerCondition.Always))); }
                catch (Exception exception) when (exception is ArgumentException || exception is FormatException || exception is OverflowException) { Add(diagnostics, "status.trigger.invalid", row, "$trigger", exception.Message, "Correct trigger signal, priority, or graph actions."); }
            }

            foreach (var id in definitions.Keys.OrderBy(item => item, StringComparer.Ordinal))
            {
                var baseDefinition = definitions[id];
                var definition = new StatusEffectDefinition(baseDefinition.Id, baseDefinition.Lifetime, baseDefinition.DurationTicks, baseDefinition.IntervalTicks, baseDefinition.Stacking, baseDefinition.MaximumStacks, modifierMap[id], triggerMap[id], baseDefinition.Tags, baseDefinition.ConflictGroup, baseDefinition.DispelTags, baseDefinition.ImmunityTags);
                var conflicts = definition.Modifiers.GroupBy(item => item.StatId.Value + "|" + item.Stage.ToString(CultureInfo.InvariantCulture) + "|" + item.Operation + "|" + item.Priority.ToString(CultureInfo.InvariantCulture), StringComparer.Ordinal).Where(group => group.Count() > 1);
                foreach (var conflict in conflicts) Add(diagnostics, "status.modifier.conflict", statuses[id], "StatusModifier", "Modifiers have the same stat, stage, operation and priority.", "Assign a deterministic unique priority or remove the duplicate.");
                definitions[id] = definition;
            }

            diagnostics.Sort((left, right) => string.CompareOrdinal(left.Code + left.Source + left.ContentId + left.FieldPath, right.Code + right.Source + right.ContentId + right.FieldPath));
            return new StatusEffectContentCompilationResult(diagnostics.Any(item => item.Severity == ContentDiagnosticSeverity.Error) ? Array.Empty<StatusEffectDefinition>() : definitions.Values.OrderBy(item => item.Id).ToArray(), diagnostics);
        }

        private static void ValidateGraph(ContentSourceRow row, ContentGraphDocument graph, ISet<ContentId> operations, ICollection<ContentDiagnostic> diagnostics)
        {
            if (!string.Equals(graph.GraphTypeId, "effectgraph", StringComparison.Ordinal)) Add(diagnostics, "status.graph.type", row, "EffectGraphId", "Status triggers require an EffectGraph graph type.", "Use graph type effectgraph.");
            foreach (var node in graph.Nodes)
            {
                if (node.Values.TryGetValue("TargetFanout", out var fanout) && (!int.TryParse(fanout, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1 || count > 64)) Add(diagnostics, "status.graph.target_fanout", row, node.Id, "Target fanout must be an integer from 1 through 64.", "Reduce the target selector fanout.");
                if (node.Values.TryGetValue("RecursionBudget", out var recursion) && (!int.TryParse(recursion, NumberStyles.None, CultureInfo.InvariantCulture, out var depth) || depth < 1 || depth > 16)) Add(diagnostics, "status.graph.recursion_budget", row, node.Id, "Recursion budget must be an integer from 1 through 16.", "Keep recursive status actions within the runtime depth budget.");
                if (node.Values.TryGetValue("OperationId", out var operation) && !operations.Contains(new ContentId(operation))) Add(diagnostics, "status.operation.unregistered", row, node.Id, "EffectGraph calls an unregistered operation.", "Register the operation in the content project before compiling.");
            }
        }

        private static IEnumerable<StatusActionDefinition> Actions(ContentGraphDocument graph)
        {
            foreach (var node in graph.Nodes.OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                if (!node.Values.TryGetValue("Action", out var action)) continue;
                var kind = (StatusActionKind)Enum.Parse(typeof(StatusActionKind), action, false);
                node.Values.TryGetValue("TargetId", out var target); node.Values.TryGetValue("Argument", out var argument);
                yield return new StatusActionDefinition(kind, string.IsNullOrWhiteSpace(target) ? (ContentId?)null : new ContentId(target), string.IsNullOrWhiteSpace(argument) ? 0 : int.Parse(argument, CultureInfo.InvariantCulture), node.Id);
            }
        }

        private static void AddUnique(IDictionary<string, ContentSourceRow> statuses, ContentSourceRow row, ICollection<ContentDiagnostic> diagnostics) { var id = row.ContentId.Trim().ToLowerInvariant(); if (string.IsNullOrWhiteSpace(id) || !statuses.TryAdd(id, row)) Add(diagnostics, "status.id.duplicate", row, "ContentId", "Status identifiers must be non-empty and unique.", "Use a unique stable ContentId."); }
        private static string TableName(string source) { var name = System.IO.Path.GetFileNameWithoutExtension(source); return name.Replace(".", string.Empty).ToLowerInvariant(); }
        private static string Required(ContentSourceRow row, string field) => row.Values.TryGetValue(field, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("Field '" + field + "' is required.");
        private static string? Optional(ContentSourceRow row, string field) => row.Values.TryGetValue(field, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
        private static ContentId? OptionalId(ContentSourceRow row, string field) { var value = Optional(row, field); return value == null ? (ContentId?)null : new ContentId(value); }
        private static int Number(ContentSourceRow row, string field) => int.Parse(Required(row, field), NumberStyles.Integer, CultureInfo.InvariantCulture);
        private static T ParseEnum<T>(ContentSourceRow row, string field) where T : struct => Enum.TryParse<T>(Required(row, field), false, out var value) ? value : throw new FormatException("Field '" + field + "' is invalid.");
        private static T OptionalEnum<T>(ContentSourceRow row, string field, T fallback) where T : struct { var value = Optional(row, field); return value == null ? fallback : (Enum.TryParse<T>(value, false, out var parsed) ? parsed : throw new FormatException("Field '" + field + "' is invalid.")); }
        private static IReadOnlyList<ContentId> Tags(ContentSourceRow row, string field) => (Optional(row, field) ?? string.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(item => new ContentId(item.Trim())).Distinct().OrderBy(item => item).ToArray();
        private static void Add(ICollection<ContentDiagnostic> diagnostics, string code, ContentSourceRow row, string field, string message, string recommendation) => diagnostics.Add(new ContentDiagnostic(code, ContentDiagnosticSeverity.Error, string.IsNullOrWhiteSpace(row.ContentId) ? "status" : row.ContentId, field, row.Source, message, recommendation, row.Line));
    }

    public sealed class StatusEffectContentCompilationResult
    {
        public StatusEffectContentCompilationResult(IEnumerable<StatusEffectDefinition> definitions, IEnumerable<ContentDiagnostic> diagnostics) { Definitions = new ReadOnlyCollection<StatusEffectDefinition>(definitions.ToList()); Diagnostics = new ReadOnlyCollection<ContentDiagnostic>(diagnostics.ToList()); }
        public IReadOnlyList<StatusEffectDefinition> Definitions { get; }
        public IReadOnlyList<ContentDiagnostic> Diagnostics { get; }
        public bool Succeeded => Diagnostics.All(item => item.Severity != ContentDiagnosticSeverity.Error);
    }
}
