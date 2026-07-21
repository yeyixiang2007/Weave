#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Weave.Editor.Core
{
    public enum ContentProjectOutputPolicy { PreviewOnly, Publishable }

    public sealed class ContentProjectProfile
    {
        public ContentProjectProfile(string id, ContentProjectOutputPolicy outputPolicy, bool warningsBlockBuild)
        {
            Id = WorkbenchContext.Require(id, nameof(id)); OutputPolicy = outputPolicy; WarningsBlockBuild = warningsBlockBuild;
        }
        public string Id { get; }
        public ContentProjectOutputPolicy OutputPolicy { get; }
        public bool WarningsBlockBuild { get; }
    }

    public sealed class ContentProjectDefinition
    {
        public ContentProjectDefinition(string projectId, string schemaPath, string gameDataVersion, string schemaVersion, IEnumerable<string> sourceRoots, IEnumerable<ContentProjectProfile> profiles, IEnumerable<string>? operationIds = null)
        {
            ProjectId = WorkbenchContext.Require(projectId, nameof(projectId)); SchemaPath = WorkbenchContext.Require(schemaPath, nameof(schemaPath)); GameDataVersion = WorkbenchContext.Require(gameDataVersion, nameof(gameDataVersion)); SchemaVersion = WorkbenchContext.Require(schemaVersion, nameof(schemaVersion));
            SourceRoots = new ReadOnlyCollection<string>((sourceRoots ?? throw new ArgumentNullException(nameof(sourceRoots))).Select(item => WorkbenchContext.Require(item, nameof(sourceRoots))).OrderBy(item => item, StringComparer.Ordinal).ToList());
            Profiles = new ReadOnlyCollection<ContentProjectProfile>((profiles ?? throw new ArgumentNullException(nameof(profiles))).OrderBy(item => item.Id, StringComparer.Ordinal).ToList());
            OperationIds = new ReadOnlyCollection<string>((operationIds ?? Array.Empty<string>()).Select(item => WorkbenchContext.Require(item, nameof(operationIds))).Distinct(StringComparer.Ordinal).OrderBy(item => item, StringComparer.Ordinal).ToList());
            if (SourceRoots.Count == 0 || Profiles.Count == 0) throw new ArgumentException("A content project requires source roots and profiles.");
            if (Profiles.GroupBy(item => item.Id, StringComparer.Ordinal).Any(group => group.Count() != 1)) throw new ArgumentException("Content profile identifiers must be unique.", nameof(profiles));
        }
        public string ProjectId { get; }
        public string SchemaPath { get; }
        public string GameDataVersion { get; }
        public string SchemaVersion { get; }
        public IReadOnlyList<string> SourceRoots { get; }
        public IReadOnlyList<ContentProjectProfile> Profiles { get; }
        public IReadOnlyList<string> OperationIds { get; }
        public bool TryGetProfile(string id, out ContentProjectProfile profile)
        {
            foreach (var candidate in Profiles) if (string.Equals(candidate.Id, id, StringComparison.Ordinal)) { profile = candidate; return true; }
            profile = null!; return false;
        }
    }

    public enum WorkbenchCommandKind { Validate, PreviewBuild, Publish }

    public enum WorkbenchArtifactState { None, Current, Stale }

    public sealed class WorkbenchContext
    {
        public WorkbenchContext(string projectId, string profileId, string inputFingerprint, string toolchainVersion)
        {
            ProjectId = Require(projectId, nameof(projectId));
            ProfileId = Require(profileId, nameof(profileId));
            InputFingerprint = Require(inputFingerprint, nameof(inputFingerprint));
            ToolchainVersion = Require(toolchainVersion, nameof(toolchainVersion));
        }

        public string ProjectId { get; }
        public string ProfileId { get; }
        public string InputFingerprint { get; }
        public string ToolchainVersion { get; }

        internal static string Require(string value, string parameter) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A workbench context value is required.", parameter) : value.Trim();
    }

    public sealed class WorkbenchSourceSummary
    {
        public WorkbenchSourceSummary(string source, string kind, int itemCount, bool changed)
        {
            Source = Require(source, nameof(source));
            Kind = Require(kind, nameof(kind));
            if (itemCount < 0) throw new ArgumentOutOfRangeException(nameof(itemCount));
            ItemCount = itemCount;
            Changed = changed;
        }

        public string Source { get; }
        public string Kind { get; }
        public int ItemCount { get; }
        public bool Changed { get; }

        private static string Require(string value, string parameter) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A source summary value is required.", parameter) : value.Trim();
    }

    public sealed class WorkbenchArtifactSummary
    {
        public WorkbenchArtifactSummary(string location, string hash, long byteLength)
        {
            Location = Require(location, nameof(location));
            Hash = Require(hash, nameof(hash));
            if (byteLength < 0) throw new ArgumentOutOfRangeException(nameof(byteLength));
            ByteLength = byteLength;
        }

        public string Location { get; }
        public string Hash { get; }
        public long ByteLength { get; }

        private static string Require(string value, string parameter) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("An artifact summary value is required.", parameter) : value.Trim();
    }

    public sealed class WorkbenchReport
    {
        public WorkbenchReport(
            WorkbenchContext context,
            WorkbenchCommandKind command,
            IEnumerable<WorkbenchSourceSummary> sources,
            IEnumerable<ContentDiagnostic> diagnostics,
            IEnumerable<WorkbenchArtifactSummary> artifacts,
            WorkbenchArtifactState artifactState)
        {
            Context = context ?? throw new ArgumentNullException(nameof(context));
            Command = command;
            Sources = new ReadOnlyCollection<WorkbenchSourceSummary>((sources ?? throw new ArgumentNullException(nameof(sources))).OrderBy(item => item.Source, StringComparer.Ordinal).ToList());
            Diagnostics = new ReadOnlyCollection<ContentDiagnostic>((diagnostics ?? throw new ArgumentNullException(nameof(diagnostics))).OrderBy(item => item.Severity).ThenBy(item => item.Code, StringComparer.Ordinal).ThenBy(item => item.Source, StringComparer.Ordinal).ToList());
            Artifacts = new ReadOnlyCollection<WorkbenchArtifactSummary>((artifacts ?? throw new ArgumentNullException(nameof(artifacts))).OrderBy(item => item.Location, StringComparer.Ordinal).ToList());
            ArtifactState = artifactState;
        }

        public WorkbenchContext Context { get; }
        public WorkbenchCommandKind Command { get; }
        public IReadOnlyList<WorkbenchSourceSummary> Sources { get; }
        public IReadOnlyList<ContentDiagnostic> Diagnostics { get; }
        public IReadOnlyList<WorkbenchArtifactSummary> Artifacts { get; }
        public WorkbenchArtifactState ArtifactState { get; }
        public bool IsValid => Diagnostics.All(item => item.Severity != ContentDiagnosticSeverity.Error);
        public bool CanPreview => IsValid;
        public bool CanPublish => IsValid && ArtifactState == WorkbenchArtifactState.Current;
    }

    public interface IWorkbenchProject
    {
        string ProjectId { get; }
        IReadOnlyList<string> ProfileIds { get; }
        WorkbenchContext CreateContext(string profileId);
        WorkbenchReport Run(WorkbenchContext context, WorkbenchCommandKind command);
    }

    public sealed class WorkbenchProjectRegistry
    {
        private readonly Dictionary<string, IWorkbenchProject> _projects = new Dictionary<string, IWorkbenchProject>(StringComparer.Ordinal);

        public IReadOnlyList<IWorkbenchProject> Projects => new ReadOnlyCollection<IWorkbenchProject>(_projects.Values.OrderBy(item => item.ProjectId, StringComparer.Ordinal).ToList());

        public void Register(IWorkbenchProject project)
        {
            if (project == null) throw new ArgumentNullException(nameof(project));
            if (string.IsNullOrWhiteSpace(project.ProjectId)) throw new ArgumentException("A workbench project identifier is required.", nameof(project));
            if (project.ProfileIds == null || project.ProfileIds.Count == 0 || project.ProfileIds.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException("A workbench project must declare profiles.", nameof(project));
            if (!_projects.TryAdd(project.ProjectId, project)) throw new InvalidOperationException("Workbench project identifiers must be unique.");
        }

        public bool TryGet(string projectId, out IWorkbenchProject project) => _projects.TryGetValue(projectId, out project!);
    }
}
