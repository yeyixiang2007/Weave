#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Modules
{
    public interface IModule : IDisposable
    {
        void Configure(ModuleContext context);

        ValueTask InitializeAsync(CancellationToken cancellationToken);

        ValueTask StartAsync(CancellationToken cancellationToken);

        ValueTask StopAsync(CancellationToken cancellationToken);

    }

    public sealed class ModuleContext
    {
        public ModuleContext(ModuleProfile profile, ModuleManifest manifest)
        {
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            Manifest = manifest ?? throw new ArgumentNullException(nameof(manifest));
        }

        public ModuleProfile Profile { get; }

        public ModuleManifest Manifest { get; }
    }

    public interface IModuleActivator
    {
        IModule Create(ModuleManifest manifest);
    }

    public sealed class DefaultModuleActivator : IModuleActivator
    {
        public IModule Create(ModuleManifest manifest)
        {
            if (manifest == null)
            {
                throw new ArgumentNullException(nameof(manifest));
            }

            return (IModule)(Activator.CreateInstance(manifest.ImplementationType)
                ?? throw new InvalidOperationException($"Module '{manifest.Id}' could not be created."));
        }
    }

    public enum ModuleLifecycleStage
    {
        Discover,
        Validate,
        Configure,
        Initialize,
        Start,
        Stop,
        Dispose
    }

    public sealed class ModuleLifecycleEvent
    {
        public ModuleLifecycleEvent(string profileName, string moduleId, ModuleLifecycleStage stage)
        {
            ProfileName = profileName ?? throw new ArgumentNullException(nameof(profileName));
            ModuleId = moduleId ?? throw new ArgumentNullException(nameof(moduleId));
            Stage = stage;
        }

        public string ProfileName { get; }

        public string ModuleId { get; }

        public ModuleLifecycleStage Stage { get; }
    }

    public interface IModuleLifecycleObserver
    {
        void OnLifecycleEvent(ModuleLifecycleEvent lifecycleEvent);
    }
}
