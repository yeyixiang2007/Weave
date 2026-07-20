#nullable enable

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Editor.Core;

namespace Weave.Tests
{
    public sealed class ContentCompilerTests
    {
        [Test]
        public void StructuredRowsCompileInStableContentAndWireOrder()
        {
            var schema = CreateSchema();
            var forward = Compile(schema, Mage(), Archer());
            var reverse = Compile(schema, Archer(), Mage());

            Assert.That(forward.Succeeded, Is.True);
            Assert.That(reverse.Succeeded, Is.True);
            Assert.That(forward.Records.Select(record => record.ContentId),
                Is.EqualTo(new[] { "units.archer", "units.mage" }));
            Assert.That(Project(forward), Is.EqualTo(Project(reverse)));
            Assert.That(forward.Dependencies.Select(FormatDependency),
                Is.EqualTo(reverse.Dependencies.Select(FormatDependency)));
        }

        [Test]
        public void MissingReferenceRejectsTheEntireCompilation()
        {
            var row = Row("units.archer", "unit", new Dictionary<string, string>
            {
                ["health"] = "18",
                ["weight"] = "0.5",
                ["upgrade"] = "units.missing"
            });

            var result = Compile(CreateSchema(), row);

            AssertRejected(result, "content.reference.missing", "units.archer", "upgrade", "units.csv");
        }

        [Test]
        public void DuplicateContentIdentifierIsRejectedAfterNormalization()
        {
            var result = Compile(CreateSchema(), Archer(),
                Row("UNITS.ARCHER", "unit", new Dictionary<string, string>
                {
                    ["health"] = "20",
                    ["weight"] = "0.25"
                }));

            AssertRejected(result, "content.id.duplicate", "units.archer", "$contentId", "units.csv");
        }

        [Test]
        public void NumericAndProbabilityConstraintsRejectInvalidValues()
        {
            var row = Row("units.archer", "unit", new Dictionary<string, string>
            {
                ["health"] = "0",
                ["weight"] = "1.5"
            });

            var result = Compile(CreateSchema(), row);

            AssertRejected(result, "content.number.out_of_range", "units.archer", "health", "units.csv");
            AssertRejected(result, "content.probability.out_of_range", "units.archer", "weight", "units.csv");
        }

        [Test]
        public void AcyclicReferenceConstraintRejectsCycles()
        {
            var archer = Row("units.archer", "unit", new Dictionary<string, string>
            {
                ["health"] = "18",
                ["weight"] = "0.5",
                ["upgrade"] = "units.mage"
            });
            var mage = Row("units.mage", "unit", new Dictionary<string, string>
            {
                ["health"] = "12",
                ["weight"] = "0.25",
                ["upgrade"] = "units.archer"
            });

            var result = Compile(CreateSchema(), mage, archer);

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Diagnostics.Any(diagnostic => diagnostic.Code == "content.graph.cycle"), Is.True);
            Assert.That(result.Records, Is.Empty);
            Assert.That(result.Dependencies, Is.Empty);
            AssertDiagnosticContext(result.Diagnostics.Single(diagnostic => diagnostic.Code == "content.graph.cycle"));
        }

