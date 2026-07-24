#nullable enable

using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weave.Editor.Build;
using Weave.Unity.Bootstrap;

namespace Weave.Editor.Workbench
{
    public sealed class WeaveStarterProjectScaffolder
    {
        public string Create(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory)) throw new ArgumentException("A project root directory is required.", nameof(rootDirectory));
            var root = Path.GetFullPath(rootDirectory);
            var assetsRoot = Path.GetFullPath(Application.dataPath);
            if (!root.StartsWith(assetsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Starter projects must be created inside Assets.", nameof(rootDirectory));
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Starter project root must be empty.");

            var projectId = Path.GetFileName(root).Trim().ToLowerInvariant().Replace(' ', '-');
            if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("Starter project directory must have a name.", nameof(rootDirectory));
            var contentRoot = Path.Combine(root, "Content");
            CreateStandardDirectories(root);
            var contentProject = new ContentProjectScaffolder().Create(contentRoot, projectId, projectId + ".data.1", projectId + ".schema.1");
            File.WriteAllText(Path.Combine(root, "README.md"), ArchitectureReadme(projectId));

            AssetDatabase.Refresh();
            var assetRoot = ToAssetPath(root);
            var composition = ScriptableObject.CreateInstance<MinimalProductCompositionAsset>();
            var compositionPath = assetRoot + "/Runtime/MinimalProductComposition.asset";
            AssetDatabase.CreateAsset(composition, compositionPath);
            var profile = ScriptableObject.CreateInstance<RuntimeProfileAsset>();
            var profilePath = assetRoot + "/Runtime/RuntimeProfile.asset";
            AssetDatabase.CreateAsset(profile, profilePath);
            AssignComposition(profile, composition);
            AssetDatabase.SaveAssets();

            var scenePath = assetRoot + "/Scenes/Bootstrap.unity";
            CreateScene(scenePath, profile);
            AddToBuildSettings(scenePath);
            var project = new ContentProjectLoader().Load(contentProject);
            ContentWorkbenchProjects.Register(new ContentProjectWorkbench(project, Path.Combine(contentRoot, "Build")));
            WeaveCommandPanelWindow.Open(ContentCommandPanelTab.TabId);
            return scenePath;
        }

        private static void CreateScene(string scenePath, RuntimeProfileAsset profile)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Weave Bootstrap");
            var scope = root.AddComponent<RootLifetimeScope>();
            var status = root.AddComponent<BootstrapStatusView>();
            Assign(scope, "runtimeProfile", profile);
            Assign(status, "rootLifetimeScope", scope);
            var camera = new GameObject("Main Camera");
            camera.tag = "MainCamera";
            camera.AddComponent<Camera>();
            if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new IOException("Unable to save the Bootstrap scene.");
            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        }

        private static void CreateStandardDirectories(string root)
        {
            foreach (var relativePath in new[]
            {
                "Art/Materials",
                "Art/Sprites",
                "Audio",
                "Prefabs",
                "Runtime",
                "Scenes",
                "Scripts/Application",
                "Scripts/Composition",
                "Scripts/Domain",
                "Scripts/Presentation",
                "Settings"
            }) Directory.CreateDirectory(Path.Combine(root, relativePath));
        }

        private static string ArchitectureReadme(string projectId) =>
            "# " + projectId + "\n\n"
            + "This product root follows the Weave product boundary.\n\n"
            + "| Directory | Ownership |\n| --- | --- |\n"
            + "| `Content/` | Git-owned tables, graphs, schema, and content project definition. |\n"
            + "| `Runtime/` | Runtime Profile and Product Composition assets. |\n"
            + "| `Scenes/` | Bootstrap and product scenes. |\n"
            + "| `Scripts/Application/` | Commands, queries, orchestration, and view-model assembly. |\n"
            + "| `Scripts/Domain/` | Product rules, aggregates, and pure gameplay logic. |\n"
            + "| `Scripts/Presentation/` | Unity-only views and presentation adapters. |\n"
            + "| `Scripts/Composition/` | Product composition and dependency registration. |\n"
            + "| `Art/`, `Audio/`, `Prefabs/` | Product assets addressed through the resource adapter. |\n"
            + "| `Settings/` | Product-owned configuration assets. |\n\n"
            + "Do not add a Resources directory. Register runtime assets through the resource and content pipeline.\n";

        private static void AddToBuildSettings(string scenePath)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (!scenes.Any(item => string.Equals(item.path, scenePath, StringComparison.OrdinalIgnoreCase))) scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void AssignComposition(RuntimeProfileAsset profile, MinimalProductCompositionAsset composition) => Assign(profile, "productComposition", composition);
        private static void Assign(UnityEngine.Object target, string property, UnityEngine.Object value)
        {
            var serialized = new SerializedObject(target);
            var field = serialized.FindProperty(property) ?? throw new InvalidOperationException("Missing serialized property '" + property + "'.");
            field.objectReferenceValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static string ToAssetPath(string fullPath)
        {
            var root = Path.GetFullPath(Application.dataPath);
            return "Assets" + fullPath.Substring(root.Length).Replace(Path.DirectorySeparatorChar, '/');
        }
    }

    public static class WeaveStarterProjectCommands
    {
        public static bool TryCreate()
        {
            var root = EditorUtility.OpenFolderPanel("Create Weave Starter Project", Application.dataPath, string.Empty);
            if (string.IsNullOrWhiteSpace(root)) return false;
            try
            {
                var scene = new WeaveStarterProjectScaffolder().Create(root);
                EditorUtility.DisplayDialog("Weave Starter Project", "Created and opened " + scene + ".", "OK");
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorUtility.DisplayDialog("Create Weave Starter Project", exception.Message, "OK");
                return false;
            }
        }
    }

    public sealed class ProjectCommandPanelTab : ICommandPanelTab
    {
        public string Id => "project";
        public string DisplayName => "Project";

        public void Draw(CommandPanelContext context)
        {
            EditorGUILayout.LabelField("Create Product", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Create a product root inside Assets with a Bootstrap scene, runtime profile, content project, and the standard Weave directory layout.", MessageType.Info);
            if (GUILayout.Button("New Weave Starter Project", GUILayout.Height(30f)))
            {
                if (WeaveStarterProjectCommands.TryCreate()) context.Notify("Starter project created");
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Starter projects create Content, Runtime, Scenes, Scripts, Art, Audio, Prefabs, and Settings. Product gameplay services remain an explicit composition decision.", EditorStyles.wordWrappedLabel);
        }
    }
}
