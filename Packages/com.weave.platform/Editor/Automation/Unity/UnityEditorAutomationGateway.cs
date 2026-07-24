#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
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
    [InitializeOnLoad]
    public static class UnityEditorAutomationGateway
    {
        // The session manifest is recreated on every Unity domain reload.
        private static readonly int UnityMainThreadId = Thread.CurrentThread.ManagedThreadId;
        private static readonly EditorToolRegistry Registry = CreateRegistry();
        private static readonly UnityEditorAutomationPipeServer PipeServer = new UnityEditorAutomationPipeServer(Registry);

        public static IEditorToolGateway Current => Registry;

        private static EditorToolRegistry CreateRegistry()
        {
            var registry = new EditorToolRegistry();
            registry.Register(new UnityMainThreadTool(new EditorStatusTool(), UnityMainThreadId));
            UnityInvocationTools.Register(registry, UnityMainThreadId);
            UnitySessionReadTools.Register(registry, UnityMainThreadId);
            UnitySceneViewTools.Register(registry, UnityMainThreadId);
            UnityPlayModeTools.Register(registry, UnityMainThreadId);
            UnityInputActionsTools.Register(registry, UnityMainThreadId);
            UnityUguiTmpTools.Register(registry, UnityMainThreadId);
            UnityAddressablesTools.Register(registry, UnityMainThreadId);
            UnityPrefabTools.Register(registry, UnityMainThreadId);
            UnityAdvancedSceneTools.Register(registry, UnityMainThreadId);
            UnityDiagnosticsTools.Register(registry, UnityMainThreadId);
            WeavePlatformReadTools.Register(registry, UnityMainThreadId);
            UnityAssetManagementTools.Register(registry, UnityMainThreadId);
            UnityMediaInspectionTools.Register(registry, UnityMainThreadId);
            UnityDirectCatalogTools.Register(registry, UnityMainThreadId);
            UnityComponentCatalogTools.Register(registry, UnityMainThreadId);
            UnityAssetCatalogTools.Register(registry, UnityMainThreadId);
            UnityAnimatorCatalogTools.Register(registry, UnityMainThreadId);
            UnityReadOnlyTools.Register(registry, UnityMainThreadId);
            UnitySceneMutationTools.Register(registry, UnityMainThreadId);
            UnityCatalogMetaTools.Register(registry, UnityMainThreadId);
            return registry;
        }

        static UnityEditorAutomationGateway()
        {
            AssemblyReloadEvents.beforeAssemblyReload += PipeServer.Dispose;
            EditorApplication.quitting += PipeServer.Dispose;
            PipeServer.Start();
        }
    }

    public sealed class UnityMainThreadTool : IEditorTool
    {
        private readonly IEditorTool _inner;
        private readonly int _mainThreadId;

        public UnityMainThreadTool(IEditorTool inner, int mainThreadId) { _inner = inner ?? throw new ArgumentNullException(nameof(inner)); _mainThreadId = mainThreadId; }
        public EditorToolDescriptor Descriptor => _inner.Descriptor;

        public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromResult(Cancelled(invocation));
            if (Thread.CurrentThread.ManagedThreadId == _mainThreadId) return _inner.InvokeAsync(invocation, cancellationToken);
            var completion = new TaskCompletionSource<EditorToolResult>();
            EditorApplication.delayCall += () => Execute(invocation, cancellationToken, completion);
            return completion.Task;
        }

        private async void Execute(EditorToolInvocation invocation, CancellationToken cancellationToken, TaskCompletionSource<EditorToolResult> completion)
        {
            try
            {
                if (cancellationToken.IsCancellationRequested) { completion.SetResult(Cancelled(invocation)); return; }
                completion.SetResult(await _inner.InvokeAsync(invocation, cancellationToken));
            }
            catch (OperationCanceledException) { completion.SetResult(new EditorToolResult(AutomationOutcome.Cancelled, "cancelled", "The invocation was cancelled.", "{}", invocation.CorrelationId)); }
            catch (Exception) { completion.SetResult(new EditorToolResult(AutomationOutcome.Failed, AutomationErrorCodes.UnityApiFailure, "The Unity Editor tool failed.", "{}", invocation.CorrelationId)); }
        }

        private static EditorToolResult Cancelled(EditorToolInvocation invocation) => new EditorToolResult(AutomationOutcome.Cancelled, "cancelled", "The invocation was cancelled before Unity execution.", "{}", invocation.CorrelationId);
    }

    internal sealed class EditorStatusTool : IEditorTool
    {
        public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("editor.status", "1.0.0", "{\"type\":\"object\",\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Any", "editor.status@1.0.0");

        public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
        {
            var payload = "{\"isCompiling\":" + EditorApplication.isCompiling.ToString().ToLowerInvariant() + ",\"isUpdating\":" + EditorApplication.isUpdating.ToString().ToLowerInvariant() + ",\"isPlaying\":" + EditorApplication.isPlaying.ToString().ToLowerInvariant() + "}";
            return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Editor status read.", payload, invocation.CorrelationId));
        }
    }

    internal sealed class UnityEditorAutomationPipeServer : IDisposable
    {
        private const int MaximumMessageBytes = 1024 * 1024;
        private readonly IEditorToolGateway _gateway;
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private readonly string _projectId;
        private readonly string _profileId = AutomationProfileId.Standard.ToString();
        private readonly string _sessionId;
        private readonly string _token;
        private readonly string _auditPath;
        private readonly string _manifestPath;
        private readonly string _pipeName;
        private bool _started;
        private bool _disposed;

        public UnityEditorAutomationPipeServer(IEditorToolGateway gateway)
        {
            _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
            _projectId = HashProjectRoot(Directory.GetParent(Application.dataPath)!.FullName);
            _sessionId = Guid.NewGuid().ToString("N");
            _token = CreateToken();
            _pipeName = "weave-editor-" + _projectId.Substring(0, 16) + "-" + _sessionId;
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Weave", "EditorAutomation");
            _manifestPath = Path.Combine(directory, "Sessions", _projectId + "-" + _sessionId + ".json");
            _auditPath = Path.Combine(directory, "Audit", _projectId + "-" + _sessionId + ".jsonl");
        }

        public void Start()
        {
            if (_started || _disposed) return;
            _started = true;
            Directory.CreateDirectory(Path.GetDirectoryName(_manifestPath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(_auditPath)!);
            RemoveStaleManifestsForCurrentProcess();
            File.WriteAllText(_manifestPath, JsonConvert.SerializeObject(new { projectId = _projectId, profileId = _profileId, processId = Process.GetCurrentProcess().Id, sessionId = _sessionId, pipeName = _pipeName, token = _token }));
            _ = ListenAsync(_cancellation.Token);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _cancellation.Cancel();
            if (File.Exists(_manifestPath)) File.Delete(_manifestPath);
            _cancellation.Dispose();
        }

        private async Task ListenAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await pipe.WaitForConnectionAsync(cancellationToken);
                    var request = await ReadMessageAsync(pipe, cancellationToken);
                    await WriteMessageAsync(pipe, await HandleAsync(request, cancellationToken), cancellationToken);
                }
                catch (OperationCanceledException) { return; }
                catch (IOException) { }
                catch (Exception) { }
            }
        }

        private async Task<string> HandleAsync(string requestJson, CancellationToken cancellationToken)
        {
            JObject request;
            try { request = JObject.Parse(requestJson); }
            catch (JsonReaderException) { return Error("invalid_request", "The transport request is not valid JSON."); }
            if (!string.Equals(request.Value<string>("token"), _token, StringComparison.Ordinal) || !string.Equals(request.Value<string>("projectId"), _projectId, StringComparison.Ordinal) || !string.Equals(request.Value<string>("sessionId"), _sessionId, StringComparison.Ordinal) || !string.Equals(request.Value<string>("profileId"), _profileId, StringComparison.Ordinal)) return Error("permission_denied", "The local Editor session rejected the request.");
            var kind = request.Value<string>("kind");
            if (kind == "list") return JsonConvert.SerializeObject(new { kind = "tools", tools = _gateway.ListTools() });
            if (kind == "describe")
            {
                var toolId = request.Value<string>("toolId");
                return !string.IsNullOrWhiteSpace(toolId) && _gateway.TryDescribe(toolId!, out var descriptor)
                    ? JsonConvert.SerializeObject(new { kind = "descriptor", descriptor })
                    : Error("tool_unavailable", "The requested Tool is not registered.");
            }
            if (kind != "invoke") return Error("invalid_request", "The transport request kind is unsupported.");
            var invocation = request["invocation"] as JObject;
            if (invocation == null) return Error("invalid_request", "An invocation is required.");
            try
            {
                var result = await _gateway.InvokeAsync(new EditorToolInvocation(invocation.Value<string>("ToolId")!, invocation.Value<string>("ToolVersion")!, invocation.Value<string>("Payload")!, invocation.Value<string>("CorrelationId")!, invocation.Value<string>("DescriptorHash")!), cancellationToken);
                WriteAudit(invocation.Value<string>("ToolId")!, result);
                return JsonConvert.SerializeObject(new { kind = "result", result });
            }
            catch (ArgumentException) { return Error("invalid_request", "The invocation is incomplete."); }
        }

        private static async Task<string> ReadMessageAsync(Stream stream, CancellationToken cancellationToken)
        {
            var lengthBytes = await ReadExactlyAsync(stream, sizeof(int), cancellationToken);
            var length = BitConverter.ToInt32(lengthBytes, 0);
            if (length < 1 || length > MaximumMessageBytes) throw new IOException("The transport message length is invalid.");
            return Encoding.UTF8.GetString(await ReadExactlyAsync(stream, length, cancellationToken));
        }

        private static async Task WriteMessageAsync(Stream stream, string message, CancellationToken cancellationToken)
        {
            var payload = Encoding.UTF8.GetBytes(message);
            await stream.WriteAsync(BitConverter.GetBytes(payload.Length), 0, sizeof(int), cancellationToken);
            await stream.WriteAsync(payload, 0, payload.Length, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        private static async Task<byte[]> ReadExactlyAsync(Stream stream, int length, CancellationToken cancellationToken)
        {
            var buffer = new byte[length];
            var offset = 0;
            while (offset < length)
            {
                var read = await stream.ReadAsync(buffer, offset, length - offset, cancellationToken);
                if (read == 0) throw new EndOfStreamException("The transport connection closed before the message completed.");
                offset += read;
            }
            return buffer;
        }

        private static string Error(string code, string message) => JsonConvert.SerializeObject(new { kind = "error", code, message });
        private void WriteAudit(string toolId, EditorToolResult result)
        {
            File.AppendAllText(_auditPath, JsonConvert.SerializeObject(new { timestampUtc = DateTimeOffset.UtcNow, toolId, outcome = result.Outcome.ToString(), errorCode = result.ErrorCode, traceId = result.TraceId }) + Environment.NewLine, new UTF8Encoding(false));
        }
        private void RemoveStaleManifestsForCurrentProcess()
        {
            var currentProcessId = Process.GetCurrentProcess().Id;
            var directory = Path.GetDirectoryName(_manifestPath)!;
            foreach (var path in Directory.GetFiles(directory, _projectId + "-*.json"))
            {
                try
                {
                    var manifest = JObject.Parse(File.ReadAllText(path));
                    if (!manifest.TryGetValue("processId", out var processId) || processId.Value<int>() == currentProcessId) File.Delete(path);
                }
                catch (JsonReaderException) { File.Delete(path); }
            }
        }
        private static string CreateToken() { var bytes = new byte[32]; using var random = RandomNumberGenerator.Create(); random.GetBytes(bytes); return Convert.ToBase64String(bytes); }
        private static string HashProjectRoot(string root) { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant()))).Replace("-", string.Empty).ToLowerInvariant(); }
    }
}
