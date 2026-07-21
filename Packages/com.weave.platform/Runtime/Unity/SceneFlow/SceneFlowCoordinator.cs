#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Weave.Kernel;

namespace Weave.Unity.SceneFlow
{
    public sealed class SceneFlowCoordinator : IDisposable
    {
        private readonly ISceneLoadBackend _backend;
        private readonly SemaphoreSlim _transition = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly object _stateGate = new object();
        private SceneScope? _activeScope;
        private ISceneLease? _activeLease;
        private bool _isDisposed;

        public SceneFlowCoordinator(ISceneLoadBackend backend)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        public SceneRoute? ActiveRoute
        {
            get
            {
                lock (_stateGate)
                {
                    return _activeLease?.Route;
                }
            }
        }

        public async Task<Result> EnterAsync(
            SceneRoute route,
            TimeSpan timeout,
            CancellationToken cancellationToken = default)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(timeout), "Scene loading timeout must be positive.");
            }

            using var timeoutCancellation = new CancellationTokenSource(timeout);
            using var loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                timeoutCancellation.Token,
                _lifetime.Token);

            try
            {
                await _transition.WaitAsync(loadCancellation.Token);
            }
            catch (OperationCanceledException)
            {
                return CancellationResult(route, timeoutCancellation, cancellationToken);
            }

            try
            {
                if (IsDisposed())
                {
                    return Result.Failure(SceneFlowErrors.FlowDisposed(route));
                }

                Task<Result<ISceneLease>> loadTask;
                try
                {
                    loadTask = _backend.LoadAdditiveAsync(route, loadCancellation.Token);
                }
                catch (Exception exception)
                {
                    return Result.Failure(SceneFlowErrors.Failed(route, exception.Message));
                }

                var cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, loadCancellation.Token);
                var completed = await Task.WhenAny(loadTask, cancellationTask);
                if (completed != loadTask)
                {
                    _ = ReleaseLateLoadAsync(loadTask);
                    return CancellationResult(route, timeoutCancellation, cancellationToken);
                }

                Result<ISceneLease> loaded;
                try
                {
                    loaded = await loadTask;
                }
                catch (OperationCanceledException)
                {
                    return CancellationResult(route, timeoutCancellation, cancellationToken);
                }
                catch (Exception exception)
                {
                    return Result.Failure(SceneFlowErrors.Failed(route, exception.Message));
                }

                if (!loaded.IsSuccess)
                {
                    return Result.Failure(loaded.Error);
                }

                var lease = loaded.Value;
                if (loadCancellation.IsCancellationRequested || IsDisposed())
                {
                    lease.Dispose();
                    return IsDisposed()
                        ? Result.Failure(SceneFlowErrors.FlowDisposed(route))
                        : CancellationResult(route, timeoutCancellation, cancellationToken);
                }

                var scope = new SceneScope();
                Result activation;
                try
                {
                    activation = lease.Activate(scope);
                }
                catch (Exception exception)
                {
                    activation = Result.Failure(SceneFlowErrors.ActivationFailed(route, exception.Message));
                }

                if (!activation.IsSuccess)
                {
                    scope.Dispose();
                    lease.Dispose();
                    return activation;
                }

                if (!TryReplace(scope, lease, out var previousScope, out var previousLease))
                {
                    scope.Dispose();
                    lease.Dispose();
                    return Result.Failure(SceneFlowErrors.FlowDisposed(route));
                }

                previousScope?.Dispose();
                previousLease?.Dispose();
                return Result.Success();
            }
            finally
            {
                _transition.Release();
            }
        }

        public void Exit()
        {
            SceneScope? scope;
            ISceneLease? lease;
            lock (_stateGate)
            {
                scope = _activeScope;
                lease = _activeLease;
                _activeScope = null;
                _activeLease = null;
            }

            scope?.Dispose();
            lease?.Dispose();
        }

        public Result OwnActive(SceneRoute route, IDisposable resource)
        {
            if (resource == null) throw new ArgumentNullException(nameof(resource));
            lock (_stateGate)
            {
                if (!_isDisposed
                    && _activeScope != null
                    && _activeLease != null
                    && _activeLease.Route.Equals(route))
                {
                    _activeScope.Own(resource);
                    return Result.Success();
                }
            }

            resource.Dispose();
            return IsDisposed()
                ? Result.Failure(SceneFlowErrors.FlowDisposed(route))
                : Result.Failure(SceneFlowErrors.RouteNotActive(route));
        }

        public void Dispose()
        {
            lock (_stateGate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
            }

            _lifetime.Cancel();
            Exit();
            _lifetime.Dispose();
        }

        private bool TryReplace(
            SceneScope scope,
            ISceneLease lease,
            out SceneScope? previousScope,
            out ISceneLease? previousLease)
        {
            lock (_stateGate)
            {
                if (_isDisposed)
                {
                    previousScope = null;
                    previousLease = null;
                    return false;
                }

                previousScope = _activeScope;
                previousLease = _activeLease;
                _activeScope = scope;
                _activeLease = lease;
                return true;
            }
        }

        private bool IsDisposed()
        {
            lock (_stateGate)
            {
                return _isDisposed;
            }
        }

        private Result CancellationResult(
            SceneRoute route,
            CancellationTokenSource timeoutCancellation,
            CancellationToken callerCancellation)
        {
            if (IsDisposed())
            {
                return Result.Failure(SceneFlowErrors.FlowDisposed(route));
            }

            return timeoutCancellation.IsCancellationRequested && !callerCancellation.IsCancellationRequested
                ? Result.Failure(SceneFlowErrors.Timeout(route))
                : Result.Failure(SceneFlowErrors.Cancelled(route));
        }

        private static async Task ReleaseLateLoadAsync(Task<Result<ISceneLease>> loadTask)
        {
            try
            {
                var result = await loadTask;
                if (result.IsSuccess)
                {
                    result.Value.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
        }
    }
}
