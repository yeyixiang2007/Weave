#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Weave.Editor.Core;
using Weave.Editor.Csv;
using Weave.GameData;

namespace Weave.Editor.Build
{
    public sealed class ContentProjectScaffolder
    {
        public string Create(string rootDirectory, string projectId, string gameDataVersion, string schemaVersion)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("A content root directory is required.", nameof(rootDirectory));
            if (string.IsNullOrWhiteSpace(projectId) || projectId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ArgumentException("A portable project identifier is required.", nameof(projectId));
            var root = Path.GetFullPath(rootDirectory);
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Content root must be empty.");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "Tables"));
            Directory.CreateDirectory(Path.Combine(root, "Graphs"));
            var projectPath = Path.Combine(root, projectId + ".content-project.json");
            var schemaPath = Path.Combine(root, "schema.json");
            File.WriteAllText(projectPath, "{\n  \"projectId\": \"" + projectId + "\",\n  \"schema\": \"schema.json\",\n  \"gameDataVersion\": \"" + gameDataVersion + "\",\n  \"schemaVersion\": \"" + schemaVersion + "\",\n  \"sources\": [\"Tables\", \"Graphs\"],\n  \"operationIds\": [],\n  \"profiles\": [\n    { \"id\": \"preview\", \"outputPolicy\": \"PreviewOnly\", \"warningsBlockBuild\": false },\n    { \"id\": \"release\", \"outputPolicy\": \"Publishable\", \"warningsBlockBuild\": true }\n  ]\n}\n", new UTF8Encoding(false));
            File.WriteAllText(schemaPath, "{\n  \"toolchainVersion\": \"weave-content-toolchain.1\",\n  \"schemas\": []\n}\n", new UTF8Encoding(false));
            return projectPath;
        }
    }

