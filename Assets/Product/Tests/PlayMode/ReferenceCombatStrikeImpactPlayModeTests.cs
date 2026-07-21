#nullable enable

using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using VContainer;
using Weave.Accessibility;
using Weave.Contracts;
using Weave.Presentation;
using Weave.Product.Composition;
using Weave.ReferenceCombat;
using Weave.Resources;
using Weave.Unity.Bootstrap;
using Weave.Unity.Presentation;

namespace Weave.Product.Tests
{
    public sealed class ReferenceCombatStrikeImpactPlayModeTests
    {
        private const string BootstrapScene = "Assets/Product/Scenes/Bootstrap.unity";
        private const string LegacyAccessibilityPreferenceKey = "weave.reference-combat.accessibility.user";
        private const string AccessibilitySettingsKey = "weave.reference-combat.settings.device";
        private AccessibilityPolicyCoordinator? _accessibilityToRestore;
        private UserAccessibilitySelection? _selectionToRestore;
        private bool _legacyPreferenceExisted;
        private string? _legacyPreferenceDocument;
        private bool _settingsPreferenceExisted;
        private string? _settingsPreferenceDocument;

        [UnityTearDown]
        public IEnumerator ReleaseRuntime()
        {
            if (_accessibilityToRestore != null && _selectionToRestore != null)
            {
                yield return Await(
                    _accessibilityToRestore.SetUserSelectionAsync(_selectionToRestore),
                    "Accessibility selection restoration timed out.");
                RestoreRawPreference(
                    LegacyAccessibilityPreferenceKey,
                    _legacyPreferenceExisted,
                    _legacyPreferenceDocument);
                RestoreRawPreference(
                    AccessibilitySettingsKey,
                    _settingsPreferenceExisted,
                    _settingsPreferenceDocument);

                PlayerPrefs.Save();
                _accessibilityToRestore = null;
                _selectionToRestore = null;
                _legacyPreferenceDocument = null;
                _settingsPreferenceDocument = null;
            }

            foreach (var scope in FindSceneObjects<RootLifetimeScope>())
            {
                UnityEngine.Object.Destroy(scope.gameObject);
            }

            foreach (var eventSystem in FindSceneObjects<EventSystem>())
            {
                UnityEngine.Object.Destroy(eventSystem.gameObject);
            }

            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator StrikeCommandLoadsAddressableAudioAndVfxThenReleasesPresentationResources()
        {
            yield return LoadBootstrap();
            var scope = FindSingle<RootLifetimeScope>();
            var application = scope.Container.Resolve<ReferenceCombatApplication>();
            var commands = scope.Container.Resolve<ReferenceCombatOverviewCommandGateway>();
            var accessibility = scope.Container.Resolve<AccessibilityPolicyCoordinator>();
            var audio = scope.Container.Resolve<UnityAudioBackend>();
            var vfx = scope.Container.Resolve<UnityVfxBackend>();
            var assets = scope.Container.Resolve<IAssetProvider>();
            var target = new EntityId(20);
            var health = application.Host.State.Combatants[target].Health;
            var played = audio.GetDiagnostics().PlayedCues;
            var spawned = vfx.GetDiagnostics().SpawnedInstances;
            var originalSelection = accessibility.UserSelection;
            CaptureAccessibilityPreference(accessibility, originalSelection);
            var selection = accessibility.SetUserSelectionAsync(
                new UserAccessibilitySelection(reduceMotion: false));
            yield return Await(selection, "Accessibility selection update timed out.");

            commands.RequestStrike(new EntityId(10), target);
            yield return WaitUntil(
                () => application.Host.State.Combatants[target].Health < health,
                () => $"Strike did not commit. Health remained {application.Host.State.Combatants[target].Health}.");
            yield return WaitUntil(
                () => audio.GetDiagnostics().PlayedCues > played,
                () => Describe(audio.GetDiagnostics(), assets.GetDiagnostics()));
            yield return WaitUntil(
                () => vfx.GetDiagnostics().SpawnedInstances > spawned,
                () => Describe(vfx.GetDiagnostics(), assets.GetDiagnostics()));

            Assert.That(application.Host.State.Combatants[target].Health, Is.LessThan(health));
            Assert.That(audio.GetDiagnostics().BackendFailures, Is.Zero);
            Assert.That(vfx.GetDiagnostics().BackendFailures, Is.Zero);
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.GreaterThan(0));

            yield return RestoreAccessibilityPreference();
            UnityEngine.Object.Destroy(scope.gameObject);
            yield return null;
            yield return null;

            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Assert.That(FindSceneObjects<AudioSource>().Where(source => source.name == "Weave Audio Voice"), Is.Empty);
            Assert.That(FindSceneObjects<ParticleSystem>().Where(
                system => system.name.StartsWith("StrikeImpact", StringComparison.Ordinal)), Is.Empty);
        }

