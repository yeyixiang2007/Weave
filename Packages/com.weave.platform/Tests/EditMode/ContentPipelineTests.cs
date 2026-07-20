#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Editor.Build;
using Weave.Editor.Core;
using Weave.Editor.Csv;
using Weave.GameData;
using Weave.Serialization;

namespace Weave.Tests
{
    public sealed class ContentPipelineTests
    {
        [Test]
        public void CsvParserPreservesQuotedCommaAndNewline()
        {
            var source = new CsvContentSource("localized.csv",
                "ContentId,Schema,text\r\n" +
                "dialogue.greeting,line,\"Hello,\r\nworld\"\r\n");

            var row = source.ReadRows().Single();

            Assert.That(row.ContentId, Is.EqualTo("dialogue.greeting"));
            Assert.That(row.Values["text"], Is.EqualTo("Hello,\r\nworld"));
        }

        [Test]
        public void CsvParserRejectsMissingAndDuplicateHeaders()
        {
            Assert.Throws<ContentSourceReadException>(() =>
                new CsvContentSource("missing.csv", "ContentId,text\nitem,value\n").ReadRows());
            Assert.Throws<ContentSourceReadException>(() =>
                new CsvContentSource("duplicate.csv", "ContentId,Schema,text,text\nitem,line,a,b\n").ReadRows());
        }

