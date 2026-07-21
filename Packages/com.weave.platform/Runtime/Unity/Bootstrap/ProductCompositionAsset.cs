#nullable enable

using UnityEngine;
using VContainer;
using Weave.Modules;

namespace Weave.Unity.Bootstrap
{
    public abstract class ProductCompositionAsset : ScriptableObject
    {
        public abstract ModuleProfile CreateModuleProfile(RuntimeProfileAsset runtimeProfile);

        public abstract void Register(IContainerBuilder builder, RuntimeProfileAsset runtimeProfile);
    }
}
