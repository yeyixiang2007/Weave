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
using Weave.Unity.Adapter;
using Weave.Unity.Bootstrap;
using Weave.Modules;
using Weave.Unity.Input;

namespace Weave.Product.Tests
{
    public sealed class BootstrapScenePlayModeTests
    {
        [UnityTest]
        public IEnumerator BootstrapSceneStartsValidatedRuntime()
        {
            var loading = SceneManager.LoadSceneAsync("Assets/Product/Scenes/Bootstrap.unity", LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return loading;
            yield return null;

            var scope = FindSingle<RootLifetimeScope>();
            Assert.That(scope.StartupState, Is.Not.Null);
            Assert.That(scope.StartupState!.Status, Is.EqualTo(BootstrapStartupStatus.Running));
            Assert.That(FindSingle<UnityUnscaledTimeDriver>(), Is.Not.Null);
            Assert.That(FindSingle<InputSystemActionAdapter>(), Is.Not.Null);
            Assert.That(FindSingle<ReferenceCombatCueView>(), Is.Not.Null);
            Assert.That(FindSingle<BootstrapStatusView>(), Is.Not.Null);
            Assert.That(scope.Container.Resolve<ModuleHost>().IsRunning, Is.True);
            var profile = scope.Container.Resolve<ModuleProfile>();
            Assert.That(profile.Modules.Count, Is.EqualTo(1));
            Assert.That(profile.Modules[0].ImplementationType, Is.EqualTo(typeof(ReferenceCombatRuntimeModule)));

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
