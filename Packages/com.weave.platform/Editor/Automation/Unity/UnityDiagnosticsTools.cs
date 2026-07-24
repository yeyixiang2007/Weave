#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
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
    internal static class UnityDiagnosticsTools
    {
        private const int MaximumResults = 250;

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "missing-component.scan", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\"],\"additionalProperties\":false}", ScanMissingComponents);
            Register(registry, mainThreadId, "serialization.validate", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\"],\"additionalProperties\":false}", ValidateSerialization);
            Register(registry, mainThreadId, "dependency.audit", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", AuditDependencies);
            Register(registry, mainThreadId, "editor-log.read-tail", "{\"type\":\"object\",\"properties\":{\"maximumLines\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":500}},\"required\":[\"maximumLines\"],\"additionalProperties\":false}", ReadEditorLogTail);
        }

        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, schema, handler), mainThreadId));

        private static object ScanMissingComponents(JObject payload)
        {
            RequireOnly(payload, "sceneGuid"); var scene = ResolveScene(RequiredString(payload, "sceneGuid")); var missing = new List<object>();
            foreach (var gameObject in Objects(scene)) { var count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(gameObject); if (count > 0) missing.Add(new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(gameObject).ToString(), gameObject.name, count }); if (missing.Count == MaximumResults) break; }
            return new { sceneGuid = AssetDatabase.AssetPathToGUID(scene.path), missing, truncated = missing.Count == MaximumResults };
        }

        private static object ValidateSerialization(JObject payload)
        {
            RequireOnly(payload, "sceneGuid"); var scene = ResolveScene(RequiredString(payload, "sceneGuid")); var failures = new List<object>();
            foreach (var gameObject in Objects(scene))
            {
                foreach (var component in gameObject.GetComponents<Component>())
                {
                    if (component == null) continue; var serialized = new SerializedObject(component); var property = serialized.GetIterator(); var enterChildren = true;
                    while (property.NextVisible(enterChildren)) { enterChildren = false; if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue == null && property.objectReferenceInstanceIDValue != 0) failures.Add(new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(component).ToString(), property = property.propertyPath, code = "missing_object_reference" }); if (failures.Count == MaximumResults) break; }
                    if (failures.Count == MaximumResults) break;
                }
                if (failures.Count == MaximumResults) break;
            }
            return new { sceneGuid = AssetDatabase.AssetPathToGUID(scene.path), valid = failures.Count == 0, failures, truncated = failures.Count == MaximumResults };
        }

        private static object AuditDependencies(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var path = AssetDatabase.GUIDToAssetPath(guid); if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("The requested Asset does not exist."); var dependencies = AssetDatabase.GetDependencies(path, true).Where(dependency => !string.Equals(dependency, path, StringComparison.Ordinal)).Take(MaximumResults).Select(dependency => new { assetGuid = AssetDatabase.AssetPathToGUID(dependency), path = dependency, exists = AssetDatabase.LoadMainAssetAtPath(dependency) != null }).ToArray(); return new { assetGuid = guid, path, dependencies, missing = dependencies.Where(dependency => !dependency.exists).ToArray(), truncated = AssetDatabase.GetDependencies(path, true).Length - 1 > MaximumResults };
        }

        private static object ReadEditorLogTail(JObject payload)
        {
            RequireOnly(payload, "maximumLines"); var maximum = payload.Value<int?>("maximumLines") ?? throw new ArgumentException("maximumLines is required.", "maximumLines"); if (maximum < 1 || maximum > 500) throw new ArgumentException("maximumLines must be between 1 and 500.", "maximumLines"); var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity", "Editor", "Editor.log"); if (!File.Exists(path)) throw new InvalidOperationException("The current Editor log is unavailable."); var queue = new Queue<string>(maximum); foreach (var line in File.ReadLines(path)) { if (queue.Count == maximum) queue.Dequeue(); queue.Enqueue(Redact(line)); } return new { lines = queue.ToArray(), count = queue.Count };
        }

        private static string Redact(string value)
        {
            var markers = new[] { "token=", "authorization:", "password=" }; var result = value;
            foreach (var marker in markers) { var index = result.IndexOf(marker, StringComparison.OrdinalIgnoreCase); if (index >= 0) result = result.Substring(0, index + marker.Length) + "[REDACTED]"; }
            return result;
        }
        private static Scene ResolveScene(string guid) { var path = AssetDatabase.GUIDToAssetPath(guid); var scene = SceneManager.GetSceneByPath(path); if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("The requested Scene is not loaded."); return scene; }
        private static IEnumerable<GameObject> Objects(Scene scene) => scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(transform => transform.gameObject);
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Stable Editor session", id + "@1.0.0"); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Editor diagnostics completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
                catch (IOException exception) { return Task.FromResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, exception.Message, "{}", invocation.CorrelationId)); }
            }
        }
    }
}