        [Test]
        public void CsvFileRejectsInvalidUtfEight()
        {
            var path = Path.Combine(Path.GetTempPath(), $"weave-invalid-utf8-{Guid.NewGuid():N}.csv");
            try
            {
                File.WriteAllBytes(path, new byte[] { 0x43, 0x6f, 0x6e, 0x74, 0x65, 0x6e, 0x74, 0x49, 0x64, 0x0a, 0xc3, 0x28 });
                Assert.Throws<ContentSourceReadException>(() => CsvContentSource.FromFile(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void CsvFileRejectsUtfSixteen()
        {
            var path = Path.Combine(Path.GetTempPath(), $"weave-utf16-{Guid.NewGuid():N}.csv");
            try
            {
                File.WriteAllText(path, "ContentId,Schema,text\nline.entry,line,hello\n", Encoding.Unicode);
                Assert.Throws<ContentSourceReadException>(() => CsvContentSource.FromFile(path));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void CsvParserRejectsRowColumnCountChanges()
        {
            var source = new CsvContentSource(
                "ragged.csv",
                "ContentId,Schema,text\nline.entry,line,hello,unexpected\n");

            Assert.Throws<ContentSourceReadException>(() => source.ReadRows());
        }

        [TestCase("{\"embedded\":true}")]
        [TestCase("[\"embedded\"]")]
        [TestCase("=SUM(A1:A2)")]
        public void CompilerRejectsEmbeddedStructuresAndExpressions(string value)
        {
            var schema = new ContentSchemaContract("stable", new[]
            {
                new ContentTypeSchema("line", new[]
                {
                    new ContentFieldSchema("text", 0, ContentFieldKind.Text, true)
                })
            });
            var source = new CsvContentSource("content.csv", $"ContentId,Schema,text\nline.entry,line,\"{value.Replace("\"", "\"\"")}\"\n");

            var result = new ContentCompiler().Compile(new ContentCompilationRequest(schema, new[] { source }));

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Records, Is.Empty);
            Assert.That(result.Diagnostics.Select(item => item.Code),
                Does.Contain(value[0] == '=' ? "content.field.expression_forbidden" : "content.field.embedded_object"));
        }

        [Test]
        public void GraphCompilerProducesStableOrderAndRejectsInvalidTopology()
        {
            var compiler = new ContentGraphCompiler();
            var stable = compiler.Compile(new[]
            {
                Graph("graphs.quest", false,
                    new[] { Node("reward"), Node("start") },
                    new[] { new ContentGraphEdge("start", "reward", "next") })
            });
            var missing = compiler.Compile(new[]
            {
                Graph("graphs.missing", false,
                    new[] { Node("start") },
                    new[] { new ContentGraphEdge("start", "absent", "next") })
            });
            var cyclic = compiler.Compile(new[]
            {
                Graph("graphs.cyclic", true,
                    new[] { Node("alpha"), Node("beta") },
                    new[]
                    {
                        new ContentGraphEdge("alpha", "beta", "next"),
                        new ContentGraphEdge("beta", "alpha", "next")
                    })
            });

            Assert.That(stable.Succeeded, Is.True);
            Assert.That(stable.Graphs.Single().Nodes.Select(item => item.Id),
                Is.EqualTo(new[] { "reward", "start" }));
            Assert.That(missing.Graphs, Is.Empty);
            Assert.That(missing.Diagnostics.Select(item => item.Code), Does.Contain("content.graph.edge_unresolved"));
            Assert.That(cyclic.Graphs, Is.Empty);
            Assert.That(cyclic.Diagnostics.Select(item => item.Code), Does.Contain("content.graph.cycle"));
        }

        [Test]
        public void GraphDocumentOrderDoesNotChangePublishedArtifacts()
        {
            var compiler = new ContentGraphCompiler();
            var forward = compiler.Compile(new[]
            {
                Graph("graphs.quest", false,
                    new[] { Node("start"), Node("reward") },
                    new[] { new ContentGraphEdge("start", "reward", "next") })
            });
            var reverse = compiler.Compile(new[]
            {
                Graph("graphs.quest", false,
                    new[] { Node("reward"), Node("start") },
                    new[] { new ContentGraphEdge("start", "reward", "next") })
            });

            var forwardBuild = new ContentArtifactBuilder().Build(BuildRequest(
                new ContentCompilationResult(
                    Array.Empty<CompiledContentRecord>(),
                    Array.Empty<ContentDependency>(),
                    Array.Empty<ContentDiagnostic>()),
                graphs: forward));
            var reverseBuild = new ContentArtifactBuilder().Build(BuildRequest(
                new ContentCompilationResult(
                    Array.Empty<CompiledContentRecord>(),
                    Array.Empty<ContentDependency>(),
                    Array.Empty<ContentDiagnostic>()),
                graphs: reverse));

            Assert.That(ArtifactBytes(forwardBuild, "definitions.msgpack"),
                Is.EqualTo(ArtifactBytes(reverseBuild, "definitions.msgpack")));
            Assert.That(ArtifactBytes(forwardBuild, "content-manifest.json"),
                Is.EqualTo(ArtifactBytes(reverseBuild, "content-manifest.json")));
        }

        [Test]
        public void BinaryCodecIsDeterministicAndRoundTripsStructuredAndGraphDefinitions()
        {
            var codec = new GameDataBinaryCodec();
            var forward = Bundle(Structured(), GraphDefinition());
            var reverse = Bundle(GraphDefinition(), Structured());

            var forwardBytes = codec.Encode(forward);
            var reverseBytes = codec.Encode(reverse);
            var loaded = codec.Load(forwardBytes);

            Assert.That(forwardBytes, Is.EqualTo(reverseBytes));
            Assert.That(loaded.IsSuccess, Is.True);
            Assert.That(loaded.Value.Definitions.Select(item => item.Id.Value),
                Is.EqualTo(new[] { "graphs.quest", "units.archer" }));
            Assert.That(loaded.Value.Definitions.OfType<StructuredDefinition>().Single().Fields.Select(item => item.WireKey),
                Is.EqualTo(new[] { 0, 3 }));
            Assert.That(loaded.Value.Definitions.OfType<GraphDefinition>().Single().Nodes.Select(item => item.Id),
                Is.EqualTo(new[] { "reward", "start" }));
        }

        [Test]
        public void BinaryCodecRejectsMalformedPayload()
        {
            var result = new GameDataBinaryCodec().Load(new byte[] { 0x81, 0x00 });

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("gamedata.binary_invalid"));
        }

        [Test]
        public void BinaryCodecRejectsTrailingPayload()
        {
            var codec = new GameDataBinaryCodec();
            var encoded = codec.Encode(Bundle(Structured()));
            var appended = encoded.Concat(new byte[] { 0xc0 }).ToArray();

            Assert.That(codec.Load(appended).IsSuccess, Is.False);
        }

        [Test]
        public void ManifestCodecProducesStableBytesAndRoundTrips()
        {
            var codec = new ContentManifestJsonCodec();
            var forward = Manifest(
                Entry("artifacts.visuals", ContentArtifactKind.AssetBinding),
                Entry("artifacts.definitions", ContentArtifactKind.Definitions));
            var reverse = Manifest(
                Entry("artifacts.definitions", ContentArtifactKind.Definitions),
                Entry("artifacts.visuals", ContentArtifactKind.AssetBinding));

            var bytes = codec.Encode(forward);
            var decoded = codec.Decode(bytes);

            Assert.That(bytes, Is.EqualTo(codec.Encode(reverse)));
            Assert.That(decoded.Version, Is.EqualTo(forward.Version));
            Assert.That(decoded.Entries.Select(item => item.Id.Value),
                Is.EqualTo(new[] { "artifacts.definitions", "artifacts.visuals" }));
        }

        [TestCase("{\"manifestVersion\":\"v\",\"manifestVersion\":\"v2\",\"gameDataVersion\":\"g\",\"compatibility\":{},\"entries\":[]}")]
        [TestCase("{\"manifestVersion\":\"v\",\"gameDataVersion\":\"g\",\"extra\":true,\"compatibility\":{},\"entries\":[]}")]
        public void ManifestCodecRejectsNonCanonicalJson(string payload)
        {
            Assert.Throws<ContentManifestFormatException>(() =>
                new ContentManifestJsonCodec().Decode(Encoding.UTF8.GetBytes(payload)));
        }

        [Test]
        public void CsvRowAndColumnOrderDoNotChangePublishedBytes()
        {
            var schema = new ContentSchemaContract("stable", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 0, ContentFieldKind.Integer, true),
                    new ContentFieldSchema("role", 1, ContentFieldKind.Text, true)
                })
            });
            var forwardSource = new CsvContentSource(
                "units.csv",
                "ContentId,Schema,health,role\nunits.mage,unit,12,caster\nunits.archer,unit,18,ranged\n");
            var reorderedSource = new CsvContentSource(
                "units.csv",
                "role,health,Schema,ContentId\nranged,18,unit,units.archer\ncaster,12,unit,units.mage\n");
            var compiler = new ContentCompiler();
            var forward = compiler.Compile(new ContentCompilationRequest(schema, new[] { forwardSource }));
            var reordered = compiler.Compile(new ContentCompilationRequest(schema, new[] { reorderedSource }));

