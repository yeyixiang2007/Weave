#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Weave.Kernel;

namespace Weave.UI
{
    public sealed class UIRouter : IDisposable
    {
        private readonly UIScreenCatalog _screens;
        private readonly SemaphoreSlim _transition = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly CancellationToken _lifetimeToken;
        private readonly object _stateGate = new object();
        private IUIScreenBackend _backend;
        private UIScreenScope? _activeScope;
        private IUIScreenLease? _activeLease;
        private CancellationTokenSource? _pendingOpen;
        private bool _isDisposed;

        private UIRouter(UIScreenCatalog screens, IUIScreenBackend backend)
        {
            _screens = screens;
            _backend = backend;
            _lifetimeToken = _lifetime.Token;
        }

        public UIScreenKey? ActiveScreen
        {
            get
            {
                lock (_stateGate)
                {
                    return _activeLease?.Screen;
                }
            }
        }

        public UIBackendDescriptor Backend
        {
            get
            {
                lock (_stateGate)
                {
                    return _backend.Descriptor;
                }
            }
        }

        public static Result<UIRouter> Create(UIScreenCatalog screens, IUIScreenBackend backend)
        {
            if (screens == null)
            {
                throw new ArgumentNullException(nameof(screens));
            }

            var validation = UIBackendValidator.Validate(backend, screens);
            return validation.IsSuccess
                ? Result<UIRouter>.Success(new UIRouter(screens, backend))
                : Result<UIRouter>.Failure(validation.Error);
        }

        public async Task<Result> OpenAsync(
            UIScreenRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!_screens.TryGet(request.Screen, out var definition))
            {
                return Result.Failure(UIRouterErrors.ScreenNotRegistered(request.Screen));
            }

            var pendingOpen = ReplacePendingOpen();
            if (pendingOpen == null)
            {
                return Result.Failure(UIRouterErrors.RouterDisposed(request.Screen));
            }

