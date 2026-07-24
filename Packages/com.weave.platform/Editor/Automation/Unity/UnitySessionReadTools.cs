#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnitySessionReadTools
    {
        private const int MaximumResults = 100;

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new DelegateTool("selection.inspect", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, ReadSelection), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("selection.set", "{\"type\":\"object\",\"properties\":{\"globalObjectIds\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":100}},\"required\":[\"globalObjectIds\"],\"additionalProperties\":false}", AutomationAccess.External, AutomationEffects.SessionState, SetSelection, AutomationIdempotency.Update), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("playmode.inspect", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, ReadPlaymode), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("scene.list", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, ListScenes), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("game-object.inspect", "{\"type\":\"object\",\"properties\":{\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"globalObjectId\"],\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, InspectGameObject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("game-object.search", "{\"type\":\"object\",\"properties\":{\"nameContains\":{\"type\":\"string\"}},\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, SearchGameObjects), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("scene.search", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":[\"string\",\"null\"]},\"nameContains\":{\"type\":[\"string\",\"null\"]},\"tag\":{\"type\":[\"string\",\"null\"]},\"layer\":{\"type\":[\"integer\",\"null\"]},\"componentType\":{\"type\":[\"string\",\"null\"]},\"activeOnly\":{\"type\":\"boolean\"},\"maxResults\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":100}},\"required\":[\"activeOnly\",\"maxResults\"],\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, SearchScene), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("transform.inspect", "{\"type\":\"object\",\"properties\":{\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"globalObjectId\"],\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, InspectTransform), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("component.list-types", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, ListComponentTypes), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("component.inspect", "{\"type\":\"object\",\"properties\":{\"componentGlobalId\":{\"type\":\"string\"}},\"required\":[\"componentGlobalId\"],\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, InspectComponent), mainThreadId));
        }

        private static object ReadSelection(JObject payload)
        {
            RequireOnly(payload);
            return new { objects = Selection.objects.Take(MaximumResults).Select(DescribeObject).ToArray(), activeGlobalObjectId = Selection.activeObject == null ? null : GlobalObjectId.GetGlobalObjectIdSlow(Selection.activeObject).ToString() };
        }

        private static object SetSelection(JObject payload)
        {
            RequireOnly(payload, "globalObjectIds");
            var ids = payload["globalObjectIds"] as JArray ?? throw new ArgumentException("globalObjectIds is required.", "globalObjectIds");
            if (ids.Count > MaximumResults) throw new ArgumentException("globalObjectIds exceeds the maximum item count.", "globalObjectIds");
            var objects = ids.Select(id => Resolve<UnityEngine.Object>(id.Value<string>() ?? throw new ArgumentException("Each globalObjectIds entry must be a string.", "globalObjectIds"))).ToArray();
            Selection.objects = objects;
            return new { count = objects.Length, activeGlobalObjectId = Selection.activeObject == null ? null : GlobalObjectId.GetGlobalObjectIdSlow(Selection.activeObject).ToString() };
        }

        private static object ReadPlaymode(JObject payload)
        {
            RequireOnly(payload);
            return new { isPlaying = EditorApplication.isPlaying, isPaused = EditorApplication.isPaused, isPlayingOrWillChange = EditorApplication.isPlayingOrWillChangePlaymode, timeScale = Time.timeScale };
        }

        private static object ListScenes(JObject payload)
        {
            RequireOnly(payload);
            return new { scenes = AssetDatabase.FindAssets("t:Scene").OrderBy(guid => guid, StringComparer.Ordinal).Take(MaximumResults).Select(DescribeScene).ToArray(), truncated = AssetDatabase.FindAssets("t:Scene").Length > MaximumResults };
        }

        private static object InspectGameObject(JObject payload)
        {
            RequireOnly(payload, "globalObjectId");
            return DescribeGameObject(Resolve<GameObject>(RequiredString(payload, "globalObjectId")));
        }

        private static object SearchGameObjects(JObject payload)
        {
            RequireOnly(payload, "nameContains");
            var needle = OptionalString(payload, "nameContains") ?? string.Empty;
            var results = new List<object>();
            for (var index = 0; index < SceneManager.sceneCount && results.Count < MaximumResults; index++)
            {
                var scene = SceneManager.GetSceneAt(index);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (transform.name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        results.Add(DescribeGameObject(transform.gameObject));
                        if (results.Count == MaximumResults) break;
                    }
                    if (results.Count == MaximumResults) break;
                }
            }
            return new { nameContains = needle, objects = results, truncated = results.Count == MaximumResults };
        }

        private static object SearchScene(JObject payload)
        {
            RequireOnly(payload, "sceneGuid", "nameContains", "tag", "layer", "componentType", "activeOnly", "maxResults"); var sceneGuid = OptionalString(payload, "sceneGuid"); var name = OptionalString(payload, "nameContains"); var tag = OptionalString(payload, "tag"); var layer = payload["layer"]?.Type == JTokenType.Null || payload["layer"] == null ? (int?)null : payload.Value<int>("layer"); if (layer.HasValue && (layer < 0 || layer > 31)) throw new ArgumentException("layer must be between 0 and 31.", "layer"); var componentName = OptionalString(payload, "componentType"); Type? componentType = null; if (componentName != null) componentType = TypeCache.GetTypesDerivedFrom<Component>().SingleOrDefault(type => string.Equals(type.FullName, componentName, StringComparison.Ordinal)) ?? throw new ArgumentException("componentType is not registered.", "componentType"); var activeOnly = payload.Value<bool>("activeOnly"); var maximum = payload.Value<int>("maxResults"); if (maximum < 1 || maximum > MaximumResults) throw new ArgumentException("maxResults must be between 1 and 100.", "maxResults"); var results = new List<object>(); var matched = 0;
            for (var index = 0; index < SceneManager.sceneCount; index++) { var scene = SceneManager.GetSceneAt(index); if (!scene.isLoaded || (sceneGuid != null && !string.Equals(AssetDatabase.AssetPathToGUID(scene.path), sceneGuid, StringComparison.Ordinal))) continue; foreach (var root in scene.GetRootGameObjects()) foreach (var transform in root.GetComponentsInChildren<Transform>(!activeOnly)) { var go = transform.gameObject; if (activeOnly && !go.activeInHierarchy || name != null && go.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0 || tag != null && !string.Equals(go.tag, tag, StringComparison.Ordinal) || layer.HasValue && go.layer != layer.Value || componentType != null && go.GetComponent(componentType) == null) continue; matched++; if (results.Count < maximum) results.Add(DescribeGameObject(go)); } }
            return new { objects = results, matched, truncated = matched > results.Count };
        }

        private static object InspectTransform(JObject payload)
        {
            RequireOnly(payload, "globalObjectId");
            var transform = Resolve<Transform>(RequiredString(payload, "globalObjectId"));
            return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(transform).ToString(), localPosition = transform.localPosition, localRotation = transform.localRotation, localScale = transform.localScale, position = transform.position, rotation = transform.rotation };
        }

        private static object ListComponentTypes(JObject payload)
        {
            RequireOnly(payload);
            return new { componentTypes = new[] { new { type = typeof(BoxCollider).FullName, writableProperties = new[] { "isTrigger" } }, new { type = typeof(SphereCollider).FullName, writableProperties = new[] { "isTrigger" } } } };
        }

        private static object InspectComponent(JObject payload)
        {
            RequireOnly(payload, "componentGlobalId");
            var component = Resolve<Component>(RequiredString(payload, "componentGlobalId"));
            var collider = component as Collider;
            var behaviour = component as Behaviour;
            return new
            {
                componentGlobalId = GlobalObjectId.GetGlobalObjectIdSlow(component).ToString(),
                gameObjectGlobalId = GlobalObjectId.GetGlobalObjectIdSlow(component.gameObject).ToString(),
                type = component.GetType().FullName,
                enabled = behaviour == null ? (bool?)null : behaviour.enabled,
                isTrigger = collider == null ? (bool?)null : collider.isTrigger
            };
        }

        private static object DescribeScene(string guid)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var scene = SceneManager.GetSceneByPath(path);
            return new { sceneGuid = guid, path, loaded = scene.IsValid() && scene.isLoaded, dirty = scene.IsValid() && scene.isDirty, revision = string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.GetAssetDependencyHash(path).ToString() };
        }

        private static object DescribeGameObject(GameObject gameObject) => new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(gameObject).ToString(), name = gameObject.name, activeSelf = gameObject.activeSelf, tag = gameObject.tag, layer = gameObject.layer, sceneGuid = AssetDatabase.AssetPathToGUID(gameObject.scene.path), componentTypes = gameObject.GetComponents<Component>().Select(component => component.GetType().FullName).ToArray() };
        private static object DescribeObject(UnityEngine.Object value) => new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(value).ToString(), name = value.name, type = value.GetType().FullName };

        private static T Resolve<T>(string value) where T : UnityEngine.Object
        {
            if (!GlobalObjectId.TryParse(value, out var globalObjectId) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalObjectId) is T target)) throw new ArgumentException("The GlobalObjectId is invalid or does not resolve to the required type.", "globalObjectId");
            return target;
        }

        private static void RequireOnly(JObject payload, params string[] allowed)
        {
            foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name);
        }
        private static string RequiredString(JObject payload, string name) => OptionalString(payload, name) ?? throw new ArgumentException("A nonempty string is required.", name);
        private static string? OptionalString(JObject payload, string name)
        {
            var value = payload[name];
            if (value == null) return null;
            if (value.Type != JTokenType.String || string.IsNullOrWhiteSpace(value.Value<string>())) throw new ArgumentException("A nonempty string is required.", name);
            return value.Value<string>()!.Trim();
        }

        private sealed class DelegateTool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public DelegateTool(string toolId, string schema, AutomationAccess access, AutomationEffects effects, Func<JObject, object> handler, AutomationIdempotency idempotency = AutomationIdempotency.Read)
            {
                Descriptor = new EditorToolDescriptor(toolId, "1.0.0", schema, "{\"type\":\"object\"}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "Stable Editor state", toolId + "@1.0.0", effects, idempotency, AutomationConfirmation.Direct);
                _handler = handler;
            }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Editor session operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
