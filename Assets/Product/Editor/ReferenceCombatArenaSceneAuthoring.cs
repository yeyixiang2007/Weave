#nullable enable

using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Weave.Product.Composition;

namespace Weave.Product.Editor
{
    public static class ReferenceCombatArenaSceneAuthoring
    {
        private const string ScenePath = "Assets/Product/Scenes/ReferenceCombatArena.unity";

        [MenuItem("Weave/Product/Rebuild Reference Combat Arena")]
        public static void Rebuild()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Reference Combat Arena");
            root.AddComponent<ReferenceCombatArenaEntryPoint>();
            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(item => item.path != ScenePath))
            {
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
                EditorBuildSettings.scenes = scenes.ToArray();
            }

            AssetDatabase.SaveAssets();
        }
    }
}
