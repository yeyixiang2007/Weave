#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Weave.Modules
{
    public sealed class ModuleHost
    {
        private readonly IModuleActivator _activator;
        private readonly IModuleLifecycleObserver? _observer;
        private readonly List<ModuleEntry> _entered = new List<ModuleEntry>();
        private ModuleProfile? _profile;
        private bool _isRunning;
        private bool _hasStarted;

        public ModuleHost(IModuleActivator? activator = null, IModuleLifecycleObserver? observer = null)
        {
            _activator = activator ?? new DefaultModuleActivator();
            _observer = observer;
        }

        public bool IsRunning => _isRunning;

        public async ValueTask<ModuleOperationResult> StartAsync(
            ModuleProfile profile,
            CancellationToken cancellationToken = default)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (_hasStarted)
            {
                throw new InvalidOperationException("A module host can start only one profile.");
            }

            _hasStarted = true;
            _profile = profile;
            cancellationToken.ThrowIfCancellationRequested();

            var discoveryOrder = profile.Modules.OrderBy(module => module.Id, StringComparer.Ordinal).ToArray();
            foreach (var manifest in discoveryOrder)
            {
                Publish(manifest, ModuleLifecycleStage.Discover);
            }

            var diagnostics = Validate(profile, out var orderedManifests);
            if (diagnostics.Count > 0)
            {
                return ModuleOperationResult.Failure(diagnostics);
            }

            foreach (var manifest in orderedManifests)
            {
                Publish(manifest, ModuleLifecycleStage.Validate);
            }

            try
            {
                foreach (var manifest in orderedManifests)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        _entered.Add(new ModuleEntry(manifest, _activator.Create(manifest)));
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        diagnostics.Add(Failure(
                            "module.activation_failed",
                            manifest,
                            ModuleLifecycleStage.Configure,
                            $"Module '{manifest.Id}' could not be activated.",
                            exception));
                        await CleanupAsync(diagnostics).ConfigureAwait(false);
                        return ModuleOperationResult.Failure(diagnostics);
                    }
                }

                foreach (var entry in _entered)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        entry.Instance.Configure(new ModuleContext(profile, entry.Manifest));
                        Publish(entry.Manifest, ModuleLifecycleStage.Configure);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        diagnostics.Add(Failure(
                            "module.configure_failed",
                            entry.Manifest,
                            ModuleLifecycleStage.Configure,
                            $"Module '{entry.Manifest.Id}' failed to configure.",
                            exception));
                        await CleanupAsync(diagnostics).ConfigureAwait(false);
                        return ModuleOperationResult.Failure(diagnostics);
                    }
                }

                foreach (var entry in _entered)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        await entry.Instance.InitializeAsync(cancellationToken).ConfigureAwait(false);
                        Publish(entry.Manifest, ModuleLifecycleStage.Initialize);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        diagnostics.Add(Failure(
                            "module.initialize_failed",
                            entry.Manifest,
                            ModuleLifecycleStage.Initialize,
                            $"Module '{entry.Manifest.Id}' failed to initialize.",
                            exception));
                        await CleanupAsync(diagnostics).ConfigureAwait(false);
                        return ModuleOperationResult.Failure(diagnostics);
                    }
                }

                foreach (var entry in _entered)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        await entry.Instance.StartAsync(cancellationToken).ConfigureAwait(false);
                        Publish(entry.Manifest, ModuleLifecycleStage.Start);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception exception)
                    {
                        diagnostics.Add(Failure(
                            "module.start_failed",
                            entry.Manifest,
                            ModuleLifecycleStage.Start,
                            $"Module '{entry.Manifest.Id}' failed to start.",
                            exception));
                        await CleanupAsync(diagnostics).ConfigureAwait(false);
                        return ModuleOperationResult.Failure(diagnostics);
                    }
                }

                _isRunning = true;
                return ModuleOperationResult.Success();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                await CleanupAsync(diagnostics).ConfigureAwait(false);
                throw;
            }
        }

        public async ValueTask<ModuleOperationResult> StopAsync(CancellationToken cancellationToken = default)
        {
            if (!_isRunning)
            {
                return ModuleOperationResult.Success();
            }

            var diagnostics = new List<ModuleDiagnostic>();
            await CleanupAsync(diagnostics, cancellationToken).ConfigureAwait(false);
            return diagnostics.Count == 0
                ? ModuleOperationResult.Success()
                : ModuleOperationResult.Failure(diagnostics);
        }

        private List<ModuleDiagnostic> Validate(ModuleProfile profile, out IReadOnlyList<ModuleManifest> ordered)
        {
            var diagnostics = new List<ModuleDiagnostic>();
            var byId = new Dictionary<string, ModuleManifest>(StringComparer.Ordinal);
            foreach (var manifest in profile.Modules)
            {
                if (!byId.TryAdd(manifest.Id, manifest))
                {
                    diagnostics.Add(Failure(
                        "module.duplicate_id",
                        manifest,
                        ModuleLifecycleStage.Validate,
                        $"Profile '{profile.Name}' declares module '{manifest.Id}' more than once."));
                }

                if (!typeof(IModule).IsAssignableFrom(manifest.ImplementationType)
                    || manifest.ImplementationType.IsAbstract
                    || manifest.ImplementationType.IsInterface
                    || manifest.ImplementationType.ContainsGenericParameters)
                {
                    diagnostics.Add(Failure(
                        "module.invalid_implementation",
                        manifest,
                        ModuleLifecycleStage.Validate,
                        $"Implementation '{manifest.ImplementationType.FullName}' is not a concrete module."));
                }

                if (_activator is DefaultModuleActivator
                    && manifest.ImplementationType.GetConstructor(Type.EmptyTypes) == null)
                {
                    diagnostics.Add(Failure(
                        "module.invalid_implementation",
                        manifest,
                        ModuleLifecycleStage.Validate,
                        $"Implementation '{manifest.ImplementationType.FullName}' has no public parameterless constructor."));
                }

                ValidateServices(manifest, diagnostics);
            }

            ValidateServiceOwnership(profile, diagnostics);
            ValidateDependencies(profile, byId, diagnostics);
            ordered = diagnostics.Count == 0
                ? BuildDependencyOrder(byId, diagnostics)
                : Array.Empty<ModuleManifest>();
            return diagnostics;
        }

        private static void ValidateServices(ModuleManifest manifest, ICollection<ModuleDiagnostic> diagnostics)
        {
            foreach (var service in manifest.Services)
            {
                if (!service.ServiceType.IsAssignableFrom(service.ImplementationType)
                    || service.ImplementationType.IsAbstract
                    || service.ImplementationType.IsInterface
                    || service.ImplementationType.ContainsGenericParameters)
                {
                    diagnostics.Add(Failure(
                        "module.invalid_service",
                        manifest,
                        ModuleLifecycleStage.Validate,
                        $"Service implementation '{service.ImplementationType.FullName}' cannot provide '{service.ServiceType.FullName}'."));
                }
            }
        }

        private static void ValidateServiceOwnership(ModuleProfile profile, ICollection<ModuleDiagnostic> diagnostics)
        {
            var owners = new Dictionary<Type, ModuleManifest>();
            foreach (var manifest in profile.Modules.OrderBy(module => module.Id, StringComparer.Ordinal))
            {
                foreach (var service in manifest.Services)
                {
                    if (owners.TryGetValue(service.ServiceType, out var owner))
                    {
                        diagnostics.Add(Failure(
                            "module.duplicate_service",
                            manifest,
                            ModuleLifecycleStage.Validate,
                            $"Service '{service.ServiceType.FullName}' is declared by both '{owner.Id}' and '{manifest.Id}'."));
                    }
                    else
                    {
                        owners.Add(service.ServiceType, manifest);
                    }
                }
            }
        }

        private static void ValidateDependencies(
            ModuleProfile profile,
            IReadOnlyDictionary<string, ModuleManifest> byId,
            ICollection<ModuleDiagnostic> diagnostics)
        {
            foreach (var manifest in profile.Modules)
            {
                var dependencyIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var dependency in manifest.Dependencies)
                {
                    if (!dependencyIds.Add(dependency.ModuleId))
                    {
                        diagnostics.Add(Failure(
                            "module.duplicate_dependency",
                            manifest,
                            ModuleLifecycleStage.Validate,
                            $"Module '{manifest.Id}' declares dependency '{dependency.ModuleId}' more than once."));
                    }

                    if (!byId.TryGetValue(dependency.ModuleId, out var target))
                    {
                        diagnostics.Add(Failure(
                            "module.missing_dependency",
                            manifest,
                            ModuleLifecycleStage.Validate,
                            $"Module '{manifest.Id}' requires missing module '{dependency.ModuleId}'."));
                    }
                    else if (!dependency.Version.Accepts(target.Version))
                    {
                        diagnostics.Add(Failure(
                            "module.incompatible_dependency",
                            manifest,
                            ModuleLifecycleStage.Validate,
                            $"Module '{manifest.Id}' requires '{dependency.ModuleId}' {dependency.Version}, but profile provides {target.Version}."));
                    }
                }
            }
        }

        private static IReadOnlyList<ModuleManifest> BuildDependencyOrder(
            IReadOnlyDictionary<string, ModuleManifest> byId,
            ICollection<ModuleDiagnostic> diagnostics)
        {
            var dependencyCounts = byId.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.Dependencies.Count,
                StringComparer.Ordinal);
            var dependents = byId.Keys.ToDictionary(
                id => id,
                _ => new List<string>(),
                StringComparer.Ordinal);

            foreach (var manifest in byId.Values)
            {
                foreach (var dependency in manifest.Dependencies)
                {
                    dependents[dependency.ModuleId].Add(manifest.Id);
                }
            }

            var ready = new SortedSet<string>(
                dependencyCounts.Where(pair => pair.Value == 0).Select(pair => pair.Key),
                StringComparer.Ordinal);
            var ordered = new List<ModuleManifest>(byId.Count);
            while (ready.Count > 0)
            {
                var id = ready.Min!;
                ready.Remove(id);
                ordered.Add(byId[id]);
                foreach (var dependent in dependents[id].OrderBy(value => value, StringComparer.Ordinal))
                {
                    dependencyCounts[dependent]--;
                    if (dependencyCounts[dependent] == 0)
                    {
                        ready.Add(dependent);
                    }
                }
            }

            if (ordered.Count != byId.Count)
            {
                var involved = dependencyCounts
                    .Where(pair => pair.Value > 0)
                    .Select(pair => pair.Key)
                    .OrderBy(id => id, StringComparer.Ordinal);
                diagnostics.Add(new ModuleDiagnostic(
                    "module.dependency_cycle",
                    ModuleDiagnosticSeverity.Error,
                    $"Dependency cycle includes: {string.Join(", ", involved)}.",
                    stage: ModuleLifecycleStage.Validate));
                return Array.Empty<ModuleManifest>();
            }

            return ordered;
        }

        private async ValueTask CleanupAsync(
            ICollection<ModuleDiagnostic> diagnostics,
            CancellationToken cancellationToken = default)
        {
            var cancellationObserved = cancellationToken.IsCancellationRequested;
            for (var index = _entered.Count - 1; index >= 0; index--)
            {
                var entry = _entered[index];
                try
                {
                    var stopToken = cancellationObserved ? CancellationToken.None : cancellationToken;
                    await entry.Instance.StopAsync(stopToken).ConfigureAwait(false);
                    Publish(entry.Manifest, ModuleLifecycleStage.Stop);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    cancellationObserved = true;
                }
                catch (Exception exception)
                {
                    diagnostics.Add(Failure(
                        "module.stop_failed",
                        entry.Manifest,
                        ModuleLifecycleStage.Stop,
                        $"Module '{entry.Manifest.Id}' failed to stop.",
                        exception));
                }
            }

            for (var index = _entered.Count - 1; index >= 0; index--)
            {
                var entry = _entered[index];
                try
                {
                    entry.Instance.Dispose();
                    Publish(entry.Manifest, ModuleLifecycleStage.Dispose);
                }
                catch (Exception exception)
                {
                    diagnostics.Add(Failure(
                        "module.dispose_failed",
                        entry.Manifest,
                        ModuleLifecycleStage.Dispose,
                        $"Module '{entry.Manifest.Id}' failed to dispose.",
                        exception));
                }
            }

            _entered.Clear();
            _isRunning = false;
            if (cancellationObserved)
            {
                throw new OperationCanceledException(cancellationToken);
            }
        }

        private void Publish(ModuleManifest manifest, ModuleLifecycleStage stage)
        {
            _observer?.OnLifecycleEvent(new ModuleLifecycleEvent(_profile!.Name, manifest.Id, stage));
        }

        private static ModuleDiagnostic Failure(
            string code,
            ModuleManifest manifest,
            ModuleLifecycleStage stage,
            string message,
            Exception? exception = null)
        {
            return new ModuleDiagnostic(
                code,
                ModuleDiagnosticSeverity.Error,
                message,
                manifest.Id,
                stage,
                exception);
        }

        private sealed class ModuleEntry
        {
            public ModuleEntry(ModuleManifest manifest, IModule instance)
            {
                Manifest = manifest;
                Instance = instance;
            }

            public ModuleManifest Manifest { get; }

            public IModule Instance { get; }
        }
    }
}
