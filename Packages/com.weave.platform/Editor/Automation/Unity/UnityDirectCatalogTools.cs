#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Presets;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityDirectCatalogTools
    {
        private const string ScriptableObjectRoot = "Assets/Generated/Automation/ScriptableObjects";
        private const string UiToolkitRoot = "Assets/Generated/Automation/UIToolkit";

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "build.inspect-targets", AutomationAccess.ReadOnly, AutomationIdempotency.Read, EmptySchema(), InspectBuildTargets);
            Register(registry, mainThreadId, "build.validate", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"target\":{\"type\":\"string\"}},\"required\":[\"target\"],\"additionalProperties\":false}", ValidateBuild);
            Register(registry, mainThreadId, "preset.inspect", AutomationAccess.ReadOnly, AutomationIdempotency.Read, AssetSchema(), InspectPreset);
            Register(registry, mainThreadId, "scriptable-object.list-types", AutomationAccess.ReadOnly, AutomationIdempotency.Read, EmptySchema(), ListScriptableObjectTypes);
            Register(registry, mainThreadId, "scriptable-object.inspect", AutomationAccess.ReadOnly, AutomationIdempotency.Read, AssetSchema(), InspectScriptableObject);
            Register(registry, mainThreadId, "scriptable-object.create", AutomationAccess.AssetWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"typeName\":{\"type\":\"string\"},\"assetName\":{\"type\":\"string\"},\"initialData\":{\"type\":\"object\",\"maxProperties\":64}},\"required\":[\"typeName\",\"assetName\",\"initialData\"],\"additionalProperties\":false}", CreateScriptableObject);
            Register(registry, mainThreadId, "scriptable-object.set-property", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"propertyPath\":{\"type\":\"string\"},\"value\":{}},\"required\":[\"assetGuid\",\"expectedRevision\",\"propertyPath\",\"value\"],\"additionalProperties\":false}", SetScriptableObjectProperty);
            Register(registry, mainThreadId, "terrain.create", AutomationAccess.SceneWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"terrainDataGuid\":{\"type\":\"string\"},\"name\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"terrainDataGuid\",\"name\"],\"additionalProperties\":false}", CreateTerrain);
            Register(registry, mainThreadId, "terrain.assign-data", AutomationAccess.SceneWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"terrainDataGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"terrainDataGuid\"],\"additionalProperties\":false}", AssignTerrainData);
            Register(registry, mainThreadId, "ui-toolkit.inspect-document", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"globalObjectId\"],\"additionalProperties\":false}", InspectUiDocument);
            Register(registry, mainThreadId, "ui-toolkit.create-document", AutomationAccess.SceneWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"name\":{\"type\":\"string\"},\"visualTreeGuid\":{\"type\":[\"string\",\"null\"]},\"panelSettingsGuid\":{\"type\":[\"string\",\"null\"]}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"name\"],\"additionalProperties\":false}", CreateUiDocument);
            Register(registry, mainThreadId, "ui-toolkit.validate-layout", AutomationAccess.ReadOnly, AutomationIdempotency.Read, "{\"type\":\"object\",\"properties\":{\"globalObjectId\":{\"type\":\"string\"}},\"required\":[\"globalObjectId\"],\"additionalProperties\":false}", ValidateUiLayout);
            Register(registry, mainThreadId, "ui-toolkit.create-tree", AutomationAccess.AssetWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"template\":{\"enum\":[\"Empty\",\"Panel\",\"Form\"]}},\"required\":[\"name\",\"template\"],\"additionalProperties\":false}", CreateUiTree);
            Register(registry, mainThreadId, "ui-toolkit.add-element", AutomationAccess.AssetWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"parentKey\":{\"type\":\"string\"},\"elementType\":{\"enum\":[\"VisualElement\",\"Label\",\"Button\",\"Toggle\",\"TextField\",\"ScrollView\"]},\"elementKey\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"expectedRevision\",\"parentKey\",\"elementType\",\"elementKey\"],\"additionalProperties\":false}", AddUiElement);
            Register(registry, mainThreadId, "ui-toolkit.set-attributes", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"elementKey\":{\"type\":\"string\"},\"attributes\":{\"type\":\"object\",\"maxProperties\":16}},\"required\":[\"assetGuid\",\"expectedRevision\",\"elementKey\",\"attributes\"],\"additionalProperties\":false}", SetUiAttributes);
            Register(registry, mainThreadId, "ui-toolkit.set-classes", AutomationAccess.AssetWrite, AutomationIdempotency.Update, "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"elementKey\":{\"type\":\"string\"},\"classes\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"maxItems\":32,\"uniqueItems\":true}},\"required\":[\"assetGuid\",\"expectedRevision\",\"elementKey\",\"classes\"],\"additionalProperties\":false}", SetUiClasses);
            Register(registry, mainThreadId, "ui-toolkit.create-style-sheet", AutomationAccess.AssetWrite, AutomationIdempotency.Create, "{\"type\":\"object\",\"properties\":{\"name\":{\"type\":\"string\"},\"tokenSet\":{\"enum\":[\"Default\",\"Compact\",\"HighContrast\"]}},\"required\":[\"name\",\"tokenSet\"],\"additionalProperties\":false}", CreateUiStyleSheet);
            Register(registry, mainThreadId, "game-view.inspect", AutomationAccess.ReadOnly, AutomationIdempotency.Read, EmptySchema(), InspectGameView);
        }

        private static string EmptySchema() => "{\"type\":\"object\",\"additionalProperties\":false}";
        private static string AssetSchema() => "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}";
        private static void Register(EditorToolRegistry registry, int threadId, string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) => registry.Register(new UnityMainThreadTool(new Tool(id, access, idempotency, schema, handler), threadId));

        private static object InspectBuildTargets(JObject payload)
        {
            RequireOnly(payload);
            var targets = Enum.GetValues(typeof(BuildTarget)).Cast<BuildTarget>().Where(target => target != BuildTarget.NoTarget).Distinct().Select(target =>
            {
                var group = BuildPipeline.GetBuildTargetGroup(target);
                return new { target = target.ToString(), group = group.ToString(), supported = group != BuildTargetGroup.Unknown && BuildPipeline.IsBuildTargetSupported(group, target), active = EditorUserBuildSettings.activeBuildTarget == target };
            }).OrderBy(item => item.target, StringComparer.Ordinal).ToArray();
            return new { activeTarget = EditorUserBuildSettings.activeBuildTarget.ToString(), activeGroup = EditorUserBuildSettings.selectedBuildTargetGroup.ToString(), targets };
        }

        private static object ValidateBuild(JObject payload)
        {
            RequireOnly(payload, "target");
            if (!Enum.TryParse(RequiredString(payload, "target"), true, out BuildTarget target) || target == BuildTarget.NoTarget) throw new ArgumentException("target is invalid.", "target");
            var group = BuildPipeline.GetBuildTargetGroup(target);
            var diagnostics = new List<object>();
            if (group == BuildTargetGroup.Unknown || !BuildPipeline.IsBuildTargetSupported(group, target)) diagnostics.Add(new { code = "target_module_unavailable", severity = "error", message = "The requested platform support module is not installed." });
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).ToArray();
            if (scenes.Length == 0) diagnostics.Add(new { code = "no_enabled_scenes", severity = "error", message = "The build has no enabled Scenes." });
            foreach (var scene in scenes.Where(scene => AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path) == null)) diagnostics.Add(new { code = "missing_scene", severity = "error", message = scene.path });
            if (EditorApplication.isCompiling) diagnostics.Add(new { code = "compiling", severity = "error", message = "Script compilation is in progress." });
            return new { target = target.ToString(), group = group.ToString(), valid = diagnostics.Count == 0, scenes = scenes.Select(scene => new { scene.path, guid = AssetDatabase.AssetPathToGUID(scene.path) }).ToArray(), diagnostics };
        }

        private static object InspectPreset(JObject payload)
        {
            var guid = OnlyGuid(payload); var path = PathFor(guid); var preset = AssetDatabase.LoadAssetAtPath<Preset>(path) ?? throw new InvalidOperationException("The requested Asset is not a Preset.");
            var serialized = new SerializedObject(preset); return new { assetGuid = guid, path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), targetType = preset.GetTargetFullTypeName(), properties = ReadProperties(serialized) };
        }

        private static Type[] CreatableScriptableObjectTypes() => TypeCache.GetTypesWithAttribute<CreateAssetMenuAttribute>().Where(type => typeof(ScriptableObject).IsAssignableFrom(type) && !type.IsAbstract && !type.IsGenericType).OrderBy(type => type.FullName, StringComparer.Ordinal).ToArray();

        private static object ListScriptableObjectTypes(JObject payload)
        {
            RequireOnly(payload); return new { types = CreatableScriptableObjectTypes().Select(type => { var menu = (CreateAssetMenuAttribute)type.GetCustomAttributes(typeof(CreateAssetMenuAttribute), false)[0]; return new { typeName = type.FullName, menuName = menu.menuName, defaultFileName = menu.fileName }; }).ToArray() };
        }

        private static object InspectScriptableObject(JObject payload)
        {
            var guid = OnlyGuid(payload); var path = PathFor(guid); var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path) ?? throw new InvalidOperationException("The requested Asset is not a ScriptableObject."); return new { assetGuid = guid, path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), typeName = asset.GetType().FullName, properties = ReadProperties(new SerializedObject(asset)) };
        }

        private static object CreateScriptableObject(JObject payload)
        {
            RequireOnly(payload, "typeName", "assetName", "initialData"); var typeName = RequiredString(payload, "typeName"); var type = CreatableScriptableObjectTypes().SingleOrDefault(candidate => string.Equals(candidate.FullName, typeName, StringComparison.Ordinal)) ?? throw new ArgumentException("typeName is not an explicitly registered creatable ScriptableObject type.", "typeName"); var name = SafeName(RequiredString(payload, "assetName")); var initialData = payload["initialData"] as JObject ?? throw new ArgumentException("initialData must be an object.", "initialData"); if (initialData.Count > 64) throw new ArgumentException("initialData has too many properties.", "initialData");
            EnsureFolder(ScriptableObjectRoot); var path = AssetDatabase.GenerateUniqueAssetPath(ScriptableObjectRoot + "/" + name + ".asset"); var asset = ScriptableObject.CreateInstance(type); try { var serialized = new SerializedObject(asset); foreach (var property in initialData.Properties()) SetSerializedValue(serialized, property.Name, property.Value); serialized.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.CreateAsset(asset, path); AssetDatabase.SaveAssets(); var token = UnitySceneMutationTools.RecordAssetUndoToken(path); return new { assetGuid = AssetDatabase.AssetPathToGUID(path), path, typeName, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), undoToken = token }; } catch { if (AssetDatabase.LoadMainAssetAtPath(path) != null) AssetDatabase.DeleteAsset(path); else UnityEngine.Object.DestroyImmediate(asset); throw; }
        }

        private static object SetScriptableObjectProperty(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "expectedRevision", "propertyPath", "value"); var guid = RequiredString(payload, "assetGuid"); var path = PathFor(guid); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("The Asset changed after inspection."); var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path) ?? throw new InvalidOperationException("The requested Asset is not a ScriptableObject."); var serialized = new SerializedObject(asset); SetSerializedValue(serialized, RequiredString(payload, "propertyPath"), payload["value"] ?? JValue.CreateNull()); serialized.ApplyModifiedProperties(); EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset); return new { assetGuid = guid, path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString() };
        }

        private static object CreateTerrain(JObject payload)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "terrainDataGuid", "name"); var scene = LoadedScene(payload); var data = LoadAsset<TerrainData>(RequiredString(payload, "terrainDataGuid")); Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup(); var gameObject = Terrain.CreateTerrainGameObject(data); Undo.RegisterCreatedObjectUndo(gameObject, "Weave create Terrain"); gameObject.name = RequiredString(payload, "name"); SceneManager.MoveGameObjectToScene(gameObject, scene); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group); var token = UnitySceneMutationTools.RecordUndoToken(group); return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(gameObject).ToString(), sceneGuid = RequiredString(payload, "sceneGuid"), terrainDataGuid = RequiredString(payload, "terrainDataGuid"), dirty = true, saveRequired = true, undoToken = token };
        }

        private static object AssignTerrainData(JObject payload)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "terrainDataGuid"); var scene = LoadedScene(payload); var terrain = Resolve<Terrain>(RequiredString(payload, "globalObjectId")); if (terrain.gameObject.scene != scene) throw new ArgumentException("The Terrain does not belong to the requested Scene.", "globalObjectId"); var data = LoadAsset<TerrainData>(RequiredString(payload, "terrainDataGuid")); var collider = terrain.GetComponent<TerrainCollider>(); var targets = collider == null ? new UnityEngine.Object[] { terrain } : new UnityEngine.Object[] { terrain, collider }; Undo.RecordObjects(targets, "Weave assign TerrainData"); terrain.terrainData = data; if (collider != null) collider.terrainData = data; EditorSceneManager.MarkSceneDirty(scene); return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(terrain).ToString(), terrainDataGuid = RequiredString(payload, "terrainDataGuid"), dirty = true, saveRequired = true };
        }

        private static object InspectUiDocument(JObject payload)
        {
            RequireOnly(payload, "globalObjectId"); var document = Resolve<UIDocument>(RequiredString(payload, "globalObjectId")); var root = document.rootVisualElement; return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(document).ToString(), visualTreeGuid = document.visualTreeAsset == null ? null : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(document.visualTreeAsset)), panelSettingsGuid = document.panelSettings == null ? null : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(document.panelSettings)), sortingOrder = document.sortingOrder, root = root == null ? null : DescribeVisualElement(root, 0) };
        }

        private static object CreateUiDocument(JObject payload)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "name", "visualTreeGuid", "panelSettingsGuid"); var scene = LoadedScene(payload); Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup(); var gameObject = new GameObject(RequiredString(payload, "name")); Undo.RegisterCreatedObjectUndo(gameObject, "Weave create UI Toolkit document"); SceneManager.MoveGameObjectToScene(gameObject, scene); var document = Undo.AddComponent<UIDocument>(gameObject); var treeGuid = payload.Value<string>("visualTreeGuid"); if (!string.IsNullOrWhiteSpace(treeGuid)) document.visualTreeAsset = LoadAsset<VisualTreeAsset>(treeGuid!); var panelGuid = payload.Value<string>("panelSettingsGuid"); if (!string.IsNullOrWhiteSpace(panelGuid)) document.panelSettings = LoadAsset<PanelSettings>(panelGuid!); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group); var token = UnitySceneMutationTools.RecordUndoToken(group); return new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(gameObject).ToString(), sceneGuid = RequiredString(payload, "sceneGuid"), dirty = true, saveRequired = true, undoToken = token };
        }

        private static object ValidateUiLayout(JObject payload)
        {
            RequireOnly(payload, "globalObjectId"); var document = Resolve<UIDocument>(RequiredString(payload, "globalObjectId")); var diagnostics = new List<object>(); if (document.visualTreeAsset == null) diagnostics.Add(new { code = "missing_visual_tree", severity = "warning" }); if (document.panelSettings == null) diagnostics.Add(new { code = "missing_panel_settings", severity = "error" }); var root = document.rootVisualElement; if (root != null) { var names = root.Query<VisualElement>().ToList().Where(item => !string.IsNullOrWhiteSpace(item.name)).GroupBy(item => item.name, StringComparer.Ordinal).Where(group => group.Count() > 1); foreach (var duplicate in names) diagnostics.Add(new { code = "duplicate_element_name", severity = "error", name = duplicate.Key, count = duplicate.Count() }); } return new { valid = diagnostics.All(item => !string.Equals((string)item.GetType().GetProperty("severity")!.GetValue(item), "error", StringComparison.Ordinal)), diagnostics };
        }

        private static object DescribeVisualElement(VisualElement element, int depth)
        {
            return new { element.name, type = element.GetType().FullName, classes = element.GetClasses().OrderBy(value => value, StringComparer.Ordinal).ToArray(), childCount = element.childCount, children = depth >= 8 ? Array.Empty<object>() : element.Children().Take(256).Select(child => DescribeVisualElement(child, depth + 1)).ToArray() };
        }

        private static object CreateUiTree(JObject payload)
        {
            RequireOnly(payload, "name", "template"); EnsureFolder(UiToolkitRoot); var path = UiToolkitRoot + "/" + SafeName(RequiredString(payload, "name")) + ".uxml"; if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("The approved UXML path already exists."); XNamespace ui = "UnityEngine.UIElements"; var root = new XElement(ui + "UXML", new XAttribute(XNamespace.Xmlns + "ui", ui)); var template = RequiredString(payload, "template"); if (template == "Panel") root.Add(new XElement(ui + "VisualElement", new XAttribute("name", "root"), new XAttribute("class", "panel"))); else if (template == "Form") root.Add(new XElement(ui + "VisualElement", new XAttribute("name", "root"), new XAttribute("class", "form"), new XElement(ui + "Label", new XAttribute("name", "title"), new XAttribute("text", "Title")), new XElement(ui + "TextField", new XAttribute("name", "input")), new XElement(ui + "Button", new XAttribute("name", "submit"), new XAttribute("text", "Submit")))); else if (template != "Empty") throw new ArgumentException("template is invalid.", "template"); SaveXml(path, new XDocument(new XDeclaration("1.0", "utf-8", null), root)); var token = UnitySceneMutationTools.RecordAssetUndoToken(path); return new { assetGuid = AssetDatabase.AssetPathToGUID(path), path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), undoToken = token };
        }

        private static object AddUiElement(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "expectedRevision", "parentKey", "elementType", "elementKey"); var document = LoadUiXml(payload, out var guid, out var path); var parent = FindUiElement(document, RequiredString(payload, "parentKey")); var key = UiIdentifier(RequiredString(payload, "elementKey"), "elementKey"); if (document.Descendants().Any(element => string.Equals((string?)element.Attribute("name"), key, StringComparison.Ordinal))) throw new ArgumentException("elementKey already exists.", "elementKey"); XNamespace ui = "UnityEngine.UIElements"; parent.Add(new XElement(ui + RequiredString(payload, "elementType"), new XAttribute("name", key))); SaveXml(path, document); return UiAssetResult(guid, path);
        }

        private static object SetUiAttributes(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "expectedRevision", "elementKey", "attributes"); var document = LoadUiXml(payload, out var guid, out var path); var element = FindUiElement(document, RequiredString(payload, "elementKey")); var attributes = payload["attributes"] as JObject ?? throw new ArgumentException("attributes must be an object.", "attributes"); var allowed = new[] { "text", "tooltip", "focusable", "tabindex", "picking-mode" }; if (attributes.Count > 16) throw new ArgumentException("attributes has too many properties.", "attributes"); foreach (var property in attributes.Properties()) { if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The UI Toolkit attribute is not registered: " + property.Name, "attributes"); if (property.Value.Type != JTokenType.String && property.Value.Type != JTokenType.Boolean && property.Value.Type != JTokenType.Integer) throw new ArgumentException("Attribute values must be scalar.", "attributes"); element.SetAttributeValue(property.Name, property.Value.ToString().ToLowerInvariant()); } SaveXml(path, document); return UiAssetResult(guid, path);
        }

        private static object SetUiClasses(JObject payload)
        {
            RequireOnly(payload, "assetGuid", "expectedRevision", "elementKey", "classes"); var document = LoadUiXml(payload, out var guid, out var path); var element = FindUiElement(document, RequiredString(payload, "elementKey")); var classes = payload["classes"] as JArray ?? throw new ArgumentException("classes must be an array.", "classes"); if (classes.Count > 32) throw new ArgumentException("classes exceeds the maximum item count.", "classes"); var values = classes.Select(item => UiIdentifier(item.Value<string>() ?? string.Empty, "classes")).Distinct(StringComparer.Ordinal).ToArray(); if (values.Length != classes.Count) throw new ArgumentException("classes must be unique.", "classes"); element.SetAttributeValue("class", string.Join(" ", values)); SaveXml(path, document); return UiAssetResult(guid, path);
        }

        private static object CreateUiStyleSheet(JObject payload)
        {
            RequireOnly(payload, "name", "tokenSet"); EnsureFolder(UiToolkitRoot); var path = UiToolkitRoot + "/" + SafeName(RequiredString(payload, "name")) + ".uss"; if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("The approved USS path already exists."); var tokenSet = RequiredString(payload, "tokenSet"); string content; if (tokenSet == "Default") content = ".panel { padding: 12px; background-color: rgb(35, 35, 35); }\n.form > * { margin-bottom: 6px; }\n"; else if (tokenSet == "Compact") content = ".panel { padding: 6px; }\n.form > * { margin-bottom: 2px; }\n"; else if (tokenSet == "HighContrast") content = ".panel { padding: 12px; color: white; background-color: black; }\nButton { color: black; background-color: white; }\n"; else throw new ArgumentException("tokenSet is invalid.", "tokenSet"); File.WriteAllText(Path.GetFullPath(path), content); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); var token = UnitySceneMutationTools.RecordAssetUndoToken(path); return new { assetGuid = AssetDatabase.AssetPathToGUID(path), path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString(), undoToken = token };
        }

        private static XDocument LoadUiXml(JObject payload, out string guid, out string path)
        {
            guid = RequiredString(payload, "assetGuid"); path = AssetDatabase.GUIDToAssetPath(guid); if (!path.StartsWith(UiToolkitRoot + "/", StringComparison.Ordinal) || !path.EndsWith(".uxml", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Only Automation-owned UXML Assets can be edited."); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("The UXML Asset changed after inspection."); return XDocument.Load(Path.GetFullPath(path), LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
        }
        private static XElement FindUiElement(XDocument document, string key) => key == "$document" ? document.Root ?? throw new InvalidOperationException("The UXML document has no root element.") : document.Descendants().SingleOrDefault(element => string.Equals((string?)element.Attribute("name"), key, StringComparison.Ordinal)) ?? throw new ArgumentException("The element key does not exist.", "elementKey");
        private static string UiIdentifier(string value, string parameter) { if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || !value.All(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')) throw new ArgumentException("The value must be a bounded UI identifier.", parameter); return value; }
        private static void SaveXml(string path, XDocument document) { document.Save(Path.GetFullPath(path), SaveOptions.DisableFormatting); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); }
        private static object UiAssetResult(string guid, string path) => new { assetGuid = guid, path, revision = AssetDatabase.GetAssetDependencyHash(path).ToString() };

        private static object InspectGameView(JObject payload)
        {
            RequireOnly(payload); var size = Handles.GetMainGameViewSize(); return new { width = Mathf.RoundToInt(size.x), height = Mathf.RoundToInt(size.y), display = 0, playing = EditorApplication.isPlaying };
        }


        private static Scene LoadedScene(JObject payload)
        {
            var guid = RequiredString(payload, "sceneGuid"); var path = AssetDatabase.GUIDToAssetPath(guid); var scene = SceneManager.GetSceneByPath(path); if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) throw new InvalidOperationException("The requested Scene is not loaded."); if (!string.Equals(RequiredString(payload, "expectedRevision"), AssetDatabase.GetAssetDependencyHash(path).ToString(), StringComparison.Ordinal)) throw new InvalidOperationException("The Scene changed after inspection."); return scene;
        }

        private static object[] ReadProperties(SerializedObject serialized)
        {
            var result = new List<object>(); var iterator = serialized.GetIterator(); var enterChildren = true; while (iterator.NextVisible(enterChildren)) { enterChildren = false; if (iterator.propertyPath == "m_Script") continue; result.Add(new { path = iterator.propertyPath, type = iterator.propertyType.ToString(), value = SerializedValue(iterator) }); if (result.Count >= 512) break; } return result.ToArray();
        }

        private static object? SerializedValue(SerializedProperty property)
        {
            switch (property.propertyType) { case SerializedPropertyType.Integer: return property.longValue; case SerializedPropertyType.Boolean: return property.boolValue; case SerializedPropertyType.Float: return property.doubleValue; case SerializedPropertyType.String: return property.stringValue; case SerializedPropertyType.Enum: return property.enumValueIndex >= 0 && property.enumValueIndex < property.enumDisplayNames.Length ? property.enumDisplayNames[property.enumValueIndex] : property.enumValueIndex.ToString(); case SerializedPropertyType.ObjectReference: return property.objectReferenceValue == null ? null : new { globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(property.objectReferenceValue).ToString(), name = property.objectReferenceValue.name, type = property.objectReferenceValue.GetType().FullName }; case SerializedPropertyType.Vector2: return property.vector2Value; case SerializedPropertyType.Vector3: return property.vector3Value; case SerializedPropertyType.Vector4: return property.vector4Value; case SerializedPropertyType.Color: return property.colorValue; default: return null; }
        }

        private static void SetSerializedValue(SerializedObject serialized, string path, JToken value)
        {
            var property = serialized.FindProperty(path) ?? throw new ArgumentException("The serialized property is not registered on the target.", "propertyPath"); if (property.propertyPath == "m_Script" || !property.editable || property.isArray) throw new ArgumentException("The serialized property cannot be changed by this tool.", "propertyPath"); switch (property.propertyType) { case SerializedPropertyType.Integer: property.longValue = value.Value<long>(); break; case SerializedPropertyType.Boolean: property.boolValue = value.Value<bool>(); break; case SerializedPropertyType.Float: property.doubleValue = value.Value<double>(); break; case SerializedPropertyType.String: property.stringValue = value.Value<string>() ?? string.Empty; break; case SerializedPropertyType.Enum: if (value.Type == JTokenType.Integer) property.enumValueIndex = value.Value<int>(); else { var enumName = value.Value<string>(); var index = Array.FindIndex(property.enumNames, item => string.Equals(item, enumName, StringComparison.Ordinal)); if (index < 0) throw new ArgumentException("The enum value is invalid.", "value"); property.enumValueIndex = index; } break; case SerializedPropertyType.Vector2: property.vector2Value = value.ToObject<Vector2>(); break; case SerializedPropertyType.Vector3: property.vector3Value = value.ToObject<Vector3>(); break; case SerializedPropertyType.Vector4: property.vector4Value = value.ToObject<Vector4>(); break; case SerializedPropertyType.Color: property.colorValue = value.ToObject<Color>(); break; case SerializedPropertyType.ObjectReference: var id = value.Type == JTokenType.Null ? null : value.Value<string>(); property.objectReferenceValue = string.IsNullOrWhiteSpace(id) ? null : Resolve<UnityEngine.Object>(id!); break; default: throw new ArgumentException("The serialized property type is not allowlisted.", "propertyPath"); }
        }

        private static T Resolve<T>(string globalId) where T : UnityEngine.Object { if (!GlobalObjectId.TryParse(globalId, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is T target)) throw new ArgumentException("The GlobalObjectId is invalid or has the wrong type.", "globalObjectId"); return target; }
        private static T LoadAsset<T>(string guid) where T : UnityEngine.Object { var path = PathFor(guid); return AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("The requested Asset has the wrong type."); }
        private static string OnlyGuid(JObject payload) { RequireOnly(payload, "assetGuid"); return RequiredString(payload, "assetGuid"); }
        private static string PathFor(string guid) { var path = AssetDatabase.GUIDToAssetPath(guid); if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) == null) throw new InvalidOperationException("The requested Asset does not exist."); return path; }
        private static string SafeName(string value) => value.IndexOfAny(new[] { '/', '\\' }) >= 0 || value == "." || value == ".." ? throw new ArgumentException("assetName must be one safe path segment.", "assetName") : value;
        private static string RequiredString(JObject payload, string name) => payload.Value<string>(name) is string value && !string.IsNullOrWhiteSpace(value) ? value.Trim() : throw new ArgumentException("A nonempty string is required.", name);
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }
        private static void EnsureFolder(string path) { var parts = path.Split('/'); var current = parts[0]; for (var index = 1; index < parts.Length; index++) { var next = current + "/" + parts[index]; if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[index]); current = next; } }

        private sealed class Tool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;
            public Tool(string id, AutomationAccess access, AutomationIdempotency idempotency, string schema, Func<JObject, object> handler) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", access, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and stable AssetDatabase", id + "@1.0.0", AutomationEffects.None, idempotency, AutomationConfirmation.Direct); _handler = handler; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken) { try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Unity operation completed.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); } catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); } catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); } catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); } }
        }
    }
}
