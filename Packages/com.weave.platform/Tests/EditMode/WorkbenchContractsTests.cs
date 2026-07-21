#nullable enable

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Weave.Editor.Core;

namespace Weave.Tests.EditMode
{
    [TestFixture]
    public sealed class WorkbenchContractsTests
    {
        [Test]
        public void ReportOrdersEvidenceAndBlocksPublishForStaleArtifacts()
        {
            var report = new WorkbenchReport(new WorkbenchContext("tower-defense", "preview", "abc", "1"), WorkbenchCommandKind.PreviewBuild,
                new[] { new WorkbenchSourceSummary("z.csv", "table", 1, false), new WorkbenchSourceSummary("a.csv", "table", 2, true) },
                Array.Empty<ContentDiagnostic>(), new[] { new WorkbenchArtifactSummary("z.bin", "z", 1), new WorkbenchArtifactSummary("a.bin", "a", 2) }, WorkbenchArtifactState.Stale);

            Assert.That(report.IsValid, Is.True);
            Assert.That(report.CanPreview, Is.True);
            Assert.That(report.CanPublish, Is.False);
            Assert.That(report.Sources[0].Source, Is.EqualTo("a.csv"));
            Assert.That(report.Artifacts[0].Location, Is.EqualTo("a.bin"));
        }

        [Test]
        public void RegistryRejectsDuplicateProjectIdentifiers()
        {
            var registry = new WorkbenchProjectRegistry();
            registry.Register(new TestProject("content"));

            Assert.That(() => registry.Register(new TestProject("content")), Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void ContentProjectProfilesAreDeclaredAndResolvedWithoutUnityState()
        {
            var definition = new ContentProjectDefinition("tower-defense", "Content/schema.json", "tower-data", "tower-schema", new[] { "Content/Tables", "Content/Graphs" }, new[]
            {
                new ContentProjectProfile("preview", ContentProjectOutputPolicy.PreviewOnly, false),
                new ContentProjectProfile("release", ContentProjectOutputPolicy.Publishable, true)
            });

            Assert.That(definition.TryGetProfile("release", out var release), Is.True);
            Assert.That(release.WarningsBlockBuild, Is.True);
            Assert.That(release.OutputPolicy, Is.EqualTo(ContentProjectOutputPolicy.Publishable));
        }

        private sealed class TestProject : IWorkbenchProject
        {
            public TestProject(string projectId) { ProjectId = projectId; }
            public string ProjectId { get; }
            public IReadOnlyList<string> ProfileIds { get; } = new[] { "preview" };
            public WorkbenchContext CreateContext(string profileId) => new WorkbenchContext(ProjectId, profileId, "test", "test");
            public WorkbenchReport Run(WorkbenchContext context, WorkbenchCommandKind command) => throw new NotSupportedException();
        }
    }
}
