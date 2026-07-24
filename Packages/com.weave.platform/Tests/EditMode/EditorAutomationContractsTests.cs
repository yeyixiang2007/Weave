#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Tests
{
    public sealed class EditorAutomationContractsTests
    {
        [Test]
        public async Task Registry_ListsAndInvokesAnExplicitlyRegisteredTool()
        {
            var registry = new EditorToolRegistry();
            var tool = new FixedTool("editor.status");
            registry.Register(tool);

            var descriptor = registry.ListTools().Single();
            var result = await registry.InvokeAsync(new EditorToolInvocation(descriptor.ToolId, descriptor.ToolVersion, "{}", "trace-1", descriptor.DescriptorHash), CancellationToken.None);

            Assert.That(result.Succeeded, Is.True);
            Assert.That(tool.InvocationCount, Is.EqualTo(1));
        }

        [Test]
        public async Task Registry_RejectsUnknownToolsBeforeDispatch()
        {
            var result = await new EditorToolRegistry().InvokeAsync(new EditorToolInvocation("shell.execute", "1.0.0", "{}", "trace-2", "unknown"), CancellationToken.None);

            Assert.That(result.Outcome, Is.EqualTo(AutomationOutcome.Rejected));
            Assert.That(result.ErrorCode, Is.EqualTo(AutomationErrorCodes.ToolUnavailable));
        }

        [Test]
        public async Task Registry_RejectsDescriptorMismatchesBeforeDispatch()
        {
            var registry = new EditorToolRegistry();
            var tool = new FixedTool("editor.status");
            registry.Register(tool);

            var result = await registry.InvokeAsync(new EditorToolInvocation("editor.status", "2.0.0", "{}", "trace-3", "wrong"), CancellationToken.None);

            Assert.That(result.ErrorCode, Is.EqualTo(AutomationErrorCodes.DescriptorMismatch));
            Assert.That(tool.InvocationCount, Is.EqualTo(0));
        }

        [Test]
        public async Task Registry_ProfileCannotExposeDisallowedAccess()
        {
            var policy = new AutomationProfilePolicy(AutomationProfileId.Standard, new[] { AutomationAccess.ReadOnly }, AutomationMaturity.Experimental);
            var registry = new EditorToolRegistry(policy);
            var tool = new FixedTool("project.write", AutomationAccess.ProjectWrite);
            registry.Register(tool);

            var result = await registry.InvokeAsync(new EditorToolInvocation("project.write", "1.0.0", "{}", "trace-4", "project.write@1.0.0"), CancellationToken.None);

            Assert.That(registry.ListTools(), Is.Empty);
            Assert.That(result.ErrorCode, Is.EqualTo(AutomationErrorCodes.PermissionDenied));
            Assert.That(tool.InvocationCount, Is.EqualTo(0));
        }

        [Test]
        public void ProductionAndReleasePoliciesRejectUnqualifiedOrSceneWriteTools()
        {
            var experimentalScene = new EditorToolDescriptor("scene.write", "1.0.0", "{}", "{}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "scene.write@1.0.0");
            var qualifiedScene = new EditorToolDescriptor("scene.qualified", "1.0.0", "{}", "{}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Qualified, "Any", "scene.qualified@1.0.0");

            Assert.That(AutomationProfilePolicy.Production.Allows(experimentalScene), Is.False);
            Assert.That(AutomationProfilePolicy.Production.Allows(qualifiedScene), Is.True);
            Assert.That(AutomationProfilePolicy.Release.Allows(qualifiedScene), Is.False);
        }

        [Test]
        public void ProfilePoliciesRejectEffectsOutsideTheirDeclaredBoundary()
        {
            var networkTool = new EditorToolDescriptor("release.publish", "1.0.0", "{}", "{}", AutomationAccess.External, AutomationRisk.Privileged, AutomationMaturity.Qualified, "Release", "release.publish@1.0.0", AutomationEffects.Network | AutomationEffects.Secrets, AutomationIdempotency.Job, AutomationConfirmation.ExplicitRequired, TimeSpan.FromMinutes(5));
            var processTool = new EditorToolDescriptor("build.create-player", "1.0.0", "{}", "{}", AutomationAccess.External, AutomationRisk.Privileged, AutomationMaturity.Qualified, "EditMode", "build.create-player@1.0.0", AutomationEffects.Process | AutomationEffects.LongRunning, AutomationIdempotency.Job, AutomationConfirmation.ExplicitRequired, TimeSpan.FromMinutes(10));

            Assert.That(AutomationProfilePolicy.Standard.Allows(networkTool), Is.False);
            Assert.That(AutomationProfilePolicy.Production.Allows(processTool), Is.False);
            Assert.That(AutomationProfilePolicy.Release.Allows(networkTool), Is.True);
            Assert.That(AutomationProfilePolicy.Release.Allows(processTool), Is.True);
        }

        [Test]
        public void DescriptorSchemasAreJsonObjectsAndToolIdsUseStableLowercaseSegments()
        {
            var descriptors = new[]
            {
                new EditorToolDescriptor("editor.status", "1.0.0", "{\"type\":\"object\"}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "editor.status@1.0.0"),
                new EditorToolDescriptor("scene.create-game-object", "1.0.0", "{\"type\":\"object\"}", "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode", "scene.create-game-object@1.0.0")
            };

            foreach (var descriptor in descriptors)
            {
                Assert.That(descriptor.InputSchema.TrimStart(), Does.StartWith("{"));
                Assert.That(descriptor.InputSchema, Does.Contain("\"type\":\"object\""));
                Assert.That(descriptor.OutputSchema.TrimStart(), Does.StartWith("{"));
                Assert.That(descriptor.OutputSchema, Does.Contain("\"type\":\"object\""));
                Assert.That(descriptor.ToolId, Does.Match("^[a-z]+(?:[.-][a-z]+)*$"));
            }
        }

        private sealed class FixedTool : IEditorTool
        {
            public FixedTool(string toolId, AutomationAccess access = AutomationAccess.ReadOnly) { Descriptor = new EditorToolDescriptor(toolId, "1.0.0", "{}", "{}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", toolId + "@1.0.0"); }
            public EditorToolDescriptor Descriptor { get; }
            public int InvocationCount { get; private set; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken) { InvocationCount++; return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "OK", "{}", invocation.CorrelationId)); }
        }
    }
}
