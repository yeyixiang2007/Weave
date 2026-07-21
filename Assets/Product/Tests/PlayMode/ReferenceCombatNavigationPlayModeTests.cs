#nullable enable

using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using RTLTMPro;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using VContainer;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Product.Composition;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.UI;
using Weave.UI;
using Weave.Unity.Bootstrap;
using Weave.Unity.UI;

namespace Weave.Product.Tests
{
    public sealed class ReferenceCombatNavigationPlayModeTests
    {
        private const string BootstrapScene = "Assets/Product/Scenes/Bootstrap.unity";
        private const string OverviewPage = "Reference Combat UGUI Page";
        private const string DetailsPage = "Reference Combat Details UGUI Page";
        private const string ConfirmationModal = "Reference Combat Strike Confirmation UGUI Modal";
        private const string InputEventSystem = "UGUI Input Event System";

        [UnityTearDown]
        public IEnumerator ReleaseProductRuntime()
        {
            foreach (var scope in FindSceneObjects<RootLifetimeScope>())
            {
                UnityEngine.Object.Destroy(scope.gameObject);
            }

            foreach (var name in new[] { OverviewPage, DetailsPage, ConfirmationModal })
            {
                foreach (var view in FindSceneObjects(name))
                {
                    UnityEngine.Object.Destroy(view);
                }
            }

            foreach (var eventSystem in FindSceneObjects<EventSystem>())
            {
                if (eventSystem.name == InputEventSystem || eventSystem.name == "UGUI Event System")
                {
                    UnityEngine.Object.Destroy(eventSystem.gameObject);
                }
            }

            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator OverviewDetailsBackRestoresPageStateAndFocus()
        {
            yield return LoadBootstrap();
            var overview = FindSceneObject(OverviewPage);
            var detailsTrigger = OpenDetailsTrigger(overview);
            EventSystem.current.SetSelectedGameObject(detailsTrigger.gameObject);
            detailsTrigger.onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(DetailsPage);

            var details = FindSceneObject(DetailsPage);
            Assert.That(overview.activeInHierarchy, Is.False);
            Assert.That(details.activeInHierarchy, Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject?.name, Is.EqualTo("Back"));

            FindDescendant(details, "Back").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForAbsent(DetailsPage);

            Assert.That(overview.activeInHierarchy, Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(detailsTrigger.gameObject));
            Assert.That(detailsTrigger.interactable, Is.True);
        }

        [UnityTest]
        public IEnumerator CaptureAcceptanceViewsFromRunningProduct()
        {
            yield return LoadBootstrap();
            Screen.SetResolution(1280, 720, false);
            yield return null;
            var mediaDirectory = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "Docs",
                "Acceptance",
                "Media"));
            Directory.CreateDirectory(mediaDirectory);
            var overview = FindSceneObject(OverviewPage);
            FindDescendant(overview, "Arabic Locale").GetComponent<Button>().onClick.Invoke();
            yield return null;
            CaptureActiveCanvases(Path.Combine(mediaDirectory, "overview-rtl.png"));

            var detailsTrigger = OpenDetailsTrigger(overview);
            detailsTrigger.onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(DetailsPage);
            CaptureActiveCanvases(Path.Combine(mediaDirectory, "combatant-details.png"));

            var details = FindSceneObject(DetailsPage);
            FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);
            CaptureActiveCanvases(Path.Combine(mediaDirectory, "strike-confirmation.png"));

