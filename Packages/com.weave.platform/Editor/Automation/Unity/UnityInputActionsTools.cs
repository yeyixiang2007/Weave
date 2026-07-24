#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityInputActionsTools
    {
        private const string ApprovedRoot = "Assets/Generated/Automation/Input";

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "input-actions.inspect", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", Inspect);
            Register(registry, mainThreadId, "input-actions.create", AutomationAccess.AssetWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"assetName\":{\"type\":\"string\"}},\"required\":[\"assetName\"],\"additionalProperties\":false}", Create);
            Register(registry, mainThreadId, "input-actions.add-map", AutomationAccess.AssetWrite, AutomationIdempotency.Update, MutationSchema("mapName"), AddMap);
            Register(registry, mainThreadId, "input-actions.add-action", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"mapName\":{\"type\":\"string\"},\"actionName\":{\"type\":\"string\"},\"actionType\":{\"enum\":[\"Button\",\"Value\",\"PassThrough\"]},\"expectedControlLayout\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"expectedRevision\",\"mapName\",\"actionName\",\"actionType\"],\"additionalProperties\":false}", AddAction);
            Register(registry, mainThreadId, "input-actions.add-binding", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"mapName\":{\"type\":\"string\"},\"actionName\":{\"type\":\"string\"},\"path\":{\"type\":\"string\"},\"groups\":{\"type\":\"string\"},\"processors\":{\"type\":\"string\"},\"interactions\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"expectedRevision\",\"mapName\",\"actionName\",\"path\"],\"additionalProperties\":false}", AddBinding);
            Register(registry, mainThreadId, "input-actions.add-control-scheme", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"schemeName\":{\"type\":\"string\"},\"bindingGroup\":{\"type\":\"string\"},\"requiredDevices\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":16}},\"required\":[\"assetGuid\",\"expectedRevision\",\"schemeName\",\"requiredDevices\"],\"additionalProperties\":false}", AddControlScheme);
            Register(registry, mainThreadId, "input-actions.validate", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", Validate);
        }

        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, access, idempotency, schema, handler), mainThreadId));
        private static string MutationSchema(string field) => "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"" + field + "\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"expectedRevision\",\"" + field + "\"],\"additionalProperties\":false}";

        private static object Inspect(JObject payload) => Describe(Load(payload, false));
        private static object Validate(JObject payload)
        {
            var asset = Load(payload, false);
            var duplicateMaps = asset.actionMaps.GroupBy(map => map.name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
            var duplicateActions = asset.actionMaps.SelectMany(map => map.actions.GroupBy(action => action.name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => map.name + "/" + group.Key)).ToArray();
            var invalidBindings = asset.actionMaps.SelectMany(map => map.actions).SelectMany(action => action.bindings.Select(binding => new { action = action.actionMap!.name + "/" + action.name, binding })).Where(item => string.IsNullOrWhiteSpace(item.binding.effectivePath)).Select(item => item.action).ToArray();
            return new { assetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)), valid = duplicateMaps.Length == 0 && duplicateActions.Length == 0 && invalidBindings.Length == 0, duplicateMaps, duplicateActions, invalidBindings };
        }

        private static object Create(JObject payload)
        {
            RequireOnly(payload, "assetName");
            var name = SafeSegment(RequiredString(payload, "assetName"), "assetName");
            EnsureFolder(ApprovedRoot);
            var path = ApprovedRoot + "/" + name + ".asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("The approved InputActionAsset path already exists.");
            var asset = ScriptableObject.CreateInstance<InputActionAsset>();
            asset.name = name;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssets();
            return Describe(asset);
        }

        private static object AddMap(JObject payload)
        {
            var asset = Load(payload, true);
            var name = RequiredString(payload, "mapName");
            if (asset.FindActionMap(name, false) != null) throw new ArgumentException("The action map already exists.", "mapName");
            asset.AddActionMap(name);
            Save(asset);
            return Describe(asset);
        }

        private static object AddAction(JObject payload)
        {
            var asset = Load(payload, true);
            var map = RequireMap(asset, RequiredString(payload, "mapName"));
            var name = RequiredString(payload, "actionName");
            if (map.FindAction(name, false) != null) throw new ArgumentException("The action already exists.", "actionName");
            if (!Enum.TryParse(RequiredString(payload, "actionType"), out InputActionType type)) throw new ArgumentException("The action type is invalid.", "actionType");
            map.AddAction(name, type, expectedControlLayout: OptionalString(payload, "expectedControlLayout"));
            Save(asset);
            return Describe(asset);
        }

        private static object AddBinding(JObject payload)
        {
            var asset = Load(payload, true);
            var action = RequireMap(asset, RequiredString(payload, "mapName")).FindAction(RequiredString(payload, "actionName"), true);
            action.AddBinding(RequiredString(payload, "path"), interactions: OptionalString(payload, "interactions"), processors: OptionalString(payload, "processors"), groups: OptionalString(payload, "groups"));
            Save(asset);
            return Describe(asset);
        }

        private static object AddControlScheme(JObject payload)
        {
            var asset = Load(payload, true);
            var name = RequiredString(payload, "schemeName");
            if (asset.controlSchemes.Any(scheme => string.Equals(scheme.name, name, StringComparison.Ordinal))) throw new ArgumentException("The control scheme already exists.", "schemeName");
            var devices = payload["requiredDevices"] as JArray ?? throw new ArgumentException("requiredDevices is required.", "requiredDevices");
            if (devices.Count > 16) throw new ArgumentException("requiredDevices exceeds the maximum item count.", "requiredDevices");
            var bindingGroup = OptionalString(payload, "bindingGroup");
            if (bindingGroup != null && !string.Equals(bindingGroup, name, StringComparison.Ordinal)) throw new ArgumentException("Input System 1.7 requires the control-scheme binding group to match its name.", "bindingGroup");
            var syntax = asset.AddControlScheme(name);
            foreach (var device in devices) syntax = syntax.WithRequiredDevice(device.Value<string>() ?? throw new ArgumentException("Each device must be a string.", "requiredDevices"));
            Save(asset);
            return Describe(asset);
        }

        private static InputActionAsset Load(JObject payload, bool mutation)
        {
            var allowed = mutation ? new[] { "assetGuid", "expectedRevision", "mapName", "actionName", "actionType", "expectedControlLayout", "path", "groups", "processors", "interactions", "schemeName", "bindingGroup", "requiredDevices" } : new[] { "assetGuid" };
            RequireOnly(payload, allowed);
            var guid = RequiredString(payload, "assetGuid");
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<InputActionAsset>(path);
            if (asset == null) throw new InvalidOperationException("The requested Asset is not an InputActionAsset.");
            if (mutation && !string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("The InputActionAsset changed after inspection.");
            return asset;
        }

        private static InputActionMap RequireMap(InputActionAsset asset, string name) => asset.FindActionMap(name, false) ?? throw new ArgumentException("The action map does not exist.", "mapName");
        private static object Describe(InputActionAsset asset)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            return new { assetGuid = AssetDatabase.AssetPathToGUID(path), path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), maps = asset.actionMaps.Select(map => new { map.name, id = map.id.ToString(), actions = map.actions.Select(action => new { action.name, id = action.id.ToString(), type = action.type.ToString(), action.expectedControlType, bindings = action.bindings.Select(binding => new { binding.path, binding.groups, binding.processors, binding.interactions, binding.isComposite, binding.isPartOfComposite }).ToArray() }).ToArray() }).ToArray(), controlSchemes = asset.controlSchemes.Select(scheme => new { scheme.name, scheme.bindingGroup, devices = scheme.deviceRequirements.Select(device => new { device.controlPath, device.isOptional, device.isOR }).ToArray() }).ToArray() };
        }
        private static void Save(InputActionAsset asset) { EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets(); AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(asset), ImportAssetOptions.ForceUpdate); }
        private static string SafeSegment(string value, string parameter) => value.IndexOfAny(new[] { '/', '\\' }) >= 0 || value == "." || value == ".." ? throw new ArgumentException(parameter + " must be one safe path segment.", parameter) : value;
        private static string RequiredString(JObject payload, string name) => OptionalString(payload, name) ?? throw new ArgumentException("A nonempty string is required.", name);
        private static string? OptionalString(JObject payload, string name) => payload[name] == null ? null : payload[name]!.Type == JTokenType.String && !string.IsNullOrWhiteSpace(payload.Value<string>(name)) ? payload.Value<string>(name)!.Trim() : throw new ArgumentException("A string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }
        private static void EnsureFolder(string path) { var segments = path.Split('/'); var current = segments[0]; for (var i = 1; i < segments.Length; i++) { var next = current + "/" + segments[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, segments[i]); current = next; } }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and Input System package", id + "@1.0.0", AutomationEffects.None, idempotency, AutomationConfirmation.Direct); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Input Actions operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
