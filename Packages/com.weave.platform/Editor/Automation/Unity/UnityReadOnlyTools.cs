#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;
using Weave.Editor.Build;
using Weave.Unity.Bootstrap;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityReadOnlyTools
    {
        private const int MaximumResults = 100;

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("editor.capabilities", "{\"type\":\"object\",\"additionalProperties\":false}", ReadCapabilities), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("project.inspect", "{\"type\":\"object\",\"additionalProperties\":false}", ReadProject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("project.validate", "{\"type\":\"object\",\"additionalProperties\":false}", ValidateProject), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("project.inspect-tags-layers", "{\"type\":\"object\",\"additionalProperties\":false}", ReadTagsAndLayers), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("project.inspect-quality", "{\"type\":\"object\",\"additionalProperties\":false}", ReadQuality), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("project.inspect-player-settings", "{\"type\":\"object\",\"additionalProperties\":false}", ReadPlayerSettings), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("project.inspect-build-scenes", "{\"type\":\"object\",\"additionalProperties\":false}", ReadBuildScenes), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("package.list", "{\"type\":\"object\",\"additionalProperties\":false}", ListPackages), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("package.inspect", "{\"type\":\"object\",\"properties\":{\"packageName\":{\"type\":\"string\"}},\"required\":[\"packageName\"],\"additionalProperties\":false}", InspectPackage), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("compilation.inspect", "{\"type\":\"object\",\"additionalProperties\":false}", InspectCompilation), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("asset-database.inspect", "{\"type\":\"object\",\"additionalProperties\":false}", InspectAssetDatabase), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("scene.inspect", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"additionalProperties\":false}", ReadScene), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("asset.search", "{\"type\":\"object\",\"properties\":{\"search\":{\"type\":\"string\"}},\"additionalProperties\":false}", SearchAssets), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("asset.inspect", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", InspectAsset), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("runtime-profile.validate", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"}},\"required\":[\"assetGuid\"],\"additionalProperties\":false}", ValidateRuntimeProfile), mainThreadId));
            registry.Register(new UnityMainThreadTool(new DelegateReadOnlyTool("content.validate", "{\"type\":\"object\",\"properties\":{\"assetGuid\":{\"type\":\"string\"},\"profileId\":{\"type\":\"string\"}},\"required\":[\"assetGuid\",\"profileId\"],\"additionalProperties\":false}", ValidateContent), mainThreadId));
        }

        private static object ReadCapabilities(JObject payload)
        {
            RequireFields(payload);
            return new
            {
                unityVersion = Application.unityVersion,
                activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                renderPipeline = GraphicsSettings.currentRenderPipeline == null ? "BuiltIn" : GraphicsSettings.currentRenderPipeline.GetType().FullName,
                packages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().OrderBy(package => package.name, StringComparer.Ordinal).Take(MaximumResults).Select(package => new { name = package.name, version = package.version, source = package.source.ToString() }).ToArray()
            };
        }

        private static object ReadProject(JObject payload)
        {
            RequireFields(payload);
            return new
            {
                unityVersion = Application.unityVersion,
                productName = PlayerSettings.productName,
                companyName = PlayerSettings.companyName,
                activeBuildTarget = EditorUserBuildSettings.activeBuildTarget.ToString(),
                colorSpace = PlayerSettings.colorSpace.ToString(),
                isCompiling = EditorApplication.isCompiling,
                isUpdating = EditorApplication.isUpdating
            };
        }

        private static object ValidateProject(JObject payload)
        {
            RequireFields(payload);
            var diagnostics = new List<ProjectDiagnostic>();
            if (string.IsNullOrWhiteSpace(PlayerSettings.productName)) diagnostics.Add(new ProjectDiagnostic("missing_product_name", "Error", "PlayerSettings.productName is required."));
            if (string.IsNullOrWhiteSpace(PlayerSettings.companyName)) diagnostics.Add(new ProjectDiagnostic("missing_company_name", "Warning", "PlayerSettings.companyName is empty."));
            if (EditorBuildSettings.scenes.Length == 0) diagnostics.Add(new ProjectDiagnostic("no_build_scenes", "Warning", "No build scenes are configured."));
            return new { valid = diagnostics.All(diagnostic => !string.Equals(diagnostic.Severity, "Error", StringComparison.Ordinal)), diagnostics = diagnostics.Select(diagnostic => new { code = diagnostic.Code, severity = diagnostic.Severity, message = diagnostic.Message }).ToArray() };
        }

        private static object ReadTagsAndLayers(JObject payload)
        {
            RequireFields(payload);
            return new { tags = InternalEditorUtility.tags.OrderBy(value => value, StringComparer.Ordinal).ToArray(), layers = Enumerable.Range(0, 32).Select(index => new { index, name = LayerMask.LayerToName(index) }).Where(layer => !string.IsNullOrEmpty(layer.name)).ToArray(), sortingLayers = SortingLayer.layers.Select(layer => new { id = layer.id, name = layer.name, value = layer.value }).ToArray() };
        }

        private static object ReadQuality(JObject payload)
        {
            RequireFields(payload);
            return new { activeQualityLevel = QualitySettings.GetQualityLevel(), activeQualityName = QualitySettings.names.ElementAtOrDefault(QualitySettings.GetQualityLevel()), qualityLevels = QualitySettings.names.Select((name, index) => new { index, name }).ToArray(), renderPipeline = GraphicsSettings.currentRenderPipeline == null ? "BuiltIn" : GraphicsSettings.currentRenderPipeline.GetType().FullName };
        }

        private static object ReadPlayerSettings(JObject payload)
        {
            RequireFields(payload);
            return new { productName = PlayerSettings.productName, companyName = PlayerSettings.companyName, bundleVersion = PlayerSettings.bundleVersion, colorSpace = PlayerSettings.colorSpace.ToString(), defaultScreenWidth = PlayerSettings.defaultScreenWidth, defaultScreenHeight = PlayerSettings.defaultScreenHeight, runInBackground = PlayerSettings.runInBackground };
        }

        private static object ReadBuildScenes(JObject payload)
        {
            RequireFields(payload);
            return new { scenes = EditorBuildSettings.scenes.Select((scene, index) => new { index, path = scene.path, sceneGuid = AssetDatabase.AssetPathToGUID(scene.path), enabled = scene.enabled }).ToArray() };
        }

        private static object ListPackages(JObject payload)
        {
            RequireFields(payload);
            return new { packages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().OrderBy(package => package.name, StringComparer.Ordinal).Take(MaximumResults).Select(DescribePackage).ToArray(), truncated = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().Length > MaximumResults };
        }

        private static object InspectPackage(JObject payload)
        {
            RequireFields(payload, "packageName");
            var name = RequiredString(payload, "packageName");
            var package = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(candidate => string.Equals(candidate.name, name, StringComparison.Ordinal));
            if (package == null) throw new InvalidOperationException("The requested package is not registered.");
            return DescribePackage(package);
        }

        private static object InspectCompilation(JObject payload)
        {
            RequireFields(payload);
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.Editor).OrderBy(assembly => assembly.name, StringComparer.Ordinal).Take(MaximumResults).Select(assembly => new { name = assembly.name, outputPath = assembly.outputPath, sourceFileCount = assembly.sourceFiles.Length, references = assembly.allReferences.Take(MaximumResults).ToArray() }).ToArray();
            return new { isCompiling = EditorApplication.isCompiling, isUpdating = EditorApplication.isUpdating, assemblies, truncated = CompilationPipeline.GetAssemblies(AssembliesType.Editor).Length > MaximumResults };
        }

        private static object InspectAssetDatabase(JObject payload)
        {
            RequireFields(payload);
            return new { isUpdating = EditorApplication.isUpdating, isCompiling = EditorApplication.isCompiling, assetEditing = AssetDatabase.IsAssetImportWorkerProcess(), assetCount = AssetDatabase.GetAllAssetPaths().Length };
        }

        private static object ReadScene(JObject payload)
        {
            RequireFields(payload, "sceneGuid");
            var requestedGuid = OptionalString(payload, "sceneGuid");
            if (!string.IsNullOrEmpty(requestedGuid))
            {
                var path = AssetDatabase.GUIDToAssetPath(requestedGuid);
                if (string.IsNullOrEmpty(path) || AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null) throw new InvalidOperationException("The requested Scene does not exist.");
                var loaded = SceneManager.GetSceneByPath(path);
                return DescribeScene(loaded.IsValid() ? loaded : default, requestedGuid!, path);
            }
            var scenes = new List<object>();
            for (var index = 0; index < SceneManager.sceneCount; index++)
            {
                var scene = SceneManager.GetSceneAt(index);
                scenes.Add(DescribeScene(scene, AssetDatabase.AssetPathToGUID(scene.path) ?? string.Empty, scene.path));
            }
            return new { scenes };
        }

        private static object SearchAssets(JObject payload)
        {
            RequireFields(payload, "search");
            var search = OptionalString(payload, "search") ?? string.Empty;
            var assets = AssetDatabase.FindAssets(search).OrderBy(guid => guid, StringComparer.Ordinal).Take(MaximumResults).Select(DescribeAsset).ToArray();
            return new { search, assets, truncated = AssetDatabase.FindAssets(search).Length > MaximumResults };
        }

        private static object InspectAsset(JObject payload)
        {
            RequireFields(payload, "assetGuid");
            var guid = RequiredString(payload, "assetGuid");
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("The requested Asset does not exist.");
            var dependencies = AssetDatabase.GetDependencies(path, false).Where(dependency => !string.Equals(dependency, path, StringComparison.Ordinal)).Take(MaximumResults).Select(dependency => new { assetGuid = AssetDatabase.AssetPathToGUID(dependency), path = dependency }).ToArray();
            return new { asset = DescribeAsset(guid), dependencies, dependencyCount = dependencies.Length };
        }

        private static object ValidateRuntimeProfile(JObject payload)
        {
            RequireFields(payload, "assetGuid");
            var guid = RequiredString(payload, "assetGuid");
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var profile = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<RuntimeProfileAsset>(path);
            if (profile == null) throw new InvalidOperationException("The requested Asset is not a RuntimeProfileAsset.");
            var diagnostics = profile.ValidateForStartup();
            return new
            {
                assetGuid = guid,
                profileName = profile.ProfileName,
                valid = diagnostics.Count == 0,
                diagnostics = diagnostics.Select(diagnostic => new { code = diagnostic.Code, severity = diagnostic.Severity.ToString(), message = diagnostic.Message }).ToArray()
            };
        }

        private static object ValidateContent(JObject payload)
        {
            RequireFields(payload, "assetGuid", "profileId");
            var guid = RequiredString(payload, "assetGuid");
            var profileId = RequiredString(payload, "profileId");
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".content-project.json", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("The requested Asset is not a content project definition.");
            var report = new ContentBuildRunner().Validate(new ContentProjectLoader().Load(Path.GetFullPath(path)), profileId);
            return new
            {
                assetGuid = guid,
                projectId = report.Context.ProjectId,
                profileId = report.Context.ProfileId,
                valid = report.IsValid,
                diagnostics = report.Diagnostics.Take(MaximumResults).Select(diagnostic => new { code = diagnostic.Code, severity = diagnostic.Severity.ToString(), source = diagnostic.Source, message = diagnostic.Message }).ToArray()
            };
        }

        private static object DescribeScene(Scene scene, string guid, string path) => new { sceneGuid = guid, path, revision = string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.GetAssetDependencyHash(path).ToString(), loaded = scene.IsValid() && scene.isLoaded, dirty = scene.IsValid() && scene.isDirty, rootCount = scene.IsValid() && scene.isLoaded ? scene.rootCount : 0 };
        private static object DescribeAsset(string guid)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("An Asset search result no longer exists.");
            var type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return new { assetGuid = guid, path, type = type == null ? "Unknown" : type.FullName };
        }

        private static object DescribePackage(UnityEditor.PackageManager.PackageInfo package) => new { name = package.name, version = package.version, source = package.source.ToString(), resolvedPath = package.resolvedPath, displayName = package.displayName, dependencies = package.dependencies.Select(dependency => new { name = dependency.name, version = dependency.version }).ToArray() };

        private static void RequireFields(JObject payload, params string[] allowed)
        {
            foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name);
        }
        private static string RequiredString(JObject payload, string name) => OptionalString(payload, name) ?? throw new ArgumentException("A string value is required.", name);
        private static string? OptionalString(JObject payload, string name)
        {
            var value = payload[name];
            if (value == null) return null;
            if (value.Type != JTokenType.String || string.IsNullOrWhiteSpace(value.Value<string>())) throw new ArgumentException("A nonempty string value is required.", name);
            return value.Value<string>()!.Trim();
        }

        private sealed class DelegateReadOnlyTool : IEditorTool
        {
            private readonly Func<JObject, object> _handler;

            public DelegateReadOnlyTool(string toolId, string inputSchema, Func<JObject, object> handler)
            {
                Descriptor = new EditorToolDescriptor(toolId, "1.0.0", inputSchema, "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode and not compiling", toolId + "@1.0.0");
                _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            }

            public EditorToolDescriptor Descriptor { get; }

            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try { return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "Editor data read.", JsonConvert.SerializeObject(_handler(JObject.Parse(invocation.Payload))), invocation.CorrelationId)); }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
                catch (InvalidOperationException exception) { return Task.FromResult(EditorToolResult.Rejected("target_not_found", exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class ProjectDiagnostic
        {
            public ProjectDiagnostic(string code, string severity, string message) { Code = code; Severity = severity; Message = message; }
            public string Code { get; }
            public string Severity { get; }
            public string Message { get; }
        }
    }
}
