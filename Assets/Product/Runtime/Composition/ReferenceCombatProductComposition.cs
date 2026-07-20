#nullable enable

using System;
using VContainer;
using VContainer.Unity;
using Weave.Modules;
using Weave.ReferenceCombat;
using Weave.Simulation;
using Weave.Unity.Adapter;
using Weave.Unity.Bootstrap;
using Weave.Unity.Input;
using Weave.Unity.SceneFlow;

namespace Weave.Product.Composition
{
    [UnityEngine.CreateAssetMenu(menuName = "Weave/Product Composition/Reference Combat", fileName = "ReferenceCombatComposition")]
    public sealed class ReferenceCombatProductComposition : ProductCompositionAsset
    {
        public override ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile) =>
            new ModuleProfile(runtimeProfile.ProfileName, Array.Empty<ModuleManifest>());

        public override void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile)
        {
            builder.RegisterInstance(CreateApplication());
            builder.Register<IMainThreadDispatcher, MainThreadDispatcher>(Lifetime.Singleton);
            builder.Register<ISceneLoadBackend, UnityAdditiveSceneBackend>(Lifetime.Singleton);
            builder.Register<SceneFlowCoordinator>(Lifetime.Singleton);
            builder.RegisterComponentInHierarchy<UnityUnscaledTimeDriver>();
            builder.RegisterComponentInHierarchy<InputSystemActionAdapter>();
            builder.RegisterComponentInHierarchy<ReferenceCombatCueView>();
            builder.RegisterEntryPoint<ReferenceCombatRuntimeCoordinator>(Lifetime.Singleton);
        }

        private static ReferenceCombatApplication CreateApplication()
        {
            var ruleSet = new ReferenceCombatRuleSet(
                ReferenceCombatEvidence.CreateContentRegistry(),
                ReferenceCombatEvidence.CombatId,
                16,
                8);
            var session = new SimulationSession(
                ReferenceCombatEvidence.Version,
                ReferenceCombatEvidence.Seed,
                TimeSpan.FromMilliseconds(100));
            return ReferenceCombatApplication.Create(ruleSet, session);
        }
    }
}
