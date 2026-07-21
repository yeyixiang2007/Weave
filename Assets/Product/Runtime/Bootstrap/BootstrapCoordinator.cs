#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VContainer.Unity;
using Weave.Contracts;
using Weave.Modules;

namespace Weave.Unity.Bootstrap
{
    public interface IBootstrapRuntime
    {
        ValueTask StartRuntimeAsync(CancellationToken cancellationToken);
        void StopRuntime();
    }

    public sealed class BootstrapCoordinator : IStartable, IDisposable
    {
        private readonly ModuleHost _moduleHost;
        private readonly ModuleProfile _moduleProfile;
        private readonly RuntimeProfileAsset _runtimeProfile;
        private readonly BootstrapStartupState _startupState;
        private readonly IReadOnlyList<IBootstrapRuntime> _runtimes;
        private readonly List<IBootstrapRuntime> _startedRuntimes = new List<IBootstrapRuntime>();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private bool _isDisposed;

        public BootstrapCoordinator(
            ModuleHost moduleHost,
            ModuleProfile moduleProfile,
            RuntimeProfileAsset runtimeProfile,
            BootstrapStartupState startupState,
            IEnumerable<IBootstrapRuntime>? runtimes = null)
        {
            _moduleHost = moduleHost ?? throw new ArgumentNullException(nameof(moduleHost));
            _moduleProfile = moduleProfile ?? throw new ArgumentNullException(nameof(moduleProfile));
            _runtimeProfile = runtimeProfile ?? throw new ArgumentNullException(nameof(runtimeProfile));
            _startupState = startupState ?? throw new ArgumentNullException(nameof(startupState));
            _runtimes = (runtimes ?? Array.Empty<IBootstrapRuntime>()).ToArray();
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

                foreach (var runtime in _runtimes)
                {
                    _startedRuntimes.Add(runtime);
                    await runtime.StartRuntimeAsync(_lifetime.Token);
                }

                _startupState.TryMarkRunning();
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                StopStartedRuntimes();
                await _moduleHost.StopAsync().ConfigureAwait(false);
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
                StopStartedRuntimes();
                _moduleHost.StopAsync().AsTask().GetAwaiter().GetResult();
            }
            finally
            {
                _startupState.Dispose();
                _lifetime.Dispose();
            }
        }

        private void StopStartedRuntimes()
        {
            for (var index = _startedRuntimes.Count - 1; index >= 0; index--)
            {
                try
                {
                    _startedRuntimes[index].StopRuntime();
                }
                catch (Exception exception)
                {
                    _startupState.Record(CreateDiagnostic(
                        "bootstrap.runtime.stop_failed",
                        "Product runtime stop failed: " + exception.Message));
                }
            }

            _startedRuntimes.Clear();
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
