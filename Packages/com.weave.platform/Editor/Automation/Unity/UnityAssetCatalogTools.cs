#nullable enable

using System;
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
    internal static class UnityAssetCatalogTools
    {
        private const string Root = "Assets/Generated/Automation";
        public static void Register(EditorToolRegistry registry, int threadId)
        {
            Add(registry, threadId, "material.create", AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"shaderGuid\":{\"type\":\"string\"}},\"required\":[\"name\",\"shaderGuid\"],\"additionalProperties\":false}", CreateMaterial);
            Add(registry, threadId, "material.duplicate", AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"materialGuid\":{\"type\":\"string\"}},\"required\":[\"name\",\"materialGuid\"],\"additionalProperties\":false}", DuplicateMaterial);
            Add(registry, threadId, "material.set-property", AutomationIdempotency.Update, PropertySchema("propertyName", "{\"type\":\"string\"}", "propertyType", "{\"enum\":[\"Float\",\"Integer\",\"Color\",\"Vector\",\"Texture\"]}", "value", "{}"), SetMaterialProperty);
            Add(registry, threadId, "material.set-keyword", AutomationIdempotency.Update, PropertySchema("keyword", "{\"type\":\"string\"}", "enabled", "{\"type\":\"boolean\"}"), SetMaterialKeyword);
            Add(registry, threadId, "material.set-render-queue", AutomationIdempotency.Update, PropertySchema("renderQueue", "{\"type\":\"integer\",\"minimum\":-1,\"maximum\":5000}"), SetRenderQueue);
            Add(registry, threadId, "render-texture.create", AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"width\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":8192},\"height\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":8192},\"depth\":{\"type\":\"integer\",\"minimum\":0,\"maximum\":32},\"format\":{\"type\":\"string\"}},\"required\":[\"name\",\"width\",\"height\",\"depth\",\"format\"],\"additionalProperties\":false}", CreateRenderTexture);
            Add(registry, threadId, "physics-material.create", AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"dynamicFriction\":{\"type\":\"number\"},\"staticFriction\":{\"type\":\"number\"},\"bounciness\":{\"type\":\"number\"}},\"required\":[\"name\",\"dynamicFriction\",\"staticFriction\",\"bounciness\"],\"additionalProperties\":false}", CreatePhysicsMaterial);
            Add(registry, threadId, "physics2d-material.create", AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"friction\":{\"type\":\"number\"},\"bounciness\":{\"type\":\"number\"}},\"required\":[\"name\",\"friction\",\"bounciness\"],\"additionalProperties\":false}", CreatePhysicsMaterial2D);
            Add(registry, threadId, "animation-clip.create", AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"frameRate\":{\"type\":\"number\",\"exclusiveMinimum\":0}},\"required\":[\"name\",\"frameRate\"],\"additionalProperties\":false}", CreateAnimationClip);
            Add(registry, threadId, "animation-clip.set-settings", AutomationIdempotency.Update, PropertySchema("frameRate", "{\"type\":\"number\",\"exclusiveMinimum\":0}", "loop", "{\"type\":\"boolean\"}"), SetAnimationClipSettings);
        }

        private static void Add(EditorToolRegistry registry, int threadId, string id, AutomationIdempotency semantics, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, semantics, schema, handler), threadId));
        private static string PropertySchema(params string[] fields) { var properties = "\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"}"; var required = "\"assetGuid\",\"expectedRevision\""; for (var i = 0; i < fields.Length; i += 2) { properties += ",\"" + fields[i] + "\":" + fields[i + 1]; required += ",\"" + fields[i] + "\""; } return "{\"type\":\"object\",\"properties\":{" + properties + "},\"required\":[" + required + "],\"additionalProperties\":false}"; }

        private static object CreateMaterial(JObject p) { RequireOnly(p, "name", "shaderGuid"); var shader = Load<Shader>(Required(p, "shaderGuid")); return CreateAsset(new Material(shader), "Materials", SafeName(Required(p, "name")) + ".mat"); }
        private static object DuplicateMaterial(JObject p) { RequireOnly(p, "name", "materialGuid"); return CreateAsset(new Material(Load<Material>(Required(p, "materialGuid"))), "Materials", SafeName(Required(p, "name")) + ".mat"); }
        private static object SetMaterialProperty(JObject p)
        {
            RequireOnly(p, "assetGuid", "expectedRevision", "propertyName", "propertyType", "value"); var material = Mutable<Material>(p, out var guid, out var path); var name = Required(p, "propertyName"); if (!material.HasProperty(name)) throw new ArgumentException("The Material does not declare this property."); var value = p["value"] ?? throw new ArgumentException("value is required."); switch (Required(p, "propertyType")) { case "Float": material.SetFloat(name, value.Value<float>()); break; case "Integer": material.SetInt(name, value.Value<int>()); break; case "Color": material.SetColor(name, value.ToObject<Color>()); break; case "Vector": material.SetVector(name, value.ToObject<Vector4>()); break; case "Texture": var textureGuid = value.Type == JTokenType.Null ? null : value.Value<string>(); material.SetTexture(name, string.IsNullOrWhiteSpace(textureGuid) ? null : Load<Texture>(textureGuid!)); break; default: throw new ArgumentException("propertyType is invalid."); } return Save(material, guid, path);
        }
        private static object SetMaterialKeyword(JObject p) { RequireOnly(p, "assetGuid", "expectedRevision", "keyword", "enabled"); var material = Mutable<Material>(p, out var guid, out var path); var keyword = Required(p, "keyword"); if (keyword.Any(ch => !(char.IsLetterOrDigit(ch) || ch == '_')) || keyword.Length > 128) throw new ArgumentException("keyword is invalid."); if (p.Value<bool>("enabled")) material.EnableKeyword(keyword); else material.DisableKeyword(keyword); return Save(material, guid, path); }
        private static object SetRenderQueue(JObject p) { RequireOnly(p, "assetGuid", "expectedRevision", "renderQueue"); var material = Mutable<Material>(p, out var guid, out var path); var queue = p.Value<int>("renderQueue"); if (queue < -1 || queue > 5000) throw new ArgumentException("renderQueue is outside the supported range."); material.renderQueue = queue; return Save(material, guid, path); }
        private static object CreateRenderTexture(JObject p) { RequireOnly(p, "name", "width", "height", "depth", "format"); if (!Enum.TryParse(Required(p, "format"), out RenderTextureFormat format)) throw new ArgumentException("format is invalid."); var width = p.Value<int>("width"); var height = p.Value<int>("height"); var depth = p.Value<int>("depth"); if (width < 1 || width > 8192 || height < 1 || height > 8192 || depth < 0 || depth > 32) throw new ArgumentException("RenderTexture dimensions are outside the supported range."); return CreateAsset(new RenderTexture(width, height, depth, format), "RenderTextures", SafeName(Required(p, "name")) + ".renderTexture"); }
        private static object CreatePhysicsMaterial(JObject p) { RequireOnly(p, "name", "dynamicFriction", "staticFriction", "bounciness"); var asset = new PhysicMaterial { dynamicFriction = Mathf.Clamp01(p.Value<float>("dynamicFriction")), staticFriction = Mathf.Clamp01(p.Value<float>("staticFriction")), bounciness = Mathf.Clamp01(p.Value<float>("bounciness")) }; return CreateAsset(asset, "PhysicsMaterials", SafeName(Required(p, "name")) + ".physicMaterial"); }
        private static object CreatePhysicsMaterial2D(JObject p) { RequireOnly(p, "name", "friction", "bounciness"); var asset = new PhysicsMaterial2D { friction = Mathf.Max(0, p.Value<float>("friction")), bounciness = Mathf.Clamp01(p.Value<float>("bounciness")) }; return CreateAsset(asset, "PhysicsMaterials2D", SafeName(Required(p, "name")) + ".physicsMaterial2D"); }
        private static object CreateAnimationClip(JObject p) { RequireOnly(p, "name", "frameRate"); var frameRate = p.Value<float>("frameRate"); if (frameRate <= 0) throw new ArgumentException("frameRate must be positive."); return CreateAsset(new AnimationClip { frameRate = frameRate }, "Animations", SafeName(Required(p, "name")) + ".anim"); }
        private static object SetAnimationClipSettings(JObject p) { RequireOnly(p, "assetGuid", "expectedRevision", "frameRate", "loop"); var clip = Mutable<AnimationClip>(p, out var guid, out var path); var frameRate = p.Value<float>("frameRate"); if (frameRate <= 0) throw new ArgumentException("frameRate must be positive."); clip.frameRate = frameRate; var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = p.Value<bool>("loop"); AnimationUtility.SetAnimationClipSettings(clip, settings); return Save(clip, guid, path); }

        private static object CreateAsset(UnityEngine.Object asset, string folder, string fileName)
        {
            var directory = Root + "/" + folder; EnsureFolder(directory); var path = directory + "/" + fileName; if (AssetDatabase.LoadMainAssetAtPath(path) != null) { UnityEngine.Object.DestroyImmediate(asset); throw new InvalidOperationException("The approved Asset path already exists."); } try { AssetDatabase.CreateAsset(asset, path); AssetDatabase.SaveAssets(); var token = UnitySceneMutationTools.RecordAssetUndoToken(path); return new { assetGuid = AssetDatabase.AssetPathToGUID(path), path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), undoToken = token }; } catch { if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path); else UnityEngine.Object.DestroyImmediate(asset); throw; }
        }
        private static T Mutable<T>(JObject p, out string guid, out string path) where T : UnityEngine.Object { guid = Required(p, "assetGuid"); path = AssetDatabase.GUIDToAssetPath(guid); if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("The requested Asset does not exist."); if (!string.Equals(Required(p, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("The Asset changed after inspection."); return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("The Asset has the wrong type."); }
        private static object Save(UnityEngine.Object asset, string guid, string path) { EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset); return new { assetGuid = guid, path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString() }; }
        private static T Load<T>(string guid) where T : UnityEngine.Object { var path = AssetDatabase.GUIDToAssetPath(guid); return string.IsNullOrEmpty(path) ? throw new InvalidOperationException("The requested Asset does not exist.") : AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("The Asset has the wrong type."); }
        private static string Required(JObject p, string name) => p.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException(name + " is required.");
        private static string SafeName(string value) => value.IndexOfAny(new[] { '/', '\\' }) >= 0 || value == "." || value == ".." ? throw new ArgumentException("name must be one safe path segment.") : value;
        private static void RequireOnly(JObject p, params string[] allowed) { foreach (var property in p.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field: " + property.Name); }
        private static void EnsureFolder(string path) { var parts = path.Split('/'); var current = parts[0]; for (var i = 1; i < parts.Length; i++) { var next = current + "/" + parts[i]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]); current = next; } }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, AutomationIdempotency semantics, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.AssetWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and stable AssetDatabase", id + "@1.0.0", AutomationEffects.None, semantics, AutomationConfirmation.Direct); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken) { try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Asset operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); } catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); } catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); } catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); } }
        }
    }
}
