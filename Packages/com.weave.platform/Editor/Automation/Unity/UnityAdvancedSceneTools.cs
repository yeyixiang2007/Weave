#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityAdvancedSceneTools
    {
        private delegate UnityEngine.Object Mutation(JObject payload, Scene scene);

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "game-object.set-static-flags", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"flags\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":16,\"uniqueItems\":true}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"flags\"],\"additionalProperties\":false}", SetStaticFlags);
            Register(registry, mainThreadId, "transform.align-to-object", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"sourceGlobalObjectId\":{\"type\":\"string\"},\"position\":{\"type\":\"boolean\"},\"rotation\":{\"type\":\"boolean\"},\"scale\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"sourceGlobalObjectId\",\"position\",\"rotation\",\"scale\"],\"additionalProperties\":false}", AlignTransform);
            Register(registry, mainThreadId, "transform.snap", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectIds\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":100},\"grid\":{\"type\":\"object\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectIds\",\"grid\"],\"additionalProperties\":false}", SnapTransforms);
            Register(registry, mainThreadId, "rect-transform.set-layout", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"anchorMin\":{\"type\":\"object\"},\"anchorMax\":{\"type\":\"object\"},\"pivot\":{\"type\":\"object\"},\"anchoredPosition\":{\"type\":\"object\"},\"sizeDelta\":{\"type\":\"object\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"anchorMin\",\"anchorMax\",\"pivot\",\"anchoredPosition\",\"sizeDelta\"],\"additionalProperties\":false}", SetRectLayout);
            Register(registry, mainThreadId, "rect-transform.copy-layout", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"sourceGlobalObjectId\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"sourceGlobalObjectId\"],\"additionalProperties\":false}", CopyRectLayout);
            Register(registry, mainThreadId, "component.patch-properties", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"},\"enabled\":{\"type\":\"boolean\"},\"isTrigger\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\"],\"additionalProperties\":false}", PatchComponent);
            Register(registry, mainThreadId, "component.copy-values", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"},\"sourceComponentGlobalId\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\",\"sourceComponentGlobalId\"],\"additionalProperties\":false}", CopyComponentValues);
            Register(registry, mainThreadId, "component.bind-reference", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"},\"propertyPath\":{\"type\":\"string\"},\"referenceGlobalId\":{\"type\":[\"string\",\"null\"]}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\",\"propertyPath\"],\"additionalProperties\":false}", BindReference);
            Register(registry, mainThreadId, "component.reorder", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"},\"direction\":{\"enum\":[\"Up\",\"Down\"]},\"steps\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":32}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\",\"direction\",\"steps\"],\"additionalProperties\":false}", ReorderComponent);
        }

        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, string schema, Mutation mutation) => registry.Register(new UnityMainThreadTool(new Tool(id, schema, mutation), mainThreadId));

        private static UnityEngine.Object SetStaticFlags(JObject payload, Scene scene)
        {
            var target = ResolveInScene<GameObject>(RequiredString(payload, "globalObjectId"), scene); var values = payload["flags"] as JArray ?? throw new ArgumentException("flags is required.", "flags"); if (values.Count > 16) throw new ArgumentException("flags exceeds the maximum item count.", "flags"); StaticEditorFlags flags = 0; foreach (var value in values) { if (!Enum.TryParse(value.Value<string>(), out StaticEditorFlags flag)) throw new ArgumentException("A static flag is invalid.", "flags"); flags |= flag; } Undo.RecordObject(target, "Weave set static flags"); GameObjectUtility.SetStaticEditorFlags(target, flags); return target;
        }

        private static UnityEngine.Object AlignTransform(JObject payload, Scene scene)
        {
            var target = ResolveInScene<GameObject>(RequiredString(payload, "globalObjectId"), scene).transform; var source = ResolveInScene<GameObject>(RequiredString(payload, "sourceGlobalObjectId"), scene).transform; Undo.RecordObject(target, "Weave align Transform"); if (RequiredBool(payload, "position")) target.position = source.position; if (RequiredBool(payload, "rotation")) target.rotation = source.rotation; if (RequiredBool(payload, "scale")) target.localScale = source.localScale; return target;
        }

        private static UnityEngine.Object SnapTransforms(JObject payload, Scene scene)
        {
            var ids = payload["globalObjectIds"] as JArray ?? throw new ArgumentException("globalObjectIds is required.", "globalObjectIds"); if (ids.Count == 0 || ids.Count > 100) throw new ArgumentException("globalObjectIds must contain between 1 and 100 targets.", "globalObjectIds"); var grid = Vector3Value(payload, "grid"); if (grid.x <= 0 || grid.y <= 0 || grid.z <= 0) throw new ArgumentException("Grid values must be positive.", "grid"); Transform? first = null; foreach (var id in ids) { var transform = ResolveInScene<GameObject>(id.Value<string>() ?? string.Empty, scene).transform; first ??= transform; Undo.RecordObject(transform, "Weave snap Transform"); var p = transform.position; transform.position = new Vector3(Mathf.Round(p.x / grid.x) * grid.x, Mathf.Round(p.y / grid.y) * grid.y, Mathf.Round(p.z / grid.z) * grid.z); } return first!;
        }

        private static UnityEngine.Object SetRectLayout(JObject payload, Scene scene)
        {
            var rect = ResolveInScene<RectTransform>(RequiredString(payload, "globalObjectId"), scene); Undo.RecordObject(rect, "Weave set RectTransform layout"); rect.anchorMin = Vector2Value(payload, "anchorMin"); rect.anchorMax = Vector2Value(payload, "anchorMax"); rect.pivot = Vector2Value(payload, "pivot"); rect.anchoredPosition = Vector2Value(payload, "anchoredPosition"); rect.sizeDelta = Vector2Value(payload, "sizeDelta"); return rect;
        }

        private static UnityEngine.Object CopyRectLayout(JObject payload, Scene scene)
        {
            var target = ResolveInScene<RectTransform>(RequiredString(payload, "globalObjectId"), scene); var source = ResolveInScene<RectTransform>(RequiredString(payload, "sourceGlobalObjectId"), scene); Undo.RecordObject(target, "Weave copy RectTransform layout"); target.anchorMin = source.anchorMin; target.anchorMax = source.anchorMax; target.pivot = source.pivot; target.anchoredPosition = source.anchoredPosition; target.sizeDelta = source.sizeDelta; target.offsetMin = source.offsetMin; target.offsetMax = source.offsetMax; return target;
        }

        private static UnityEngine.Object PatchComponent(JObject payload, Scene scene)
        {
            var component = ResolveInScene<Component>(RequiredString(payload, "componentGlobalId"), scene); var changed = false; Undo.RecordObject(component, "Weave patch component"); if (payload["enabled"] != null) { if (!(component is Behaviour behaviour)) throw new ArgumentException("enabled is not registered for this component.", "enabled"); behaviour.enabled = RequiredBool(payload, "enabled"); changed = true; } if (payload["isTrigger"] != null) { if (!(component is Collider collider)) throw new ArgumentException("isTrigger is not registered for this component.", "isTrigger"); collider.isTrigger = RequiredBool(payload, "isTrigger"); changed = true; } if (!changed) throw new ArgumentException("At least one registered property is required."); return component;
        }

        private static UnityEngine.Object CopyComponentValues(JObject payload, Scene scene)
        {
            var target = ResolveInScene<Component>(RequiredString(payload, "componentGlobalId"), scene); var source = ResolveInScene<Component>(RequiredString(payload, "sourceComponentGlobalId"), scene); if (target.GetType() != source.GetType()) throw new ArgumentException("Components must have the same registered type."); Undo.RecordObject(target, "Weave copy component values"); var copied = false; if (target is Behaviour targetBehaviour && source is Behaviour sourceBehaviour) { targetBehaviour.enabled = sourceBehaviour.enabled; copied = true; } if (target is Collider targetCollider && source is Collider sourceCollider) { targetCollider.isTrigger = sourceCollider.isTrigger; copied = true; } if (!copied) throw new ArgumentException("No copy adapter is registered for the component type."); return target;
        }

        private static UnityEngine.Object BindReference(JObject payload, Scene scene)
        {
            var component = ResolveInScene<Component>(RequiredString(payload, "componentGlobalId"), scene); var propertyPath = RequiredString(payload, "propertyPath"); var serialized = new SerializedObject(component); var property = serialized.FindProperty(propertyPath) ?? throw new ArgumentException("The propertyPath does not exist.", "propertyPath"); if (property.propertyType != SerializedPropertyType.ObjectReference || property.propertyPath == "m_Script" || !property.editable) throw new ArgumentException("propertyPath is not an editable object reference.", "propertyPath"); var referenceId = payload.Value<string>("referenceGlobalId"); UnityEngine.Object? reference = null; if (!string.IsNullOrWhiteSpace(referenceId)) { if (!GlobalObjectId.TryParse(referenceId, out var parsed)) throw new ArgumentException("referenceGlobalId is invalid.", "referenceGlobalId"); reference = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed); if (reference == null) throw new ArgumentException("referenceGlobalId does not resolve.", "referenceGlobalId"); } Undo.RecordObject(component, "Weave bind component reference"); property.objectReferenceValue = reference; serialized.ApplyModifiedProperties(); return component;
        }

        private static UnityEngine.Object ReorderComponent(JObject payload, Scene scene)
        {
            var component = ResolveInScene<Component>(RequiredString(payload, "componentGlobalId"), scene); if (component is Transform) throw new ArgumentException("Transform cannot be reordered.", "componentGlobalId"); var direction = RequiredString(payload, "direction"); var steps = payload.Value<int>("steps"); if (steps < 1 || steps > 32) throw new ArgumentException("steps must be between 1 and 32.", "steps"); Undo.RecordObject(component.gameObject, "Weave reorder component"); for (var i = 0; i < steps; i++) { var moved = direction == "Up" ? ComponentUtility.MoveComponentUp(component) : direction == "Down" ? ComponentUtility.MoveComponentDown(component) : throw new ArgumentException("direction is invalid.", "direction"); if (!moved) break; } return component;
        }

        private static T ResolveInScene<T>(string id, Scene scene) where T : UnityEngine.Object { if (!GlobalObjectId.TryParse(id, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is T value)) throw new ArgumentException("The GlobalObjectId is invalid or has the wrong type."); var gameObject = value as GameObject ?? (value as Component)?.gameObject; if (gameObject == null || gameObject.scene != scene) throw new ArgumentException("The target does not belong to the requested Scene."); return value; }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static bool RequiredBool(JObject payload, string name) => payload[name]?.Type == JTokenType.Boolean ? payload.Value<bool>(name) : throw new ArgumentException("A boolean is required.", name);
        private static float Number(JObject value, string name) { var result = value.Value<float?>(name); return result.HasValue && !float.IsNaN(result.Value) && !float.IsInfinity(result.Value) ? result.Value : throw new ArgumentException("A finite number is required.", name); }
        private static Vector2 Vector2Value(JObject payload, string name) { var value = payload[name] as JObject ?? throw new ArgumentException("A Vector2 object is required.", name); return new Vector2(Number(value, "x"), Number(value, "y")); }
        private static Vector3 Vector3Value(JObject payload, string name) { var value = payload[name] as JObject ?? throw new ArgumentException("A Vector3 object is required.", name); return new Vector3(Number(value, "x"), Number(value, "y"), Number(value, "z")); }

        private sealed class Tool : IEditorTool
        {
            private readonly Mutation _mutation;
            public Tool(string id, string schema, Mutation mutation) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and loaded Scene", id + "@1.0.0", AutomationEffects.None, AutomationIdempotency.Update, AutomationConfirmation.Direct); _mutation = mutation; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { var payload = JObject.Parse(invocation.Payload); var sceneGuid = RequiredString(payload, "sceneGuid"); var path = AssetDatabase.GUIDToAssetPath(sceneGuid); var scene = SceneManager.GetSceneByPath(path); if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The requested Scene is not loaded.", invocation.CorrelationId)); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The Scene changed after inspection.", invocation.CorrelationId)); Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName(Descriptor.ToolId); var result = _mutation(payload, scene); EditorUtility.SetDirty(result); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group); var token = UnitySceneMutationTools.RecordUndoToken(group); return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Scene operation completed.", JsonConvert.SerializeObject(new { sceneGuid, globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(result).ToString(), undoToken = token, dirty = true, saveRequired = true }), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
