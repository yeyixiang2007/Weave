#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityAddressablesTools
    {
        private const int MaximumResults = 250;

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "addressables.inspect", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"additionalProperties\":false}", Inspect);
            Register(registry, mainThreadId, "addressables.list-groups", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"additionalProperties\":false}", ListGroups);
            Register(registry, mainThreadId, "addressables.inspect-entry", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", InspectEntry);
            Register(registry, mainThreadId, "addressables.set-labels", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"labels\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":32,\"uniqueItems\":true}},\"required\":[\"assetGuid\",\"expectedRevision\",\"labels\"],\"additionalProperties\":false}", SetLabels);
            Register(registry, mainThreadId, "addressables.validate", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"additionalProperties\":false}", Validate);
        }

        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, access, idempotency, schema, handler), mainThreadId));

        private static object Inspect(JObject payload)
        {
            RequireOnly(payload); var settings = RequireSettings(); var path = AssetDatabase.GetAssetPath(settings);
            return new { settingsGuid = AssetDatabase.AssetPathToGUID(path), path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), activeProfileId = settings.activeProfileId, defaultGroup = settings.DefaultGroup == null ? null : settings.DefaultGroup.Name, labels = settings.GetLabels().OrderBy(label => label, StringComparer.Ordinal).ToArray(), groups = DescribeGroups(settings) };
        }

        private static object ListGroups(JObject payload) { RequireOnly(payload); var settings = RequireSettings(); return new { groups = DescribeGroups(settings) }; }
        private static object InspectEntry(JObject payload) { RequireOnly(payload, "assetGuid"); var settings = RequireSettings(); var entry = settings.FindAssetEntry(RequiredString(payload, "assetGuid")); if (entry == null) throw new InvalidOperationException("The requested Asset is not an Addressables entry."); return DescribeEntry(entry); }

        private static object SetLabels(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "expectedRevision", "labels"); var settings = RequireSettings(); RequireRevision(settings, payload); var entry = settings.FindAssetEntry(RequiredString(payload, "assetGuid")); if (entry == null) throw new InvalidOperationException("The requested Asset is not an Addressables entry.");
            var labels = payload["labels"] as JArray ?? throw new ArgumentException("labels is required.", "labels"); if (labels.Count > 32) throw new ArgumentException("labels exceeds the maximum item count.", "labels"); var requested = labels.Select(label => label.Value<string>() is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("Each label must be a nonempty string.", "labels")).Distinct(StringComparer.Ordinal).ToArray(); if (requested.Length != labels.Count) throw new ArgumentException("labels must be unique.", "labels");
            foreach (var label in entry.labels.ToArray()) entry.SetLabel(label, false, true, false); foreach (var label in requested) entry.SetLabel(label, true, true, false); EditorUtility.SetDirty(settings); EditorUtility.SetDirty(entry.parentGroup); AssetDatabase.SaveAssets(); return DescribeEntry(entry);
        }

        private static object Validate(JObject payload)
        {
            RequireOnly(payload); var settings = RequireSettings(); var entries = settings.groups.Where(group => group != null).SelectMany(group => group.entries).ToArray(); var duplicateAddresses = entries.GroupBy(entry => entry.address, StringComparer.Ordinal).Where(group => !string.IsNullOrWhiteSpace(group.Key) && group.Count() > 1).Select(group => group.Key).ToArray(); var missingAssets = entries.Where(entry => string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(entry.guid))).Select(entry => entry.guid).ToArray(); var duplicateGuids = entries.GroupBy(entry => entry.guid, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToArray(); return new { valid = duplicateAddresses.Length == 0 && missingAssets.Length == 0 && duplicateGuids.Length == 0, duplicateAddresses, missingAssets, duplicateGuids };
        }

        private static object[] DescribeGroups(AddressableAssetSettings settings) => settings.groups.Where(group => group != null).OrderBy(group => group.Name, StringComparer.Ordinal).Take(MaximumResults).Select(group => (object)new { name = group.Name, guid = group.Guid, readOnly = group.ReadOnly, entryCount = group.entries.Count, schemas = group.Schemas.Select(schema => schema.GetType().FullName).ToArray() }).ToArray();
        private static object DescribeEntry(AddressableAssetEntry entry) => new { assetGuid = entry.guid, path = AssetDatabase.GUIDToAssetPath(entry.guid), entry.address, group = entry.parentGroup == null ? null : entry.parentGroup.Name, labels = entry.labels.OrderBy(label => label, StringComparer.Ordinal).ToArray(), readOnly = entry.ReadOnly };
        private static AddressableAssetSettings RequireSettings() => AddressableAssetSettingsDefaultObject.Settings ?? throw new InvalidOperationException("Addressables settings are not configured for this project.");
        private static void RequireRevision(AddressableAssetSettings settings, JObject payload) { var path = AssetDatabase.GetAssetPath(settings); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("Addressables settings changed after inspection."); }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and Addressables package", id + "@1.0.0", AutomationEffects.None, idempotency, AutomationConfirmation.Direct); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Addressables operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