    public sealed class ContentProjectFile
    {
        public ContentProjectFile(ContentProjectDefinition definition, string projectPath)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            ProjectPath = Path.GetFullPath(projectPath ?? throw new ArgumentNullException(nameof(projectPath)));
        }
        public ContentProjectDefinition Definition { get; }
        public string ProjectPath { get; }
    }

    public sealed class ContentProjectLoader
    {
        public ContentProjectFile Load(string path)
        {
            try
            {
                var root = JObject.Parse(File.ReadAllText(path, new UTF8Encoding(false, true)), new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                RequireProperties(root, "projectId", "schema", "gameDataVersion", "schemaVersion", "sources", "profiles");
                var profiles = new List<ContentProjectProfile>();
                foreach (var profile in RequireArray(root, "profiles"))
                {
                    var item = profile as JObject ?? throw new InvalidDataException("Content profile must be an object.");
                    RequireProperties(item, "id", "outputPolicy", "warningsBlockBuild");
                    if (!Enum.TryParse((string?)item["outputPolicy"], false, out ContentProjectOutputPolicy policy)) throw new InvalidDataException("Content profile outputPolicy is invalid.");
                    profiles.Add(new ContentProjectProfile(RequireString(item, "id"), policy, (bool?)item["warningsBlockBuild"] ?? throw new InvalidDataException("warningsBlockBuild is required.")));
                }
                return new ContentProjectFile(new ContentProjectDefinition(RequireString(root, "projectId"), RequireString(root, "schema"), RequireString(root, "gameDataVersion"), RequireString(root, "schemaVersion"), RequireArray(root, "sources").Select(token => token.Value<string>() ?? throw new InvalidDataException("Source root must be text.")), profiles, (root["operationIds"] as JArray ?? new JArray()).Select(token => token.Value<string>() ?? throw new InvalidDataException("Operation identifier must be text."))), path);
            }
            catch (Exception exception) when (exception is IOException || exception is JsonException || exception is ArgumentException || exception is InvalidDataException)
            {
                throw new InvalidDataException("Content project file is invalid.", exception);
            }
        }
        private static JArray RequireArray(JObject item, string name) => item[name] as JArray ?? throw new InvalidDataException(name + " is required.");
        private static string RequireString(JObject item, string name) => (string?)item[name] ?? throw new InvalidDataException(name + " is required.");
        private static void RequireProperties(JObject item, params string[] names) { foreach (var name in names) if (item[name] == null) throw new InvalidDataException(name + " is required."); }
    }

    public sealed class ContentBuildRunner
    {
        public StatusEffectContentCompilationResult CompileStatusEffects(ContentProjectFile project)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            var baseDirectory = Path.GetDirectoryName(project.ProjectPath) ?? throw new InvalidOperationException("Content project has no directory.");
            var sourcePaths = DiscoverSources(baseDirectory, project.Definition.SourceRoots).ToArray();
            var sources = sourcePaths.Where(path => !IsGraph(path)).Select(CsvContentSource.FromFile).Cast<IContentRowSource>().ToArray();
            var graphResult = new ContentGraphCompiler().Compile(sourcePaths.Where(IsGraph).Select(GraphContentSource.FromFile).SelectMany(item => item.ReadGraphs()));
            var result = new StatusEffectContentCompiler().Compile(sources, graphResult.Graphs.Select(graph => new ContentGraphDocument("compiled", graph.ContentId, graph.GraphTypeId, graph.Nodes, graph.Edges, true)), project.Definition.OperationIds.Select(id => new Weave.Contracts.ContentId(id)));
            return new StatusEffectContentCompilationResult(result.Definitions, graphResult.Diagnostics.Concat(result.Diagnostics));
        }

        public WorkbenchReport BuildPreview(ContentProjectFile project, string profileId, string outputDirectory)
        {
            if (string.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("A preview output directory is required.", nameof(outputDirectory));
            var validation = Validate(project, profileId);
            if (!validation.IsValid) return validation;
            var baseDirectory = Path.GetDirectoryName(project.ProjectPath) ?? throw new InvalidOperationException("Content project has no directory.");
            var sourcePaths = DiscoverSources(baseDirectory, project.Definition.SourceRoots).ToArray();
            var schema = ReadSchema(Resolve(baseDirectory, project.Definition.SchemaPath));
            var tableSources = sourcePaths.Where(path => !IsGraph(path)).Select(CsvContentSource.FromFile).Cast<IContentRowSource>().ToArray();
            var graphSources = sourcePaths.Where(IsGraph).Select(GraphContentSource.FromFile).Cast<IContentGraphSource>().ToArray();
            var content = new ContentCompiler().Compile(new ContentCompilationRequest(schema, tableSources));
            var graphs = new ContentGraphCompiler().Compile(graphSources.SelectMany(item => item.ReadGraphs()));
            var status = new StatusEffectContentCompiler().Compile(tableSources, graphs.Graphs.Select(graph => new ContentGraphDocument("compiled", graph.ContentId, graph.GraphTypeId, graph.Nodes, graph.Edges, true)), project.Definition.OperationIds.Select(id => new Weave.Contracts.ContentId(id)));
            if (!status.Succeeded || !graphs.Succeeded) return new WorkbenchReport(validation.Context, WorkbenchCommandKind.PreviewBuild, validation.Sources, validation.Diagnostics.Concat(graphs.Diagnostics).Concat(status.Diagnostics), Array.Empty<WorkbenchArtifactSummary>(), WorkbenchArtifactState.None);
            var version = new CompatibilityVersion(1, 0, 0);
            var build = new ContentArtifactBuilder().Build(new ContentArtifactBuildRequest(
                content,
                graphs,
                Array.Empty<AssetBindingRecord>(),
                new ContentManifestVersion("preview." + validation.Context.InputFingerprint),
                new GameDataVersion(project.Definition.GameDataVersion),
                new GameDataSchemaVersion(project.Definition.SchemaVersion),
                new ContentCompatibility(version, new CompatibilityRange(version, new CompatibilityVersion(2, 0, 0)), new GameDataSchemaVersion(project.Definition.SchemaVersion))));
            var root = Path.GetFullPath(Path.Combine(outputDirectory, validation.Context.InputFingerprint));
            var artifacts = new List<WorkbenchArtifactSummary>();
            foreach (var artifact in build.Artifacts)
            {
                var path = Path.Combine(root, artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, artifact.Bytes);
                artifacts.Add(new WorkbenchArtifactSummary(path, Hash(artifact.Bytes), artifact.Bytes.LongLength));
            }
            var fingerprintPath = Path.Combine(root, "input-fingerprint.txt");
            File.WriteAllText(fingerprintPath, validation.Context.InputFingerprint + "\n", new UTF8Encoding(false));
            artifacts.Add(new WorkbenchArtifactSummary(fingerprintPath, Hash(File.ReadAllBytes(fingerprintPath)), new FileInfo(fingerprintPath).Length));
            var report = new WorkbenchReport(validation.Context, WorkbenchCommandKind.PreviewBuild, validation.Sources, validation.Diagnostics, artifacts, WorkbenchArtifactState.Current);
            var reportPath = Path.Combine(root, "build-report.json");
            File.WriteAllText(reportPath, EncodeReport(report), new UTF8Encoding(false));
            artifacts.Add(new WorkbenchArtifactSummary(reportPath, Hash(File.ReadAllBytes(reportPath)), new FileInfo(reportPath).Length));
            return new WorkbenchReport(validation.Context, WorkbenchCommandKind.PreviewBuild, validation.Sources, validation.Diagnostics, artifacts, WorkbenchArtifactState.Current);
        }
        public WorkbenchReport Validate(ContentProjectFile project, string profileId)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            if (!project.Definition.TryGetProfile(profileId, out var profile)) throw new ArgumentException("The content profile is not declared.", nameof(profileId));
            var baseDirectory = Path.GetDirectoryName(project.ProjectPath) ?? throw new InvalidOperationException("Content project has no directory.");
            var schemaPath = Resolve(baseDirectory, project.Definition.SchemaPath);
            var schema = ReadSchema(schemaPath);
            var sourcePaths = DiscoverSources(baseDirectory, project.Definition.SourceRoots);
            var sources = sourcePaths.Where(path => !IsGraph(path)).Select(CsvContentSource.FromFile).Cast<IContentRowSource>().ToArray();
            var result = new ContentCompiler().Compile(new ContentCompilationRequest(schema, sources));
            var graphResult = new ContentGraphCompiler().Compile(sourcePaths.Where(IsGraph).Select(GraphContentSource.FromFile).SelectMany(item => item.ReadGraphs()));
            var statusResult = new StatusEffectContentCompiler().Compile(sources, graphResult.Graphs.Select(graph => new ContentGraphDocument("compiled", graph.ContentId, graph.GraphTypeId, graph.Nodes, graph.Edges, true)), project.Definition.OperationIds.Select(id => new Weave.Contracts.ContentId(id)));
            var summaries = sourcePaths.Select(path => new WorkbenchSourceSummary(path, IsGraph(path) ? "effectgraph" : "csv", 0, true)).Append(new WorkbenchSourceSummary(schemaPath, "schema", schema.Types.Count, true));
            var diagnostics = result.Diagnostics.Concat(graphResult.Diagnostics).Concat(statusResult.Diagnostics).ToList();
            if (profile.WarningsBlockBuild && diagnostics.Any(item => item.Severity == ContentDiagnosticSeverity.Warning)) diagnostics.Add(new ContentDiagnostic("content.profile.warning_blocked", ContentDiagnosticSeverity.Error, "project", "$profile", project.ProjectPath, "This profile blocks builds with warnings.", "Resolve warnings or select a development profile."));
            return new WorkbenchReport(new WorkbenchContext(project.Definition.ProjectId, profileId, Fingerprint(new[] { schemaPath }.Concat(sourcePaths)), schema.ToolchainVersion), WorkbenchCommandKind.Validate, summaries, diagnostics, Array.Empty<WorkbenchArtifactSummary>(), WorkbenchArtifactState.None);
        }
        private static IEnumerable<string> DiscoverSources(string baseDirectory, IEnumerable<string> roots) => roots.SelectMany(root => Directory.EnumerateFiles(Resolve(baseDirectory, root), "*.csv", SearchOption.AllDirectories)).OrderBy(path => path, StringComparer.Ordinal);
        private static bool IsGraph(string path) => Path.GetFileName(path).EndsWith(".effectgraph.csv", StringComparison.OrdinalIgnoreCase);
        private static string Resolve(string directory, string relative) { var path = Path.GetFullPath(Path.Combine(directory, relative)); if (!path.StartsWith(directory, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Content paths must remain inside the project directory."); return path; }
        private static string Fingerprint(IEnumerable<string> paths) { using var hash = SHA256.Create(); foreach (var path in paths.OrderBy(item => item, StringComparer.Ordinal)) { var bytes = File.ReadAllBytes(path); hash.TransformBlock(bytes, 0, bytes.Length, bytes, 0); } hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0); var builder = new StringBuilder(); foreach (var value in hash.Hash!) builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)); return builder.ToString(); }
        private static string Hash(byte[] bytes) { using var hash = SHA256.Create(); var builder = new StringBuilder(); foreach (var value in hash.ComputeHash(bytes)) builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)); return builder.ToString(); }
        private static string EncodeReport(WorkbenchReport report)
        {
            var root = new JObject
            {
                ["projectId"] = report.Context.ProjectId,
                ["profileId"] = report.Context.ProfileId,
                ["inputFingerprint"] = report.Context.InputFingerprint,
                ["toolchainVersion"] = report.Context.ToolchainVersion,
                ["artifactState"] = report.ArtifactState.ToString(),
                ["diagnostics"] = new JArray(report.Diagnostics.Select(item => new JObject { ["code"] = item.Code, ["severity"] = item.Severity.ToString(), ["source"] = item.Source, ["line"] = item.Line, ["column"] = item.Column, ["contentId"] = item.ContentId, ["fieldPath"] = item.FieldPath, ["graphNodeId"] = item.GraphNodeId, ["message"] = item.Message, ["recommendation"] = item.Recommendation })),
                ["artifacts"] = new JArray(report.Artifacts.Select(item => new JObject { ["location"] = item.Location, ["hash"] = item.Hash, ["byteLength"] = item.ByteLength }))
            };
            return root.ToString(Formatting.None);
        }
        private static ContentSchemaContract ReadSchema(string path) { var root = JObject.Parse(File.ReadAllText(path, new UTF8Encoding(false, true))); var types = new List<ContentTypeSchema>(); foreach (var type in root["schemas"] as JArray ?? throw new InvalidDataException("Schema definitions are required.")) { var fields = new List<ContentFieldSchema>(); foreach (var field in (JArray?)type["fields"] ?? throw new InvalidDataException("Schema fields are required.")) { if (!Enum.TryParse((string?)field["kind"], false, out ContentFieldKind kind)) throw new InvalidDataException("Schema field kind is invalid."); fields.Add(new ContentFieldSchema((string?)field["name"] ?? throw new InvalidDataException(), (int?)field["wireKey"] ?? throw new InvalidDataException(), kind, (bool?)field["required"] ?? false, (decimal?)field["minimum"], (decimal?)field["maximum"], (string?)field["referencedSchema"])); } types.Add(new ContentTypeSchema((string?)type["name"] ?? throw new InvalidDataException(), fields)); } return new ContentSchemaContract((string?)root["toolchainVersion"] ?? throw new InvalidDataException("Schema toolchainVersion is required."), types); }
    }
}
