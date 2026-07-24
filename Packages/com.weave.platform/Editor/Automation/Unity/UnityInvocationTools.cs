#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityInvocationTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new InspectTool(registry.Invocations), mainThreadId));
            registry.Register(new UnityMainThreadTool(new CancelTool(registry.Invocations), mainThreadId));
        }

        private sealed class InspectTool : IEditorTool
        {
            private readonly InvocationLedger _ledger;
            public InspectTool(InvocationLedger ledger) { _ledger = ledger; }
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("invocation.inspect", "1.0.0", "{\"type\":\"object\",\"properties\":{\"correlationId\":{\"type\":\"string\"}},\"required\":[\"correlationId\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "invocation.inspect@1.0.0", AutomationEffects.None, AutomationIdempotency.Read, AutomationConfirmation.Direct);

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var correlationId = RequiredCorrelationId(invocation.Payload);
                    if (!_ledger.TryInspect(correlationId, out var summary)) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "No invocation was recorded for the requested CorrelationId.", invocation.CorrelationId));
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Invocation summary read.", JsonConvert.SerializeObject(new { correlationId = summary.CorrelationId, toolId = summary.ToolId, state = summary.State.ToString(), startedUtc = summary.StartedUtc, completedUtc = summary.CompletedUtc, summary.ErrorCode, summary.TraceId }), invocation.CorrelationId));
                }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class CancelTool : IEditorTool
        {
            private readonly InvocationLedger _ledger;
            public CancelTool(InvocationLedger ledger) { _ledger = ledger; }
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("invocation.cancel", "1.0.0", "{\"type\":\"object\",\"properties\":{\"correlationId\":{\"type\":\"string\"}},\"required\":[\"correlationId\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.External, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "invocation.cancel@1.0.0", AutomationEffects.SessionState, AutomationIdempotency.Job, AutomationConfirmation.Direct);

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var correlationId = RequiredCorrelationId(invocation.Payload);
                    return Task.FromResult(_ledger.TryCancel(correlationId)
                        ? new EditorToolResult(AutomationOutcome.Succeeded, null, "Cancellation requested for the invocation.", "{}", invocation.CorrelationId)
                        : EditorToolResult.Rejected("target_not_found", "The requested invocation is not active.", invocation.CorrelationId));
                }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }

        private static string RequiredCorrelationId(string payload)
        {
            try
            {
                var value = JObject.Parse(payload).Value<string>("correlationId");
                return string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("correlationId is required.", "correlationId") : value.Trim();
            }
            catch (JsonReaderException) { throw new ArgumentException("The payload must be a JSON object.", "payload"); }
        }
    }
}
