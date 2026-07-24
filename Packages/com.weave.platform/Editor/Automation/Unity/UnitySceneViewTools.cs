#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnitySceneViewTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new DelegateTool("scene-view.inspect", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationAccess.ReadOnly, AutomationEffects.None, Inspect), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("scene-view.frame-target", "{\"type\":\"object\",\"properties\":{\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"globalObjectId\"],\"additionalProperties\":false}", AutomationAccess.External, AutomationEffects.SessionState, FrameTarget), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateTool("scene-view.set-camera", "{\"type\":\"object\",\"properties\":{\"pivot\":{\"type\":\"object\"},\"eulerAngles\":{\"type\":\"object\"},\"size\":{\"type\":\"number\",\"exclusiveMinimum\":0},\"orthographic\":{\"type\":\"boolean\"}},\"required\":[\"pivot\",\"eulerAngles\",\"size\",\"orthographic\"],\"additionalProperties\":false}", AutomationAccess.External, AutomationEffects.SessionState, SetCamera), mainThreadId));
        }

        private static object Inspect(JObject payload)
        {
            RequireOnly(payload);
            var view = RequireView();
            return new { pivot = view.pivot, rotation = view.rotation, size = view.size, orthographic = view.orthographic, in2DMode = view.in2DMode, cameraPosition = view.camera.transform.position };
        }

        private static object FrameTarget(JObject payload)
        {
            RequireOnly(payload, "globalObjectId");
            var globalObjectId = RequiredString(payload, "globalObjectId");
            if (!GlobalObjectId.TryParse(globalObjectId, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is GameObject target)) throw new ArgumentException("globalObjectId must resolve to a Scene GameObject.", "globalObjectId");
            var bounds = ResolveBounds(target);
            RequireView().Frame(bounds, false);
            return new { globalObjectId, bounds };
        }

        private static object SetCamera(JObject payload)
        {
            RequireOnly(payload, "pivot", "eulerAngles", "size", "orthographic");
            var view = RequireView();
            var size = payload.Value<float?>("size") ?? throw new ArgumentException("size is required.", "size");
            if (float.IsNaN(size) || float.IsInfinity(size) || size <= 0f) throw new ArgumentException("size must be a finite positive number.", "size");
            var orthographic = payload["orthographic"]?.Type == JTokenType.Boolean ? payload.Value<bool>("orthographic") : throw new ArgumentException("orthographic is required.", "orthographic");
            view.pivot = RequiredVector3(payload, "pivot");
            view.rotation = Quaternion.Euler(RequiredVector3(payload, "eulerAngles"));
            view.size = size;
            view.orthographic = orthographic;
            view.Repaint();
            return Inspect(new JObject());
        }

        private static SceneView RequireView() => SceneView.lastActiveSceneView ?? throw new InvalidOperationException("No active Scene View is available.");
        private static Bounds ResolveBounds(GameObject target)
        {
            var renderer = target.GetComponentInChildren<Renderer>();
            if (renderer != null) return renderer.bounds;
            var collider = target.GetComponentInChildren<Collider>();
            return collider != null ? collider.bounds : new Bounds(target.transform.position, Vector3.one);
        }
        private static void RequireOnly(JObject payload, params string[] allowed)
        {
            foreach (var property in payload.Properties())
            {
                var permitted = false;
                foreach (var name in allowed) if (string.Equals(property.Name, name, StringComparison.Ordinal)) { permitted = true; break; }
                if (!permitted) throw new ArgumentException("The payload contains an unsupported field.", property.Name);
            }
        }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static Vector3 RequiredVector3(JObject payload, string name)
        {
            var value = payload[name] as JObject;
            if (value == null) throw new ArgumentException("A Vector3 object is required.", name);
            var x = value.Value<float?>("x"); var y = value.Value<float?>("y"); var z = value.Value<float?>("z");
            if (!x.HasValue || !y.HasValue || !z.HasValue || float.IsNaN(x.Value) || float.IsNaN(y.Value) || float.IsNaN(z.Value) || float.IsInfinity(x.Value) || float.IsInfinity(y.Value) || float.IsInfinity(z.Value)) throw new ArgumentException("A finite Vector3 is required.", name);
            return new Vector3(x.Value, y.Value, z.Value);
        }

        private sealed class DelegateTool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public DelegateTool(string toolId, string schema, AutomationAccess access, AutomationEffects effects, Func<JObject, object> handler)
            {
                Descriptor = new EditorToolDescriptor(toolId, "1.0.0", schema, "{\"type\":\"object\"}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "Active Scene View", toolId + "@1.0.0", effects, access == AutomationAccess.ReadOnly ? AutomationIdempotency.Read : AutomationIdempotency.Update, AutomationConfirmation.Direct);
                _handler = handler;
            }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Scene View operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.EditorStateConflict, exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
