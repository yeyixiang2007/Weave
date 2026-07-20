#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Modules;

namespace Weave.Tests
{
    public sealed class ModuleVerificationTests
    {
        [Test]
        public void InvalidProfilesAreRejectedBeforeActivation()
        {
            foreach (var rejectedProfile in CreateRejectedProfiles())
            {
                var activator = new CountingActivator();
                var host = new ModuleHost(activator);

                var result = host.StartAsync(rejectedProfile.Profile).AsTask().GetAwaiter().GetResult();

                Assert.That(result.Succeeded, Is.False, rejectedProfile.DiagnosticCode);
                Assert.That(
                    result.Diagnostics.Select(diagnostic => diagnostic.Code),
                    Does.Contain(rejectedProfile.DiagnosticCode));
                Assert.That(activator.CreatedCount, Is.Zero, rejectedProfile.DiagnosticCode);
                Assert.That(host.IsRunning, Is.False, rejectedProfile.DiagnosticCode);
            }
        }

        [Test]
        public void StartupCancellationDisposesCreatedModulesInReverseDependencyOrder()
        {
            var journal = new List<string>();
            using var cancellation = new CancellationTokenSource();
            var activator = new CancellingActivator(cancellation, journal, "gameplay");
            var host = new ModuleHost(activator);
            var profile = new ModuleProfile(
                "headless",
                new[]
                {
                    CreateManifest(
                        "gameplay",
                        dependencies: new[]
                        {
                            new ModuleDependency("foundation", CompatibleVersion())
                        }),
                    CreateManifest("foundation")
                });

            OperationCanceledException? exception = null;
            try
            {
                host.StartAsync(profile, cancellation.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (OperationCanceledException caught)
            {
                exception = caught;
            }

            Assert.That(exception, Is.Not.Null);
            Assert.That(exception, Is.TypeOf<OperationCanceledException>());
            Assert.That(exception!.CancellationToken, Is.EqualTo(cancellation.Token));
            Assert.That(journal, Is.EqualTo(new[]
            {
                "Stop:gameplay",
                "Stop:foundation",
                "Dispose:gameplay",
                "Dispose:foundation"
            }));
            Assert.That(host.IsRunning, Is.False);
        }

        private static IEnumerable<RejectedProfile> CreateRejectedProfiles()
        {
            yield return new RejectedProfile(
                "module.missing_dependency",
                new ModuleProfile(
                    "missing-dependency",
                    new[]
                    {
                        CreateManifest(
                            "gameplay",
                            dependencies: new[]
                            {
                                new ModuleDependency("foundation", CompatibleVersion())
                            })
                    }));

            yield return new RejectedProfile(
                "module.dependency_cycle",
                new ModuleProfile(
                    "dependency-cycle",
                    new[]
                    {
                        CreateManifest(
                            "foundation",
                            dependencies: new[]
                            {
                                new ModuleDependency("gameplay", CompatibleVersion())
                            }),
                        CreateManifest(
                            "gameplay",
                            dependencies: new[]
                            {
                                new ModuleDependency("foundation", CompatibleVersion())
                            })
                    }));

            yield return new RejectedProfile(
                "module.incompatible_dependency",
                new ModuleProfile(
                    "incompatible-version",
                    new[]
                    {
                        CreateManifest("foundation"),
                        CreateManifest(
                            "gameplay",
                            dependencies: new[]
                            {
                                new ModuleDependency(
                                    "foundation",
                                    new VersionRequirement(new SemanticVersion(2, 0, 0)))
                            })
                    }));

            var service = new ServiceDeclaration(typeof(IPlatformService), typeof(PlatformService));
            yield return new RejectedProfile(
                "module.duplicate_service",
                new ModuleProfile(
                    "duplicate-service",
                    new[]
                    {
                        CreateManifest("foundation", services: new[] { service }),
                        CreateManifest("gameplay", services: new[] { service })
                    }));

            yield return new RejectedProfile(
                "module.invalid_implementation",
                new ModuleProfile(
                    "invalid-implementation",
                    new[]
                    {
                        CreateManifest("gameplay", typeof(NotAModule))
                    }));
        }

        private static ModuleManifest CreateManifest(
            string id,
            Type? implementationType = null,
            IEnumerable<ModuleDependency>? dependencies = null,
            IEnumerable<ServiceDeclaration>? services = null)
        {
            return new ModuleManifest(
                id,
                new SemanticVersion(1, 0, 0),
                implementationType ?? typeof(RecordingModule),
                AuthorityModel.Local,
                DeterminismLevel.Deterministic,
                dependencies: dependencies,
                services: services);
        }

        private static VersionRequirement CompatibleVersion()
        {
            return new VersionRequirement(new SemanticVersion(1, 0, 0));
        }

        private sealed class RejectedProfile
        {
            public RejectedProfile(string diagnosticCode, ModuleProfile profile)
            {
                DiagnosticCode = diagnosticCode;
                Profile = profile;
            }

            public string DiagnosticCode { get; }

            public ModuleProfile Profile { get; }
        }

        private interface IPlatformService
        {
        }

        private sealed class PlatformService : IPlatformService
        {
        }

        private sealed class NotAModule
        {
        }

        private sealed class CountingActivator : IModuleActivator
        {
            public int CreatedCount { get; private set; }

            public IModule Create(ModuleManifest manifest)
            {
                CreatedCount++;
                return new RecordingModule(manifest.Id, new List<string>());
            }
        }

        private sealed class CancellingActivator : IModuleActivator
        {
            private readonly CancellationTokenSource _cancellation;
            private readonly IList<string> _journal;
            private readonly string _cancellationModuleId;

            public CancellingActivator(
                CancellationTokenSource cancellation,
                IList<string> journal,
                string cancellationModuleId)
            {
                _cancellation = cancellation;
                _journal = journal;
                _cancellationModuleId = cancellationModuleId;
            }

            public IModule Create(ModuleManifest manifest)
            {
                var module = new RecordingModule(manifest.Id, _journal);
                if (string.Equals(manifest.Id, _cancellationModuleId, StringComparison.Ordinal))
                {
                    _cancellation.Cancel();
                }

                return module;
            }
        }

        private sealed class RecordingModule : IModule
        {
            private readonly string _moduleId;
            private readonly IList<string> _journal;

            public RecordingModule(string moduleId, IList<string> journal)
            {
                _moduleId = moduleId;
                _journal = journal;
            }

            public void Configure(ModuleContext context)
            {
            }

            public ValueTask InitializeAsync(CancellationToken cancellationToken) => default;

            public ValueTask StartAsync(CancellationToken cancellationToken) => default;

            public ValueTask StopAsync(CancellationToken cancellationToken)
            {
                _journal.Add($"Stop:{_moduleId}");
                return default;
            }

            public void Dispose()
            {
                _journal.Add($"Dispose:{_moduleId}");
            }
        }
    }
}
