#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Weave.Editor.Automation.Contracts;

namespace Weave.Editor.Automation.Core
{
    public sealed class EditorToolRegistry : IEditorToolGateway
    {
        private readonly Dictionary<string, IEditorTool> _tools = new Dictionary<string, IEditorTool>(StringComparer.Ordinal);
        private readonly AutomationProfilePolicy _policy;
        private readonly InvocationLedger _invocations = new InvocationLedger();

        public EditorToolRegistry(AutomationProfilePolicy? policy = null) { _policy = policy ?? AutomationProfilePolicy.Standard; }

        public void Register(IEditorTool tool)
        {
            if (tool == null) throw new ArgumentNullException(nameof(tool));
            if (_tools.ContainsKey(tool.Descriptor.ToolId)) throw new InvalidOperationException("A tool is already registered for " + tool.Descriptor.ToolId + ".");
            _tools.Add(tool.Descriptor.ToolId, tool);
        }

        public InvocationLedger Invocations => _invocations;

        public IReadOnlyList<EditorToolDescriptor> ListTools()
        {
            return EditorToolDescriptors.ReadOnlyCollection(_tools.Values.Select(tool => tool.Descriptor).Where(_policy.Allows).OrderBy(descriptor => descriptor.ToolId, StringComparer.Ordinal));
        }

        public bool TryDescribe(string toolId, out EditorToolDescriptor descriptor)
        {
            if (toolId != null && _tools.TryGetValue(toolId, out var tool) && _policy.Allows(tool.Descriptor)) { descriptor = tool.Descriptor; return true; }
            descriptor = null!;
            return false;
        }

        public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
        {
            if (invocation == null) throw new ArgumentNullException(nameof(invocation));
            var traceId = invocation.CorrelationId;
            if (!_tools.TryGetValue(invocation.ToolId, out var tool)) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.ToolUnavailable, "The requested tool is not registered.", traceId));
            if (!_policy.Allows(tool.Descriptor)) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.PermissionDenied, "The current automation profile does not allow the requested tool.", traceId));
            if (!string.Equals(tool.Descriptor.ToolVersion, invocation.ToolVersion, StringComparison.Ordinal) || !string.Equals(tool.Descriptor.DescriptorHash, invocation.DescriptorHash, StringComparison.Ordinal)) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.DescriptorMismatch, "The invocation does not match the registered descriptor.", traceId));
            return _invocations.RunAsync(tool, invocation, cancellationToken);
        }
    }
}
