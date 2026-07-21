#nullable enable

using System;
using System.Threading;
using VContainer;
using VContainer.Unity;
using Weave.Accessibility;
using Weave.Contracts;
using Weave.Localization;
using Weave.Modules;
using Weave.Platform.Persistence;
using Weave.Presentation;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.UI;
using Weave.Resources;
using Weave.Simulation;
using Weave.UI;
using Weave.Unity.Adapter;
using Weave.Unity.Accessibility;
using Weave.Unity.Bootstrap;
using Weave.Unity.Input;
using Weave.Unity.Presentation;
using Weave.Unity.Resources;
using Weave.Unity.SceneFlow;
using Weave.Unity.UI;

namespace Weave.Product.Composition
{
    [UnityEngine.CreateAssetMenu(menuName = "Weave/Product Composition/Reference Combat", fileName = "ReferenceCombatComposition")]
    public sealed class ReferenceCombatProductComposition : ProductCompositionAsset
    {
        public override ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile) =>
            new ModuleProfile(runtimeProfile.ProfileName, new[]
            {
                new ModuleManifest(
                    "reference-combat.runtime",
                    new SemanticVersion(1, 0, 0),
                    typeof(ReferenceCombatRuntimeModule),
                    AuthorityModel.Local,
                    DeterminismLevel.Deterministic,
                    new[]
                    {
                        "content.published",
                        "reference-combat.rules",
                        "ui.navigation"
                    })
            });

