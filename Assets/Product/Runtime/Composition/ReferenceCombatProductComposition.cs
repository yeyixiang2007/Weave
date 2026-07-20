#nullable enable

using System;
using VContainer;
using Weave.Modules;
using Weave.ReferenceCombat;
using Weave.Simulation;
using Weave.Unity.Bootstrap;

namespace Weave.Product.Composition
{
    [UnityEngine.CreateAssetMenu(menuName = "Weave/Product Composition/Reference Combat", fileName = "ReferenceCombatComposition")]
    public sealed class ReferenceCombatProductComposition : ProductCompositionAsset
    {
        public override ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile) =>
            new ModuleProfile(runtimeProfile.ProfileName, Array.Empty<ModuleManifest>());

        public override void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile)
        {
            builder.Register<ReferenceCombatApplication>(_ => CreateApplication(), Lifetime.Singleton);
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