            using (var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                pendingOpen.Token,
                _lifetimeToken))
            {
                try
                {
                    await _transition.WaitAsync(linkedCancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    ClearPendingOpen(pendingOpen);
                    return CancellationResult(request.Screen);
                }

                try
                {
                    if (IsDisposed())
                    {
                        return Result.Failure(UIRouterErrors.RouterDisposed(request.Screen));
                    }

                    IUIScreenBackend backend;
                    lock (_stateGate)
                    {
                        backend = _backend;
                    }

                    foreach (var capability in definition.RequiredCapabilities)
                    {
                        if (!backend.Descriptor.Supports(capability))
                        {
                            return Result.Failure(UIRouterErrors.UnsupportedCapability(
                                backend.Descriptor.Name,
                                request.Screen,
                                capability));
                        }
                    }

                    var scope = new UIScreenScope();
                    Task<Result<IUIScreenLease>> openTask;
                    try
                    {
                        openTask = backend.OpenAsync(request, scope, linkedCancellation.Token);
                        if (openTask == null)
                        {
                            scope.Dispose();
                            return Result.Failure(UIRouterErrors.OpenFailed(request.Screen, "The backend returned no operation."));
                        }
                    }
                    catch (Exception exception)
                    {
                        scope.Dispose();
                        return Result.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
                    }

                    var cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, linkedCancellation.Token);
                    var completed = await Task.WhenAny(openTask, cancellationTask);
                    if (completed != openTask)
                    {
                        scope.Dispose();
                        _ = ReleaseLateOpenAsync(openTask);
                        return CancellationResult(request.Screen);
                    }

                    Result<IUIScreenLease> opened;
                    try
                    {
                        opened = await openTask;
                    }
                    catch (OperationCanceledException)
                    {
                        scope.Dispose();
                        return CancellationResult(request.Screen);
                    }
                    catch (Exception exception)
                    {
                        scope.Dispose();
                        return Result.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
                    }

                    if (!opened.IsSuccess)
                    {
                        scope.Dispose();
                        return Result.Failure(opened.Error);
                    }

                    var lease = opened.Value;
                    if (lease == null)
                    {
                        scope.Dispose();
                        return Result.Failure(UIRouterErrors.OpenFailed(request.Screen, "The backend returned no screen lease."));
                    }

                    if (!lease.Screen.Equals(request.Screen))
                    {
                        lease.Dispose();
                        scope.Dispose();
                        return Result.Failure(UIRouterErrors.OpenFailed(request.Screen, "The backend returned a lease for a different screen."));
                    }

                    if (linkedCancellation.IsCancellationRequested
                        || !TryReplaceActive(scope, lease, out var previousScope, out var previousLease))
                    {
                        lease.Dispose();
                        scope.Dispose();
                        return CancellationResult(request.Screen);
                    }

                    DisposeScreen(previousScope, previousLease);
                    return Result.Success();
                }
                finally
                {
                    ClearPendingOpen(pendingOpen);
                    _transition.Release();
                }
            }
        }

        public async Task<Result> ReplaceBackendAsync(
            IUIScreenBackend backend,
            CancellationToken cancellationToken = default)
        {
            var validation = UIBackendValidator.Validate(backend, _screens);
            if (!validation.IsSuccess)
            {
                return validation;
            }

            CancelPendingOpen();
            try
            {
                await _transition.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return Result.Failure(UIRouterErrors.OpenCancelled(ActiveScreen ?? default));
            }

            try
            {
                UIScreenScope? scope;
                IUIScreenLease? lease;
                lock (_stateGate)
                {
                    if (_isDisposed)
                    {
                        return Result.Failure(UIRouterErrors.InvalidBackend("The router has shut down."));
                    }

                    _backend = backend;
                    scope = _activeScope;
                    lease = _activeLease;
                    _activeScope = null;
                    _activeLease = null;
                }

                DisposeScreen(scope, lease);
                return Result.Success();
            }
            finally
            {
                _transition.Release();
            }
        }

        public void Close()
        {
            CancelPendingOpen();
            UIScreenScope? scope;
            IUIScreenLease? lease;
            lock (_stateGate)
            {
                scope = _activeScope;
                lease = _activeLease;
                _activeScope = null;
                _activeLease = null;
            }

            DisposeScreen(scope, lease);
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
            Close();
        }

        private CancellationTokenSource? ReplacePendingOpen()
        {
            CancellationTokenSource? previousOpen;
            CancellationTokenSource pendingOpen;
            lock (_stateGate)
            {
                if (_isDisposed)
                {
                    return null;
                }

                previousOpen = _pendingOpen;
                pendingOpen = new CancellationTokenSource();
                _pendingOpen = pendingOpen;
            }

            Cancel(previousOpen);
            return pendingOpen;
        }

        private void CancelPendingOpen()
        {
            CancellationTokenSource? pendingOpen;
            lock (_stateGate)
            {
                pendingOpen = _pendingOpen;
                _pendingOpen = null;
            }

            Cancel(pendingOpen);
        }

        private void ClearPendingOpen(CancellationTokenSource pendingOpen)
        {
            lock (_stateGate)
            {
                if (ReferenceEquals(_pendingOpen, pendingOpen))
                {
                    _pendingOpen = null;
                }
            }

            pendingOpen.Dispose();
        }

        private bool TryReplaceActive(
            UIScreenScope scope,
            IUIScreenLease lease,
            out UIScreenScope? previousScope,
            out IUIScreenLease? previousLease)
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

        private Result CancellationResult(UIScreenKey screen)
        {
            return IsDisposed()
                ? Result.Failure(UIRouterErrors.RouterDisposed(screen))
                : Result.Failure(UIRouterErrors.OpenCancelled(screen));
        }

        private static void DisposeScreen(UIScreenScope? scope, IUIScreenLease? lease)
        {
            Exception? scopeFailure = null;
            try
            {
                scope?.Dispose();
            }
            catch (Exception exception)
            {
                scopeFailure = exception;
            }

            try
            {
                lease?.Dispose();
            }
            catch (Exception leaseFailure)
            {
                if (scopeFailure != null)
                {
                    throw new AggregateException("Screen cleanup failed.", scopeFailure, leaseFailure);
                }

                throw;
            }

            if (scopeFailure != null)
            {
                throw scopeFailure;
            }
        }

        private static async Task ReleaseLateOpenAsync(Task<Result<IUIScreenLease>> openTask)
        {
            try
            {
                var result = await openTask;
                if (result.IsSuccess)
                {
                    result.Value?.Dispose();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch
            {
            }
        }

        private static void Cancel(CancellationTokenSource? cancellation)
        {
            if (cancellation == null)
            {
                return;
            }

            try
            {
                cancellation.Cancel(throwOnFirstException: false);
            }
            catch (AggregateException)
            {
            }
        }
    }
}
