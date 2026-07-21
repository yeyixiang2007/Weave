#nullable enable

using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;
using Weave.Product.Composition;
using Weave.ReferenceCombat;
using Weave.Resources;
using Weave.Unity.Adapter;
using Weave.Unity.Bootstrap;
using Weave.Modules;
using Weave.Unity.Input;
using Weave.Unity.SceneFlow;

namespace Weave.Product.Tests
{
    public sealed class BootstrapScenePlayModeTests
    {
        [UnityTest]
        public IEnumerator BootstrapSceneStartsValidatedRuntime()
        {
            ReferenceCombatPlayModeSaveIsolation.Clear();
            var loading = SceneManager.LoadSceneAsync("Assets/Product/Scenes/Bootstrap.unity", LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return loading;
            yield return null;

            var scope = FindSingle<RootLifetimeScope>();
            Assert.That(scope.StartupState, Is.Not.Null);
            for (var frame = 0;
                 frame < 120 && scope.StartupState!.Status == BootstrapStartupStatus.Starting;
                 frame++)
            {
                yield return null;
            }
            Assert.That(scope.StartupState!.Status, Is.EqualTo(BootstrapStartupStatus.Running));
            Assert.That(FindSingle<UnityUnscaledTimeDriver>(), Is.Not.Null);
            Assert.That(FindSingle<InputSystemActionAdapter>(), Is.Not.Null);
            Assert.That(FindSingle<ReferenceCombatCueView>(), Is.Not.Null);
            Assert.That(FindSingle<BootstrapStatusView>(), Is.Not.Null);
            Assert.That(scope.Container.Resolve<ModuleHost>().IsRunning, Is.True);
            var profile = scope.Container.Resolve<ModuleProfile>();
            Assert.That(profile.Modules.Count, Is.EqualTo(1));
            Assert.That(profile.Modules[0].ImplementationType, Is.EqualTo(typeof(ReferenceCombatRuntimeModule)));
            var arena = SceneManager.GetSceneByName("ReferenceCombatArena");
            Assert.That(arena.IsValid(), Is.True);
            Assert.That(arena.isLoaded, Is.True);
            var arenaEntry = FindSingle<ReferenceCombatArenaEntryPoint>();
            Assert.That(arenaEntry.IsScopeActive, Is.True);
            Assert.That(arenaEntry.ScopeActivationCount, Is.EqualTo(1));
            var runtime = (ReferenceCombatRuntimeCoordinator)scope.Container.Resolve<IBootstrapRuntime>();
            var assets = scope.Container.Resolve<IAssetProvider>();
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.EqualTo(4));

            runtime.StopRuntime();

            Assert.That(arenaEntry.IsScopeActive, Is.False);
            Assert.That(arenaEntry.ScopeReleaseCount, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            for (var frame = 0; frame < 120 && SceneManager.GetSceneByName("ReferenceCombatArena").isLoaded; frame++)
            {
                yield return null;
            }
            Assert.That(SceneManager.GetSceneByName("ReferenceCombatArena").isLoaded, Is.False);
            Assert.That(scope.Container.Resolve<SceneFlowCoordinator>().ActiveRoute, Is.Null);

            Object.Destroy(scope.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RejectedBootstrapLeavesUnboundDriverSilent()
        {
            var root = new GameObject("rejected-bootstrap-runtime");
            root.AddComponent<UnityUnscaledTimeDriver>();
            var scope = root.AddComponent<RootLifetimeScope>();

            yield return null;

            Assert.That(scope.StartupState, Is.Not.Null);
            Assert.That(scope.StartupState!.Status, Is.EqualTo(BootstrapStartupStatus.Rejected));
            Object.Destroy(root);
            yield return null;
        }

        private static T FindSingle<T>()
            where T : Object
        {
            var objects = UnityEngine.Resources.FindObjectsOfTypeAll<T>()
                .Where(item => !EditorOnly(item))
                .ToArray();
            Assert.That(objects, Has.Length.EqualTo(1), typeof(T).FullName);
            return objects.Single();
        }

        private static bool EditorOnly(Object item)
        {
            if (!(item is Component component))
            {
                return false;
            }

            return !component.gameObject.scene.IsValid();
        }
    }
}
