#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VContainer;
using Weave.Product.Composition;
using Weave.ReferenceCombat;
using Weave.Contracts;
using Weave.Modules;
using Weave.Unity.Adapter;
using Weave.Unity.Bootstrap;
using Weave.Unity.Input;

namespace Weave.Product.Tests
{
    public sealed class BootstrapCompositionTests
    {
        [Test]
        public void ValidProfileAcceptsProductComposition()
        {
            var profile = ScriptableObject.CreateInstance<RuntimeProfileAsset>();
            var composition = ScriptableObject.CreateInstance<FixtureComposition>();
            try
            {
                AssignComposition(profile, composition);

                Assert.That(profile.ValidateForStartup(), Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(composition);
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void MissingProductCompositionRejectsProfile()
        {
            var profile = ScriptableObject.CreateInstance<RuntimeProfileAsset>();
            try
            {
                var diagnostics = profile.ValidateForStartup();

                Assert.That(
                    diagnostics.Select(diagnostic => diagnostic.Code),
                    Does.Contain("bootstrap.profile.composition_required"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void MissingRuntimeProfileLeavesBootstrapAtSafeEntry()
        {
            var root = new GameObject("bootstrap-profile-verifier");
            root.SetActive(false);
            try
            {
                var scope = root.AddComponent<RootLifetimeScope>();

                scope.Build();

                Assert.That(scope.StartupState, Is.Not.Null);
                Assert.That(scope.StartupState!.Status, Is.EqualTo(BootstrapStartupStatus.Rejected));
                Assert.That(
                    scope.StartupState.Diagnostics.Select(diagnostic => diagnostic.Code),
                    Does.Contain("bootstrap.profile.missing"));
                Assert.That(scope.StartupState.TryMarkStarting(), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void InvalidModuleManifestRejectsRuntimeBeforeActivation()
        {
            var profile = ScriptableObject.CreateInstance<RuntimeProfileAsset>();
            var invalidManifest = new ModuleManifest(
                "invalid-runtime-module",
                new SemanticVersion(1, 0, 0),
                typeof(string),
                AuthorityModel.Local,
                DeterminismLevel.Deterministic);
            var moduleProfile = new ModuleProfile("rejected-runtime", new[] { invalidManifest });
            var startupState = new BootstrapStartupState(8);
            var coordinator = new BootstrapCoordinator(new ModuleHost(), moduleProfile, profile, startupState);
            try
            {
                coordinator.StartRuntimeAsync().AsTask().GetAwaiter().GetResult();

                Assert.That(startupState.Status, Is.EqualTo(BootstrapStartupStatus.Rejected));
                Assert.That(
                    startupState.Diagnostics.Select(diagnostic => diagnostic.Code),
                    Does.Contain("module.invalid_implementation"));
            }
            finally
            {
                coordinator.Dispose();
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void ProductRuntimeFailureStopsStartedRuntimesAndModuleHost()
        {
            var profile = ScriptableObject.CreateInstance<RuntimeProfileAsset>();
            var moduleProfile = new ModuleProfile("reference-combat-runtime", new[]
            {
                new ModuleManifest(
                    "reference-combat.runtime",
                    new SemanticVersion(1, 0, 0),
                    typeof(ReferenceCombatRuntimeModule),
                    AuthorityModel.Local,
                    DeterminismLevel.Deterministic)
            });
            var host = new ModuleHost();
            var startupState = new BootstrapStartupState(8);
            var journal = new List<string>();
            var coordinator = new BootstrapCoordinator(
                host,
                moduleProfile,
                profile,
                startupState,
                new IBootstrapRuntime[]
                {
                    new RecordingBootstrapRuntime("rules", journal, false),
                    new RecordingBootstrapRuntime("presentation", journal, true)
                });
            try
            {
                coordinator.StartRuntimeAsync().AsTask().GetAwaiter().GetResult();

                Assert.That(startupState.Status, Is.EqualTo(BootstrapStartupStatus.Rejected));
                Assert.That(
                    startupState.Diagnostics.Select(diagnostic => diagnostic.Code),
                    Does.Contain("bootstrap.runtime.start_failed"));
                Assert.That(host.IsRunning, Is.False);
                Assert.That(journal, Is.EqualTo(new[]
                {
                    "Start:rules",
                    "Start:presentation",
                    "Stop:presentation",
                    "Stop:rules"
                }));
            }
            finally
            {
                coordinator.Dispose();
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void ContentCompositionFailureRejectsBootstrapBeforeRuntimeStarts()
        {
            var profile = ScriptableObject.CreateInstance<RuntimeProfileAsset>();
            var composition = ScriptableObject.CreateInstance<RejectingComposition>();
            var root = new GameObject("bootstrap-verifier");
            root.SetActive(false);
            try
            {
                AssignComposition(profile, composition);
                var scope = root.AddComponent<RootLifetimeScope>();
                var serializedScope = new SerializedObject(scope);
                serializedScope.FindProperty("runtimeProfile").objectReferenceValue = profile;
                serializedScope.ApplyModifiedPropertiesWithoutUndo();

                scope.Build();

                Assert.That(scope.StartupState, Is.Not.Null);
                Assert.That(scope.StartupState!.Status, Is.EqualTo(BootstrapStartupStatus.Rejected));
                Assert.That(
                    scope.StartupState.Diagnostics.Select(diagnostic => diagnostic.Code),
                    Does.Contain("bootstrap.composition.rejected"));
                Assert.That(scope.StartupState.TryMarkRunning(), Is.False);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(composition);
                UnityEngine.Object.DestroyImmediate(profile);
            }
        }

        [Test]
        public void DisposedStartupStateIgnoresLateCallbacks()
        {
            var state = new BootstrapStartupState(4);
            state.Dispose();

            state.Record(new StartupDiagnostic(
                DateTimeOffset.UtcNow,
                StartupDiagnosticSeverity.Error,
                "bootstrap.callback.late",
                "Late callback.",
                new TraceId(Guid.NewGuid()),
                new VersionMetadata(
                    "release.test",
                    "ruleset.test",
                    "gamedata.test",
                    "save.test",
                    "replay.test")));

            Assert.That(state.Status, Is.EqualTo(BootstrapStartupStatus.Stopped));
            Assert.That(state.Diagnostics, Is.Empty);
            Assert.That(state.TryMarkStarting(), Is.False);
            Assert.That(state.TryMarkRunning(), Is.False);
        }

        [Test]
        public void RejectedStartupDiagnosticsRemainBoundedAndVersioned()
        {
            var state = new BootstrapStartupState(2);
            var version = new VersionMetadata(
                "release.verifier",
                "ruleset.verifier",
                "gamedata.verifier",
                "save.verifier",
                "replay.verifier");
            var diagnostics = Enumerable.Range(0, 4)
                .Select(index => new StartupDiagnostic(
                    DateTimeOffset.UnixEpoch,
                    StartupDiagnosticSeverity.Error,
                    "bootstrap.verifier." + index,
                    "Rejected startup diagnostic.",
                    new TraceId(Guid.NewGuid()),
                    version))
                .ToArray();

            state.Reject(diagnostics);

            Assert.That(state.Status, Is.EqualTo(BootstrapStartupStatus.Rejected));
            Assert.That(state.Diagnostics.Count, Is.EqualTo(2));
            Assert.That(
                state.Diagnostics.Select(diagnostic => diagnostic.Code),
                Is.EqualTo(new[] { "bootstrap.verifier.2", "bootstrap.verifier.3" }));
            Assert.That(state.Diagnostics.All(diagnostic => diagnostic.Version.Equals(version)), Is.True);
            Assert.That(state.TryMarkStarting(), Is.False);
        }

        [Test]
        public void BuildDeclaresBootstrapEntryAndCombatArena()
        {
            const string bootstrapPath = "Assets/Product/Scenes/Bootstrap.unity";
            const string arenaPath = "Assets/Product/Scenes/ReferenceCombatArena.unity";
            var enabledScenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).ToArray();

            Assert.That(enabledScenes.Select(scene => scene.path), Is.EqualTo(new[]
            {
                bootstrapPath,
                arenaPath
            }));

            var scene = EditorSceneManager.OpenScene(bootstrapPath, OpenSceneMode.Additive);
            try
            {
                var scopes = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<RootLifetimeScope>(true))
                    .ToArray();
                Assert.That(scopes, Has.Length.EqualTo(1));

                var roots = scene.GetRootGameObjects();
                Assert.That(FindComponents<UnityUnscaledTimeDriver>(roots), Has.Length.EqualTo(1));
                Assert.That(FindComponents<InputSystemActionAdapter>(roots), Has.Length.EqualTo(1));
                Assert.That(FindComponents<ReferenceCombatCueView>(roots), Has.Length.EqualTo(1));
                Assert.That(FindComponents<BootstrapStatusView>(roots), Has.Length.EqualTo(1));

                var serializedScope = new SerializedObject(scopes.Single());
                var profile = serializedScope.FindProperty("runtimeProfile").objectReferenceValue as RuntimeProfileAsset;
                Assert.That(profile, Is.Not.Null);
                Assert.That(profile!.ValidateForStartup(), Is.Empty);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }

            var arena = EditorSceneManager.OpenScene(arenaPath, OpenSceneMode.Additive);
            try
            {
                var roots = arena.GetRootGameObjects();
                Assert.That(FindComponents<RootLifetimeScope>(roots), Is.Empty);
                Assert.That(FindComponents<ReferenceCombatArenaEntryPoint>(roots), Has.Length.EqualTo(1));
            }
            finally
            {
                EditorSceneManager.CloseScene(arena, true);
            }
        }

        private static T[] FindComponents<T>(GameObject[] roots)
            where T : Component => roots
                .SelectMany(root => root.GetComponentsInChildren<T>(true))
                .ToArray();

        private static void AssignComposition(RuntimeProfileAsset profile, ProductCompositionAsset composition)
        {
            var serializedProfile = new SerializedObject(profile);
            serializedProfile.FindProperty("productComposition").objectReferenceValue = composition;
            serializedProfile.ApplyModifiedPropertiesWithoutUndo();
        }

        private sealed class FixtureComposition : ProductCompositionAsset
        {
            public override ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile) =>
                new ModuleProfile(runtimeProfile.ProfileName, Array.Empty<ModuleManifest>());

            public override void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile)
            {
            }
        }

        private sealed class RejectingComposition : ProductCompositionAsset
        {
            public override ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile) =>
                new ModuleProfile(runtimeProfile.ProfileName, Array.Empty<ModuleManifest>());

            public override void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile)
            {
                throw new InvalidOperationException("Content registry is unavailable.");
            }
        }

        private sealed class RecordingBootstrapRuntime : IBootstrapRuntime
        {
            private readonly string _name;
            private readonly IList<string> _journal;
            private readonly bool _throwOnStart;

            public RecordingBootstrapRuntime(string name, IList<string> journal, bool throwOnStart)
            {
                _name = name;
                _journal = journal;
                _throwOnStart = throwOnStart;
            }

            public ValueTask StartRuntimeAsync(System.Threading.CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _journal.Add("Start:" + _name);
                if (_throwOnStart)
                {
                    throw new InvalidOperationException("Injected product runtime failure.");
                }

                return default;
            }

            public void StopRuntime()
            {
                _journal.Add("Stop:" + _name);
            }
        }
    }
}
