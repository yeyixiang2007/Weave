#nullable enable

using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using Weave.Editor.Automation.Contracts;
using Weave.Unity.Editor.Automation;

namespace Weave.Tests
{
    public sealed class EditorAutomationUnityIntegrationTests
    {
        // These tests exercise the actual Editor scheduler and Undo/AssetDatabase boundaries.
        [UnityTest]
        public IEnumerator MainThreadTool_RoutesBackgroundInvocationToEditorThread()
        {
            var mainThreadId = Thread.CurrentThread.ManagedThreadId;
            var inner = new ThreadCapturingTool();
            var tool = new UnityMainThreadTool(inner, mainThreadId);
            var invocation = new EditorToolInvocation(inner.Descriptor.ToolId, inner.Descriptor.ToolVersion, "{}", "main-thread", inner.Descriptor.DescriptorHash);
            var task = Task.Factory.StartNew(() => tool.InvokeAsync(invocation, CancellationToken.None)).Unwrap();

            yield return new WaitUntil(() => task.IsCompleted);

            Assert.That(task.Result.Succeeded, Is.True);
            Assert.That(inner.InvocationThreadId, Is.EqualTo(mainThreadId));
        }

        [Test]
        public void MainThreadTool_PreCancelledInvocationDoesNotReachUnityTool()
        {
            var inner = new ThreadCapturingTool();
            var tool = new UnityMainThreadTool(inner, Thread.CurrentThread.ManagedThreadId);
            var invocation = new EditorToolInvocation(inner.Descriptor.ToolId, inner.Descriptor.ToolVersion, "{}", "cancelled", inner.Descriptor.DescriptorHash);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var result = tool.InvokeAsync(invocation, cancellation.Token).GetAwaiter().GetResult();

            Assert.That(result.Outcome, Is.EqualTo(AutomationOutcome.Cancelled));
            Assert.That(inner.InvocationThreadId, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator MutationTools_RevertOnlyInvocationOwnedChanges()
        {
            var folder = "Assets/Generated/Automation/EditorAutomationTests";
            if (!AssetDatabase.IsValidFolder("Assets/Generated")) AssetDatabase.CreateFolder("Assets", "Generated");
            if (!AssetDatabase.IsValidFolder("Assets/Generated/Automation")) AssetDatabase.CreateFolder("Assets/Generated", "Automation");
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Generated/Automation", "EditorAutomationTests");
            var scenePath = folder + "/" + Guid.NewGuid().ToString("N") + ".unity";
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, scenePath);
            var sceneGuid = AssetDatabase.AssetPathToGUID(scenePath);
            string? protectedPath = null;

            try
            {
                var created = Invoke("scene.create-game-object", Payload("sceneGuid", sceneGuid, "expectedRevision", Revision(scenePath), "name", "UndoSubject"));
                var createdId = RequiredPayloadValue(created, "globalObjectId");
                Assert.That(Invoke("scene.revert-invocation", Payload("undoToken", RequiredPayloadValue(created, "undoToken"))).Succeeded, Is.True);
                Assert.That(ResolveGlobalObjectId(createdId), Is.Null);

                var recreated = Invoke("scene.create-game-object", Payload("sceneGuid", sceneGuid, "expectedRevision", Revision(scenePath), "name", "ComponentSubject"));
                var recreatedId = RequiredPayloadValue(recreated, "globalObjectId");
                var component = Invoke("component.add", Payload("sceneGuid", sceneGuid, "expectedRevision", Revision(scenePath), "gameObjectGlobalId", recreatedId, "componentType", "BoxCollider"));
                var componentId = RequiredPayloadValue(component, "globalObjectId");
                Assert.That(Invoke("scene.revert-invocation", Payload("undoToken", RequiredPayloadValue(component, "undoToken"))).Succeeded, Is.True);
                Assert.That(ResolveGlobalObjectId(componentId), Is.Null);

                var collider = Invoke("component.add", Payload("sceneGuid", sceneGuid, "expectedRevision", Revision(scenePath), "gameObjectGlobalId", recreatedId, "componentType", "BoxCollider"));
                var colliderId = RequiredPayloadValue(collider, "globalObjectId");
                var changed = Invoke("component.set-property", Payload("sceneGuid", sceneGuid, "expectedRevision", Revision(scenePath), "componentGlobalId", colliderId, "property", "isTrigger", "value", true));
                Assert.That(Invoke("scene.revert-invocation", Payload("undoToken", RequiredPayloadValue(changed, "undoToken"))).Succeeded, Is.True);
                var resolved = ResolveGlobalObjectId(colliderId) as Collider;
                Assert.That(resolved, Is.Not.Null);
                Assert.That(resolved!.isTrigger, Is.False);

                var asset = Invoke("asset.create-folder", Payload("folderName", "revert-" + Guid.NewGuid().ToString("N")));
                var assetPath = RequiredPayloadValue(asset, "path");
                Assert.That(AssetDatabase.IsValidFolder(assetPath), Is.True);
                Assert.That(Invoke("asset.revert-invocation", Payload("undoToken", RequiredPayloadValue(asset, "undoToken"))).Succeeded, Is.True);
                Assert.That(AssetDatabase.IsValidFolder(assetPath), Is.False);

                var protectedAsset = Invoke("asset.create-folder", Payload("folderName", "ownership-" + Guid.NewGuid().ToString("N")));
                protectedPath = RequiredPayloadValue(protectedAsset, "path");
                AssetDatabase.CreateFolder(protectedPath, "later-change");
                var protectedRevert = UnityEditorAutomationGateway.Current.InvokeAsync(new EditorToolInvocation("asset.revert-invocation", Describe("asset.revert-invocation").ToolVersion, Payload("undoToken", RequiredPayloadValue(protectedAsset, "undoToken")), Guid.NewGuid().ToString("N"), Describe("asset.revert-invocation").DescriptorHash), CancellationToken.None).GetAwaiter().GetResult();
                Assert.That(protectedRevert.Outcome, Is.EqualTo(AutomationOutcome.Rejected));
                Assert.That(AssetDatabase.IsValidFolder(protectedPath), Is.True);
                AssetDatabase.DeleteAsset(protectedPath);
                protectedPath = null;
            }
            finally
            {
                AssetDatabase.DeleteAsset(scenePath);
                if (!string.IsNullOrEmpty(protectedPath)) AssetDatabase.DeleteAsset(protectedPath);
                AssetDatabase.Refresh();
            }

            yield return null;
        }

        [Test]
        public void AutomationWindows_OpenThroughTheirPublicEntryPoints()
        {
            AutomationToolBrowserWindow.Open();
            McpSessionMonitorWindow.Open();
            Assert.That(EditorWindow.HasOpenInstances<AutomationToolBrowserWindow>(), Is.True);
            Assert.That(EditorWindow.HasOpenInstances<McpSessionMonitorWindow>(), Is.True);
            foreach (var window in UnityEngine.Resources.FindObjectsOfTypeAll<AutomationToolBrowserWindow>()) window.Close();
            foreach (var window in UnityEngine.Resources.FindObjectsOfTypeAll<McpSessionMonitorWindow>()) window.Close();
        }

        private static EditorToolResult Invoke(string toolId, string payload)
        {
            var descriptor = Describe(toolId);
            var result = UnityEditorAutomationGateway.Current.InvokeAsync(new EditorToolInvocation(toolId, descriptor.ToolVersion, payload, Guid.NewGuid().ToString("N"), descriptor.DescriptorHash), CancellationToken.None).GetAwaiter().GetResult();
            Assert.That(result.Succeeded, Is.True, result.Message);
            return result;
        }

        private static EditorToolDescriptor Describe(string toolId)
        {
            Assert.That(UnityEditorAutomationGateway.Current.TryDescribe(toolId, out var descriptor), Is.True, toolId + " must be registered.");
            return descriptor;
        }

        private static string Payload(params object[] fields)
        {
            var values = new string[fields.Length / 2];
            for (var index = 0; index < fields.Length; index += 2)
            {
                var name = (string)fields[index];
                var value = fields[index + 1];
                values[index / 2] = "\"" + name + "\":" + (value is bool boolean ? boolean.ToString().ToLowerInvariant() : "\"" + Escape((string)value) + "\"");
            }
            return "{" + string.Join(",", values) + "}";
        }

        private static string RequiredPayloadValue(EditorToolResult result, string name)
        {
            var match = Regex.Match(result.Payload, "\\\"" + Regex.Escape(name) + "\\\":\\\"(?<value>(?:\\\\.|[^\\\"])*)\\\"");
            Assert.That(match.Success, Is.True, "Result payload must contain " + name + ".");
            return Regex.Unescape(match.Groups["value"].Value);
        }

        private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

        private static UnityEngine.Object? ResolveGlobalObjectId(string value)
        {
            Assert.That(GlobalObjectId.TryParse(value, out var globalObjectId), Is.True, "Result must contain a valid GlobalObjectId.");
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalObjectId);
        }

        private static string Revision(string scenePath) => AssetDatabase.GetAssetDependencyHash(scenePath).ToString();

        private sealed class ThreadCapturingTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("test.main-thread", "1.0.0", "{}", "{}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "test.main-thread@1.0.0");
            public int InvocationThreadId { get; private set; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                InvocationThreadId = Thread.CurrentThread.ManagedThreadId;
                return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "OK", "{}", invocation.CorrelationId));
            }
        }
    }
}
