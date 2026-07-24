#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Weave.Editor.Automation.Contracts;

namespace Weave.Editor.McpServer
{
    public interface ILocalEditorTransport
    {
        Task<IReadOnlyList<EditorToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken);
        Task<EditorToolDescriptor?> DescribeToolAsync(string toolId, CancellationToken cancellationToken);
        Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken);
    }

    public sealed class NamedPipeEditorTransport : ILocalEditorTransport
    {
        private const int MaximumMessageBytes = 1024 * 1024;
        private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(5);
        private readonly string _projectId;
        private readonly string _profileId;
        private readonly string _sessionId;
        private readonly string _pipeName;
        private readonly string _token;

        private NamedPipeEditorTransport(string projectId, string profileId, string sessionId, string pipeName, string token) { _projectId = projectId; _profileId = profileId; _sessionId = sessionId; _pipeName = pipeName; _token = token; }

        public static NamedPipeEditorTransport ConnectToProject(string projectRoot)
        {
            return ConnectToProject(projectRoot, GetSessionsDirectory());
        }

        internal static NamedPipeEditorTransport ConnectToProject(string projectRoot, string sessionsDirectory)
        {
            if (string.IsNullOrWhiteSpace(projectRoot)) throw new ArgumentException("A project root is required.", nameof(projectRoot));
            if (string.IsNullOrWhiteSpace(sessionsDirectory)) throw new ArgumentException("A sessions directory is required.", nameof(sessionsDirectory));
            var projectId = HashProjectRoot(projectRoot);
            var manifests = Directory.Exists(sessionsDirectory) ? Directory.GetFiles(sessionsDirectory, projectId + "-*.json") : Array.Empty<string>();
            if (manifests.Length != 1) throw new InvalidOperationException(manifests.Length == 0 ? "No active Unity Editor automation session was found for the project." : "More than one Unity Editor automation session matches the project.");
            using var document = JsonDocument.Parse(File.ReadAllText(manifests[0]));
            var root = document.RootElement;
            var processId = root.GetProperty("processId").GetInt32();
            try { _ = Process.GetProcessById(processId); }
            catch (ArgumentException) { throw new InvalidOperationException("The Unity Editor automation session is no longer running."); }
            var profileId = root.TryGetProperty("profileId", out var profileValue) && !string.IsNullOrWhiteSpace(profileValue.GetString()) ? profileValue.GetString()! : "Standard";
            return new NamedPipeEditorTransport(root.GetProperty("projectId").GetString()!, profileId, root.GetProperty("sessionId").GetString()!, root.GetProperty("pipeName").GetString()!, root.GetProperty("token").GetString()!);
        }

        public static async Task VerifyWrongTokenRejectedAsync(string projectRoot, CancellationToken cancellationToken)
        {
            var valid = ConnectToProject(projectRoot);
            await VerifyRejectedAsync(new NamedPipeEditorTransport(valid._projectId, valid._profileId, valid._sessionId, valid._pipeName, "invalid-token"), cancellationToken, "token");
        }

        public static async Task VerifySessionBoundariesAsync(string projectRoot, CancellationToken cancellationToken)
        {
            var valid = ConnectToProject(projectRoot);
            await VerifyRejectedAsync(new NamedPipeEditorTransport(valid._projectId, valid._profileId, valid._sessionId, valid._pipeName, "invalid-token"), cancellationToken, "token");
            await VerifyRejectedAsync(new NamedPipeEditorTransport("invalid-project", valid._profileId, valid._sessionId, valid._pipeName, valid._token), cancellationToken, "project");
            await VerifyRejectedAsync(new NamedPipeEditorTransport(valid._projectId, valid._profileId, "invalid-session", valid._pipeName, valid._token), cancellationToken, "session");

            var verificationDirectory = Path.Combine(Path.GetTempPath(), "Weave", "EditorAutomation", Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(verificationDirectory);
                File.WriteAllText(Path.Combine(verificationDirectory, HashProjectRoot(projectRoot) + "-invalid-process.json"), "{\"processId\":-1}");
                ExpectConnectionRejected(projectRoot, verificationDirectory, "no longer running");

                File.Delete(Path.Combine(verificationDirectory, HashProjectRoot(projectRoot) + "-invalid-process.json"));
                File.WriteAllText(Path.Combine(verificationDirectory, HashProjectRoot(projectRoot) + "-first.json"), "{}");
                File.WriteAllText(Path.Combine(verificationDirectory, HashProjectRoot(projectRoot) + "-second.json"), "{}");
                ExpectConnectionRejected(projectRoot, verificationDirectory, "more than one");
            }
            finally
            {
                if (Directory.Exists(verificationDirectory)) Directory.Delete(verificationDirectory, true);
            }
        }

        private static async Task VerifyRejectedAsync(NamedPipeEditorTransport invalid, CancellationToken cancellationToken, string boundary)
        {
            try { await invalid.ListToolsAsync(cancellationToken); }
            catch (InvalidOperationException exception) when (exception.Message.IndexOf("rejected", StringComparison.OrdinalIgnoreCase) >= 0) { return; }
            throw new InvalidOperationException("The Unity Editor session accepted an invalid " + boundary + ".");
        }

        private static void ExpectConnectionRejected(string projectRoot, string sessionsDirectory, string expectedMessage)
        {
            try { _ = ConnectToProject(projectRoot, sessionsDirectory); }
            catch (InvalidOperationException exception) when (exception.Message.IndexOf(expectedMessage, StringComparison.OrdinalIgnoreCase) >= 0) { return; }
            throw new InvalidOperationException("The session manifest validation did not reject " + expectedMessage + ".");
        }

        public async Task<IReadOnlyList<EditorToolDescriptor>> ListToolsAsync(CancellationToken cancellationToken)
        {
            using var response = JsonDocument.Parse(await SendAsync(new { kind = "list", token = _token, projectId = _projectId, profileId = _profileId, sessionId = _sessionId }, cancellationToken));
            ThrowIfError(response.RootElement);
            return JsonSerializer.Deserialize<List<EditorToolDescriptor>>(response.RootElement.GetProperty("tools").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        }

        public async Task<EditorToolDescriptor?> DescribeToolAsync(string toolId, CancellationToken cancellationToken)
        {
            using var response = JsonDocument.Parse(await SendAsync(new { kind = "describe", token = _token, projectId = _projectId, profileId = _profileId, sessionId = _sessionId, toolId }, cancellationToken));
            if (response.RootElement.TryGetProperty("kind", out var kind) && kind.GetString() == "error" && response.RootElement.GetProperty("code").GetString() == "tool_unavailable") return null;
            ThrowIfError(response.RootElement);
            return JsonSerializer.Deserialize<EditorToolDescriptor>(response.RootElement.GetProperty("descriptor").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }

        public async Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
        {
            using var response = JsonDocument.Parse(await SendAsync(new { kind = "invoke", token = _token, projectId = _projectId, profileId = _profileId, sessionId = _sessionId, invocation }, cancellationToken));
            ThrowIfError(response.RootElement);
            return JsonSerializer.Deserialize<EditorToolResult>(response.RootElement.GetProperty("result").GetRawText(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        }

        private async Task<string> SendAsync(object request, CancellationToken cancellationToken)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            var requestToken = timeout.Token;
            using var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync((int)RequestTimeout.TotalMilliseconds, requestToken);
            var payload = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request));
            await pipe.WriteAsync(BitConverter.GetBytes(payload.Length), requestToken);
            await pipe.WriteAsync(payload, requestToken);
            await pipe.FlushAsync(requestToken);
            var length = BitConverter.ToInt32(await ReadExactlyAsync(pipe, sizeof(int), requestToken), 0);
            if (length < 1 || length > MaximumMessageBytes) throw new IOException("The Editor transport response length is invalid.");
            return Encoding.UTF8.GetString(await ReadExactlyAsync(pipe, length, requestToken));
        }

        private static async Task<byte[]> ReadExactlyAsync(Stream stream, int length, CancellationToken cancellationToken)
        {
            var buffer = new byte[length];
            var offset = 0;
            while (offset < length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(offset, length - offset), cancellationToken);
                if (read == 0) throw new EndOfStreamException("The Editor transport closed before the message completed.");
                offset += read;
            }
            return buffer;
        }

        private static void ThrowIfError(JsonElement response)
        {
            if (response.TryGetProperty("kind", out var kind) && kind.GetString() == "error") throw new InvalidOperationException(response.GetProperty("message").GetString());
        }

        private static string HashProjectRoot(string root)
        {
            using var hash = SHA256.Create();
            var normalized = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar).ToUpperInvariant();
            return Convert.ToHexString(hash.ComputeHash(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
        }

        private static string GetSessionsDirectory() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Weave", "EditorAutomation", "Sessions");
    }

    public sealed class McpProtocolHost
    {
        private readonly ILocalEditorTransport _transport;

        public McpProtocolHost(ILocalEditorTransport transport) { _transport = transport ?? throw new ArgumentNullException(nameof(transport)); }

        public async Task RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
        {
            string? line;
            while ((line = await input.ReadLineAsync()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                await output.WriteLineAsync(await HandleAsync(line.TrimStart('\uFEFF'), cancellationToken));
                await output.FlushAsync();
            }
        }

        public async Task<string> HandleAsync(string requestJson, CancellationToken cancellationToken)
        {
            try
            {
                using var document = JsonDocument.Parse(requestJson);
                var root = document.RootElement;
                var id = root.TryGetProperty("id", out var idValue) ? idValue.GetRawText() : "null";
                var method = root.TryGetProperty("method", out var methodValue) ? methodValue.GetString() : null;
                if (method == "initialize") return Success(id, "{\"protocolVersion\":\"2025-03-26\",\"serverInfo\":{\"name\":\"weave-editor\",\"version\":\"0.1.0\"},\"capabilities\":{\"tools\":{}}}");
                if (method == "tools/list") return await ListToolsAsync(id, cancellationToken);
                if (method == "tools/call") return await CallToolAsync(id, root, cancellationToken);
                return Error(id, -32601, "Method not found.");
            }
            catch (JsonException) { return Error("null", -32700, "Parse error."); }
            catch (OperationCanceledException) { return Error("null", -32001, "The Unity Editor session did not respond; no invocation was replayed."); }
            catch (TimeoutException) { return Error("null", -32001, "The Unity Editor session did not respond; no invocation was replayed."); }
            catch (IOException) { return Error("null", -32001, "The Unity Editor session is unavailable; no invocation was replayed."); }
        }

        private async Task<string> ListToolsAsync(string id, CancellationToken cancellationToken)
        {
            var tools = await _transport.ListToolsAsync(cancellationToken);
            var payload = JsonSerializer.Serialize(new { tools = ManagementToolDefinitions.Concat(tools.Select(tool => new { name = ToMcpName(tool.ToolId), description = tool.RequiredEditorState, inputSchema = McpToolSchema.FromDescriptor(tool) })).ToArray() });
            return Success(id, payload);
        }

        private async Task<string> CallToolAsync(string id, JsonElement root, CancellationToken cancellationToken)
        {
            if (!root.TryGetProperty("params", out var parameters) || !parameters.TryGetProperty("name", out var nameValue)) return Error(id, -32602, "Tool name is required.");
            var name = nameValue.GetString() ?? string.Empty;
            if (string.Equals(name, "weave_editor_list_tools", StringComparison.Ordinal)) return await ListToolsAsync(id, cancellationToken);
            if (string.Equals(name, "weave_editor_describe_tool", StringComparison.Ordinal)) return await DescribeToolAsync(id, parameters, cancellationToken);
            var toolId = FromMcpName(nameValue.GetString() ?? string.Empty);
            if (!parameters.TryGetProperty("arguments", out var arguments)) return Error(id, -32602, "Tool arguments are required.");
            var correlationId = arguments.TryGetProperty("correlationId", out var correlationValue) ? correlationValue.GetString() : null;
            var descriptor = (await _transport.ListToolsAsync(cancellationToken)).SingleOrDefault(candidate => string.Equals(candidate.ToolId, toolId, StringComparison.Ordinal));
            if (descriptor == null) return Error(id, -32602, "The requested tool is unavailable.");
            var result = await _transport.InvokeAsync(new EditorToolInvocation(toolId, descriptor.ToolVersion, arguments.GetRawText(), string.IsNullOrWhiteSpace(correlationId) ? Guid.NewGuid().ToString("N") : correlationId, descriptor.DescriptorHash), cancellationToken);
            return Success(id, JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = result.Message } }, isError = !result.Succeeded, structuredContent = new { outcome = result.Outcome.ToString(), result.ErrorCode, result.Payload, result.TraceId } }));
        }

        private async Task<string> DescribeToolAsync(string id, JsonElement parameters, CancellationToken cancellationToken)
        {
            if (!parameters.TryGetProperty("arguments", out var arguments) || !arguments.TryGetProperty("toolId", out var toolIdValue) || string.IsNullOrWhiteSpace(toolIdValue.GetString())) return Error(id, -32602, "toolId is required.");
            var descriptor = await _transport.DescribeToolAsync(toolIdValue.GetString()!, cancellationToken);
            if (descriptor == null) return Error(id, -32602, "The requested tool is unavailable.");
            return Success(id, JsonSerializer.Serialize(new { content = new[] { new { type = "text", text = descriptor.ToolId } }, structuredContent = descriptor }));
        }

        private static string ToMcpName(string toolId) => "weave_editor_" + toolId.Replace(".", "__");
        private static string FromMcpName(string name) => name.StartsWith("weave_editor_", StringComparison.Ordinal) ? name.Substring("weave_editor_".Length).Replace("__", ".") : name;
        private static readonly object[] ManagementToolDefinitions =
        {
            new { name = "weave_editor_list_tools", description = "List effective Weave Editor tool descriptors.", inputSchema = JsonDocument.Parse("{\"type\":\"object\",\"additionalProperties\":false}").RootElement },
            new { name = "weave_editor_describe_tool", description = "Describe one effective Weave Editor tool.", inputSchema = JsonDocument.Parse("{\"type\":\"object\",\"properties\":{\"toolId\":{\"type\":\"string\"}},\"required\":[\"toolId\"],\"additionalProperties\":false}").RootElement }
        };
        private static string Success(string id, string result) => "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"result\":" + result + "}";
        private static string Error(string id, int code, string message) => "{\"jsonrpc\":\"2.0\",\"id\":" + id + ",\"error\":{\"code\":" + code + ",\"message\":\"" + message + "\"}}";
    }

    public static class McpToolSchema
    {
        public static JsonElement FromDescriptor(EditorToolDescriptor descriptor)
        {
            if (descriptor == null) throw new ArgumentNullException(nameof(descriptor));
            var schema = JsonNode.Parse(descriptor.InputSchema) as JsonObject;
            if (schema == null) throw new InvalidOperationException("An MCP tool input schema must be a JSON object.");
            var properties = schema["properties"] as JsonObject;
            if (properties == null)
            {
                properties = new JsonObject();
                schema["properties"] = properties;
            }
            if (!properties.ContainsKey("correlationId")) properties["correlationId"] = new JsonObject { ["type"] = "string", ["description"] = "Optional caller correlation identifier." };
            schema["x-weave-tool-id"] = descriptor.ToolId;
            schema["x-weave-tool-version"] = descriptor.ToolVersion;
            schema["x-weave-descriptor-hash"] = descriptor.DescriptorHash;
            using var document = JsonDocument.Parse(schema.ToJsonString());
            return document.RootElement.Clone();
        }
    }
}
