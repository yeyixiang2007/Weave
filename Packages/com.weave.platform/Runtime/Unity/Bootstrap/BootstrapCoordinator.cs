#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using VContainer.Unity;
using Weave.Contracts;
using Weave.Kernel;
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
        private readonly ILogSink? _logSink;
        private readonly IReadOnlyList<IBootstrapRuntime> _runtimes;
        private readonly List<IBootstrapRuntime> _startedRuntimes = new List<IBootstrapRuntime>();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private TaskScheduler? _ownerTaskScheduler;
        private bool _isDisposed;

        public BootstrapCoordinator(
            ModuleHost moduleHost,
            ModuleProfile moduleProfile,
            RuntimeProfileAsset runtimeProfile,
            BootstrapStartupState startupState,
            IEnumerable<IBootstrapRuntime>? runtimes = null,
            ILogSink? logSink = null)
        {
            _moduleHost = moduleHost ?? throw new ArgumentNullException(nameof(moduleHost));
            _moduleProfile = moduleProfile ?? throw new ArgumentNullException(nameof(moduleProfile));
            _runtimeProfile = runtimeProfile ?? throw new ArgumentNullException(nameof(runtimeProfile));
            _startupState = startupState ?? throw new ArgumentNullException(nameof(startupState));
            _runtimes = (runtimes ?? Array.Empty<IBootstrapRuntime>()).ToArray();
            _logSink = logSink;
        }

        public void Start()
        {
            try
            {
                _ownerTaskScheduler = TaskScheduler.FromCurrentSynchronizationContext();
            }
            catch (InvalidOperationException)
            {
                // Headless compositions execute their runtime directly on the calling thread.
            }

            Log(LogLevel.Information, "bootstrap.start.requested", "Bootstrap start requested.");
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
                Log(LogLevel.Information, "bootstrap.modules.starting", "Module startup is beginning.");
                var result = await _moduleHost.StartAsync(_moduleProfile, _lifetime.Token);
                if (!result.Succeeded)
                {
                    Log(LogLevel.Error, "bootstrap.modules.rejected", "Module startup was rejected.");
                    _startupState.Reject(ToStartupDiagnostics(result.Diagnostics));
                    return;
                }

                Log(LogLevel.Information, "bootstrap.runtimes.starting", "Product runtime startup is beginning.");
                await StartProductRuntimesOnOwnerThreadAsync();

                _startupState.TryMarkRunning();
                Log(LogLevel.Information, "bootstrap.running", "Bootstrap reached the running state.");
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                Log(LogLevel.Error, "bootstrap.runtime.start_failed", exception.ToString());
                await StopProductRuntimesOnOwnerThreadAsync();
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

        private Task StartProductRuntimesOnOwnerThreadAsync()
        {
            var scheduler = _ownerTaskScheduler;
            if (scheduler == null)
            {
                return StartProductRuntimesAsync();
            }

            return Task.Factory.StartNew(
                StartProductRuntimesAsync,
                CancellationToken.None,
                TaskCreationOptions.None,
                scheduler).Unwrap();
        }

        private async Task StartProductRuntimesAsync()
        {
            foreach (var runtime in _runtimes)
            {
                _startedRuntimes.Add(runtime);
                Log(LogLevel.Debug, "bootstrap.runtime.starting", runtime.GetType().FullName ?? runtime.GetType().Name);
                await runtime.StartRuntimeAsync(_lifetime.Token);
                Log(LogLevel.Debug, "bootstrap.runtime.started", runtime.GetType().FullName ?? runtime.GetType().Name);
            }
        }

        private Task StopProductRuntimesOnOwnerThreadAsync()
        {
            var scheduler = _ownerTaskScheduler;
            if (scheduler == null)
            {
                StopStartedRuntimes();
                return Task.CompletedTask;
            }

            return Task.Factory.StartNew(
                StopStartedRuntimes,
                CancellationToken.None,
                TaskCreationOptions.None,
                scheduler);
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

        private void Log(LogLevel level, string eventId, string message)
        {
            try
            {
                _logSink?.Write(new LogEntry(
                    DateTimeOffset.UtcNow,
                    level,
                    new LogEventId(eventId),
                    nameof(BootstrapCoordinator),
                    message,
                    new TraceContext(Guid.NewGuid(), Guid.Empty),
                    new[]
                    {
                        new LogProperty("thread", Environment.CurrentManagedThreadId.ToString()),
                        new LogProperty("owner_scheduler", (_ownerTaskScheduler != null).ToString())
                    }));
            }
            catch
            {
            }
        }
    }
}
