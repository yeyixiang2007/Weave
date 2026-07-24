#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityPrefabTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new InspectTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new OpenStageTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new InstantiateTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new CreateVariantTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SetPropertyOverrideTool(), mainThreadId));
        }

        private static GameObject LoadPrefab(string guid)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid); var prefab = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.NotAPrefab) throw new InvalidOperationException("The requested Asset is not a Prefab."); return prefab;
        }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }

        private sealed class InspectTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("prefab.inspect", "1.0.0", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode", "prefab.inspect@1.0.0");
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { var payload = JObject.Parse(invocation.Payload); RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var prefab = LoadPrefab(guid); var path = AssetDatabase.GUIDToAssetPath(guid); var components = prefab.GetComponentsInChildren<Component>(true).Where(component => component != null).Select(component => component.GetType().FullName).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray(); var result = new { assetGuid = guid, path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), prefabAssetType = PrefabUtility.GetPrefabAssetType(prefab).ToString(), rootName = prefab.name, objectCount = prefab.GetComponentsInChildren<Transform>(true).Length, componentTypes = components, dependencies = AssetDatabase.GetDependencies(path, false).Select(AssetDatabase.AssetPathToGUID).Where(value => !string.IsNullOrEmpty(value)).ToArray() }; return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Prefab inspected.", JsonConvert.SerializeObject(result), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class OpenStageTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("prefab.open-stage", "1.0.0", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.External, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode", "prefab.open-stage@1.0.0", AutomationEffects.SessionState, AutomationIdempotency.Update, AutomationConfirmation.Direct);
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { var payload = JObject.Parse(invocation.Payload); RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var prefab = LoadPrefab(guid); if (!AssetDatabase.OpenAsset(prefab)) return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, "Unity did not open the Prefab Stage.", "{}", invocation.CorrelationId)); return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Prefab Stage open requested.", JsonConvert.SerializeObject(new { assetGuid = guid }), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class InstantiateTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("prefab.instantiate", "1.0.0", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"parentGlobalObjectId\":{\"type\":[\"string\",\"null\"]}},\"required\":[\"assetGuid\",\"sceneGuid\",\"expectedRevision\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and loaded Scene", "prefab.instantiate@1.0.0", AutomationEffects.None, AutomationIdempotency.Create, AutomationConfirmation.Direct);
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var payload = JObject.Parse(invocation.Payload); RequireOnly(payload, "assetGuid", "sceneGuid", "expectedRevision", "parentGlobalObjectId"); var prefab = LoadPrefab(RequiredString(payload, "assetGuid")); var sceneGuid = RequiredString(payload, "sceneGuid"); var scenePath = AssetDatabase.GUIDToAssetPath(sceneGuid); var scene = SceneManager.GetSceneByPath(scenePath); if (string.IsNullOrEmpty(scenePath) || !scene.IsValid() || !scene.isLoaded) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The requested Scene is not loaded.", invocation.CorrelationId)); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(scenePath).ToString(), StringComparison.Ordinal)) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The Scene changed after inspection.", invocation.CorrelationId));
                    Transform? parentTransform = null; var parentId = payload.Value<string>("parentGlobalObjectId"); if (!string.IsNullOrWhiteSpace(parentId)) { if (!GlobalObjectId.TryParse(parentId, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is GameObject parent) || parent.scene != scene) throw new ArgumentException("parentGlobalObjectId is invalid or belongs to another Scene.", "parentGlobalObjectId"); parentTransform = parent.transform; }
                    Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName(Descriptor.ToolId); var instance = PrefabUtility.InstantiatePrefab(prefab, scene) as GameObject ?? throw new InvalidOperationException("Unity did not instantiate the Prefab."); Undo.RegisterCreatedObjectUndo(instance, "Weave instantiate Prefab"); if (parentTransform != null) Undo.SetTransformParent(instance.transform, parentTransform, "Weave parent Prefab instance"); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group); var token = UnitySceneMutationTools.RecordUndoToken(group); return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Prefab instantiated.", JsonConvert.SerializeObject(new { sceneGuid, globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(instance).ToString(), undoToken = token, dirty = true, saveRequired = true }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class CreateVariantTool : IEditorTool
        {
            private const string ApprovedRoot = "Assets/Generated/Automation/Prefabs";
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("prefab.create-variant", "1.0.0", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"variantName\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"variantName\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.AssetWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and stable AssetDatabase", "prefab.create-variant@1.0.0", AutomationEffects.None, AutomationIdempotency.Create, AutomationConfirmation.Direct);
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                GameObject? instance = null;
                Scene previewScene = default;
                try
                {
                    var payload = JObject.Parse(invocation.Payload); RequireOnly(payload, "assetGuid", "variantName"); var sourceGuid = RequiredString(payload, "assetGuid"); var prefab = LoadPrefab(sourceGuid); var name = RequiredString(payload, "variantName"); if (name.IndexOfAny(new[] { '/', '\\' }) >= 0 || name == "." || name == "..") throw new ArgumentException("variantName must be one safe path segment.", "variantName"); EnsureFolder(ApprovedRoot); var path = ApprovedRoot + "/" + name + ".prefab"; if (AssetDatabase.LoadMainAssetAtPath(path) != null) return Task.FromResult(EditorToolResult.Rejected("would_overwrite", "The approved Prefab path already exists.", invocation.CorrelationId)); previewScene = EditorSceneManager.NewPreviewScene(); instance = PrefabUtility.InstantiatePrefab(prefab, previewScene) as GameObject ?? throw new InvalidOperationException("Unity did not instantiate the source Prefab."); var variant = PrefabUtility.SaveAsPrefabAsset(instance, path, out var succeeded); if (!succeeded || variant == null) throw new InvalidOperationException("Unity did not create the Prefab variant."); var undoToken = UnitySceneMutationTools.RecordAssetUndoToken(path); return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Prefab variant created.", JsonConvert.SerializeObject(new { sourceGuid, assetGuid = AssetDatabase.AssetPathToGUID(path), path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), undoToken }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, exception.Message, "{}", invocation.CorrelationId)); }
                finally { if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene); else if (instance != null) UnityEngine.Object.DestroyImmediate(instance); }
            }
            private static void EnsureFolder(string path) { var parts = path.Split('/'); var current = parts[0]; for (var index = 1; index < parts.Length; index++) { var next = current + "/" + parts[index]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[index]); current = next; } }
        }

        private sealed class SetPropertyOverrideTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("prefab.set-property-override", "1.0.0", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"property\":{\"enum\":[\"active\",\"transform.localPosition\",\"transform.localEulerAngles\",\"transform.localScale\",\"renderer.enabled\"]},\"value\":{}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"property\",\"value\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode, loaded Scene, and Prefab instance", "prefab.set-property-override@1.0.0", AutomationEffects.None, AutomationIdempotency.Update, AutomationConfirmation.Direct);
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var payload = JObject.Parse(invocation.Payload); RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "property", "value"); var sceneGuid = RequiredString(payload, "sceneGuid"); var path = AssetDatabase.GUIDToAssetPath(sceneGuid); var scene = SceneManager.GetSceneByPath(path); if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("The requested Scene is not loaded."); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The Scene changed after inspection.", invocation.CorrelationId)); if (!GlobalObjectId.TryParse(RequiredString(payload, "globalObjectId"), out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is GameObject target) || target.scene != scene) throw new ArgumentException("globalObjectId must resolve to a GameObject in the requested Scene.", "globalObjectId"); if (!PrefabUtility.IsPartOfPrefabInstance(target)) throw new ArgumentException("The target is not part of a Prefab instance.", "globalObjectId");
                    Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup(); var property = RequiredString(payload, "property"); var value = payload["value"] ?? throw new ArgumentException("value is required.", "value"); UnityEngine.Object changed;
                    switch (property) { case "active": Undo.RecordObject(target, "Weave set Prefab override"); target.SetActive(value.Value<bool>()); changed = target; break; case "transform.localPosition": Undo.RecordObject(target.transform, "Weave set Prefab override"); target.transform.localPosition = value.ToObject<Vector3>(); changed = target.transform; break; case "transform.localEulerAngles": Undo.RecordObject(target.transform, "Weave set Prefab override"); target.transform.localEulerAngles = value.ToObject<Vector3>(); changed = target.transform; break; case "transform.localScale": Undo.RecordObject(target.transform, "Weave set Prefab override"); target.transform.localScale = value.ToObject<Vector3>(); changed = target.transform; break; case "renderer.enabled": var renderer = target.GetComponent<Renderer>() ?? throw new ArgumentException("The target has no Renderer.", "globalObjectId"); Undo.RecordObject(renderer, "Weave set Prefab override"); renderer.enabled = value.Value<bool>(); changed = renderer; break; default: throw new ArgumentException("property is not registered.", "property"); }
                    PrefabUtility.RecordPrefabInstancePropertyModifications(changed); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group); var token = UnitySceneMutationTools.RecordUndoToken(group); return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Prefab property override set.", JsonConvert.SerializeObject(new { sceneGuid, globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(target).ToString(), property, dirty = true, saveRequired = true, undoToken = token }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
