#nullable enable

using System;
using System.IO;
using System.Linq;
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
    internal static class UnityAssetManagementTools
    {
        private const string DuplicateRoot = "Assets/Generated/Automation/Duplicates";

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "asset.list-dependencies", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"recursive\":{\"type\":\"boolean\"}},\"required\":[\"assetGuid\",\"recursive\"],\"additionalProperties\":false}", ListDependencies);
            Register(registry, mainThreadId, "asset.resolve-guid", AutomationAccess.ReadOnly, AutomationIdempotency.Read, GuidSchema(), ResolveGuid);
            Register(registry, mainThreadId, "asset.get-labels", AutomationAccess.ReadOnly, AutomationIdempotency.Read, GuidSchema(), GetLabels);
            Register(registry, mainThreadId, "asset.duplicate", AutomationAccess.AssetWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"newName\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"newName\"],\"additionalProperties\":false}", Duplicate);
            Register(registry, mainThreadId, "asset.set-labels", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"labels\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":32,\"uniqueItems\":true}},\"required\":[\"assetGuid\",\"expectedRevision\",\"labels\"],\"additionalProperties\":false}", SetLabels);
            Register(registry, mainThreadId, "importer.inspect", AutomationAccess.ReadOnly, AutomationIdempotency.Read, GuidSchema(), InspectImporter);
        }

        private static string GuidSchema() => "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}";
        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, access, idempotency, schema, handler), mainThreadId));

        private static object ListDependencies(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "recursive"); var guid = RequiredString(payload, "assetGuid"); var path = PathFor(guid); var recursive = RequiredBoolean(payload, "recursive"); var dependencies = AssetDatabase.GetDependencies(path, recursive).Where(dependency => !string.Equals(dependency, path, StringComparison.Ordinal)).Select(dependency => new { assetGuid = AssetDatabase.AssetPathToGUID(dependency), path = dependency, type = AssetDatabase.GetMainAssetTypeAtPath(dependency)?.FullName ?? "Unknown" }).ToArray(); return new { assetGuid = guid, path, recursive, dependencies };
        }
        private static object ResolveGuid(JObject payload) { RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var path = PathFor(guid); return new { assetGuid = guid, path, type = AssetDatabase.GetMainAssetTypeAtPath(path)?.FullName ?? "Unknown", revision = AssetDatabase.GetAssetDependencyHash(path).ToString() }; }
        private static object GetLabels(JObject payload) { RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var path = PathFor(guid); var asset = AssetDatabase.LoadMainAssetAtPath(path); return new { assetGuid = guid, path, labels = AssetDatabase.GetLabels(asset).OrderBy(label => label, StringComparer.Ordinal).ToArray() }; }

        private static object Duplicate(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "newName"); var sourceGuid = RequiredString(payload, "assetGuid"); var source = PathFor(sourceGuid); var name = SafeSegment(RequiredString(payload, "newName")); EnsureFolder(DuplicateRoot); var extension = Path.GetExtension(source); var target = DuplicateRoot + "/" + name + extension; if (AssetDatabase.LoadMainAssetAtPath(target) != null || AssetDatabase.IsValidFolder(target)) throw new InvalidOperationException("The approved duplicate path already exists."); if (!AssetDatabase.CopyAsset(source, target)) throw new InvalidOperationException("Unity did not duplicate the Asset."); AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceSynchronousImport); var guid = AssetDatabase.AssetPathToGUID(target); return new { sourceGuid, assetGuid = guid, path = target, revision = AssetDatabase.GetAssetDependencyHash(target).ToString() };
        }

        private static object SetLabels(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "expectedRevision", "labels"); var guid = RequiredString(payload, "assetGuid"); var path = PathFor(guid); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("The Asset changed after inspection."); var asset = AssetDatabase.LoadMainAssetAtPath(path); var labels = payload["labels"] as JArray ?? throw new ArgumentException("labels is required.", "labels"); if (labels.Count > 32) throw new ArgumentException("labels exceeds the maximum item count.", "labels"); var values = labels.Select(label => label.Value<string>() is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("Each label must be nonempty.", "labels")).Distinct(StringComparer.Ordinal).ToArray(); if (values.Length != labels.Count) throw new ArgumentException("labels must be unique.", "labels"); AssetDatabase.SetLabels(asset, values); AssetDatabase.SaveAssets(); return new { assetGuid = guid, path, labels = values };
        }

        private static object InspectImporter(JObject payload)
        {
            RequireOnly(payload, "assetGuid"); var guid = RequiredString(payload, "assetGuid"); var path = PathFor(guid); var importer = AssetImporter.GetAtPath(path) ?? throw new InvalidOperationException("The Asset has no importer."); object settings = importer is TextureImporter texture ? new { textureType = texture.textureType.ToString(), textureShape = texture.textureShape.ToString(), texture.sRGBTexture, texture.alphaIsTransparency, texture.mipmapEnabled, texture.maxTextureSize, texture.textureCompression } : importer is ModelImporter model ? new { model.globalScale, model.importAnimation, model.animationType, model.importBlendShapes, model.importCameras, model.importLights, model.meshCompression } : importer is AudioImporter audio ? new { audio.forceToMono, audio.loadInBackground, audio.ambisonic, defaultSampleSettings = audio.defaultSampleSettings } : new { }; return new { assetGuid = guid, path, importerType = importer.GetType().FullName, importer.assetTimeStamp, settings };
        }

        private static string PathFor(string guid) { var path = AssetDatabase.GUIDToAssetPath(guid); if (string.IsNullOrEmpty(path) || (AssetDatabase.LoadMainAssetAtPath(path) == null && !AssetDatabase.IsValidFolder(path))) throw new InvalidOperationException("The requested Asset does not exist."); return path; }
        private static string SafeSegment(string value) => value.IndexOfAny(new[] { '/', '\\' }) >= 0 || value == "." || value == ".." ? throw new ArgumentException("newName must be one safe path segment.", "newName") : value;
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static bool RequiredBoolean(JObject payload, string name) => payload[name]?.Type == JTokenType.Boolean ? payload.Value<bool>(name) : throw new ArgumentException("A boolean is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }
        private static void EnsureFolder(string path) { var segments = path.Split('/'); var current = segments[0]; for (var index = 1; index < segments.Length; index++) { var next = current + "/" + segments[index]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, segments[index]); current = next; } }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and AssetDatabase stable", id + "@1.0.0", AutomationEffects.None, idempotency, AutomationConfirmation.Direct); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Asset operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
