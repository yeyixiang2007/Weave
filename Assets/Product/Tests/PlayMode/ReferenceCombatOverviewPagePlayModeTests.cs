#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using RTLTMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using NUnit.Framework;
using VContainer;
using Weave.Product.Composition;
using Weave.ReferenceCombat.UI;
using Weave.Kernel;
using Weave.Localization;
using Weave.UI;
using Weave.Unity.Bootstrap;
using Weave.Unity.UI;

namespace Weave.Product.Tests
{
    public sealed class ReferenceCombatOverviewPagePlayModeTests
    {
        private const string BootstrapScene = "Assets/Product/Scenes/Bootstrap.unity";
        private const string PageName = "Reference Combat UGUI Page";

        [UnityTearDown]
        public IEnumerator ReleaseProductRuntime()
        {
            foreach (var scope in FindSceneObjects<RootLifetimeScope>())
            {
                UnityEngine.Object.Destroy(scope.gameObject);
            }

            foreach (var page in FindSceneObjects(PageName))
            {
                UnityEngine.Object.Destroy(page);
            }

            foreach (var eventSystem in FindSceneObjects<EventSystem>())
            {
                if (eventSystem.name == "UGUI Input Event System"
                    || eventSystem.name == "UGUI Event System")
                {
                    UnityEngine.Object.Destroy(eventSystem.gameObject);
                }
            }

            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator RealPageSupportsLongRtlTextGamepadFocusAndReducedMotion()
        {
            yield return LoadBootstrap();
            var page = FindSceneObject(PageName);
            yield return null;
            Canvas.ForceUpdateCanvases();

            var english = FindDescendant(page, "English Locale").GetComponent<Button>();
            var arabic = FindDescendant(page, "Arabic Locale").GetComponent<Button>();
            Assert.That(EventSystem.current, Is.Not.Null);
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(english.gameObject));
            Assert.That(english.navigation.mode, Is.Not.EqualTo(Navigation.Mode.None));

            var gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                InputSystem.QueueStateEvent(
                    gamepad,
                    new GamepadState().WithButton(GamepadButton.DpadRight));
                InputSystem.Update();
                yield return null;
                InputSystem.QueueStateEvent(gamepad, new GamepadState());
                InputSystem.Update();
                yield return null;
                Assert.That(EventSystem.current.currentSelectedGameObject, Is.EqualTo(arabic.gameObject));
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
            }

            arabic.onClick.Invoke();
            yield return null;
            Canvas.ForceUpdateCanvases();

            var title = FindDescendant(page, "Title").GetComponent<TMP_Text>();
            var summary = FindDescendant(page, "Summary").GetComponent<TMP_Text>();
            var localeChoices = FindDescendant(page, "Locale Choices").GetComponent<RectTransform>();
            Assert.That(title.isRightToLeftText, Is.True);
            Assert.That(summary.isRightToLeftText, Is.True);
            Assert.That(title, Is.TypeOf<RTLTextMeshPro>());
            Assert.That(((RTLTextMeshPro)title).ForceFix, Is.True);
            Assert.That(title.font, Is.Not.Null);
            Assert.That(
                title.font.TryAddCharacters(
                    ((RTLTextMeshPro)title).OriginalText,
                    out var missingCharacters),
                Is.True,
                missingCharacters);
            Assert.That(summary.font, Is.SameAs(title.font));
            Assert.That(summary.text.Length, Is.GreaterThan(100));
            Assert.That(summary.textInfo.lineCount, Is.GreaterThan(1));
            Assert.That(summary.rectTransform.rect.height, Is.GreaterThanOrEqualTo(summary.preferredHeight - 1f));
            AssertNoVerticalOverlap(summary.rectTransform, localeChoices);
            Assert.That(
                page.GetComponentsInChildren<Button>(true).All(button => button.colors.fadeDuration == 0f),
                Is.True);
            Assert.That(
                FindDescendant(page, "Motion Policy").GetComponent<TMP_Text>().text,
                Is.Not.Empty);

