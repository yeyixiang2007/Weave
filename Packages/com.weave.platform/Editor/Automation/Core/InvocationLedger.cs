#nullable enable

using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Weave.Editor.Automation.Contracts;

namespace Weave.Editor.Automation.Core
{
    public enum InvocationState { Running, Succeeded, Rejected, Failed, Cancelled, OutcomeUnknown }

    public sealed class InvocationSummary
    {
        internal InvocationSummary(string correlationId, string toolId, DateTimeOffset startedUtc)
        {
            CorrelationId = correlationId;
            ToolId = toolId;
            StartedUtc = startedUtc;
            State = InvocationState.Running;
        }

        public string CorrelationId { get; }
        public string ToolId { get; }
        public DateTimeOffset StartedUtc { get; }
        public DateTimeOffset? CompletedUtc { get; internal set; }
        public InvocationState State { get; internal set; }
        public string? ErrorCode { get; internal set; }
        public string? TraceId { get; internal set; }
    }

    public sealed class InvocationLedger
    {
        private readonly ConcurrentDictionary<string, ActiveInvocation> _active = new ConcurrentDictionary<string, ActiveInvocation>(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, InvocationSummary> _history = new ConcurrentDictionary<string, InvocationSummary>(StringComparer.Ordinal);

        public bool TryInspect(string correlationId, out InvocationSummary summary) => _history.TryGetValue(correlationId, out summary!);

        public bool TryCancel(string correlationId)
        {
            if (!_active.TryGetValue(correlationId, out var active)) return false;
            active.Cancellation.Cancel();
            return true;
        }

        public async Task<EditorToolResult> RunAsync(IEditorTool tool, EditorToolInvocation invocation, CancellationToken cancellationToken)
        {
            var summary = new InvocationSummary(invocation.CorrelationId, invocation.ToolId, DateTimeOffset.UtcNow);
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var active = new ActiveInvocation(summary, cancellation);
            if (!_active.TryAdd(invocation.CorrelationId, active))
            {
                cancellation.Dispose();
                return EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The CorrelationId is already active.", invocation.CorrelationId);
            }
            _history[invocation.CorrelationId] = summary;
            try
            {
                var result = await tool.InvokeAsync(invocation, cancellation.Token);
                Complete(summary, result);
                return result;
            }
            catch (OperationCanceledException)
            {
                var result = new EditorToolResult(AutomationOutcome.Cancelled, "cancelled", "The invocation was cancelled.", "{}", invocation.CorrelationId);
                Complete(summary, result);
                return result;
            }
            catch
            {
                var result = new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, "The invocation failed before a result was returned.", "{}", invocation.CorrelationId);
                Complete(summary, result);
                return result;
            }
            finally
            {
                _active.TryRemove(invocation.CorrelationId, out _);
                cancellation.Dispose();
            }
        }

        private static void Complete(InvocationSummary summary, EditorToolResult result)
        {
            summary.CompletedUtc = DateTimeOffset.UtcNow;
            summary.ErrorCode = result.ErrorCode;
            summary.TraceId = result.TraceId;
            summary.State = result.Outcome == AutomationOutcome.Succeeded ? InvocationState.Succeeded : result.Outcome == AutomationOutcome.Rejected ? InvocationState.Rejected : result.Outcome == AutomationOutcome.Cancelled ? InvocationState.Cancelled : result.Outcome == AutomationOutcome.OutcomeUnknown ? InvocationState.OutcomeUnknown : InvocationState.Failed;
        }

        private sealed class ActiveInvocation
        {
            public ActiveInvocation(InvocationSummary summary, CancellationTokenSource cancellation) { Summary = summary; Cancellation = cancellation; }
            public InvocationSummary Summary { get; }
            public CancellationTokenSource Cancellation { get; }
        }
    }
}