        public override void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile)
        {
            var application = CreateApplication();
            builder.RegisterInstance(application);
            var saveStore = new LocalFileSaveStore<ReferenceCombatSaveData>(
                System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "Weave", "ReferenceCombat"),
                "reference-combat.session",
                new ReferenceCombatSaveCodec(),
                new Sha256ContentIntegrityValidator(),
                new SaveMigrationRegistry());
            builder.RegisterInstance(new ReferenceCombatCheckpointSystem(
                application,
                new SaveCoordinator<ReferenceCombatSaveData>(
                    saveStore,
                    new ReferenceCombatSaveValidator(),
                    TimeSpan.FromMilliseconds(250))));
            builder.RegisterInstance(CreateLocalization());
            var settingsStore = new PlayerPrefsSettingsStore(
                "weave.reference-combat",
                "settings.reference-combat");
            var settings = new LayeredSettings(settingsStore);
            builder.RegisterInstance(settingsStore).As<ISettingsStore>();
            builder.RegisterInstance(settings);
            builder.RegisterInstance(new ReferenceCombatInputBindingService(settings));
            var accessibility = CreateAccessibility(settings);
            builder.RegisterInstance(accessibility);
            builder.RegisterInstance(accessibility.Current);
            builder.Register<IMainThreadDispatcher, MainThreadDispatcher>(Lifetime.Singleton);
            builder.Register<IAddressablesAdapter, UnityAddressablesAdapter>(Lifetime.Singleton);
            builder.Register<IAssetProvider>(resolver => new AddressablesAssetProvider(
                new AddressablesAssetCatalog(new[]
                {
                    new AddressablesAssetBinding(ReferenceCombatStrikeImpactContent.Audio, "presentation/strike-impact/audio"),
                    new AddressablesAssetBinding(ReferenceCombatStrikeImpactContent.Vfx, "presentation/strike-impact/vfx"),
                    new AddressablesAssetBinding(ReferenceCombatViewContent.Details, "ui/reference-combat/details"),
                    new AddressablesAssetBinding(ReferenceCombatViewContent.Confirmation, "ui/reference-combat/strike-confirmation")
                }),
                resolver.Resolve<IAddressablesAdapter>()), Lifetime.Singleton);
            builder.Register<ISceneLoadBackend, UnityAdditiveSceneBackend>(Lifetime.Singleton);
            builder.Register<ReferenceCombatOverviewCommandGateway>(Lifetime.Singleton);
            builder.Register<ReferenceCombatFlowCoordinator>(Lifetime.Singleton);
            builder.Register<ReferenceCombatOverviewPageViewModel>(resolver =>
                new ReferenceCombatOverviewPageViewModel(
                    new EntityId(10),
                    resolver.Resolve<ReferenceCombatOverviewCommandGateway>(),
                    resolver.Resolve<ReferenceCombatFlowCoordinator>()),
                Lifetime.Singleton);
            builder.Register<ReferenceCombatDetailsUGUIScreenFactory>(Lifetime.Singleton)
                .As<IUGUIScreenFactory, IUGUIViewBinder>();
            builder.Register<ReferenceCombatStrikeConfirmationUGUIScreenFactory>(Lifetime.Singleton)
                .As<IUGUIScreenFactory, IUGUIViewBinder>();
            builder.Register<IUGUIScreenFactory, ReferenceCombatOverviewUGUIScreenFactory>(Lifetime.Singleton);
            builder.Register<IUIScreenBackend, UGUIScreenBackend>(Lifetime.Singleton);
            builder.Register<IUIViewFactory>(resolver => new AddressablesUGUIViewFactory(
                resolver.Resolve<IAssetProvider>(),
                resolver.Resolve<IMainThreadDispatcher>(),
                resolver.Resolve<System.Collections.Generic.IEnumerable<IUGUIViewBinder>>()), Lifetime.Singleton);
            builder.Register<IUITransitionDriver>(resolver => new CanvasGroupTransitionDriver(
                () => resolver.Resolve<AccessibilityPolicy>().ReduceMotion), Lifetime.Singleton);
            builder.Register<SceneFlowCoordinator>(Lifetime.Singleton);
            builder.RegisterComponentInHierarchy<UnityUnscaledTimeDriver>();
            builder.RegisterComponentInHierarchy<InputSystemActionAdapter>();
            builder.RegisterComponentInHierarchy<ReferenceCombatCueView>();
            builder.Register<UnityAudioBackend>(resolver => new UnityAudioBackend(
                resolver.Resolve<IAssetProvider>(),
                resolver.Resolve<IMainThreadDispatcher>(),
                16), Lifetime.Singleton);
            builder.Register<UnityVfxBackend>(resolver => new UnityVfxBackend(
                resolver.Resolve<IAssetProvider>(),
                resolver.Resolve<IMainThreadDispatcher>(),
                resolver.Resolve<ReferenceCombatCueView>(),
                16), Lifetime.Singleton);
            builder.Register<IAudioService>(resolver => resolver.Resolve<UnityAudioBackend>(), Lifetime.Singleton);
            builder.Register<IVfxService>(resolver => resolver.Resolve<UnityVfxBackend>(), Lifetime.Singleton);
            builder.Register<ReferenceCombatPresentationPolicy>(Lifetime.Singleton);
            builder.Register<ReferenceCombatStrikeImpactCueSink>(Lifetime.Singleton);
            builder.Register<ReferenceCombatCueSink>(Lifetime.Singleton);
            builder.Register<ReferenceCombatRuntimeCoordinator>(Lifetime.Singleton)
                .As<IBootstrapRuntime>();
        }

        private static ReferenceCombatApplication CreateApplication()
        {
            var definitions = UnityEngine.Resources.Load<UnityEngine.TextAsset>(
                "ReferenceCombat/reference-combat-definitions");
            var manifest = UnityEngine.Resources.Load<UnityEngine.TextAsset>(
                "ReferenceCombat/reference-combat-manifest");
            if (definitions == null || manifest == null)
            {
                throw new InvalidOperationException("Reference combat published content is unavailable.");
            }

            var ruleSet = new ReferenceCombatRuleSet(
                ReferenceCombatEvidence.LoadPublishedContent(manifest.bytes, definitions.bytes),
                ReferenceCombatEvidence.CombatId,
                16,
                8);
            var session = new SimulationSession(
                ReferenceCombatEvidence.Version,
                ReferenceCombatEvidence.Seed,
                TimeSpan.FromMilliseconds(100));
            return ReferenceCombatApplication.Create(ruleSet, session);
        }

        private static LocalizationSession CreateLocalization()
        {
            var english = new LocaleId("en-US");
            var arabic = new LocaleId("ar");
            var profiles = new[]
            {
                new LocaleTextProfile(
                    english,
                    WritingDirection.LeftToRight,
                    new[] { new FontResourceId("Fonts/NotoSans") },
                    wrapping: TextWrappingPreference.Word,
                    expectedExpansion: 1.35f),
                new LocaleTextProfile(
                    arabic,
                    WritingDirection.RightToLeft,
                    new[]
                    {
                        new FontResourceId("Fonts/NotoSansArabic"),
                        new FontResourceId("Fonts/NotoSans")
                    },
                    new[] { english },
                    TextWrappingPreference.Word,
                    expectedExpansion: 1.55f,
                    requiresContextualShaping: true)
            };
            var entries = new[]
            {
                new LocalizationEntry(english, new LocalizationKey("reference-combat.overview.title"), "Reference Combat"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.overview.summary"), "Choose a target, review current health, and issue a strike. This deliberately expansive summary validates readable wrapping on compact displays and within protected screen areas."),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.combatant"), "Combatant {combatant}: {health} health"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.overview.details"), "View selected combatant"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.details.title"), "Combatant details"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.details.identity"), "Combatant {combatant}"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.details.health"), "Current health: {health}"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.details.available"), "Available for combat"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.details.unavailable"), "Combatant unavailable"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.details.strike"), "Review strike"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.confirmation.title"), "Confirm strike"),
                new LocalizationEntry(english, new LocalizationKey("reference-combat.confirmation.prompt"), "Strike combatant {target}? This action will be issued immediately after confirmation."),
                new LocalizationEntry(english, new LocalizationKey("navigation.back"), "Back"),
                new LocalizationEntry(english, new LocalizationKey("dialog.cancel"), "Cancel"),
                new LocalizationEntry(english, new LocalizationKey("dialog.confirm"), "Confirm"),
                new LocalizationEntry(english, new LocalizationKey("locale.english"), "English"),
                new LocalizationEntry(english, new LocalizationKey("locale.arabic"), "Arabic"),
                new LocalizationEntry(english, new LocalizationKey("accessibility.motion.reduced"), "Reduced motion"),
                new LocalizationEntry(english, new LocalizationKey("accessibility.motion.standard"), "Standard motion"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.overview.title"), "\u0642\u062a\u0627\u0644 \u0645\u0631\u062c\u0639\u064a"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.overview.summary"), "\u0627\u062e\u062a\u0631 \u0647\u062f\u0641\u0627 \u0648\u0631\u0627\u062c\u0639 \u0627\u0644\u0635\u062d\u0629 \u0627\u0644\u062d\u0627\u0644\u064a\u0629 \u062b\u0645 \u0623\u0635\u062f\u0631 \u0623\u0645\u0631 \u0627\u0644\u0647\u062c\u0648\u0645. \u064a\u062a\u062d\u0642\u0642 \u0647\u0630\u0627 \u0627\u0644\u0646\u0635 \u0627\u0644\u0637\u0648\u064a\u0644 \u0645\u0646 \u0648\u0636\u0648\u062d \u0627\u0644\u0627\u0644\u062a\u0641\u0627\u0641 \u0641\u064a \u0627\u0644\u0634\u0627\u0634\u0627\u062a \u0627\u0644\u0645\u062f\u0645\u062c\u0629."),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.combatant"), "\u0627\u0644\u0645\u0642\u0627\u062a\u0644 {combatant}: \u0627\u0644\u0635\u062d\u0629 {health}"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.overview.details"), "\u0627\u0639\u0631\u0636 \u0627\u0644\u0645\u0642\u0627\u062a\u0644 \u0627\u0644\u0645\u062d\u062f\u062f"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.details.title"), "\u062a\u0641\u0627\u0635\u064a\u0644 \u0627\u0644\u0645\u0642\u0627\u062a\u0644"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.details.identity"), "\u0627\u0644\u0645\u0642\u0627\u062a\u0644 {combatant}"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.details.health"), "\u0627\u0644\u0635\u062d\u0629 \u0627\u0644\u062d\u0627\u0644\u064a\u0629: {health}"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.details.available"), "\u0645\u062a\u0627\u062d \u0644\u0644\u0642\u062a\u0627\u0644"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.details.unavailable"), "\u0627\u0644\u0645\u0642\u0627\u062a\u0644 \u063a\u064a\u0631 \u0645\u062a\u0627\u062d"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.details.strike"), "\u0631\u0627\u062c\u0639 \u0627\u0644\u0647\u062c\u0648\u0645"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.confirmation.title"), "\u062a\u0623\u0643\u064a\u062f \u0627\u0644\u0647\u062c\u0648\u0645"),
                new LocalizationEntry(arabic, new LocalizationKey("reference-combat.confirmation.prompt"), "\u0647\u0644 \u062a\u0631\u064a\u062f \u0645\u0647\u0627\u062c\u0645\u0629 \u0627\u0644\u0645\u0642\u0627\u062a\u0644 {target}\u061f \u0633\u064a\u0635\u062f\u0631 \u0627\u0644\u0623\u0645\u0631 \u0641\u0648\u0631\u0627 \u0628\u0639\u062f \u0627\u0644\u062a\u0623\u0643\u064a\u062f."),
                new LocalizationEntry(arabic, new LocalizationKey("navigation.back"), "\u0631\u062c\u0648\u0639"),
                new LocalizationEntry(arabic, new LocalizationKey("dialog.cancel"), "\u0625\u0644\u063a\u0627\u0621"),
                new LocalizationEntry(arabic, new LocalizationKey("dialog.confirm"), "\u062a\u0623\u0643\u064a\u062f"),
                new LocalizationEntry(arabic, new LocalizationKey("locale.english"), "English"),
                new LocalizationEntry(arabic, new LocalizationKey("locale.arabic"), "\u0627\u0644\u0639\u0631\u0628\u064a\u0629"),
                new LocalizationEntry(arabic, new LocalizationKey("accessibility.motion.reduced"), "\u062d\u0631\u0643\u0629 \u0645\u062e\u0641\u0636\u0629"),
                new LocalizationEntry(arabic, new LocalizationKey("accessibility.motion.standard"), "\u062d\u0631\u0643\u0629 \u0642\u064a\u0627\u0633\u064a\u0629")
            };
            return new LocalizationSession(
                new DictionaryLocalizationAdapter(english, profiles, entries),
                english);
        }

        private static AccessibilityPolicyCoordinator CreateAccessibility(LayeredSettings settings)
        {
            var defaults = new AccessibilityDefaults(
                reduceMotion: true,
                subtitlesEnabled: true,
                subtitleSpeakerLabels: true,
                ColorVisionMode.Standard,
                VibrationPreference.Reduced);
            var coordinator = new AccessibilityPolicyCoordinator(
                new MigratingAccessibilityPreferenceStore(
                    new SettingsAccessibilityPreferenceStore(settings),
                    new DurableAccessibilityPreferenceStore(
                        new PlayerPrefsPreferenceStore("weave.reference-combat"))),
                new FixedAccessibilityDefaults(defaults),
                new SynchronizationContextAccessibilityEventDispatcher(
                    SynchronizationContext.Current
                    ?? throw new InvalidOperationException("Unity synchronization context is unavailable.")));
            coordinator.RestoreAsync().GetAwaiter().GetResult();
            return coordinator;
        }

        private sealed class FixedAccessibilityDefaults : IRemoteAccessibilityDefaults
        {
            private readonly AccessibilityDefaults _defaults;

            public FixedAccessibilityDefaults(AccessibilityDefaults defaults)
            {
                _defaults = defaults ?? throw new ArgumentNullException(nameof(defaults));
            }

            public event Action? Changed
            {
                add { }
                remove { }
            }

            public AccessibilityDefaults Read() => _defaults;
        }
    }
}
