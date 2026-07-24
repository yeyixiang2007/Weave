#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Editor.Automation.Contracts
{
    public enum AutomationAccess { ReadOnly, SceneWrite, AssetWrite, ProjectWrite, External }
    [Flags]
    public enum AutomationEffects { None = 0, SessionState = 1, OutputWrite = 2, LongRunning = 4, Reloading = 8, Process = 16, Network = 32, Secrets = 64 }
    public enum AutomationRisk { Routine, Review, Destructive, Privileged }
    public enum AutomationMaturity { Experimental, Qualified, Deprecated }
    public enum AutomationProfileId { Prototype, Standard, Production, Release }
    public enum AutomationOutcome { Succeeded, Rejected, Failed, Cancelled, OutcomeUnknown }
    public enum AutomationIdempotency { Read, Ensure, Create, Update, Job, Destructive }
    public enum AutomationConfirmation { Direct, PreviewRequired, ExplicitRequired }

    public static class AutomationErrorCodes
    {
        public const string InvalidPayload = "invalid_payload";
        public const string ToolUnavailable = "tool_unavailable";
        public const string DescriptorMismatch = "descriptor_mismatch";
        public const string PermissionDenied = "permission_denied";
        public const string EditorStateConflict = "editor_state_conflict";
        public const string UnityApiFailure = "unity_api_failure";
        public const string OutcomeUnknown = "outcome_unknown";
    }

    public sealed class EditorToolDescriptor
    {
        public EditorToolDescriptor(string toolId, string toolVersion, string inputSchema, string outputSchema, AutomationAccess access, AutomationRisk risk, AutomationMaturity maturity, string requiredEditorState, string descriptorHash, AutomationEffects effects = AutomationEffects.None, AutomationIdempotency idempotency = AutomationIdempotency.Read, AutomationConfirmation confirmation = AutomationConfirmation.Direct, TimeSpan? timeout = null)
        {
            ToolId = Require(toolId, nameof(toolId));
            ToolVersion = Require(toolVersion, nameof(toolVersion));
            InputSchema = Require(inputSchema, nameof(inputSchema));
            OutputSchema = Require(outputSchema, nameof(outputSchema));
            RequiredEditorState = Require(requiredEditorState, nameof(requiredEditorState));
            DescriptorHash = Require(descriptorHash, nameof(descriptorHash));
            Access = access;
            Risk = risk;
            Maturity = maturity;
            Effects = effects;
            Idempotency = idempotency;
            Confirmation = confirmation;
            Timeout = timeout ?? TimeSpan.FromSeconds(30);
            if (Timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout), "A tool timeout must be positive.");
        }

        public string ToolId { get; }
        public string ToolVersion { get; }
        public string InputSchema { get; }
        public string OutputSchema { get; }
        public AutomationAccess Access { get; }
        public AutomationRisk Risk { get; }
        public AutomationMaturity Maturity { get; }
        public AutomationEffects Effects { get; }
        public AutomationIdempotency Idempotency { get; }
        public AutomationConfirmation Confirmation { get; }
        public TimeSpan Timeout { get; }
        public string RequiredEditorState { get; }
        public string DescriptorHash { get; }

        private static string Require(string value, string parameter) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A descriptor value is required.", parameter) : value.Trim();
    }

    public sealed class EditorToolInvocation
    {
        public EditorToolInvocation(string toolId, string toolVersion, string payload, string correlationId, string descriptorHash)
        {
            ToolId = Require(toolId, nameof(toolId));
            ToolVersion = Require(toolVersion, nameof(toolVersion));
            Payload = payload ?? throw new ArgumentNullException(nameof(payload));
            CorrelationId = Require(correlationId, nameof(correlationId));
            DescriptorHash = Require(descriptorHash, nameof(descriptorHash));
        }

        public string ToolId { get; }
        public string ToolVersion { get; }
        public string Payload { get; }
        public string CorrelationId { get; }
        public string DescriptorHash { get; }

        private static string Require(string value, string parameter) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("An invocation value is required.", parameter) : value.Trim();
    }

    public sealed class EditorToolResult
    {
        public EditorToolResult(AutomationOutcome outcome, string? errorCode, string message, string payload, string traceId)
        {
            if (outcome == AutomationOutcome.Succeeded && !string.IsNullOrEmpty(errorCode)) throw new ArgumentException("Successful results cannot have an error code.", nameof(errorCode));
            Outcome = outcome;
            ErrorCode = errorCode;
            Message = Require(message, nameof(message));
            Payload = payload ?? throw new ArgumentNullException(nameof(payload));
            TraceId = Require(traceId, nameof(traceId));
        }

        public AutomationOutcome Outcome { get; }
        public string? ErrorCode { get; }
        public string Message { get; }
        public string Payload { get; }
        public string TraceId { get; }
        public bool Succeeded => Outcome == AutomationOutcome.Succeeded;

        public static EditorToolResult Rejected(string errorCode, string message, string traceId) => new EditorToolResult(AutomationOutcome.Rejected, errorCode, message, "{}", traceId);

        private static string Require(string value, string parameter) => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("A result value is required.", parameter) : value.Trim();
    }

    public interface IEditorTool
    {
        EditorToolDescriptor Descriptor { get; }
        Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken);
    }

    public interface IEditorToolGateway
    {
        IReadOnlyList<EditorToolDescriptor> ListTools();
        bool TryDescribe(string toolId, out EditorToolDescriptor descriptor);
        Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken);
    }

    public sealed class AutomationProfilePolicy
    {
        public AutomationProfilePolicy(AutomationProfileId id, IEnumerable<AutomationAccess> allowedAccess, AutomationMaturity minimumMaturity, AutomationEffects allowedEffects = AutomationEffects.None)
        {
            Id = id;
            AllowedAccess = new ReadOnlyCollection<AutomationAccess>(new List<AutomationAccess>(allowedAccess ?? throw new ArgumentNullException(nameof(allowedAccess))));
            MinimumMaturity = minimumMaturity;
            AllowedEffects = allowedEffects;
        }

        public AutomationProfileId Id { get; }
        public IReadOnlyList<AutomationAccess> AllowedAccess { get; }
        public AutomationMaturity MinimumMaturity { get; }
        public AutomationEffects AllowedEffects { get; }
        public bool Allows(EditorToolDescriptor descriptor)
        {
            if (descriptor == null || descriptor.Maturity < MinimumMaturity) return false;
            if ((descriptor.Effects & ~AllowedEffects) != AutomationEffects.None) return false;
            foreach (var access in AllowedAccess) if (access == descriptor.Access) return true;
            return false;
        }

        public static AutomationProfilePolicy Standard { get; } = new AutomationProfilePolicy(AutomationProfileId.Standard, new[] { AutomationAccess.ReadOnly, AutomationAccess.SceneWrite, AutomationAccess.AssetWrite, AutomationAccess.External }, AutomationMaturity.Experimental, AutomationEffects.SessionState | AutomationEffects.OutputWrite | AutomationEffects.LongRunning);
        public static AutomationProfilePolicy Prototype { get; } = new AutomationProfilePolicy(AutomationProfileId.Prototype, new[] { AutomationAccess.ReadOnly, AutomationAccess.SceneWrite, AutomationAccess.AssetWrite, AutomationAccess.External }, AutomationMaturity.Experimental, AutomationEffects.SessionState | AutomationEffects.OutputWrite | AutomationEffects.LongRunning);
        public static AutomationProfilePolicy Production { get; } = new AutomationProfilePolicy(AutomationProfileId.Production, new[] { AutomationAccess.ReadOnly, AutomationAccess.SceneWrite, AutomationAccess.AssetWrite, AutomationAccess.External }, AutomationMaturity.Qualified, AutomationEffects.SessionState | AutomationEffects.OutputWrite | AutomationEffects.LongRunning);
        public static AutomationProfilePolicy Release { get; } = new AutomationProfilePolicy(AutomationProfileId.Release, new[] { AutomationAccess.ReadOnly, AutomationAccess.External }, AutomationMaturity.Qualified, AutomationEffects.OutputWrite | AutomationEffects.LongRunning | AutomationEffects.Process | AutomationEffects.Network | AutomationEffects.Secrets);
    }

    public static class EditorToolDescriptors
    {
        public static IReadOnlyList<EditorToolDescriptor> ReadOnlyCollection(IEnumerable<EditorToolDescriptor> descriptors)
        {
            return new ReadOnlyCollection<EditorToolDescriptor>(new List<EditorToolDescriptor>(descriptors ?? throw new ArgumentNullException(nameof(descriptors))));
        }
    }
}
