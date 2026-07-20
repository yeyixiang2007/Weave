#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VContainer.Unity;
using Weave.Contracts;
using Weave.Modules;

namespace Weave.Unity.Bootstrap
{
    public sealed class BootstrapCoordinator : IStartable, IDisposable
    {
        private readonly ModuleHost _moduleHost;
        private readonly ModuleProfile _moduleProfile;
        private readonly RuntimeProfileAsset _runtimeProfile;
        private readonly BootstrapStartupState _startupState;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private bool _isDisposed;

        public BootstrapCoordinator(
            ModuleHost moduleHost,
            ModuleProfile moduleProfile,
            RuntimeProfileAsset runtimeProfile,
            BootstrapStartupState startupState)
        {
            _moduleHost = moduleHost ?? throw new ArgumentNullException(nameof(moduleHost));
            _moduleProfile = moduleProfile ?? throw new ArgumentNullException(nameof(moduleProfile));
            _runtimeProfile = runtimeProfile ?? throw new ArgumentNullException(nameof(runtimeProfile));
            _startupState = startupState ?? throw new ArgumentNullException(nameof(startupState));
        }

        public void Start()
        {
            _ = StartRuntimeAsync();
        }

        public async ValueTask StartRuntimeAsync()
        {
            if (!_startupState.TryMarkStarting())
            {
                return;
            }

            try
            {
                var result = await _moduleHost.StartAsync(_moduleProfile, _lifetime.Token);
                if (!result.Succeeded)
                {
                    _startupState.Reject(ToStartupDiagnostics(result.Diagnostics));
                    return;
                }

                _startupState.TryMarkRunning();
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                _startupState.Reject(new[]
                {
                    CreateDiagnostic(
                        "bootstrap.runtime.start_failed",
                        "Runtime startup failed: " + exception.Message)
                });
            }
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            _lifetime.Cancel();
            try
            {
                _moduleHost.StopAsync().AsTask().GetAwaiter().GetResult();
            }
            finally
            {
                _startupState.Dispose();
                _lifetime.Dispose();
            }
        }

        private IReadOnlyList<StartupDiagnostic> ToStartupDiagnostics(IReadOnlyList<ModuleDiagnostic> diagnostics)
        {
            var converted = new StartupDiagnostic[diagnostics.Count];
            for (var index = 0; index < diagnostics.Count; index++)
            {
                converted[index] = CreateDiagnostic(diagnostics[index].Code, diagnostics[index].Message);
            }

            return converted;
        }

        private StartupDiagnostic CreateDiagnostic(string code, string message)
        {
            var version = _runtimeProfile.TryGetVersion(out var declaredVersion)
                ? declaredVersion
                : RuntimeProfileAsset.UnavailableVersion;
            return new StartupDiagnostic(
                DateTimeOffset.UtcNow,
                StartupDiagnosticSeverity.Error,
                code,
                message,
                new TraceId(Guid.NewGuid()),
                version);
        }
    }
}
