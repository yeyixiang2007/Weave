#nullable enable

using System;
using UnityEngine;
using VContainer;
using Weave.Modules;

namespace Weave.Unity.Bootstrap
{
    /// <summary>A runnable composition with no product-specific modules or gameplay services.</summary>
    [CreateAssetMenu(menuName = "Weave/Minimal Product Composition", fileName = "MinimalProductComposition")]
    public sealed class MinimalProductCompositionAsset : ProductCompositionAsset
    {
        public override ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile)
        {
            if (runtimeProfile == null) throw new ArgumentNullException(nameof(runtimeProfile));
            return new ModuleProfile(runtimeProfile.ProfileName, Array.Empty<ModuleManifest>());
        }

        public override void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile)
        {
            if (builder == null) throw new ArgumentNullException(nameof(builder));
            if (runtimeProfile == null) throw new ArgumentNullException(nameof(runtimeProfile));
        }
    }
}