            var forwardBuild = new ContentArtifactBuilder().Build(BuildRequest(forward));
            var reorderedBuild = new ContentArtifactBuilder().Build(BuildRequest(reordered));

            Assert.That(ArtifactBytes(forwardBuild, "definitions.msgpack"),
                Is.EqualTo(ArtifactBytes(reorderedBuild, "definitions.msgpack")));
            Assert.That(ArtifactBytes(forwardBuild, "content-manifest.json"),
                Is.EqualTo(ArtifactBytes(reorderedBuild, "content-manifest.json")));
        }

        [Test]
        public void FileAuthoringSourcesCompileIntoDefinitionsAndManifest()
        {
            var schema = new ContentSchemaContract("fixture", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("health", 0, ContentFieldKind.Integer, true, 1, 999),
                    new ContentFieldSchema("role", 1, ContentFieldKind.Text, true)
                })
            });
            var content = new ContentCompiler().Compile(new ContentCompilationRequest(
                schema,
                new[] { CsvContentSource.FromFile(FixturePath("units.csv")) }));
            var graphDocuments = GraphContentSource.FromFile(FixturePath("quest.graph")).ReadGraphs();
            var graphs = new ContentGraphCompiler().Compile(graphDocuments);
            var build = new ContentArtifactBuilder().Build(BuildRequest(content, graphs: graphs));
            var definitions = new GameDataBinaryCodec().Load(ArtifactBytes(build, "definitions.msgpack"));

            Assert.That(content.Succeeded, Is.True);
            Assert.That(graphs.Succeeded, Is.True);
            Assert.That(definitions.IsSuccess, Is.True);
            Assert.That(definitions.Value.Definitions.Select(item => item.Id.Value),
                Is.EqualTo(new[] { "graphs.quest", "units.archer", "units.mage" }));
            Assert.That(build.Manifest.Entries.Select(item => item.Location),
                Does.Contain("definitions.msgpack"));
        }

        [Test]
        public void GraphSourceAcceptsUtfEightBomAndRejectsRepeatedMetadata()
        {
            var sourceText = File.ReadAllText(FixturePath("quest.graph"));
            var bomSource = new GraphContentSource("bom.graph", "\uFEFF" + sourceText);
            var duplicateSource = new GraphContentSource(
                "duplicate.graph",
                sourceText + "graph|graphs.quest|quest||||||true\n");

            Assert.That(bomSource.ReadGraphs().Count, Is.EqualTo(1));
            Assert.Throws<ContentSourceReadException>(() => duplicateSource.ReadGraphs());
        }

        [Test]
        public void GoldenBinaryFixtureMatchesExplicitCodec()
        {
            Assert.That(new GameDataBinaryCodec().Encode(Bundle(Structured(), GraphDefinition())),
                Is.EqualTo(File.ReadAllBytes(FixturePath("content-bundle.msgpack"))));
        }

        [Test]
        public void GoldenManifestFixtureMatchesDeterministicJson()
        {
            var manifest = Manifest(
                Entry("artifacts.visuals", ContentArtifactKind.AssetBinding),
                Entry("artifacts.definitions", ContentArtifactKind.Definitions));

            Assert.That(new ContentManifestJsonCodec().Encode(manifest),
                Is.EqualTo(File.ReadAllBytes(FixturePath("content-manifest.json"))));
        }

        [Test]
        public void PreviousSchemaFixturePreventsWireKeyReuse()
        {
            SchemaFixture root;
            using (var stream = File.OpenRead(FixturePath("previous-schema.json")))
            {
                root = (SchemaFixture)new DataContractJsonSerializer(typeof(SchemaFixture)).ReadObject(stream)!;
            }

            var previous = new ContentSchemaContract(root.ToolchainVersion, root.Types.Select(type =>
                new ContentTypeSchema(type.Name, type.Fields.Select(field =>
                    new ContentFieldSchema(
                        field.Name,
                        field.WireKey,
                        Enum.Parse<ContentFieldKind>(field.Kind))))));
            var current = new ContentSchemaContract("current", new[]
            {
                new ContentTypeSchema("unit", new[]
                {
                    new ContentFieldSchema("armor", 0, ContentFieldKind.Integer)
                })
            });
            var result = new ContentCompiler().Compile(new ContentCompilationRequest(
                current, Array.Empty<ICsvRowSource>(), previous));

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Diagnostics.Select(item => item.Code), Does.Contain("content.schema.wire_key_reused"));
        }

        [Test]
        public void ArtifactBuilderRejectsInvalidCompilationWithoutArtifacts()
        {
            var invalid = new ContentCompilationResult(
                Array.Empty<CompiledContentRecord>(),
                Array.Empty<ContentDependency>(),
                new[] { Diagnostic() });

            Assert.Throws<ContentBuildRejectedException>(() =>
                new ContentArtifactBuilder().Build(BuildRequest(invalid)));
        }

        [Test]
        public void ManifestHashAndLengthAreVerifiedBeforeRuntimeRegistryCreation()
        {
            var build = Build();
            var definitions = ArtifactBytes(build, "definitions.msgpack");
            var schema = new Schema(
                new ContentId("schemas.current"),
                new GameDataSchemaVersion("schema-current"),
                SchemaCompatibilityPolicy.Exact,
                Array.Empty<SchemaField>());
            var codec = new GameDataBinaryCodec();
            var valid = LoadedContent.Create(
                build.Manifest,
                schema,
                definitions,
                codec,
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityVersion(1, 0, 0),
                new GameDataSchemaVersion("schema-current"));
            var corrupted = (byte[])definitions.Clone();
            corrupted[0] ^= 0x01;
            var invalid = LoadedContent.Create(
                build.Manifest,
                schema,
                corrupted,
                codec,
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityVersion(1, 0, 0),
                new GameDataSchemaVersion("schema-current"));

            Assert.That(valid.IsSuccess, Is.True);
            Assert.That(invalid.IsSuccess, Is.False);
            Assert.That(invalid.Error.Code, Is.EqualTo(GameDataErrors.BinaryInvalidCode));
        }

        [Test]
        public void ContentArtifactDoesNotExposeMutableStorage()
        {
            var source = new byte[] { 1, 2, 3 };
            var artifact = new ContentArtifact("data.bin", source);
            source[0] = 9;
            var exposed = artifact.Bytes;
            exposed[1] = 9;

            Assert.That(artifact.Bytes, Is.EqualTo(new byte[] { 1, 2, 3 }));
        }

        [TestCase("../outside.bin")]
        [TestCase("folder/../../outside.bin")]
        [TestCase("/absolute.bin")]
        [TestCase("folder//artifact.bin")]
        public void ContentArtifactRejectsUnsafePaths(string path)
        {
            Assert.Throws<ArgumentException>(() => new ContentArtifact(path, Array.Empty<byte>()));
        }

        [Test]
        public void ArtifactBuilderRejectsDuplicateBindings()
        {
            var request = BuildRequest(
                new ContentCompilationResult(
                    Array.Empty<CompiledContentRecord>(),
                    Array.Empty<ContentDependency>(),
                    Array.Empty<ContentDiagnostic>()),
                new[]
                {
                    new AssetBindingRecord(new ContentId("visual.hero"), "guid-primary", "visual.hero"),
                    new AssetBindingRecord(new ContentId("visual.hero"), "guid-copy", "visual.hero.copy")
                });

            Assert.Throws<ContentBuildRejectedException>(() => new ContentArtifactBuilder().Build(request));
        }

        [Test]
        public void InterruptedPublishRestoresPreviousReleaseAndCleansTemporaryDirectories()
        {
            var storage = new RecordingStorage("release");
            storage.FailMoveToDestination = true;
            var publisher = new AtomicContentPublisher(storage);

            Assert.Throws<IOException>(() => publisher.Publish(Build(), "release"));
            Assert.That(storage.Directories, Does.Contain("release"));
            Assert.That(storage.Directories.Any(IsTemporaryPublishDirectory), Is.False);
        }

        [Test]
        public void SuccessfulPublishReplacesReleaseAndCleansTemporaryDirectories()
        {
            var storage = new RecordingStorage("release");

            new AtomicContentPublisher(storage).Publish(Build(), "release");

            Assert.That(storage.Directories, Does.Contain("release"));
            Assert.That(storage.Directories.Any(IsTemporaryPublishDirectory), Is.False);
            Assert.That(storage.Files.Keys.Any(path => path.StartsWith("release/", StringComparison.Ordinal)), Is.True);
        }

        [Test]
        public void PhysicalPublishWritesCompleteReleaseWithoutTemporaryDirectories()
        {
            var root = Path.Combine(Path.GetTempPath(), $"weave-content-publish-{Guid.NewGuid():N}");
            var destination = Path.Combine(root, "release");
            try
            {
                Directory.CreateDirectory(destination);
                File.WriteAllText(Path.Combine(destination, "previous.txt"), "previous");

                new AtomicContentPublisher(new PhysicalContentPublishStorage()).Publish(Build(), destination);

                Assert.That(File.Exists(Path.Combine(destination, "definitions.msgpack")), Is.True);
                Assert.That(File.Exists(Path.Combine(destination, "content-manifest.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(destination, "previous.txt")), Is.False);
                Assert.That(Directory.Exists(destination + ".staging"), Is.False);
                Assert.That(Directory.Exists(destination + ".backup"), Is.False);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        [Test]
        public void PhysicalPublishFailureRestoresPreviousRelease()
        {
            var root = Path.Combine(Path.GetTempPath(), $"weave-content-failure-{Guid.NewGuid():N}");
            var destination = Path.Combine(root, "release");
            try
            {
                Directory.CreateDirectory(destination);
                File.WriteAllText(Path.Combine(destination, "previous.txt"), "previous");
                var storage = new FaultInjectingPhysicalStorage(
                    new PhysicalContentPublishStorage(), destination);

                Assert.Throws<IOException>(() => new AtomicContentPublisher(storage).Publish(Build(), destination));

                Assert.That(File.ReadAllText(Path.Combine(destination, "previous.txt")), Is.EqualTo("previous"));
                Assert.That(File.Exists(Path.Combine(destination, "definitions.msgpack")), Is.False);
                Assert.That(Directory.Exists(destination + ".staging"), Is.False);
                Assert.That(Directory.Exists(destination + ".backup"), Is.False);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        [Test]
        public void PublishRecoversDiscoverableInterruptedTransaction()
        {
            var storage = new RecordingStorage("release.backup", "release.staging");

            new AtomicContentPublisher(storage).Publish(Build(), "release");

            Assert.That(storage.Directories, Does.Contain("release"));
            Assert.That(storage.Directories, Does.Not.Contain("release.backup"));
            Assert.That(storage.Directories, Does.Not.Contain("release.staging"));
        }

        [Test]
        public void CleanupFailureDoesNotPreventPreviousReleaseRecovery()
        {
            var storage = new RecordingStorage("release")
            {
                FailMoveToDestination = true,
                FailDeleteOnce = true
            };

            Assert.Throws<IOException>(() => new AtomicContentPublisher(storage).Publish(Build(), "release"));

            Assert.That(storage.Directories, Does.Contain("release"));
        }

        private static ContentGraphNode Node(string id) =>
            new ContentGraphNode(id, new Dictionary<string, string> { ["label"] = id });

        private static ContentGraphDocument Graph(
            string id,
            bool acyclic,
            IEnumerable<ContentGraphNode> nodes,
            IEnumerable<ContentGraphEdge> edges) =>
            new ContentGraphDocument("quests.graph", id, "quest", nodes, edges, acyclic);

        private static DefinitionBundle Bundle(params Definition[] definitions) =>
            new DefinitionBundle(new GameDataVersion("content-current"), new GameDataSchemaVersion("schema-current"), definitions);

        private static StructuredDefinition Structured() =>
            new StructuredDefinition(
                new ContentId("units.archer"),
                new ContentId("unit"),
                new[] { new DefinitionField(3, "ranged"), new DefinitionField(0, "18") });

        private static GraphDefinition GraphDefinition() =>
            new GraphDefinition(
                new ContentId("graphs.quest"),
                new ContentId("quest"),
                new[]
                {
                    new GraphNode("start", new Dictionary<string, string> { ["label"] = "Start" }),
                    new GraphNode("reward", new Dictionary<string, string> { ["label"] = "Reward" })
                },
                new[] { new GraphEdge("start", "reward", "next") });

        private static ContentManifest Manifest(params ContentManifestEntry[] entries) =>
            new ContentManifest(
                new ContentManifestVersion("manifest-current"),
                new GameDataVersion("content-current"),
                Compatibility(),
                entries);

        private static ContentManifestEntry Entry(string id, ContentArtifactKind kind) =>
            new ContentManifestEntry(
                new ContentId(id), kind, id + ".bin", "abc", 3,
                new[] { new ContentId("units.archer") });

        private static ContentCompatibility Compatibility() =>
            new ContentCompatibility(
                new CompatibilityVersion(1, 0, 0),
                new CompatibilityRange(new CompatibilityVersion(1, 0, 0), new CompatibilityVersion(2, 0, 0)),
                new GameDataSchemaVersion("schema-current"));

        private static ContentDiagnostic Diagnostic() =>
            new ContentDiagnostic(
                "content.invalid", ContentDiagnosticSeverity.Error, "units.archer", "health",
                "units.csv", "Content is invalid.", "Correct the content value.");

        private static ContentArtifactBuildRequest BuildRequest(
            ContentCompilationResult content,
            IEnumerable<AssetBindingRecord>? bindings = null,
            GraphCompilationResult? graphs = null) =>
            new ContentArtifactBuildRequest(
                content,
                graphs ?? new GraphCompilationResult(Array.Empty<CompiledGraphRecord>(), Array.Empty<ContentDiagnostic>()),
                bindings ?? Array.Empty<AssetBindingRecord>(),
                new ContentManifestVersion("manifest-current"),
                new GameDataVersion("content-current"),
                new GameDataSchemaVersion("schema-current"),
                Compatibility());

        private static ContentArtifactBuildResult Build() =>
            new ContentArtifactBuilder().Build(BuildRequest(new ContentCompilationResult(
                Array.Empty<CompiledContentRecord>(),
                Array.Empty<ContentDependency>(),
                Array.Empty<ContentDiagnostic>())));

        private static string FixturePath(string fileName)
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(
                    directory.FullName,
                    "Packages",
                    "com.weave.platform",
                    "Tests",
                    "Fixtures",
                    "GameData",
                    fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException("GameData fixture was not found.", fileName);
        }

        private static byte[] ArtifactBytes(ContentArtifactBuildResult build, string path) =>
            build.Artifacts.Single(item => item.RelativePath == path).Bytes;

        private static bool IsTemporaryPublishDirectory(string path) =>
            path.EndsWith(".staging", StringComparison.Ordinal)
            || path.EndsWith(".backup", StringComparison.Ordinal);

        private sealed class RecordingStorage : IContentPublishStorage
        {
            public RecordingStorage(params string[] directories)
            {
                Directories = new HashSet<string>(directories, StringComparer.Ordinal);
            }

            public HashSet<string> Directories { get; }

            public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            public bool FailMoveToDestination { get; set; }

            public bool FailDeleteOnce { get; set; }

            public bool DirectoryExists(string path) => Directories.Contains(path);

            public void CreateDirectory(string path) => Directories.Add(path);

            public void WriteAllBytes(string path, byte[] bytes) => Files[path.Replace('\\', '/')] = (byte[])bytes.Clone();

            public void MoveDirectory(string source, string destination)
            {
                if (FailMoveToDestination && string.Equals(destination, "release", StringComparison.Ordinal))
                {
                    FailMoveToDestination = false;
                    throw new IOException("Injected publish interruption.");
                }

                if (!Directories.Remove(source))
                {
                    throw new DirectoryNotFoundException(source);
                }

                Directories.Add(destination);
                MoveFiles(source, destination);
            }

            public void DeleteDirectory(string path)
            {
                if (FailDeleteOnce)
                {
                    FailDeleteOnce = false;
                    throw new IOException("Injected cleanup interruption.");
                }

                Directories.Remove(path);
                foreach (var file in Files.Keys.Where(item => IsWithin(item, path)).ToArray())
                {
                    Files.Remove(file);
                }
            }

            private void MoveFiles(string source, string destination)
            {
                foreach (var file in Files.Keys.Where(item => IsWithin(item, source)).ToArray())
                {
                    var moved = destination + file.Substring(source.Length);
                    Files[moved] = Files[file];
                    Files.Remove(file);
                }
            }

            private static bool IsWithin(string candidate, string directory) =>
                candidate.StartsWith(directory + "/", StringComparison.Ordinal)
                || candidate.StartsWith(directory + "\\", StringComparison.Ordinal);
        }

        private sealed class FaultInjectingPhysicalStorage : IContentPublishStorage
        {
            private readonly IContentPublishStorage _inner;
            private readonly string _destination;
            private bool _failed;

            public FaultInjectingPhysicalStorage(IContentPublishStorage inner, string destination)
            {
                _inner = inner;
                _destination = destination;
            }

            public bool DirectoryExists(string path) => _inner.DirectoryExists(path);

            public void CreateDirectory(string path) => _inner.CreateDirectory(path);

            public void WriteAllBytes(string path, byte[] bytes) => _inner.WriteAllBytes(path, bytes);

            public void MoveDirectory(string source, string destination)
            {
                if (!_failed && string.Equals(destination, _destination, StringComparison.Ordinal))
                {
                    _failed = true;
                    throw new IOException("Injected physical publish interruption.");
                }

                _inner.MoveDirectory(source, destination);
            }

            public void DeleteDirectory(string path) => _inner.DeleteDirectory(path);
        }

        [DataContract]
        private sealed class SchemaFixture
        {
            [DataMember(Name = "toolchainVersion")]
            public string ToolchainVersion { get; set; } = string.Empty;

            [DataMember(Name = "types")]
            public SchemaTypeFixture[] Types { get; set; } = Array.Empty<SchemaTypeFixture>();
        }

        [DataContract]
        private sealed class SchemaTypeFixture
        {
            [DataMember(Name = "name")]
            public string Name { get; set; } = string.Empty;

            [DataMember(Name = "fields")]
            public SchemaFieldFixture[] Fields { get; set; } = Array.Empty<SchemaFieldFixture>();
        }

        [DataContract]
        private sealed class SchemaFieldFixture
        {
            [DataMember(Name = "name")]
            public string Name { get; set; } = string.Empty;

            [DataMember(Name = "wireKey")]
            public int WireKey { get; set; }

            [DataMember(Name = "kind")]
            public string Kind { get; set; } = string.Empty;
        }
    }
}
