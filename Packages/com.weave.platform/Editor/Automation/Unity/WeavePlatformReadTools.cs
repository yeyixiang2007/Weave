#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;
using Weave.Editor.Build;
using Weave.Unity.Bootstrap;
using Weave.Unity.Content;

namespace Weave.Unity.Editor.Automation
{
    internal static class WeavePlatformReadTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "weave.runtime-profile.inspect", InspectRuntimeProfile);
            Register(registry, mainThreadId, "weave.runtime-profile.validate", ValidateRuntimeProfile);
            Register(registry, mainThreadId, "weave.content-project.inspect", InspectContentProject);
            Register(registry, mainThreadId, "weave.content-project.validate", ValidateContentProject, true);
            Register(registry, mainThreadId, "weave.asset-bindings.inspect", InspectAssetBindings);
            Register(registry, mainThreadId, "weave.asset-bindings.validate", ValidateAssetBindings);
        }

        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, Func<JObject, object> handler, bool profile = false)
        {
            var properties = profile ? "{\"assetGuid\":{\"type\":\"string\"},\"profileId\":{\"type\":\"string\"}}" : "{\"assetGuid\":{\"type\":\"string\"}}";
            var required = profile ? "[\"assetGuid\",\"profileId\"]" : "[\"assetGuid\"]";
            registry.Register(new UnityMainThreadTool(new Tool(id, "{\"type\":\"object\",\"properties\":" + properties + ",\"required\":" + required + ",\"additionalProperties\":false}", handler), mainThreadId));
        }

        private static object InspectRuntimeProfile(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var profile = Load<RuntimeProfileAsset>(guid); var versionAvailable = profile.TryGetVersion(out var version);
            return new { assetGuid = guid, profileName = profile.ProfileName, diagnosticCapacity = profile.DiagnosticCapacity, composition = profile.ProductComposition == null ? null : new { name = profile.ProductComposition.name, assetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(profile.ProductComposition)) }, versionAvailable, version = versionAvailable ? (object)version : null };
        }

        private static object ValidateRuntimeProfile(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var profile = Load<RuntimeProfileAsset>(guid); var diagnostics = profile.ValidateForStartup(); return new { assetGuid = guid, valid = diagnostics.Count == 0, diagnostics = diagnostics.Select(item => new { item.Code, severity = item.Severity.ToString(), item.Message }).ToArray() };
        }

        private static object InspectContentProject(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var project = LoadContentProject(guid); var definition = project.Definition;
            return new { assetGuid = guid, projectPath = project.ProjectPath, definition.ProjectId, definition.SchemaPath, definition.GameDataVersion, definition.SchemaVersion, sourceRoots = definition.SourceRoots, operationIds = definition.OperationIds, profiles = definition.Profiles.Select(profile => new { profile.Id, outputPolicy = profile.OutputPolicy.ToString(), profile.WarningsBlockBuild }).ToArray() };
        }

        private static object ValidateContentProject(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "profileId"); var guid = RequiredString(payload, "assetGuid"); var report = new ContentBuildRunner().Validate(LoadContentProject(guid), RequiredString(payload, "profileId")); return new { assetGuid = guid, valid = report.IsValid, context = new { report.Context.ProjectId, report.Context.ProfileId, report.Context.InputFingerprint, report.Context.ToolchainVersion }, diagnostics = report.Diagnostics.Select(item => new { item.Code, severity = item.Severity.ToString(), item.Source, item.Message, item.Recommendation }).ToArray(), sources = report.Sources.Select(source => new { source.Source, source.Kind, source.ItemCount, source.Changed }).ToArray() };
        }

        private static object InspectAssetBindings(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var catalog = Load<UnityAssetBindingCatalog>(guid); return new { assetGuid = guid, bindings = catalog.Bindings.Select(binding => new { contentId = binding.ContentIdText, assetGuid = binding.AssetGuid, path = AssetDatabase.GUIDToAssetPath(binding.AssetGuid), address = binding.AddressableKey }).ToArray() };
        }

        private static object ValidateAssetBindings(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var result = UnityAssetBindingCatalogValidator.Validate(Load<UnityAssetBindingCatalog>(guid)); return new { assetGuid = guid, valid = result.IsValid, diagnostics = result.Diagnostics.Select(item => new { item.Code, item.ContentId, item.Message }).ToArray() };
        }

        private static ContentProjectFile LoadContentProject(string guid) { var path = AssetDatabase.GUIDToAssetPath(guid); if (string.IsNullOrEmpty(path) || !path.EndsWith(".content-project.json", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The requested Asset is not a content project definition."); return new ContentProjectLoader().Load(Path.GetFullPath(path)); }
        private static T Load<T>(string guid) where T : UnityEngine.Object { var path = AssetDatabase.GUIDToAssetPath(guid); var value = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path); return value == null ? throw new InvalidOperationException("The requested Asset has the wrong type or does not exist.") : value; }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and Weave domain adapters", id + "@1.0.0"); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Weave domain operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (Exception exception) when (exception is InvalidOperationException || exception is IOException || exception is InvalidDataException) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
