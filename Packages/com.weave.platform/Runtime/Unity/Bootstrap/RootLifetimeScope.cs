#nullable enable

using System;
using UnityEngine;
using VContainer;
using VContainer.Unity;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Modules;
using Weave.Unity.Adapter;

namespace Weave.Unity.Bootstrap
{
    public sealed class RootLifetimeScope : LifetimeScope
    {
        [SerializeField] private RuntimeProfileAsset? runtimeProfile;

        public BootstrapStartupState? StartupState { get; private set; }

        public BootstrapLogBuffer? BootstrapLogs { get; private set; }

        protected override void Awake()
        {
            DontDestroyOnLoad(gameObject);
            base.Awake();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            StartupState?.Dispose();
        }

        protected override void Configure(IContainerBuilder builder)
        {
            var capacity = runtimeProfile != null && runtimeProfile.DiagnosticCapacity > 0
                ? runtimeProfile.DiagnosticCapacity
                : 64;
            StartupState = new BootstrapStartupState(capacity);
            builder.RegisterInstance(StartupState);
            BootstrapLogs = new BootstrapLogBuffer(capacity);
            builder.RegisterInstance(BootstrapLogs).As<ILogSink>();
            builder.RegisterInstance(new MainThreadDispatcher()).As<IMainThreadDispatcher>();

            if (runtimeProfile == null)
            {
                StartupState.Reject(new[]
                {
                    CreateMissingProfileDiagnostic()
                });
                return;
            }

            var profileDiagnostics = runtimeProfile.ValidateForStartup();
            if (profileDiagnostics.Count > 0)
            {
                StartupState.Reject(profileDiagnostics);
                return;
            }

            try
            {
                var composition = runtimeProfile.ProductComposition!;
                var moduleProfile = composition.CreateModuleProfile(runtimeProfile);
                composition.Register(builder, runtimeProfile);
                builder.RegisterInstance(runtimeProfile);
                builder.RegisterInstance(moduleProfile);
                builder.RegisterInstance(new ModuleHost());
                builder.RegisterEntryPoint<BootstrapCoordinator>(Lifetime.Singleton);
            }
            catch (Exception exception)
            {
                var version = runtimeProfile.TryGetVersion(out var declaredVersion)
                    ? declaredVersion
                    : RuntimeProfileAsset.UnavailableVersion;
                StartupState.Reject(new[]
                {
                    new StartupDiagnostic(
                        DateTimeOffset.UtcNow,
                        StartupDiagnosticSeverity.Error,
                        "bootstrap.composition.rejected",
                        "Product composition was rejected: " + exception.Message,
                        new TraceId(Guid.NewGuid()),
                        version)
                });
            }
        }

        private static StartupDiagnostic CreateMissingProfileDiagnostic() => new StartupDiagnostic(
            DateTimeOffset.UtcNow,
            StartupDiagnosticSeverity.Error,
            "bootstrap.profile.missing",
            "Root lifetime scope requires a runtime profile.",
            new TraceId(Guid.NewGuid()),
            RuntimeProfileAsset.UnavailableVersion);
    }
}
