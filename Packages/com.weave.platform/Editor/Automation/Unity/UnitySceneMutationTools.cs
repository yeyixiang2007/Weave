#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
    internal static class UnitySceneMutationTools
    {
        private static readonly Dictionary<string, string> SavePreviews = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> UndoTokens = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, AssetUndoToken> AssetUndoTokens = new Dictionary<string, AssetUndoToken>(StringComparer.Ordinal);

        internal static string RecordAssetUndoToken(string path)
        {
            var guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrWhiteSpace(guid)) throw new InvalidOperationException("Unity did not assign a GUID to the created Asset.");
            var token = "asset-" + Guid.NewGuid().ToString("N");
            AssetUndoTokens[token] = new AssetUndoToken(path, guid);
            return token;
        }

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new CreateAutomationFolderTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new CreateSceneTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SetActiveSceneTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("scene.create-game-object", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"name\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"name\"],\"additionalProperties\":false}", CreateGameObject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.create-primitive", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"primitiveType\":{\"enum\":[\"Cube\",\"Sphere\",\"Capsule\",\"Cylinder\",\"Plane\",\"Quad\"]}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"primitiveType\"],\"additionalProperties\":false}", CreatePrimitive), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.rename", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"name\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"name\"],\"additionalProperties\":false}", RenameGameObject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.set-active", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"active\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"active\"],\"additionalProperties\":false}", SetGameObjectActive), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.set-tag", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"tag\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"tag\"],\"additionalProperties\":false}", SetGameObjectTag), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.set-layer", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"layer\":{\"type\":\"integer\"},\"propagateChildren\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"layer\",\"propagateChildren\"],\"additionalProperties\":false}", SetGameObjectLayer), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.reparent", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"parentGlobalObjectId\":{\"type\":[\"string\",\"null\"]},\"worldPositionStays\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"worldPositionStays\"],\"additionalProperties\":false}", ReparentGameObject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.set-sibling-index", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"siblingIndex\":{\"type\":\"integer\",\"minimum\":0}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"siblingIndex\"],\"additionalProperties\":false}", SetSiblingIndex), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("game-object.duplicate", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"parentGlobalObjectId\":{\"type\":[\"string\",\"null\"]}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\"],\"additionalProperties\":false}", DuplicateGameObject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("transform.set-local", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"localPosition\":{\"type\":\"object\"},\"localEulerAngles\":{\"type\":\"object\"},\"localScale\":{\"type\":\"object\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"localPosition\",\"localEulerAngles\",\"localScale\"],\"additionalProperties\":false}", SetTransformLocal), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("transform.set-world", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"position\":{\"type\":\"object\"},\"eulerAngles\":{\"type\":\"object\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"position\",\"eulerAngles\"],\"additionalProperties\":false}", SetTransformWorld), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("transform.reset", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\"],\"additionalProperties\":false}", ResetTransform), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("component.add", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"gameObjectGlobalId\":{\"type\":\"string\"},\"componentType\":{\"enum\":[\"BoxCollider\",\"SphereCollider\"]}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"gameObjectGlobalId\",\"componentType\"],\"additionalProperties\":false}", AddComponent), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("component.set-property", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"},\"property\":{\"enum\":[\"isTrigger\"]},\"value\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\",\"property\",\"value\"],\"additionalProperties\":false}", SetComponentProperty), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("component.set-enabled", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"},\"enabled\":{\"type\":\"boolean\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\",\"enabled\"],\"additionalProperties\":false}", SetComponentEnabled), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("component.reset", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"componentGlobalId\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"componentGlobalId\"],\"additionalProperties\":false}", ResetComponent), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("scene.preview-save", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\"],\"additionalProperties\":false}", PreviewSave), mainThreadId));
            registry.Register(new UnityMainThreadTool(new SceneMutationTool("scene.save", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"previewHash\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"previewHash\"],\"additionalProperties\":false}", SaveScene), mainThreadId));
            registry.Register(new UnityMainThreadTool(new RevertInvocationTool(), mainThreadId));
            registry.Register(new UnityMainThreadTool(new RevertAssetInvocationTool(), mainThreadId));
        }

        internal static string RecordUndoToken(int group)
        {
            var token = group.ToString(System.Globalization.CultureInfo.InvariantCulture);
            UndoTokens[token] = group;
            return token;
        }

        private static object CreateGameObject(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = new GameObject(RequiredString(payload, "name"));
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            Undo.RegisterCreatedObjectUndo(gameObject, "Weave create GameObject");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object CreatePrimitive(JObject payload, Scene scene, string revision, int undoGroup)
        {
            if (!Enum.TryParse(RequiredString(payload, "primitiveType"), out PrimitiveType primitiveType)) throw new ArgumentException("The primitive type is not registered.", "primitiveType");
            var gameObject = GameObject.CreatePrimitive(primitiveType);
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            Undo.RegisterCreatedObjectUndo(gameObject, "Weave create primitive");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object RenameGameObject(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = ResolveSceneObject(payload, scene);
            Undo.RecordObject(gameObject, "Weave rename GameObject");
            gameObject.name = RequiredString(payload, "name");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object SetGameObjectActive(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = ResolveSceneObject(payload, scene);
            var value = RequiredBoolean(payload, "active");
            Undo.RecordObject(gameObject, "Weave set GameObject active");
            gameObject.SetActive(value);
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object SetGameObjectTag(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = ResolveSceneObject(payload, scene);
            var tag = RequiredString(payload, "tag");
            if (Array.IndexOf(InternalEditorUtility.tags, tag) < 0) throw new ArgumentException("The requested tag is not registered.", "tag");
            Undo.RecordObject(gameObject, "Weave set GameObject tag");
            gameObject.tag = tag;
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object SetGameObjectLayer(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = ResolveSceneObject(payload, scene);
            var layer = payload.Value<int?>("layer") ?? throw new ArgumentException("layer is required.", "layer");
            if (layer < 0 || layer > 31 || string.IsNullOrEmpty(LayerMask.LayerToName(layer))) throw new ArgumentException("The requested layer is not registered.", "layer");
            var targets = RequiredBoolean(payload, "propagateChildren") ? gameObject.GetComponentsInChildren<Transform>(true).Select(transform => transform.gameObject).ToArray() : new[] { gameObject };
            foreach (var target in targets) { Undo.RecordObject(target, "Weave set GameObject layer"); target.layer = layer; }
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object ReparentGameObject(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = ResolveSceneObject(payload, scene);
            var parentValue = payload.Value<string>("parentGlobalObjectId");
            Transform? parent = null;
            if (!string.IsNullOrWhiteSpace(parentValue))
            {
                parent = Resolve<GameObject>(parentValue).transform;
                if (parent.gameObject.scene != scene) throw new ArgumentException("The parent GameObject does not belong to the requested Scene.", "parentGlobalObjectId");
                if (parent == gameObject.transform || parent.IsChildOf(gameObject.transform)) throw new ArgumentException("A GameObject cannot be parented to itself or one of its descendants.", "parentGlobalObjectId");
            }
            var worldPositionStays = RequiredBoolean(payload, "worldPositionStays");
            var localPosition = gameObject.transform.localPosition;
            var localRotation = gameObject.transform.localRotation;
            var localScale = gameObject.transform.localScale;
            Undo.SetTransformParent(gameObject.transform, parent, "Weave reparent GameObject");
            if (!worldPositionStays)
            {
                gameObject.transform.localPosition = localPosition;
                gameObject.transform.localRotation = localRotation;
                gameObject.transform.localScale = localScale;
            }
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object SetSiblingIndex(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = ResolveSceneObject(payload, scene);
            var siblingIndex = payload.Value<int?>("siblingIndex") ?? throw new ArgumentException("siblingIndex is required.", "siblingIndex");
            var maximum = gameObject.transform.parent == null ? scene.rootCount - 1 : gameObject.transform.parent.childCount - 1;
            if (siblingIndex < 0 || siblingIndex > maximum) throw new ArgumentException("siblingIndex is outside the current hierarchy bounds.", "siblingIndex");
            Undo.RecordObject(gameObject.transform, "Weave set sibling index");
            gameObject.transform.SetSiblingIndex(siblingIndex);
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, gameObject, undoGroup);
        }

        private static object DuplicateGameObject(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var source = ResolveSceneObject(payload, scene);
            var parentValue = payload.Value<string>("parentGlobalObjectId");
            Transform? parent = source.transform.parent;
            if (!string.IsNullOrWhiteSpace(parentValue))
            {
                parent = Resolve<GameObject>(parentValue).transform;
                if (parent.gameObject.scene != scene) throw new ArgumentException("The parent GameObject does not belong to the requested Scene.", "parentGlobalObjectId");
            }
            var duplicate = UnityEngine.Object.Instantiate(source, parent, false);
            SceneManager.MoveGameObjectToScene(duplicate, scene);
            Undo.RegisterCreatedObjectUndo(duplicate, "Weave duplicate GameObject");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, duplicate, undoGroup);
        }

        private static object SetTransformLocal(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var transform = ResolveSceneObject(payload, scene).transform;
            Undo.RecordObject(transform, "Weave set Transform local values");
            transform.localPosition = RequiredVector3(payload, "localPosition");
            transform.localEulerAngles = RequiredVector3(payload, "localEulerAngles");
            transform.localScale = RequiredVector3(payload, "localScale");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, transform, undoGroup);
        }

        private static object SetTransformWorld(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var transform = ResolveSceneObject(payload, scene).transform;
            Undo.RecordObject(transform, "Weave set Transform world values");
            transform.position = RequiredVector3(payload, "position");
            transform.eulerAngles = RequiredVector3(payload, "eulerAngles");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, transform, undoGroup);
        }

        private static object ResetTransform(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var transform = ResolveSceneObject(payload, scene).transform;
            Undo.RecordObject(transform, "Weave reset Transform");
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, transform, undoGroup);
        }

        private static object AddComponent(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var gameObject = Resolve<GameObject>(RequiredString(payload, "gameObjectGlobalId"));
            if (gameObject.scene != scene) throw new ArgumentException("The target GameObject does not belong to the requested Scene.");
            var componentType = RequiredString(payload, "componentType");
            var component = componentType == "BoxCollider" ? Undo.AddComponent<BoxCollider>(gameObject) as Component : componentType == "SphereCollider" ? Undo.AddComponent<SphereCollider>(gameObject) : throw new ArgumentException("The component type is not registered.");
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, component!, undoGroup);
        }

        private static object SetComponentProperty(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var collider = Resolve<Collider>(RequiredString(payload, "componentGlobalId"));
            if (collider.gameObject.scene != scene || RequiredString(payload, "property") != "isTrigger") throw new ArgumentException("The component property is not registered for this target.");
            var value = payload["value"];
            if (value == null || value.Type != JTokenType.Boolean) throw new ArgumentException("A boolean value is required.", "value");
            Undo.RecordObject(collider, "Weave set component property");
            collider.isTrigger = value.Value<bool>();
            EditorUtility.SetDirty(collider);
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, collider, undoGroup);
        }

        private static object SetComponentEnabled(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var behaviour = Resolve<Behaviour>(RequiredString(payload, "componentGlobalId"));
            if (behaviour.gameObject.scene != scene) throw new ArgumentException("The component does not belong to the requested Scene.");
            Undo.RecordObject(behaviour, "Weave set component enabled");
            behaviour.enabled = RequiredBoolean(payload, "enabled");
            EditorUtility.SetDirty(behaviour);
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, behaviour, undoGroup);
        }

        private static object ResetComponent(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var component = Resolve<Component>(RequiredString(payload, "componentGlobalId"));
            if (component.gameObject.scene != scene) throw new ArgumentException("The component does not belong to the requested Scene.");
            if (!(component is Collider) && !(component is Behaviour)) throw new ArgumentException("No reset adapter is registered for the component type.", "componentGlobalId");
            Undo.RecordObject(component, "Weave reset component");
            if (component is Collider collider) collider.isTrigger = false;
            if (component is Behaviour behaviour) behaviour.enabled = true;
            EditorUtility.SetDirty(component);
            EditorSceneManager.MarkSceneDirty(scene);
            return MutationResult(scene, component, undoGroup);
        }

        private static object PreviewSave(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var previewHash = Hash(scene.path + "|" + revision + "|" + scene.isDirty);
            SavePreviews[previewHash] = scene.path + "|" + revision;
            return new { sceneGuid = AssetDatabase.AssetPathToGUID(scene.path), revision, dirty = scene.isDirty, previewHash };
        }

        private static object SaveScene(JObject payload, Scene scene, string revision, int undoGroup)
        {
            var previewHash = RequiredString(payload, "previewHash");
            if (!SavePreviews.TryGetValue(previewHash, out var boundPreview) || !string.Equals(boundPreview, scene.path + "|" + revision, StringComparison.Ordinal)) throw new ArgumentException("The save preview is missing or stale.", "previewHash");
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Unity did not save the Scene.");
            SavePreviews.Remove(previewHash);
            return new { sceneGuid = AssetDatabase.AssetPathToGUID(scene.path), revision = Revision(scene), dirty = scene.isDirty, saveRequired = false };
        }

        private static object MutationResult(Scene scene, UnityEngine.Object target, int undoGroup) => new { sceneGuid = AssetDatabase.AssetPathToGUID(scene.path), globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(target).ToString(), revision = Revision(scene), dirty = scene.isDirty, saveRequired = scene.isDirty, undoToken = undoGroup.ToString(System.Globalization.CultureInfo.InvariantCulture) };

        private static T Resolve<T>(string globalId) where T : UnityEngine.Object
        {
            if (!GlobalObjectId.TryParse(globalId, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is T target)) throw new ArgumentException("The target GlobalObjectId is invalid or no longer resolves.");
            return target;
        }

        private static GameObject ResolveSceneObject(JObject payload, Scene scene)
        {
            var gameObject = Resolve<GameObject>(RequiredString(payload, "globalObjectId"));
            if (gameObject.scene != scene) throw new ArgumentException("The target GameObject does not belong to the requested Scene.");
            return gameObject;
        }

        private static bool RequiredBoolean(JObject payload, string name)
        {
            var value = payload[name];
            if (value == null || value.Type != JTokenType.Boolean) throw new ArgumentException("A boolean value is required.", name);
            return value.Value<bool>();
        }

        private static Vector3 RequiredVector3(JObject payload, string name)
        {
            var value = payload[name] as JObject;
            if (value == null) throw new ArgumentException("A Vector3 object is required.", name);
            var x = RequiredFiniteFloat(value, "x", name);
            var y = RequiredFiniteFloat(value, "y", name);
            var z = RequiredFiniteFloat(value, "z", name);
            return new Vector3(x, y, z);
        }

        private static float RequiredFiniteFloat(JObject payload, string component, string parameter)
        {
            var value = payload.Value<float?>(component);
            if (!value.HasValue || float.IsInfinity(value.Value) || float.IsNaN(value.Value)) throw new ArgumentException("A finite numeric value is required.", parameter);
            return value.Value;
        }

        private static string Revision(Scene scene) => AssetDatabase.GetAssetDependencyHash(scene.path).ToString();
        private static string Hash(string value) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", string.Empty).ToLowerInvariant(); }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A string value is required.", name);

        private sealed class SceneMutationTool : IEditorTool
        {
            private readonly Func<JObject, Scene, string, int, object> _handler;
            public SceneMutationTool(string toolId, string schema, Func<JObject, Scene, string, int, object> handler) { Descriptor = new EditorToolDescriptor(toolId, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode, loaded Scene, and not compiling", toolId + "@1.0.0"); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.EditorStateConflict, "The Editor is not in a stable EditMode state.", invocation.CorrelationId));
                    var payload = JObject.Parse(invocation.Payload);
                    var scene = ResolveScene(RequiredString(payload, "sceneGuid"));
                    var revision = Revision(scene);
                    if (Descriptor.ToolId != "scene.preview-save" && !string.Equals(RequiredString(payload, "expectedRevision"), revision, StringComparison.Ordinal)) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The Scene changed after the caller inspected it.", invocation.CorrelationId));
                    Undo.IncrementCurrentGroup();
                    var group = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName(Descriptor.ToolId);
                    var result = _handler(payload, scene, revision, group);
                    Undo.CollapseUndoOperations(group);
                    if (scene.isDirty && Descriptor.ToolId != "scene.preview-save") RecordUndoToken(group);
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Scene mutation completed.", JsonConvert.SerializeObject(result), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
            private static Scene ResolveScene(string guid) { var path = AssetDatabase.GUIDToAssetPath(guid); var scene = SceneManager.GetSceneByPath(path); if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("The requested Scene is not loaded."); return scene; }
        }

        private sealed class RevertInvocationTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("scene.revert-invocation", "1.0.0", "{\"type\":\"object\",\"properties\":{\"undoToken\":{\"type\":\"string\"}},\"required\":[\"undoToken\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Review, AutomationMaturity.Experimental, "EditMode and unchanged Undo stack", "scene.revert-invocation@1.0.0");

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var token = RequiredString(JObject.Parse(invocation.Payload), "undoToken");
                    if (!UndoTokens.TryGetValue(token, out var group)) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The invocation-owned Undo token is unavailable.", invocation.CorrelationId));
                    if (Undo.GetCurrentGroup() != group) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The Undo stack changed after the invocation completed.", invocation.CorrelationId));
                    Undo.RevertAllDownToGroup(group);
                    UndoTokens.Remove(token);
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Invocation-owned Scene changes reverted.", "{}", invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class CreateAutomationFolderTool : IEditorTool
        {
            internal const string ApprovedRoot = "Assets/Generated/Automation";
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("asset.create-folder", "1.0.0", "{\"type\":\"object\",\"properties\":{\"folderName\":{\"type\":\"string\"}},\"required\":[\"folderName\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.AssetWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and not compiling", "asset.create-folder@1.0.0");

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.EditorStateConflict, "The Editor is not in a stable EditMode state.", invocation.CorrelationId));
                    var folderName = RequiredString(JObject.Parse(invocation.Payload), "folderName");
                    if (folderName.IndexOfAny(new[] { '/', '\\' }) >= 0 || folderName == "." || folderName == "..") throw new ArgumentException("folderName must be one safe path segment.", "folderName");
                    EnsureFolder(ApprovedRoot);
                    var target = ApprovedRoot + "/" + folderName;
                    if (AssetDatabase.IsValidFolder(target)) return Task.FromResult(EditorToolResult.Rejected("would_overwrite", "The approved Asset folder already exists.", invocation.CorrelationId));
                    var guid = AssetDatabase.CreateFolder(ApprovedRoot, folderName);
                    if (string.IsNullOrWhiteSpace(guid)) throw new InvalidOperationException("Unity did not create the Asset folder.");
                    AssetDatabase.Refresh();
                    var undoToken = "asset-" + Guid.NewGuid().ToString("N");
                    AssetUndoTokens[undoToken] = new AssetUndoToken(target, guid);
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Approved Asset folder created.", JsonConvert.SerializeObject(new { assetGuid = guid, path = AssetDatabase.GUIDToAssetPath(guid), undoToken }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, exception.Message, "{}", invocation.CorrelationId)); }
            }

            private static void EnsureFolder(string path)
            {
                var segments = path.Split('/');
                var current = segments[0];
                for (var index = 1; index < segments.Length; index++)
                {
                    var next = current + "/" + segments[index];
                    if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, segments[index]);
                    current = next;
                }
            }
        }

        private sealed class RevertAssetInvocationTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("asset.revert-invocation", "1.0.0", "{\"type\":\"object\",\"properties\":{\"undoToken\":{\"type\":\"string\"}},\"required\":[\"undoToken\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.AssetWrite, AutomationRisk.Review, AutomationMaturity.Experimental, "EditMode and unchanged invocation ownership", "asset.revert-invocation@1.0.0");

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var token = RequiredString(JObject.Parse(invocation.Payload), "undoToken");
                    if (!AssetUndoTokens.TryGetValue(token, out var asset)) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The invocation-owned Asset token is unavailable.", invocation.CorrelationId));
                    var isFolder = AssetDatabase.IsValidFolder(asset.Path);
                    var exists = isFolder || AssetDatabase.LoadMainAssetAtPath(asset.Path) != null;
                    if (!IsApprovedAssetPath(asset.Path) || !exists || !string.Equals(AssetDatabase.AssetPathToGUID(asset.Path), asset.Guid, StringComparison.Ordinal) || (isFolder && HasChildren(asset.Path))) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The invocation-owned Asset changed after creation.", invocation.CorrelationId));
                    if (!AssetDatabase.DeleteAsset(asset.Path)) return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, "Unity did not remove the invocation-owned Asset.", "{}", invocation.CorrelationId));
                    AssetUndoTokens.Remove(token);
                    AssetDatabase.Refresh();
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Invocation-owned Asset folder reverted.", "{}", invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }

            private static bool HasChildren(string path)
            {
                var prefix = path + "/";
                foreach (var assetPath in AssetDatabase.GetAllAssetPaths()) if (assetPath.StartsWith(prefix, StringComparison.Ordinal)) return true;
                return false;
            }

            private static bool IsApprovedAssetPath(string path) => path.StartsWith(CreateAutomationFolderTool.ApprovedRoot + "/", StringComparison.Ordinal) || path.StartsWith(CreateSceneTool.ApprovedRoot + "/", StringComparison.Ordinal);
        }

        private sealed class CreateSceneTool : IEditorTool
        {
            internal const string ApprovedRoot = "Assets/Generated/Automation/Scenes";
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("scene.create", "1.0.0", "{\"type\":\"object\",\"properties\":{\"sceneName\":{\"type\":\"string\"}},\"required\":[\"sceneName\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.AssetWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and not compiling", "scene.create@1.0.0", AutomationEffects.None, AutomationIdempotency.Create, AutomationConfirmation.Direct);

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                Scene created = default;
                try
                {
                    if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.EditorStateConflict, "The Editor is not in a stable EditMode state.", invocation.CorrelationId));
                    var name = RequiredString(JObject.Parse(invocation.Payload), "sceneName");
                    if (name.IndexOfAny(new[] { '/', '\\' }) >= 0 || name == "." || name == "..") throw new ArgumentException("sceneName must be one safe path segment.", "sceneName");
                    EnsureFolder(ApprovedRoot);
                    var path = ApprovedRoot + "/" + name + ".unity";
                    if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null) return Task.FromResult(EditorToolResult.Rejected("would_overwrite", "The approved Scene path already exists.", invocation.CorrelationId));
                    created = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    if (!EditorSceneManager.SaveScene(created, path)) throw new InvalidOperationException("Unity did not save the created Scene.");
                    var guid = AssetDatabase.AssetPathToGUID(path);
                    if (string.IsNullOrWhiteSpace(guid)) throw new InvalidOperationException("Unity did not assign a GUID to the created Scene.");
                    var undoToken = "asset-" + Guid.NewGuid().ToString("N");
                    AssetUndoTokens[undoToken] = new AssetUndoToken(path, guid);
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Approved Scene created.", JsonConvert.SerializeObject(new { sceneGuid = guid, path, undoToken }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, exception.Message, "{}", invocation.CorrelationId)); }
                finally
                {
                    if (created.IsValid() && created.isLoaded) EditorSceneManager.CloseScene(created, true);
                }
            }

            private static void EnsureFolder(string path)
            {
                var segments = path.Split('/');
                var current = segments[0];
                for (var index = 1; index < segments.Length; index++)
                {
                    var next = current + "/" + segments[index];
                    if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, segments[index]);
                    current = next;
                }
            }
        }

        private sealed class SetActiveSceneTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("scene.set-active", "1.0.0", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "Loaded Scene", "scene.set-active@1.0.0", AutomationEffects.SessionState, AutomationIdempotency.Update, AutomationConfirmation.Direct);

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var sceneGuid = RequiredString(JObject.Parse(invocation.Payload), "sceneGuid");
                    var path = AssetDatabase.GUIDToAssetPath(sceneGuid);
                    var scene = SceneManager.GetSceneByPath(path);
                    if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The requested Scene is not loaded.", invocation.CorrelationId));
                    if (!SceneManager.SetActiveScene(scene)) return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, "Unity did not set the active Scene.", "{}", invocation.CorrelationId));
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Active Scene updated.", JsonConvert.SerializeObject(new { sceneGuid, path }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class AssetUndoToken
        {
            public AssetUndoToken(string path, string guid) { Path = path; Guid = guid; }
            public string Path { get; }
            public string Guid { get; }
        }
    }
}
