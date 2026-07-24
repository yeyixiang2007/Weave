#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityPlayModeTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new Tool("playmode.pause", "{\"type\":\"object\",\"properties\":{\"paused\":{\"type\":\"boolean\"}},\"required\":[\"paused\"],\"additionalProperties\":false}", AutomationIdempotency.Update, Pause), mainThreadId));
            registry.Register(new UnityMainThreadTool(new Tool("playmode.advance-frame", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationIdempotency.Update, AdvanceFrame), mainThreadId));
            registry.Register(new UnityMainThreadTool(new Tool("playmode.exit", "{\"type\":\"object\",\"additionalProperties\":false}", AutomationIdempotency.Update, Exit), mainThreadId));
        }

        private static object Pause(JObject payload)
        {
            RequireOnly(payload, "paused");
            if (!EditorApplication.isPlaying) throw new InvalidOperationException("PlayMode is not active.");
            if (payload["paused"]?.Type != JTokenType.Boolean) throw new ArgumentException("paused is required.", "paused");
            EditorApplication.isPaused = payload.Value<bool>("paused");
            return State();
        }

        private static object AdvanceFrame(JObject payload)
        {
            RequireOnly(payload);
            if (!EditorApplication.isPlaying || !EditorApplication.isPaused) throw new InvalidOperationException("PlayMode must be active and paused before advancing a frame.");
            EditorApplication.Step();
            return State();
        }

        private static object Exit(JObject payload)
        {
            RequireOnly(payload);
            if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode) return State();
            EditorApplication.isPlaying = false;
            return new { exitRequested = true, isPlaying = EditorApplication.isPlaying, isPlayingOrWillChange = EditorApplication.isPlayingOrWillChangePlaymode };
        }

        private static object State() => new { isPlaying = EditorApplication.isPlaying, isPaused = EditorApplication.isPaused, isPlayingOrWillChange = EditorApplication.isPlayingOrWillChangePlaymode };
        private static void RequireOnly(JObject payload, params string[] allowed)
        {
            foreach (var property in payload.Properties())
            {
                var permitted = false;
                foreach (var name in allowed) if (string.Equals(property.Name, name, StringComparison.Ordinal)) { permitted = true; break; }
                if (!permitted) throw new ArgumentException("The payload contains an unsupported field.", property.Name);
            }
        }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string toolId, string schema, AutomationIdempotency idempotency, Func<JObject, object> handler)
            {
                Descriptor = new EditorToolDescriptor(toolId, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.External, AutomationRisk.Routine, AutomationMaturity.Experimental, "Editor session", toolId + "@1.0.0", AutomationEffects.SessionState, idempotency, AutomationConfirmation.Direct);
                _handler = handler;
            }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "PlayMode session operation completed.", Newtonsoft.Json.JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (Newtonsoft.Json.JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.EditorStateConflict, exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
