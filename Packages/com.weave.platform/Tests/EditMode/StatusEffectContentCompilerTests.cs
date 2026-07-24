#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Editor.Build;
using Weave.Editor.Core;

namespace Weave.Tests
{
    public sealed class StatusEffectContentCompilerTests
    {
        [Test]
        public void Compile_BuildsStatusFromGitTablesAndEffectGraph()
        {
            var result = new StatusEffectContentCompiler().Compile(new IContentRowSource[]
            {
                Rows("Status.csv", Row("burn", ("Lifetime", "FixedTicks"), ("DurationTicks", "3"), ("IntervalTicks", "1"), ("Stacking", "AddStacks"), ("MaximumStacks", "3"), ("Tags", "fire;harmful"), ("ConflictGroup", "temperature"), ("DispelTags", "cleanse"), ("ImmunityTags", "fireproof"))),
                Rows("StatusModifier.csv", Row("burn.damage", ("StatusId", "burn"), ("StatId", "health"), ("Stage", "1"), ("Operation", "AddFlat"), ("Value", "-3"), ("Priority", "10"))),
                Rows("StatusTrigger.csv", Row("burn.tick", ("StatusId", "burn"), ("Signal", "Interval"), ("CustomSignalId", ""), ("Priority", "5"), ("Condition", "TargetExists"), ("EffectGraphId", "burn.tick.graph")))
            }, new[] { Graph("burn.tick.graph", "op", "InvokeOperation", "damage.operation") }, new[] { new ContentId("damage.operation") });

            Assert.That(result.Succeeded, Is.True);
            Assert.That(result.Definitions.Count, Is.EqualTo(1));
            Assert.That(result.Definitions[0].Tags.Count, Is.EqualTo(2));
            Assert.That(result.Definitions[0].Triggers[0].Actions.Count, Is.EqualTo(1));
            Assert.That(result.Definitions[0].Triggers[0].Condition, Is.EqualTo(Weave.Simulation.StatusEffects.StatusTriggerCondition.TargetExists));
        }

        [Test]
        public void Compile_ReportsUnknownOperationAndModifierConflict()
        {
            var result = new StatusEffectContentCompiler().Compile(new IContentRowSource[]
            {
                Rows("Status.csv", Row("burn", ("Lifetime", "Permanent"), ("DurationTicks", "0"), ("IntervalTicks", "0"), ("Stacking", "UniquePerSource"), ("MaximumStacks", "1"))),
                Rows("StatusModifier.csv", Row("one", ("StatusId", "burn"), ("StatId", "health"), ("Stage", "1"), ("Operation", "AddFlat"), ("Value", "1"), ("Priority", "1")), Row("two", ("StatusId", "burn"), ("StatId", "health"), ("Stage", "1"), ("Operation", "AddFlat"), ("Value", "2"), ("Priority", "1"))),
                Rows("StatusTrigger.csv", Row("burn.tick", ("StatusId", "burn"), ("Signal", "Interval"), ("Priority", "0"), ("EffectGraphId", "burn.tick.graph")))
            }, new[] { Graph("burn.tick.graph", "op", "InvokeOperation", "missing.operation") }, Array.Empty<ContentId>());

            Assert.That(result.Diagnostics, Has.Some.Matches<ContentDiagnostic>(item => item.Code == "status.operation.unregistered"));
            Assert.That(result.Diagnostics, Has.Some.Matches<ContentDiagnostic>(item => item.Code == "status.modifier.conflict"));
        }

        [Test]
        public void Compile_RejectsPerGraphRecursionBudgetOverride()
        {
            var graph = new ContentGraphDocument("EffectGraph.effectgraph.csv", "burn.tick.graph", "effectgraph", new[]
            {
                new ContentGraphNode("op", new Dictionary<string, string> { ["Action"] = "RemoveSelf", ["TargetFanout"] = "1", ["RecursionBudget"] = "17" })
            }, Array.Empty<ContentGraphEdge>(), true);
            var result = new StatusEffectContentCompiler().Compile(new IContentRowSource[]
            {
                Rows("Status.csv", Row("burn", ("Lifetime", "Permanent"), ("DurationTicks", "0"), ("IntervalTicks", "0"), ("Stacking", "UniquePerSource"), ("MaximumStacks", "1"))),
                Rows("StatusTrigger.csv", Row("burn.tick", ("StatusId", "burn"), ("Signal", "Interval"), ("Priority", "0"), ("EffectGraphId", "burn.tick.graph")))
            }, new[] { graph }, Array.Empty<ContentId>());

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Diagnostics, Has.Some.Matches<ContentDiagnostic>(item => item.Code == "status.graph.recursion_budget.unsupported"));
        }

        private static ContentGraphDocument Graph(string id, string nodeId, string action, string operation) => new ContentGraphDocument("EffectGraph.effectgraph.csv", id, "effectgraph", new[] { new ContentGraphNode(nodeId, new Dictionary<string, string> { ["Action"] = action, ["TargetId"] = operation, ["OperationId"] = operation, ["TargetFanout"] = "1" }) }, Array.Empty<ContentGraphEdge>(), true);
        private static IContentRowSource Rows(string source, params ContentSourceRow[] rows) => new FixedRows(rows.Select(row => new ContentSourceRow(source, row.ContentId, row.Schema, row.Values)));
        private static ContentSourceRow Row(string id, params (string key, string value)[] values) { var map = new Dictionary<string, string>(); foreach (var value in values) map.Add(value.key, value.value); return new ContentSourceRow("table", id, "Status", map); }
        private sealed class FixedRows : IContentRowSource { private readonly IReadOnlyList<ContentSourceRow> _rows; public FixedRows(IEnumerable<ContentSourceRow> rows) { _rows = new List<ContentSourceRow>(rows); } public IReadOnlyList<ContentSourceRow> ReadRows() => _rows; }
    }
}