            Assert.That(File.Exists(Path.Combine(mediaDirectory, "overview-rtl.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(mediaDirectory, "combatant-details.png")), Is.True);
            Assert.That(File.Exists(Path.Combine(mediaDirectory, "strike-confirmation.png")), Is.True);
        }

        [UnityTest]
        public IEnumerator ModalCancelBlocksPageInputAndRestoresTriggerFocus()
        {
            yield return LoadBootstrap();
            yield return OpenDetails();
            var details = FindSceneObject(DetailsPage);
            var strikeTrigger = FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>();
            EventSystem.current.SetSelectedGameObject(strikeTrigger.gameObject);
            strikeTrigger.onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);

            var modal = FindSceneObject(ConfirmationModal);
            Assert.That(modal.GetComponent<Image>().raycastTarget, Is.True);
            Assert.That(details.activeInHierarchy, Is.True);
            Assert.That(EventSystem.current.currentSelectedGameObject?.name, Is.EqualTo("Cancel"));

            var blockedInvocations = 0;
            strikeTrigger.onClick.AddListener(() => blockedInvocations++);
            ExecuteEvents.Execute(
                strikeTrigger.gameObject,
                new PointerEventData(EventSystem.current),
                ExecuteEvents.pointerClickHandler);
            yield return WaitForNavigation();
            Assert.That(blockedInvocations, Is.Zero);
            Assert.That(FindSceneObjects(ConfirmationModal), Has.Length.EqualTo(1));

            var gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                EventSystem.current.SetSelectedGameObject(strikeTrigger.gameObject);
                yield return Press(gamepad, GamepadButton.South);
                yield return WaitForNavigation();
                Assert.That(FindSceneObjects(ConfirmationModal), Has.Length.EqualTo(1));

                EventSystem.current.SetSelectedGameObject(
                    FindDescendant(modal, "Cancel"));
                yield return Press(gamepad, GamepadButton.East);
                yield return WaitForNavigation();
                yield return WaitForAbsent(ConfirmationModal);
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
            }

            Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(strikeTrigger.gameObject));
        }

        [UnityTest]
        public IEnumerator GamepadSubmitConfirmsStrikeAndChangesApplicationState()
        {
            yield return LoadBootstrap();
            var rootScope = FindSingle<RootLifetimeScope>();
            var application = rootScope.Container.Resolve<ReferenceCombatApplication>();
            var target = new EntityId(20);
            var healthBeforeConfirmation = application.Host.State.Combatants[target].Health;
            yield return OpenDetails();
            var details = FindSceneObject(DetailsPage);
            FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);

            var gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                Assert.That(EventSystem.current.currentSelectedGameObject?.name, Is.EqualTo("Cancel"));
                yield return Press(gamepad, GamepadButton.DpadRight);
                Assert.That(EventSystem.current.currentSelectedGameObject?.name, Is.EqualTo("Confirm Strike"));
                yield return Press(gamepad, GamepadButton.South);
                yield return WaitForNavigation();
                yield return WaitForAbsent(ConfirmationModal);
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
            }

            var deadline = Time.frameCount + 120;
            while (application.Host.State.Combatants[target].Health == healthBeforeConfirmation
                   && Time.frameCount < deadline)
            {
                yield return null;
            }

            Assert.That(application.Host.State.Combatants[target].Health, Is.LessThan(healthBeforeConfirmation));
            Assert.That(
                FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().IsInteractable(),
                Is.True);
        }

        [UnityTest]
        public IEnumerator GameplayStrikeInputIsSuppressedWhileConfirmationIsOpen()
        {
            yield return LoadBootstrap();
            var application = FindSingle<RootLifetimeScope>()
                .Container.Resolve<ReferenceCombatApplication>();
            var target = new EntityId(20);
            var healthBeforeConfirmation = application.Host.State.Combatants[target].Health;
            yield return OpenDetails();
            var details = FindSceneObject(DetailsPage);
            FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);

            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
                yield return null;
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
            }

            Assert.That(
                application.Host.State.Combatants[target].Health,
                Is.EqualTo(healthBeforeConfirmation));
            Assert.That(FindSceneObjects(ConfirmationModal), Has.Length.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator GamepadCancelClosesModalBeforeReturningFromDetails()
        {
            yield return LoadBootstrap();
            yield return OpenDetails();
            var details = FindSceneObject(DetailsPage);
            FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);

            var gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                yield return Press(gamepad, GamepadButton.East);
                yield return WaitForNavigation();
                yield return WaitForAbsent(ConfirmationModal);
                Assert.That(details.activeInHierarchy, Is.True);
                Assert.That(FindSceneObject(OverviewPage).activeInHierarchy, Is.False);

                yield return Press(gamepad, GamepadButton.East);
                yield return WaitForNavigation();
                yield return WaitForAbsent(DetailsPage);
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
            }

            Assert.That(FindSceneObject(OverviewPage).activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator DetailsAndModalHonorRtlSafeAreaAndReducedMotion()
        {
            yield return LoadBootstrap();
            var overview = FindSceneObject(OverviewPage);
            FindDescendant(overview, "Arabic Locale").GetComponent<Button>().onClick.Invoke();
            yield return null;
            yield return OpenDetails();
            var details = FindSceneObject(DetailsPage);
            Canvas.ForceUpdateCanvases();

            var detailsTitle = FindDescendant(details, "Title").GetComponent<RTLTextMeshPro>();
            Assert.That(detailsTitle.isRightToLeftText, Is.True);
            Assert.That(detailsTitle.ForceFix, Is.True);
            Assert.That(detailsTitle.font, Is.Not.Null);
            Assert.That(detailsTitle.font.name, Does.Contain("NotoSansArabic"));
            Assert.That(FindDescendant(details, "Safe Area").GetComponent<SafeAreaLayout>(), Is.Not.Null);
            Assert.That(
                details.GetComponentsInChildren<Button>(true).All(button => button.colors.fadeDuration == 0f),
                Is.True);

            FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);
            var modal = FindSceneObject(ConfirmationModal);
            Canvas.ForceUpdateCanvases();
            var prompt = FindDescendant(modal, "Prompt").GetComponent<RTLTextMeshPro>();
            Assert.That(prompt.isRightToLeftText, Is.True);
            Assert.That(prompt.ForceFix, Is.True);
            Assert.That(prompt.font.name, Is.EqualTo(detailsTitle.font.name));
            Assert.That(prompt.text, Is.Not.Empty);
            Assert.That(FindDescendant(modal, "Safe Area").GetComponent<SafeAreaLayout>(), Is.Not.Null);
            Assert.That(
                modal.GetComponentsInChildren<Button>(true).All(button => button.colors.fadeDuration == 0f),
                Is.True);
        }

        [UnityTest]
        public IEnumerator NavigationChurnReleasesViewsBindingsAndManagedMemory()
        {
            const int NavigationChurn = 32;
            yield return LoadBootstrap();
            yield return OpenDetails();
            yield return CloseDetails();
            yield return null;
            GC.Collect();
            var memoryBeforeChurn = Profiler.GetMonoUsedSizeLong();
            var collectionsBeforeChurn = GC.CollectionCount(0);

            for (var visit = 0; visit < NavigationChurn; visit++)
            {
                yield return OpenDetails();
                var details = FindSceneObject(DetailsPage);
                FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
                yield return WaitForNavigation();
                yield return WaitForActive(ConfirmationModal);
                FindDescendant(FindSceneObject(ConfirmationModal), "Cancel").GetComponent<Button>().onClick.Invoke();
                yield return WaitForNavigation();
                yield return WaitForAbsent(ConfirmationModal);
                yield return CloseDetails();
            }

            yield return UnityEngine.Resources.UnloadUnusedAssets();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var retainedMemory = Profiler.GetMonoUsedSizeLong() - memoryBeforeChurn;

            Assert.That(FindSceneObjects(OverviewPage), Has.Length.EqualTo(1));
            Assert.That(FindSceneObjects(DetailsPage), Is.Empty);
            Assert.That(FindSceneObjects(ConfirmationModal), Is.Empty);
            Assert.That(GC.CollectionCount(0), Is.GreaterThan(collectionsBeforeChurn));
            Assert.That(retainedMemory, Is.LessThan(12L * 1024L * 1024L));
        }

        [UnityTest]
        public IEnumerator SceneSwitchReleasesNavigationViewsAndInputHost()
        {
            yield return LoadBootstrap();
            yield return OpenDetails();
            var details = FindSceneObject(DetailsPage);
            FindDescendant(details, "Open Strike Confirmation").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(ConfirmationModal);
            var bootstrap = SceneManager.GetActiveScene();

            var destination = SceneManager.CreateScene("Navigation Release Destination");
            Assert.That(SceneManager.SetActiveScene(destination), Is.True);
            var unloading = SceneManager.UnloadSceneAsync(bootstrap);
            Assert.That(unloading, Is.Not.Null);
            yield return unloading;
            yield return null;

            Assert.That(FindSceneObjects(OverviewPage), Is.Empty);
            Assert.That(FindSceneObjects(DetailsPage), Is.Empty);
            Assert.That(FindSceneObjects(ConfirmationModal), Is.Empty);
            Assert.That(FindSceneObjects<EventSystem>().Where(system => system.name == InputEventSystem), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ReplacingBackendPreservesProductNavigationAndRuleState()
        {
            yield return LoadBootstrap();
            var rootScope = FindSingle<RootLifetimeScope>();
            var ugui = rootScope.Container.Resolve<IUIScreenBackend>();
            var viewModel = rootScope.Container.Resolve<ReferenceCombatOverviewPageViewModel>();
            var application = rootScope.Container.Resolve<ReferenceCombatApplication>();
            var target = new EntityId(20);
            var snapshot = viewModel.Snapshot.Current;
            var health = application.Host.State.Combatants[target].Health;
            var catalog = new UIScreenCatalog(new[]
            {
                new UIScreenDefinition(
                    ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                    RequiredCapabilities())
            });
            var created = UIRouter.Create(catalog, ugui);
            Assert.That(created.IsSuccess, Is.True);
            using var router = created.Value;
            var opening = router.PushAsync(
                new UIScreenRequest(
                    ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                    viewModel),
                UIRoutePresencePolicy.Reject);
            yield return Await(opening);
            Assert.That(opening.Result.IsSuccess, Is.True);
            Assert.That(FindSceneObjects(OverviewPage), Has.Length.EqualTo(2));

            var replacement = new RecordingNavigationBackend();
            var replacing = router.ReplaceBackendAsync(replacement);
            yield return Await(replacing);
            yield return null;

            Assert.That(replacing.Result.IsSuccess, Is.True);
            Assert.That(FindSceneObjects(OverviewPage), Has.Length.EqualTo(1));
            Assert.That(viewModel.Snapshot.Current, Is.SameAs(snapshot));
            Assert.That(application.Host.State.Combatants[target].Health, Is.EqualTo(health));
            var replacementOpen = router.PushAsync(
                new UIScreenRequest(
                    ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                    viewModel),
                UIRoutePresencePolicy.Reject);
            yield return Await(replacementOpen);

            Assert.That(replacementOpen.Result.IsSuccess, Is.True);
            Assert.That(replacement.OpenCount, Is.EqualTo(1));
            Assert.That(router.Backend.Name, Is.EqualTo("test.navigation"));
        }

        private static IEnumerator LoadBootstrap()
        {
            ReferenceCombatPlayModeSaveIsolation.Clear();
            var loading = SceneManager.LoadSceneAsync(BootstrapScene, LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return loading;
            yield return WaitForActive(OverviewPage);
        }

        private static IEnumerator OpenDetails()
        {
            var overview = FindSceneObject(OverviewPage);
            OpenDetailsTrigger(overview).onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForActive(DetailsPage);
        }

        private static IEnumerator CloseDetails()
        {
            FindDescendant(FindSceneObject(DetailsPage), "Back").GetComponent<Button>().onClick.Invoke();
            yield return WaitForNavigation();
            yield return WaitForAbsent(DetailsPage);
        }

        private static IEnumerator WaitForNavigation()
        {
            var flow = FindSingle<RootLifetimeScope>().Container.Resolve<ReferenceCombatFlowCoordinator>();
            var navigation = flow.PendingNavigation;
            while (!navigation.IsCompleted)
            {
                yield return null;
            }

            if (navigation.IsFaulted)
            {
                throw navigation.Exception!;
            }

            Assert.That(flow.LastNavigationError, Is.Null);
            yield return null;
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }

            if (task.IsFaulted)
            {
                throw task.Exception!;
            }
        }

        private static UIBackendCapability[] RequiredCapabilities()
        {
            return new[]
            {
                UIBackendCapabilities.DataBinding,
                UIBackendCapabilities.TextRendering,
                UIBackendCapabilities.FocusNavigation,
                UIBackendCapabilities.PointerInput,
                UIBackendCapabilities.GamepadInput,
                UIBackendCapabilities.ReducedMotion,
                UIBackendCapabilities.BidirectionalLayout
            };
        }

        private static Button OpenDetailsTrigger(GameObject overview)
        {
            var target = overview.GetComponentsInChildren<Button>(true)
                .Single(button => button.name == "Combatant"
                    && button.interactable);
            target.onClick.Invoke();
            var details = FindDescendant(overview, "Open Combatant Details").GetComponent<Button>();
            Assert.That(details.interactable, Is.True);
            return details;
        }

        private static IEnumerator Press(Gamepad gamepad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(button));
            InputSystem.Update();
            yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            InputSystem.Update();
            yield return null;
        }

        private static IEnumerator WaitForActive(string name)
        {
            var deadline = Time.realtimeSinceStartup + 10f;
            while (!FindSceneObjects(name).Any(item => item.activeInHierarchy)
                   && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (FindSceneObjects(name).Any(item => item.activeInHierarchy))
            {
                yield break;
            }

            var root = FindSingle<RootLifetimeScope>();
            var detail = "Startup state: " + root.StartupState?.Status;
            foreach (var diagnostic in root.StartupState?.Diagnostics ?? Array.Empty<StartupDiagnostic>())
            {
                detail += "\n" + diagnostic.Code + ": " + diagnostic.Message;
            }

            foreach (var entry in root.BootstrapLogs?.Snapshot() ?? Array.Empty<LogEntry>())
            {
                detail += "\n[" + entry.Level + "] " + entry.EventId + " " + entry.MessageTemplate;
                foreach (var property in entry.Properties)
                {
                    detail += " " + property.Name + "=" + property.Value;
                }
            }

            Assert.Fail(name + "\n" + detail);
        }

        private static IEnumerator WaitForAbsent(string name)
        {
            var deadline = Time.frameCount + 120;
            while (FindSceneObjects(name).Length > 0 && Time.frameCount < deadline)
            {
                yield return null;
            }

            Assert.That(FindSceneObjects(name), Is.Empty, name);
        }

        private static void CaptureActiveCanvases(string path)
        {
            const int width = 1280;
            const int height = 720;
            var canvases = FindSceneObjects<Canvas>()
                .Where(canvas => canvas.isActiveAndEnabled)
                .ToArray();
            var previousModes = canvases.Select(canvas => canvas.renderMode).ToArray();
            var previousCameras = canvases.Select(canvas => canvas.worldCamera).ToArray();
            var previousTarget = RenderTexture.active;
            var cameraObject = new GameObject("Acceptance Capture Camera");
            var camera = cameraObject.AddComponent<Camera>();
            var renderTarget = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            try
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(20, 25, 27, 255);
                camera.enabled = false;
                camera.targetTexture = renderTarget;
                for (var index = 0; index < canvases.Length; index++)
                {
                    canvases[index].renderMode = RenderMode.ScreenSpaceCamera;
                    canvases[index].worldCamera = camera;
                    canvases[index].planeDistance = 1f;
                }

                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = renderTarget;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, EncodePng(texture));
                UnityEngine.Object.Destroy(texture);
            }
            finally
            {
                for (var index = 0; index < canvases.Length; index++)
                {
                    canvases[index].worldCamera = previousCameras[index];
                    canvases[index].renderMode = previousModes[index];
                }

                RenderTexture.active = previousTarget;
                camera.targetTexture = null;
                UnityEngine.Object.Destroy(renderTarget);
                UnityEngine.Object.Destroy(cameraObject);
            }
        }

        private static byte[] EncodePng(Texture2D texture)
        {
            var imageConversion = Type.GetType(
                "UnityEngine.ImageConversion, UnityEngine.ImageConversionModule",
                throwOnError: true);
            var encode = imageConversion!.GetMethod("EncodeToPNG", new[] { typeof(Texture2D) });
            Assert.That(encode, Is.Not.Null);
            return (byte[])encode!.Invoke(null, new object[] { texture });
        }

        private static GameObject FindSceneObject(string name)
        {
            return FindSceneObjects(name).Single();
        }

        private static GameObject[] FindSceneObjects(string name)
        {
            return UnityEngine.Resources.FindObjectsOfTypeAll<GameObject>()
                .Where(item => item.scene.IsValid() && item.name == name)
                .ToArray();
        }

        private static GameObject FindDescendant(GameObject root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true)
                .Single(item => item.name == name)
                .gameObject;
        }

        private static T FindSingle<T>() where T : UnityEngine.Object
        {
            return FindSceneObjects<T>().Single();
        }

        private static T[] FindSceneObjects<T>() where T : UnityEngine.Object
        {
            return UnityEngine.Resources.FindObjectsOfTypeAll<T>()
                .Where(item => !(item is Component component) || component.gameObject.scene.IsValid())
                .ToArray();
        }

        private sealed class RecordingNavigationBackend : IUIScreenBackend
        {
            public UIBackendDescriptor Descriptor { get; } = new UIBackendDescriptor(
                "test.navigation",
                RequiredCapabilities());

            public int OpenCount { get; private set; }

            public Task<Result<IUIScreenLease>> OpenAsync(
                UIScreenRequest request,
                UIScreenScope scope,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                OpenCount++;
                return Task.FromResult(Result<IUIScreenLease>.Success(
                    new RecordingNavigationLease(request.Screen)));
            }
        }

        private sealed class RecordingNavigationLease : IUIScreenNavigationLease
        {
            public RecordingNavigationLease(UIScreenKey screen)
            {
                Screen = screen;
            }

            public UIScreenKey Screen { get; }

            public Task<Result> EnterAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(Result.Success());
            }

            public Task<Result> ExitAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(Result.Success());
            }

            public void SetInputBlocked(bool isBlocked)
            {
            }

            public void RememberFocus()
            {
            }

            public void RestoreFocus()
            {
            }

            public void Dispose()
            {
            }
        }
    }
}