            UnityEngine.Object.Destroy(FindSingle<RootLifetimeScope>().gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ReplacingLocalizationAdapterRerendersOpenPageDirectionFontAndText()
        {
            yield return LoadBootstrap();
            var rootScope = FindSingle<RootLifetimeScope>();
            var localization = rootScope.Container.Resolve<LocalizationSession>();
            var page = FindSceneObject(PageName);
            var title = FindDescendant(page, "Title").GetComponent<RTLTextMeshPro>();
            var content = FindDescendant(page, "Overview Content").GetComponent<RectTransform>();
            var replacementTitle = "\u0648\u0627\u062c\u0647\u0629 \u0642\u062a\u0627\u0644 \u0628\u062f\u064a\u0644\u0629";
            var arabic = new LocaleId("ar-replacement");
            var profile = new LocaleTextProfile(
                arabic,
                WritingDirection.RightToLeft,
                new[]
                {
                    new FontResourceId("Fonts/NotoSansArabic"),
                    new FontResourceId("Fonts/NotoSans")
                },
                wrapping: TextWrappingPreference.Word,
                expectedExpansion: 1.55f,
                requiresContextualShaping: true);
            localization.ReplaceAdapter(new DictionaryLocalizationAdapter(
                arabic,
                new[] { profile },
                new[]
                {
                    new LocalizationEntry(
                        arabic,
                        new LocalizationKey("reference-combat.overview.title"),
                        replacementTitle)
                }));

            yield return null;
            Canvas.ForceUpdateCanvases();

            Assert.That(title.OriginalText, Is.EqualTo(replacementTitle));
            Assert.That(title.isRightToLeftText, Is.True);
            Assert.That(title.ForceFix, Is.True);
            Assert.That(title.font, Is.Not.Null);
            Assert.That(title.font.name, Does.Contain("NotoSansArabic"));
            Assert.That(content.anchorMin.x, Is.EqualTo(0.32f).Within(0.001f));
            Assert.That(content.anchorMax.x, Is.EqualTo(0.94f).Within(0.001f));

            UnityEngine.Object.Destroy(rootScope.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BackendCreatesPersistentInputHostBeforeFactoryOpen()
        {
            var factory = new RecordingScreenFactory();
            using var backend = new UGUIScreenBackend(new[] { factory });
            using var scope = new UIScreenScope();
            var opening = backend.OpenAsync(
                new UIScreenRequest(factory.Screen, new object()),
                scope,
                default);
            yield return Await(opening);

            Assert.That(opening.Result.IsSuccess, Is.True);
            Assert.That(factory.ObservedEventSystem, Is.Not.Null);
            Assert.That(EventSystem.current, Is.SameAs(factory.ObservedEventSystem));
            opening.Result.Value.Dispose();
            yield return null;
            Assert.That(EventSystem.current, Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator RepeatedPageVisitsReleaseUnityObjectsAndBoundResources()
        {
            const int NavigationChurn = 128;
            yield return LoadBootstrap();
            var rootScope = FindSingle<RootLifetimeScope>();
            var factory = rootScope.Container.Resolve<IUGUIScreenFactory>();
            var viewModel = rootScope.Container.Resolve<ReferenceCombatOverviewPageViewModel>();
            var request = new UIScreenRequest(
                ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                viewModel);

            using (var warmScope = new UIScreenScope())
            {
                var warm = factory.Open(request, warmScope);
                Assert.That(warm.IsSuccess, Is.True);
                warm.Value.Dispose();
            }
            yield return null;
            GC.Collect();
            var memoryBeforeChurn = Profiler.GetMonoUsedSizeLong();
            var collectionsBeforeChurn = GC.CollectionCount(0);

            for (var visit = 0; visit < NavigationChurn; visit++)
            {
                using var screenScope = new UIScreenScope();
                var opened = factory.Open(request, screenScope);
                Assert.That(opened.IsSuccess, Is.True);
                opened.Value.Dispose();
                if ((visit & 15) == 0)
                {
                    yield return null;
                }
            }

            yield return null;
            yield return UnityEngine.Resources.UnloadUnusedAssets();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var retainedMemory = Profiler.GetMonoUsedSizeLong() - memoryBeforeChurn;

            Assert.That(FindSceneObjects(PageName), Has.Length.EqualTo(1));
            Assert.That(GC.CollectionCount(0), Is.GreaterThan(collectionsBeforeChurn));
            Assert.That(retainedMemory, Is.LessThan(8L * 1024L * 1024L));

            UnityEngine.Object.Destroy(rootScope.gameObject);
            yield return null;
            Assert.That(FindSceneObjects(PageName), Is.Empty);
        }

        [UnityTest]
        public IEnumerator SceneSwitchReleasesPageAndEventSystem()
        {
            yield return LoadBootstrap();
            var bootstrap = SceneManager.GetActiveScene();
            Assert.That(FindSceneObject(PageName), Is.Not.Null);

            var destination = SceneManager.CreateScene("UI Release Destination");
            Assert.That(SceneManager.SetActiveScene(destination), Is.True);
            var unloading = SceneManager.UnloadSceneAsync(bootstrap);
            Assert.That(unloading, Is.Not.Null);
            yield return unloading;
            yield return null;

            Assert.That(FindSceneObjects(PageName), Is.Empty);
            Assert.That(EventSystem.current, Is.Null);
        }

        [UnityTest]
        public IEnumerator RouterReplacementPreservesBackendEventSystemAndFocus()
        {
            yield return LoadBootstrap();
            var rootScope = FindSingle<RootLifetimeScope>();
            var backend = rootScope.Container.Resolve<IUIScreenBackend>();
            var viewModel = rootScope.Container.Resolve<ReferenceCombatOverviewPageViewModel>();
            var catalog = new UIScreenCatalog(new[]
            {
                new UIScreenDefinition(
                    ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                    new[]
                    {
                        UIBackendCapabilities.DataBinding,
                        UIBackendCapabilities.TextRendering,
                        UIBackendCapabilities.FocusNavigation,
                        UIBackendCapabilities.GamepadInput
                    })
            });
            var created = UIRouter.Create(catalog, backend);
            Assert.That(created.IsSuccess, Is.True);
            using var router = created.Value;
            var request = new UIScreenRequest(
                ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                viewModel);

            var opening = router.OpenAsync(request);
            yield return Await(opening);
            Assert.That(opening.Result.IsSuccess, Is.True);
            var eventSystem = EventSystem.current;
            Assert.That(eventSystem, Is.Not.Null);

            var replacement = router.OpenAsync(request);
            yield return Await(replacement);
            yield return null;

            Assert.That(replacement.Result.IsSuccess, Is.True);
            Assert.That(EventSystem.current, Is.SameAs(eventSystem));
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.Not.Null);
            Assert.That(EventSystem.current.currentSelectedGameObject.activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator DesktopLandscapeGoldenScreenshotMatchesRenderedPage()
        {
            yield return LoadBootstrap();
            Screen.SetResolution(1280, 720, false);
            yield return null;
            var page = FindSceneObject(PageName);
            FindDescendant(page, "Arabic Locale").GetComponent<Button>().onClick.Invoke();
            yield return null;

            var actualPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "Build",
                "desktop-landscape-reference-combat-actual.png"));
            var baselinePath = Path.Combine(
                Application.dataPath,
                "Product",
                "Tests",
                "Fixtures",
                "desktop-landscape-reference-combat.png");
            if (File.Exists(actualPath))
            {
                File.Delete(actualPath);
            }

            var actual = CaptureRenderedPage(page, actualPath, 1280, 720);
            Assert.That(File.Exists(actualPath), Is.True);
            Assert.That(File.Exists(baselinePath), Is.True, "Representative device baseline is missing.");
            var baseline = LoadTexture(baselinePath);
            Assert.That(actual.width, Is.EqualTo(1280));
            Assert.That(actual.height, Is.EqualTo(720));
            Assert.That(actual.width, Is.EqualTo(baseline.width));
            Assert.That(actual.height, Is.EqualTo(baseline.height));
            Assert.That(CountDistinctSampledColors(actual), Is.GreaterThan(4));
            AssertVisualSimilarity(actual, baseline);
            UnityEngine.Object.Destroy(actual);
            UnityEngine.Object.Destroy(baseline);
            UnityEngine.Object.Destroy(FindSingle<RootLifetimeScope>().gameObject);
            yield return null;
        }

        private static IEnumerator LoadBootstrap()
        {
            ReferenceCombatPlayModeSaveIsolation.Clear();
            var loading = SceneManager.LoadSceneAsync(BootstrapScene, LoadSceneMode.Single);
            Assert.That(loading, Is.Not.Null);
            yield return loading;
            var deadline = Time.frameCount + 120;
            while (Time.frameCount < deadline)
            {
                var scopes = FindSceneObjects<RootLifetimeScope>();
                if (scopes.Length == 1
                    && scopes[0].StartupState?.Status == BootstrapStartupStatus.Running
                    && FindSceneObjects(PageName).Any(page => page.activeInHierarchy))
                {
                    break;
                }

                yield return null;
            }

            Assert.That(FindSingle<RootLifetimeScope>().StartupState!.Status,
                Is.EqualTo(BootstrapStartupStatus.Running));
            Assert.That(FindSceneObjects(PageName).Count(page => page.activeInHierarchy), Is.EqualTo(1));
        }

        private static IEnumerator Await(System.Threading.Tasks.Task task)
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

        private static void AssertNoVerticalOverlap(RectTransform upper, RectTransform lower)
        {
            var upperCorners = new Vector3[4];
            var lowerCorners = new Vector3[4];
            upper.GetWorldCorners(upperCorners);
            lower.GetWorldCorners(lowerCorners);
            Assert.That(upperCorners[0].y, Is.GreaterThanOrEqualTo(lowerCorners[1].y - 1f));
        }

        private static int CountDistinctSampledColors(Texture2D texture)
        {
            var colors = new HashSet<Color32>();
            var horizontalStride = Math.Max(1, texture.width / 64);
            var verticalStride = Math.Max(1, texture.height / 36);
            for (var y = 0; y < texture.height; y += verticalStride)
            {
                for (var x = 0; x < texture.width; x += horizontalStride)
                {
                    colors.Add(texture.GetPixel(x, y));
                }
            }

            return colors.Count;
        }

        private static Texture2D LoadTexture(string path)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var imageConversion = Type.GetType(
                "UnityEngine.ImageConversion, UnityEngine.ImageConversionModule",
                throwOnError: true);
            var loadImage = imageConversion!.GetMethod(
                "LoadImage",
                new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
            Assert.That(loadImage, Is.Not.Null);
            Assert.That(
                loadImage!.Invoke(null, new object[] { texture, File.ReadAllBytes(path), false }),
                Is.True);
            return texture;
        }

        private static Texture2D CaptureRenderedPage(
            GameObject page,
            string path,
            int width,
            int height)
        {
            var cameraObject = new GameObject("UI Golden Camera");
            var camera = cameraObject.AddComponent<Camera>();
            var renderTarget = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var canvas = page.GetComponent<Canvas>();
            var previousMode = canvas.renderMode;
            var previousCamera = canvas.worldCamera;
            var previousTarget = RenderTexture.active;
            try
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.enabled = false;
                camera.targetTexture = renderTarget;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                camera.Render();

                RenderTexture.active = renderTarget;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, EncodePng(texture));
                return texture;
            }
            finally
            {
                RenderTexture.active = previousTarget;
                canvas.worldCamera = previousCamera;
                canvas.renderMode = previousMode;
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
            var encode = imageConversion!.GetMethod(
                "EncodeToPNG",
                new[] { typeof(Texture2D) });
            Assert.That(encode, Is.Not.Null);
            return (byte[])encode!.Invoke(null, new object[] { texture });
        }

        private static void AssertVisualSimilarity(Texture2D actual, Texture2D baseline)
        {
            const int ChannelTolerance = 12;
            const double AllowedChangedPixelRatio = 0.015;
            const double AllowedMeanChannelDelta = 1.5;
            var actualPixels = actual.GetPixels32();
            var baselinePixels = baseline.GetPixels32();
            long totalDelta = 0;
            var changedPixels = 0;
            for (var pixel = 0; pixel < actualPixels.Length; pixel++)
            {
                var channelDelta = Math.Abs(actualPixels[pixel].r - baselinePixels[pixel].r)
                    + Math.Abs(actualPixels[pixel].g - baselinePixels[pixel].g)
                    + Math.Abs(actualPixels[pixel].b - baselinePixels[pixel].b)
                    + Math.Abs(actualPixels[pixel].a - baselinePixels[pixel].a);
                totalDelta += channelDelta;
                if (channelDelta > ChannelTolerance)
                {
                    changedPixels++;
                }
            }

            var changedRatio = (double)changedPixels / actualPixels.Length;
            var meanChannelDelta = (double)totalDelta / (actualPixels.Length * 4L);
            Assert.That(changedRatio, Is.LessThanOrEqualTo(AllowedChangedPixelRatio));
            Assert.That(meanChannelDelta, Is.LessThanOrEqualTo(AllowedMeanChannelDelta));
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
            var match = root.GetComponentsInChildren<Transform>(true)
                .Single(item => item.name == name);
            return match.gameObject;
        }

        private static T FindSingle<T>() where T : UnityEngine.Object
        {
            return UnityEngine.Resources.FindObjectsOfTypeAll<T>()
                .Where(item => !(item is Component component) || component.gameObject.scene.IsValid())
                .Single();
        }

        private static T[] FindSceneObjects<T>() where T : UnityEngine.Object
        {
            return UnityEngine.Resources.FindObjectsOfTypeAll<T>()
                .Where(item => !(item is Component component) || component.gameObject.scene.IsValid())
                .ToArray();
        }

        private sealed class RecordingScreenFactory : IUGUIScreenFactory
        {
            public UIScreenKey Screen { get; } = new UIScreenKey("backend.input-host-probe");
            public EventSystem? ObservedEventSystem { get; private set; }

            public Result<IUIScreenLease> Open(UIScreenRequest request, UIScreenScope scope)
            {
                ObservedEventSystem = EventSystem.current;
                var root = new GameObject("Backend Input Host Probe");
                return Result<IUIScreenLease>.Success(new UGUIScreenLease(Screen, root));
            }
        }
    }
}
