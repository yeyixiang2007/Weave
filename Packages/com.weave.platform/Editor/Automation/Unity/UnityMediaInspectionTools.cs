#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityMediaInspectionTools
    {
        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "sprite.inspect", AssetSchema(), InspectSprite);
            Register(registry, mainThreadId, "renderer.inspect", ObjectSchema(), InspectRenderer);
            Register(registry, mainThreadId, "material.inspect", AssetSchema(), InspectMaterial);
            Register(registry, mainThreadId, "shader.inspect", AssetSchema(), InspectShader);
            Register(registry, mainThreadId, "shader.find-compatible-properties", "{\"type\":\"object\",\"properties\":{\"sourceShaderGuid\":{\"type\":\"string\"},\"targetShaderGuid\":{\"type\":\"string\"}},\"required\":[\"sourceShaderGuid\",\"targetShaderGuid\"],\"additionalProperties\":false}", CompatibleShaderProperties);
            Register(registry, mainThreadId, "animation-clip.inspect", AssetSchema(), InspectAnimationClip);
            Register(registry, mainThreadId, "audio-clip.inspect", AssetSchema(), InspectAudioClip);
            Register(registry, mainThreadId, "particle-system.inspect", ObjectSchema(), InspectParticleSystem);
            Register(registry, mainThreadId, "terrain.inspect", ObjectSchema(), InspectTerrain);
            Register(registry, mainThreadId, "physics.validate", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\"],\"additionalProperties\":false}", ValidatePhysics);
        }

        private static string AssetSchema() => "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}";
        private static string ObjectSchema() => "{\"type\":\"object\",\"properties\":{\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"globalObjectId\"],\"additionalProperties\":false}";
        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, schema, handler), mainThreadId));

        private static object InspectSprite(JObject payload)
        {
            var guid = OnlyAssetGuid(payload); var sprite = Load<Sprite>(guid); var path = AssetDatabase.GUIDToAssetPath(guid); return new { assetGuid = guid, path, sprite.rect, sprite.pivot, sprite.border, sprite.pixelsPerUnit, sprite.bounds, sprite.packed, packingMode = sprite.packingMode.ToString(), packingRotation = sprite.packingRotation.ToString(), textureGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sprite.texture)), vertexCount = sprite.vertices.Length, triangleIndexCount = sprite.triangles.Length };
        }

        private static object InspectRenderer(JObject payload)
        {
            var renderer = Resolve<Renderer>(OnlyObjectId(payload)); return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(renderer).ToString(), type = renderer.GetType().FullName, renderer.enabled, renderer.bounds, sortingLayer = renderer.sortingLayerName, renderer.sortingOrder, shadowCastingMode = renderer.shadowCastingMode.ToString(), renderer.receiveShadows, materials = renderer.sharedMaterials.Select(material => material == null ? null : new { name = material.name, assetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material)) }).ToArray() };
        }

        private static object InspectMaterial(JObject payload)
        {
            var guid = OnlyAssetGuid(payload); var material = Load<Material>(guid); var path = AssetDatabase.GUIDToAssetPath(guid); return new { assetGuid = guid, path, shader = material.shader == null ? null : new { name = material.shader.name, assetGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material.shader)) }, material.renderQueue, keywords = material.shaderKeywords.OrderBy(value => value, StringComparer.Ordinal).ToArray(), properties = ShaderProperties(material.shader).Where(property => material.HasProperty(property.name)).ToArray() };
        }

        private static object InspectShader(JObject payload)
        {
            var guid = OnlyAssetGuid(payload); var shader = Load<Shader>(guid); return new { assetGuid = guid, path = AssetDatabase.GUIDToAssetPath(guid), shader.name, shader.isSupported, maximumLOD = shader.maximumLOD, renderQueue = shader.renderQueue, properties = ShaderProperties(shader) };
        }

        private static object CompatibleShaderProperties(JObject payload)
        {
            RequireOnly(payload, "sourceShaderGuid", "targetShaderGuid"); var source = Load<Shader>(RequiredString(payload, "sourceShaderGuid")); var target = Load<Shader>(RequiredString(payload, "targetShaderGuid")); var sourceProperties = ShaderProperties(source); var targetByName = ShaderProperties(target).ToDictionary(item => item.name, StringComparer.Ordinal); return new { source = source.name, target = target.name, compatible = sourceProperties.Where(item => targetByName.TryGetValue(item.name, out var targetItem) && string.Equals(item.type, targetItem.type, StringComparison.Ordinal)).Select(item => item.name).ToArray() };
        }

        private static object InspectAnimationClip(JObject payload)
        {
            var guid = OnlyAssetGuid(payload); var clip = Load<AnimationClip>(guid); return new { assetGuid = guid, path = AssetDatabase.GUIDToAssetPath(guid), clip.length, clip.frameRate, clip.isLooping, clip.legacy, curveBindings = AnimationUtility.GetCurveBindings(clip).Select(binding => new { binding.path, type = binding.type.FullName, binding.propertyName }).ToArray(), objectReferenceBindings = AnimationUtility.GetObjectReferenceCurveBindings(clip).Select(binding => new { binding.path, type = binding.type.FullName, binding.propertyName }).ToArray(), events = AnimationUtility.GetAnimationEvents(clip).Select(item => new { item.time, item.functionName, item.stringParameter, item.intParameter, item.floatParameter }).ToArray() };
        }

        private static object InspectAudioClip(JObject payload)
        {
            var guid = OnlyAssetGuid(payload); var clip = Load<AudioClip>(guid); var importer = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as AudioImporter; return new { assetGuid = guid, path = AssetDatabase.GUIDToAssetPath(guid), clip.length, clip.channels, clip.frequency, clip.samples, loadState = clip.loadState.ToString(), importer = importer == null ? null : new { importer.forceToMono, importer.loadInBackground, importer.ambisonic, importer.defaultSampleSettings } };
        }

        private static object InspectParticleSystem(JObject payload)
        {
            var particle = Resolve<ParticleSystem>(OnlyObjectId(payload)); var main = particle.main; var emission = particle.emission; var renderer = particle.GetComponent<ParticleSystemRenderer>(); return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(particle).ToString(), main.duration, main.loop, main.maxParticles, main.simulationSpace, emission.enabled, emission.rateOverTime, renderer = renderer == null ? null : new { renderer.renderMode, renderer.bounds, materialGuid = renderer.sharedMaterial == null ? null : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(renderer.sharedMaterial)) } };
        }

        private static object InspectTerrain(JObject payload)
        {
            var terrain = Resolve<Terrain>(OnlyObjectId(payload)); var data = terrain.terrainData; return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(terrain).ToString(), dataGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data)), data.size, data.heightmapResolution, data.alphamapResolution, data.baseMapResolution, terrainLayers = data.terrainLayers.Select(layer => layer == null ? null : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(layer))).ToArray(), treePrototypeCount = data.treePrototypes.Length, treeInstanceCount = data.treeInstanceCount, detailPrototypeCount = data.detailPrototypes.Length };
        }

        private static object ValidatePhysics(JObject payload)
        {
            RequireOnly(payload, "sceneGuid"); var guid = RequiredString(payload, "sceneGuid"); var path = AssetDatabase.GUIDToAssetPath(guid); var scene = SceneManager.GetSceneByPath(path); if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("The requested Scene is not loaded."); var diagnostics = new List<object>(); foreach (var root in scene.GetRootGameObjects()) foreach (var transform in root.GetComponentsInChildren<Transform>(true)) { var collider = transform.GetComponent<Collider>(); var body = transform.GetComponent<Rigidbody>(); if (collider != null && (Mathf.Approximately(transform.lossyScale.x, 0) || Mathf.Approximately(transform.lossyScale.y, 0) || Mathf.Approximately(transform.lossyScale.z, 0))) diagnostics.Add(new { code = "zero_scale_collider", globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(transform.gameObject).ToString() }); if (body != null && body.isKinematic && body.useGravity) diagnostics.Add(new { code = "kinematic_gravity", globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(body).ToString() }); } return new { sceneGuid = guid, valid = diagnostics.Count == 0, diagnostics };
        }

        private static ShaderProperty[] ShaderProperties(Shader shader) { var count = ShaderUtil.GetPropertyCount(shader); var result = new ShaderProperty[count]; for (var i = 0; i < count; i++) result[i] = new ShaderProperty(ShaderUtil.GetPropertyName(shader, i), ShaderUtil.GetPropertyType(shader, i).ToString()); return result; }
        private static string OnlyAssetGuid(JObject payload) { RequireOnly(payload, "assetGuid"); return RequiredString(payload, "assetGuid"); }
        private static string OnlyObjectId(JObject payload) { RequireOnly(payload, "globalObjectId"); return RequiredString(payload, "globalObjectId"); }
        private static T Load<T>(string guid) where T : UnityEngine.Object { var path = AssetDatabase.GUIDToAssetPath(guid); var value = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path); return value == null ? throw new InvalidOperationException("The requested Asset has the wrong type or does not exist.") : value; }
        private static T Resolve<T>(string id) where T : UnityEngine.Object { if (!GlobalObjectId.TryParse(id, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is T value)) throw new InvalidOperationException("The GlobalObjectId has the wrong type or does not resolve."); return value; }
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }

        private sealed class ShaderProperty { public ShaderProperty(string name, string type) { this.name = name; this.type = type; } public string name { get; } public string type { get; } }
        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Stable Editor state", id + "@1.0.0"); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Unity media inspection completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
