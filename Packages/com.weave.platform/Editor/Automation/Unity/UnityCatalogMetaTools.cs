#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityCatalogMetaTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new ListTool(registry), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DescribeTool(registry), mainThreadId));
        }

        private sealed class ListTool : IEditorTool
        {
            private readonly EditorToolRegistry _registry;
            public ListTool(EditorToolRegistry registry) { _registry = registry; }
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("tool.list", "1.0.0", "{\"type\":\"object\",\"properties\":{\"prefix\":{\"type\":[\"string\",\"null\"]}},\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "tool.list@1.0.0", AutomationEffects.None, AutomationIdempotency.Read, AutomationConfirmation.Direct);
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { var payload = JObject.Parse(invocation.Payload); foreach (var property in payload.Properties()) if (property.Name != "prefix") throw new ArgumentException("The payload contains an unsupported field."); var prefix = payload.Value<string>("prefix"); var tools = _registry.ListTools().Where(tool => string.IsNullOrWhiteSpace(prefix) || tool.ToolId.StartsWith(prefix!, StringComparison.Ordinal)).OrderBy(tool => tool.ToolId, StringComparer.Ordinal).ToArray(); return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Tool descriptors listed.", JsonConvert.SerializeObject(new { count = tools.Length, tools }), invocation.CorrelationId)); } catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); } catch (ArgumentException e) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, e.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class DescribeTool : IEditorTool
        {
            private readonly EditorToolRegistry _registry;
            public DescribeTool(EditorToolRegistry registry) { _registry = registry; }
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("tool.describe", "1.0.0", "{\"type\":\"object\",\"properties\":{\"toolId\":{\"type\":\"string\"}},\"required\":[\"toolId\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "tool.describe@1.0.0", AutomationEffects.None, AutomationIdempotency.Read, AutomationConfirmation.Direct);
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { var payload = JObject.Parse(invocation.Payload); if (payload.Properties().Any(property => property.Name != "toolId")) throw new ArgumentException("The payload contains an unsupported field."); var id = payload.Value<string>("toolId"); if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("toolId is required."); return Task.FromResult(_registry.TryDescribe(id!, out var descriptor) ? new EditorToolResult(AutomationOutcome.Succeeded, null, "Tool descriptor read.", JsonConvert.SerializeObject(new { descriptor }), invocation.CorrelationId) : EditorToolResult.Rejected("tool_unavailable", "The requested Tool is not registered.", invocation.CorrelationId)); } catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); } catch (ArgumentException e) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, e.Message, invocation.CorrelationId)); }
            }
        }
    }
}
