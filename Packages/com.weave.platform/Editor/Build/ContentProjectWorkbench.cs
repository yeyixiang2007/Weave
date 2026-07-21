#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Weave.Editor.Core;

namespace Weave.Editor.Build
{
    /// <summary>Workbench adapter that delegates every command to the shared ContentBuildRunner.</summary>
    public sealed class ContentProjectWorkbench : IWorkbenchProject
    {
        private readonly ContentProjectFile _project;
        private readonly ContentBuildRunner _runner;
        private readonly string _previewRoot;

        public ContentProjectWorkbench(ContentProjectFile project, string previewRoot, ContentBuildRunner? runner = null)
        {
            _project = project ?? throw new ArgumentNullException(nameof(project));
            _runner = runner ?? new ContentBuildRunner();
            _previewRoot = Path.GetFullPath(previewRoot ?? throw new ArgumentNullException(nameof(previewRoot)));
            ProfileIds = _project.Definition.Profiles.Select(item => item.Id).ToArray();
        }

        public string ProjectId => _project.Definition.ProjectId;
        public IReadOnlyList<string> ProfileIds { get; }

        public WorkbenchContext CreateContext(string profileId)
        {
            var report = _runner.Validate(_project, profileId);
            return report.Context;
        }

        public WorkbenchReport Run(WorkbenchContext context, WorkbenchCommandKind command)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!string.Equals(context.ProjectId, ProjectId, StringComparison.Ordinal)) throw new ArgumentException("Workbench context targets another project.", nameof(context));
            return command == WorkbenchCommandKind.Validate
                ? _runner.Validate(_project, context.ProfileId)
                : _runner.BuildPreview(_project, context.ProfileId, _previewRoot);
        }
    }
}