        [Test]
        public void ReusingReservedWireKeyIsRejected()
        {
            var previous = new ContentSchemaContract("legacy", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 0, ContentFieldKind.Integer)
                })
            });
            var current = new ContentSchemaContract("current", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("armor", 0, ContentFieldKind.Integer)
                })
            });
            var request = new ContentCompilationRequest(current, new ICsvRowSource[]
            {
                new InMemoryCsvRows(Row("units.archer", "unit", new Dictionary<string, string>
                {
                    ["armor"] = "4"
                }))
            }, previous);

            var result = new ContentCompiler().Compile(request);

            AssertRejected(result, "content.schema.wire_key_reused", "schema", "unit", "schema-contract");
        }

        [Test]
        public void MovingAFieldWireKeyIsRejected()
        {
            var previous = new ContentSchemaContract("legacy", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 0, ContentFieldKind.Integer)
                })
            });
            var current = new ContentSchemaContract("current", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 1, ContentFieldKind.Integer)
                })
            });

            var result = new ContentCompiler().Compile(new ContentCompilationRequest(
                current,
                new ICsvRowSource[] { new InMemoryCsvRows(Row("units.archer", "unit", new Dictionary<string, string>
                {
                    ["health"] = "4"
                })) },
                previous));

            AssertRejected(result, "content.schema.wire_key_changed", "schema", "unit", "schema-contract");
        }

        [Test]
        public void InvalidSchemaShapeProducesDiagnosticsInsteadOfThrowing()
        {
            var schema = new ContentSchemaContract("invalid", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 0, ContentFieldKind.Integer),
                    new ContentFieldSchema("health", 1, ContentFieldKind.Integer),
                    new ContentFieldSchema("kind", 2, (ContentFieldKind)999)
                })
            });

            var result = new ContentCompiler().Compile(new ContentCompilationRequest(
                schema,
                new ICsvRowSource[] { new InMemoryCsvRows(Row("units.archer", "unit", new Dictionary<string, string>
                {
                    ["health"] = "4",
                    ["kind"] = "x"
                })) }));

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Records, Is.Empty);
            Assert.That(result.Dependencies, Is.Empty);
            Assert.That(result.Diagnostics.Select(item => item.Code), Does.Contain("content.schema.field_kind_invalid"));
        }

        [Test]
        public void EveryReportedErrorCarriesActionableContext()
        {
            var row = Row("units.archer", "unit", new Dictionary<string, string>
            {
                ["health"] = "not-a-number",
                ["weight"] = "2",
                ["upgrade"] = "units.missing",
                ["unexpected"] = "value"
            });

            var result = Compile(CreateSchema(), row);

            Assert.That(result.Diagnostics, Is.Not.Empty);
            Assert.That(result.Diagnostics.All(diagnostic => diagnostic.Severity == ContentDiagnosticSeverity.Error), Is.True);
            foreach (var diagnostic in result.Diagnostics)
            {
                AssertDiagnosticContext(diagnostic);
            }
        }

        private static ContentSchemaContract CreateSchema()
        {
            return new ContentSchemaContract("fixture", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 0, ContentFieldKind.Integer, true, 1, 999),
                    new ContentFieldSchema("weight", 1, ContentFieldKind.Probability, true),
                    new ContentFieldSchema("upgrade", 2, ContentFieldKind.Reference,
                        referencedSchema: "unit", participatesInAcyclicGraph: true)
                })
            });
        }

        private static ContentCompilationResult Compile(
            ContentSchemaContract schema,
            params ContentSourceRow[] rows)
        {
            return new ContentCompiler().Compile(new ContentCompilationRequest(
                schema,
                new ICsvRowSource[] { new InMemoryCsvRows(rows) }));
        }

        private static ContentSourceRow Archer()
        {
            return Row("units.archer", "unit", new Dictionary<string, string>
            {
                ["health"] = "18",
                ["weight"] = "0.5"
            });
        }

        private static ContentSourceRow Mage()
        {
            return Row("units.mage", "unit", new Dictionary<string, string>
            {
                ["health"] = "12",
                ["weight"] = "0.25"
            });
        }

        private static ContentSourceRow Row(
            string contentId,
            string schema,
            IReadOnlyDictionary<string, string> values)
        {
            return new ContentSourceRow("units.csv", contentId, schema, values);
        }

        private static IEnumerable<string> Project(ContentCompilationResult result)
        {
            return result.Records.Select(record =>
                $"{record.ContentId}|{record.Schema}|{string.Join(";", record.Fields.Select(field => $"{field.Key}={field.Value}"))}");
        }

        private static string FormatDependency(ContentDependency dependency) =>
            $"{dependency.SourceId}|{dependency.Field}|{dependency.TargetId}";

        private static void AssertRejected(
            ContentCompilationResult result,
            string code,
            string contentId,
            string field,
            string source)
        {
            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Records, Is.Empty);
            Assert.That(result.Dependencies, Is.Empty);
            var diagnostic = result.Diagnostics.Single(item => item.Code == code && item.FieldPath == field);
            Assert.That(diagnostic.ContentId, Is.EqualTo(contentId));
            Assert.That(diagnostic.Source, Is.EqualTo(source));
            AssertDiagnosticContext(diagnostic);
        }

        private static void AssertDiagnosticContext(ContentDiagnostic diagnostic)
        {
            Assert.That(diagnostic.ContentId, Is.Not.Empty);
            Assert.That(diagnostic.FieldPath, Is.Not.Empty);
            Assert.That(diagnostic.Source, Is.Not.Empty);
            Assert.That(diagnostic.Recommendation, Is.Not.Empty);
            Assert.That(diagnostic.Message, Is.Not.Empty);
        }

        private sealed class InMemoryCsvRows : ICsvRowSource
        {
            private readonly IReadOnlyList<ContentSourceRow> _rows;

            public InMemoryCsvRows(params ContentSourceRow[] rows)
            {
                _rows = rows;
            }

            public IReadOnlyList<ContentSourceRow> ReadRows() => _rows;
        }
    }
}