        [UnityTest]
        public IEnumerator MutedAudioAndDisabledVfxDoNotChangeCommittedStrikeResult()
        {
            yield return LoadBootstrap();
            var scope = FindSingle<RootLifetimeScope>();
            var application = scope.Container.Resolve<ReferenceCombatApplication>();
            var commands = scope.Container.Resolve<ReferenceCombatOverviewCommandGateway>();
            var policy = scope.Container.Resolve<ReferenceCombatPresentationPolicy>();
            var audio = scope.Container.Resolve<UnityAudioBackend>();
            var vfx = scope.Container.Resolve<UnityVfxBackend>();
            var target = new EntityId(20);
            var health = application.Host.State.Combatants[target].Health;
            var muted = audio.GetDiagnostics().MutedCues;
            var skipped = vfx.GetDiagnostics().SkippedCues;
            policy.SetAudioMuted(true);
            policy.SetVfxEnabled(false);

            commands.RequestStrike(new EntityId(10), target);
            yield return WaitUntil(
                () => application.Host.State.Combatants[target].Health < health,
                () => "Muted presentation policy prevented the committed strike.");
            yield return WaitUntil(
                () => audio.GetDiagnostics().MutedCues > muted,
                () => "Muted audio cue was not recorded.");
            yield return WaitUntil(
                () => vfx.GetDiagnostics().SkippedCues > skipped,
                () => "Disabled VFX cue was not recorded.");

            Assert.That(application.Host.State.Combatants[target].Health, Is.LessThan(health));
            Assert.That(audio.GetDiagnostics().ActiveVoices, Is.Zero);
            Assert.That(vfx.GetDiagnostics().ActiveInstances, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CapacityPressureStaysBoundedAndRuntimeDisposalReleasesPooledAssets()
        {
            yield return LoadBootstrap();
            var scope = FindSingle<RootLifetimeScope>();
            var audio = scope.Container.Resolve<UnityAudioBackend>();
            var vfx = scope.Container.Resolve<UnityVfxBackend>();
            var assets = scope.Container.Resolve<IAssetProvider>();
            var handles = new System.Collections.Generic.List<IDisposable>();

            for (var cueIndex = 0; cueIndex < 24; cueIndex++)
            {
                var audioTask = audio.PlayAsync(
                    new AudioCue(cueIndex, ReferenceCombatStrikeImpactContent.Audio, 1),
                    default);
                var vfxTask = vfx.PlayAsync(
                    new VfxCue(
                        cueIndex,
                        ReferenceCombatStrikeImpactContent.Vfx,
                        new EntityId(20),
                        1,
                        reducedMotion: false),
                    default);
                yield return Await(audioTask, "Audio capacity request timed out.");
                yield return Await(vfxTask, "VFX capacity request timed out.");
                if (audioTask.Result.IsSuccess) handles.Add(audioTask.Result.Value);
                if (vfxTask.Result.IsSuccess) handles.Add(vfxTask.Result.Value);
            }

            Assert.That(audio.GetDiagnostics().ActiveVoices, Is.LessThanOrEqualTo(16));
            Assert.That(vfx.GetDiagnostics().ActiveInstances, Is.LessThanOrEqualTo(16));
            Assert.That(audio.GetDiagnostics().RejectedCues, Is.GreaterThan(0));
            Assert.That(vfx.GetDiagnostics().SkippedCues, Is.GreaterThan(0));

            foreach (var handle in handles) handle.Dispose();
            Assert.That(audio.GetDiagnostics().ActiveVoices, Is.Zero);
            Assert.That(vfx.GetDiagnostics().ActiveInstances, Is.Zero);
            Assert.That(vfx.GetDiagnostics().PooledInstances, Is.GreaterThan(0));

            UnityEngine.Object.Destroy(scope.gameObject);
            yield return null;
            yield return null;
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [UnityTest]
        public IEnumerator RepeatedPresentationCuesStayWithinMemoryAndResourceBudgets()
        {
            yield return LoadBootstrap();
            var scope = FindSingle<RootLifetimeScope>();
            var audio = scope.Container.Resolve<UnityAudioBackend>();
            var vfx = scope.Container.Resolve<UnityVfxBackend>();
            var assets = scope.Container.Resolve<IAssetProvider>();
            var target = new EntityId(20);

            yield return PlayAndRelease(audio, vfx, target, 0);
            CollectManagedMemory();
            var baseline = GC.GetTotalMemory(true);

            for (var sourceEventSequence = 1; sourceEventSequence <= 128; sourceEventSequence++)
            {
                yield return PlayAndRelease(audio, vfx, target, sourceEventSequence);
            }

            yield return null;
            CollectManagedMemory();
            var retained = Math.Max(0, GC.GetTotalMemory(true) - baseline);
            Assert.That(retained, Is.LessThanOrEqualTo(8L * 1024 * 1024));
            Assert.That(audio.GetDiagnostics().ActiveVoices, Is.Zero);
            Assert.That(vfx.GetDiagnostics().ActiveInstances, Is.Zero);
            Assert.That(audio.GetDiagnostics().PooledVoices, Is.LessThanOrEqualTo(16));
            Assert.That(vfx.GetDiagnostics().PooledInstances, Is.LessThanOrEqualTo(16));

            UnityEngine.Object.Destroy(scope.gameObject);
            yield return null;
            yield return null;
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        private static IEnumerator LoadBootstrap()
        {
            ReferenceCombatPlayModeSaveIsolation.Clear();
            var loading = SceneManager.LoadSceneAsync(BootstrapScene, LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return loading;
            yield return WaitUntil(
                () =>
                {
                    var scopes = FindSceneObjects<RootLifetimeScope>();
                    return scopes.Length == 1
                        && scopes[0].StartupState?.Status == BootstrapStartupStatus.Running;
                },
                () => "Bootstrap runtime did not become ready.");
        }

        private static IEnumerator Await(Task task, string timeoutMessage)
        {
            var deadline = Time.realtimeSinceStartup + 10f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(task.IsCompleted, Is.True, timeoutMessage);
            if (task.IsFaulted)
            {
                throw task.Exception!;
            }
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, Func<string> failureMessage)
        {
            var deadline = Time.realtimeSinceStartup + 10f;
            while (!predicate() && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.That(predicate(), Is.True, failureMessage());
        }

        private void CaptureAccessibilityPreference(
            AccessibilityPolicyCoordinator accessibility,
            UserAccessibilitySelection selection)
        {
            _accessibilityToRestore = accessibility;
            _selectionToRestore = selection;
            _legacyPreferenceExisted = PlayerPrefs.HasKey(LegacyAccessibilityPreferenceKey);
            _legacyPreferenceDocument = _legacyPreferenceExisted
                ? PlayerPrefs.GetString(LegacyAccessibilityPreferenceKey)
                : null;
            _settingsPreferenceExisted = PlayerPrefs.HasKey(AccessibilitySettingsKey);
            _settingsPreferenceDocument = _settingsPreferenceExisted
                ? PlayerPrefs.GetString(AccessibilitySettingsKey)
                : null;
        }

        private IEnumerator RestoreAccessibilityPreference()
        {
            if (_accessibilityToRestore == null || _selectionToRestore == null) yield break;
            yield return Await(
                _accessibilityToRestore.SetUserSelectionAsync(_selectionToRestore),
                "Accessibility selection restoration timed out.");
            RestoreRawPreference(
                LegacyAccessibilityPreferenceKey,
                _legacyPreferenceExisted,
                _legacyPreferenceDocument);
            RestoreRawPreference(
                AccessibilitySettingsKey,
                _settingsPreferenceExisted,
                _settingsPreferenceDocument);

            PlayerPrefs.Save();
            _accessibilityToRestore = null;
            _selectionToRestore = null;
            _legacyPreferenceDocument = null;
            _settingsPreferenceDocument = null;
        }

        private static void RestoreRawPreference(string key, bool existed, string? document)
        {
            if (existed)
            {
                PlayerPrefs.SetString(key, document!);
            }
            else
            {
                PlayerPrefs.DeleteKey(key);
            }
        }

        private static IEnumerator PlayAndRelease(
            UnityAudioBackend audio,
            UnityVfxBackend vfx,
            EntityId target,
            long sourceEventSequence)
        {
            var audioTask = audio.PlayAsync(
                new AudioCue(sourceEventSequence, ReferenceCombatStrikeImpactContent.Audio, 1),
                default);
            yield return Await(audioTask, "Repeated audio cue timed out.");
            Assert.That(audioTask.Result.IsSuccess, Is.True);
            audioTask.Result.Value.Dispose();

            var vfxTask = vfx.PlayAsync(
                new VfxCue(
                    sourceEventSequence,
                    ReferenceCombatStrikeImpactContent.Vfx,
                    target,
                    1,
                    reducedMotion: false),
                default);
            yield return Await(vfxTask, "Repeated VFX cue timed out.");
            Assert.That(vfxTask.Result.IsSuccess, Is.True);
            vfxTask.Result.Value.Dispose();
        }

        private static void CollectManagedMemory()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        private static string Describe(AudioDiagnostics audio, AssetProviderDiagnostics assets) =>
            $"Audio cue did not play. Active={audio.ActiveVoices}, Pending={audio.PendingLoads}, " +
            $"Played={audio.PlayedCues}, Rejected={audio.RejectedCues}, Cancelled={audio.CancelledCues}, " +
            $"Failures={audio.BackendFailures}, AssetHandles={assets.ActiveHandles}.";

        private static string Describe(VfxDiagnostics vfx, AssetProviderDiagnostics assets) =>
            $"VFX cue did not spawn. Active={vfx.ActiveInstances}, Pending={vfx.PendingLoads}, " +
            $"Spawned={vfx.SpawnedInstances}, Skipped={vfx.SkippedCues}, Cancelled={vfx.CancelledCues}, " +
            $"Failures={vfx.BackendFailures}, AssetHandles={assets.ActiveHandles}.";

        private static T FindSingle<T>() where T : UnityEngine.Object => FindSceneObjects<T>().Single();

        private static T[] FindSceneObjects<T>() where T : UnityEngine.Object
        {
            return UnityEngine.Resources.FindObjectsOfTypeAll<T>()
                .Where(item => !(item is Component component) || component.gameObject.scene.IsValid())
                .ToArray();
        }
    }
}
