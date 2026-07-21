#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.UI
{
    public sealed class UIRouter : IDisposable
    {
        private readonly UIScreenCatalog _screens;
        private readonly IUIViewFactory? _viewFactory;
        private readonly IUITransitionDriver? _transitionDriver;
        private readonly SemaphoreSlim _navigation = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly CancellationToken _lifetimeToken;
        private readonly object _stateGate = new object();
        private readonly List<NavigationEntry> _pages = new List<NavigationEntry>();
        private readonly List<NavigationEntry> _modals = new List<NavigationEntry>();
        private IUIScreenBackend _backend;
        private CancellationTokenSource? _activeOperation;
        private long _navigationEpoch;
        private bool _isDisposed;

        private UIRouter(
            UIScreenCatalog screens,
            IUIScreenBackend backend,
            IUIViewFactory? viewFactory = null,
            IUITransitionDriver? transitionDriver = null)
        {
            _screens = screens;
            _backend = backend;
            _viewFactory = viewFactory;
            _transitionDriver = transitionDriver;
            _lifetimeToken = _lifetime.Token;
        }

        public UIScreenKey? ActiveScreen
        {
            get
            {
                lock (_stateGate)
                {
                    return _pages.Count == 0 ? null : _pages[_pages.Count - 1].Lease.Screen;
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

        public UINavigationDiagnostics Diagnostics
        {
            get
            {
                lock (_stateGate)
                {
                    return new UINavigationDiagnostics(Snapshot(_pages), Snapshot(_modals));
                }
            }
        }

        public UIViewDiagnostics ViewDiagnostics
        {
            get
            {
                lock (_stateGate)
                {
                    var views = new List<UIViewDiagnostic>();
                    AddViewDiagnostics(_pages, views);
                    AddViewDiagnostics(_modals, views);
                    return new UIViewDiagnostics(
                        views.AsReadOnly(),
                        Array.Empty<UITransitionDiagnostic>(),
                        views.Count,
                        0,
                        views.Count,
                        0,
                        null);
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

        public static Result<UIRouter> Create(
            UIScreenCatalog screens,
            IUIScreenBackend backend,
            IUIViewFactory viewFactory,
            IUITransitionDriver transitionDriver)
        {
            if (viewFactory == null)
            {
                throw new ArgumentNullException(nameof(viewFactory));
            }

            if (transitionDriver == null)
            {
                throw new ArgumentNullException(nameof(transitionDriver));
            }

            var validation = UIBackendValidator.Validate(backend, screens);
            return validation.IsSuccess
                ? Result<UIRouter>.Success(new UIRouter(screens, backend, viewFactory, transitionDriver))
                : Result<UIRouter>.Failure(validation.Error);
        }

        public Task<Result> OpenAsync(UIScreenRequest request, CancellationToken cancellationToken = default)
        {
            return ReplaceAsync(request, UIRoutePresencePolicy.Allow, cancellationToken);
        }

        public Task<Result> PushAsync(
            UIScreenRequest request,
            UIRoutePresencePolicy presencePolicy,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(request, presencePolicy, UIScreenPresentation.Page, replaceCurrent: false, cancellationToken);
        }

        public Task<Result> ReplaceAsync(
            UIScreenRequest request,
            UIRoutePresencePolicy presencePolicy,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(request, presencePolicy, UIScreenPresentation.Page, replaceCurrent: true, cancellationToken);
        }

        public Task<Result> ShowModalAsync(
            UIScreenRequest request,
            UIRoutePresencePolicy presencePolicy,
            CancellationToken cancellationToken = default)
        {
            return AddAsync(request, presencePolicy, UIScreenPresentation.Modal, replaceCurrent: false, cancellationToken);
        }

        public Task<Result> PopAsync(CancellationToken cancellationToken = default)
        {
            return RemoveTopAsync(UIScreenPresentation.Page, cancellationToken);
        }

        public Task<Result> CloseModalAsync(CancellationToken cancellationToken = default)
        {
            return RemoveTopAsync(UIScreenPresentation.Modal, cancellationToken);
        }

        public Task<Result> HandleBackAsync(CancellationToken cancellationToken = default)
        {
            lock (_stateGate)
            {
                return _modals.Count > 0
                    ? CloseModalAsync(cancellationToken)
                    : PopAsync(cancellationToken);
            }
        }

        public async Task<Result> ResetAsync(CancellationToken cancellationToken = default)
        {
            var operation = CreateOperation(cancellationToken);
            try
            {
                await _navigation.WaitAsync(operation.Token);
            }
            catch (OperationCanceledException)
            {
                operation.Dispose();
                return CancellationResult(default);
            }

            SetActiveOperation(operation);
            try
            {
                List<NavigationEntry> pages;
                List<NavigationEntry> modals;
                lock (_stateGate)
                {
                    if (_isDisposed)
                    {
                        return Result.Failure(UIRouterErrors.RouterDisposed(default));
                    }

                    pages = new List<NavigationEntry>(_pages);
                    modals = new List<NavigationEntry>(_modals);
                    _pages.Clear();
                    _modals.Clear();
                }

                var modalRelease = await ReleaseEntriesAsync(modals, operation.Token);
                var pageRelease = await ReleaseEntriesAsync(pages, operation.Token);
                return !modalRelease.IsSuccess ? modalRelease : pageRelease;
            }
            finally
            {
                ClearActiveOperation(operation);
                operation.Dispose();
                _navigation.Release();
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

            CancelActiveOperation();
            try
            {
                await _navigation.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return CancellationResult(default);
            }

            try
            {
                List<NavigationEntry> pages;
                List<NavigationEntry> modals;
                lock (_stateGate)
                {
                    if (_isDisposed)
                    {
                        return Result.Failure(UIRouterErrors.InvalidBackend("The router has shut down."));
                    }

                    _backend = backend;
                    pages = new List<NavigationEntry>(_pages);
                    modals = new List<NavigationEntry>(_modals);
                    _pages.Clear();
                    _modals.Clear();
                }

                var modalRelease = await ReleaseEntriesAsync(modals, cancellationToken);
                var pageRelease = await ReleaseEntriesAsync(pages, cancellationToken);
                return !modalRelease.IsSuccess ? modalRelease : pageRelease;
            }
            finally
            {
                _navigation.Release();
            }
        }

        public void Close()
        {
            CancelActiveOperation();
            List<NavigationEntry> pages;
            List<NavigationEntry> modals;
            lock (_stateGate)
            {
                _navigationEpoch++;
                pages = new List<NavigationEntry>(_pages);
                modals = new List<NavigationEntry>(_modals);
                _pages.Clear();
                _modals.Clear();
            }

            ReleaseEntries(modals);
            ReleaseEntries(pages);
        }

        public async Task<Result> CloseAsync(CancellationToken cancellationToken = default)
        {
            CancelActiveOperation();
            try
            {
                await _navigation.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return CancellationResult(default);
            }

            try
            {
                List<NavigationEntry> pages;
                List<NavigationEntry> modals;
                lock (_stateGate)
                {
                    _navigationEpoch++;
                    pages = new List<NavigationEntry>(_pages);
                    modals = new List<NavigationEntry>(_modals);
                    _pages.Clear();
                    _modals.Clear();
                }

                var modalRelease = await ReleaseEntriesAsync(modals, cancellationToken);
                var pageRelease = await ReleaseEntriesAsync(pages, cancellationToken);
                return !modalRelease.IsSuccess ? modalRelease : pageRelease;
            }
            finally
            {
                _navigation.Release();
            }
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
            _lifetime.Dispose();
        }

        private async Task<Result> AddAsync(
            UIScreenRequest request,
            UIRoutePresencePolicy presencePolicy,
            UIScreenPresentation presentation,
            bool replaceCurrent,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!_screens.TryGet(request.Screen, out var definition))
            {
                return Result.Failure(UIRouterErrors.ScreenNotRegistered(request.Screen));
            }

            if (definition.BindingContextType != null
                && !definition.BindingContextType.IsInstanceOfType(request.BindingContext))
            {
                return Result.Failure(UIRouterErrors.BindingContextTypeMismatch(
                    request.Screen,
                    definition.BindingContextType,
                    request.BindingContext.GetType()));
            }

            var operation = CreateOperation(cancellationToken);
            try
            {
                await _navigation.WaitAsync(operation.Token);
            }
            catch (OperationCanceledException)
            {
                operation.Dispose();
                return CancellationResult(request.Screen);
            }

            SetActiveOperation(operation);
            try
            {
                IUIScreenBackend backend;
                List<NavigationEntry> stack;
                NavigationEntry? previous;
                NavigationEntry? focusOwner;
                long navigationEpoch;
                lock (_stateGate)
                {
                    if (_isDisposed)
                    {
                        return Result.Failure(UIRouterErrors.RouterDisposed(request.Screen));
                    }

                    backend = _backend;
                    navigationEpoch = _navigationEpoch;
                    if (presentation == UIScreenPresentation.Page && _modals.Count > 0)
                    {
                        return Result.Failure(UIRouterErrors.PageNavigationBlockedByModal());
                    }

                    stack = presentation == UIScreenPresentation.Page ? _pages : _modals;
                    if (presencePolicy == UIRoutePresencePolicy.Reject && Contains(stack, request.Screen))
                    {
                        return Result.Failure(UIRouterErrors.DuplicateRoute(request.Screen, presentation));
                    }

                    previous = stack.Count == 0 ? null : stack[stack.Count - 1];
                    focusOwner = replaceCurrent
                        ? null
                        : presentation == UIScreenPresentation.Modal
                            ? previous ?? CurrentPageEntryUnsafe()
                            : previous;
                    RememberFocus(focusOwner);
                    if (!replaceCurrent)
                    {
                        SetInputBlocked(focusOwner, true);
                    }
                }

                foreach (var capability in definition.RequiredCapabilities)
                {
                    if (!backend.Descriptor.Supports(capability))
                    {
                        await RestoreAfterFailedEntryAsync(focusOwner, navigationEpoch);
                        return Result.Failure(UIRouterErrors.UnsupportedCapability(
                            backend.Descriptor.Name,
                            request.Screen,
                            capability));
                    }
                }

                var opened = await OpenEntryAsync(backend, definition, request, presentation, operation.Token);
                if (!opened.IsSuccess)
                {
                    await RestoreAfterFailedEntryAsync(focusOwner, navigationEpoch);
                    return Result.Failure(opened.Error);
                }

                var entry = opened.Value;
                var entered = await EnterAsync(entry, operation.Token, UITransitionKind.Enter);
                if (!entered.IsSuccess || operation.IsCancellationRequested)
                {
                    await RestoreAfterFailedEntryAsync(focusOwner, navigationEpoch);
                    DisposeEntry(entry);
                    return entered.IsSuccess ? CancellationResult(request.Screen) : entered;
                }

                if (previous != null && (!replaceCurrent || presentation == UIScreenPresentation.Modal))
                {
                    var suspended = await ExitAsync(previous, operation.Token, UIScreenLifecycle.Suspended, UITransitionKind.Suspend);
                    if (!suspended.IsSuccess)
                    {
                        await RestoreAfterFailedEntryAsync(previous, navigationEpoch);
                        DisposeEntry(entry);
                        return suspended;
                    }
                }

                NavigationEntry? replaced = null;
                var committed = false;
                lock (_stateGate)
                {
                    if (!_isDisposed
                        && !operation.IsCancellationRequested
                        && navigationEpoch == _navigationEpoch)
                    {
                        stack = presentation == UIScreenPresentation.Page ? _pages : _modals;
                        if (replaceCurrent && stack.Count > 0)
                        {
                            replaced = stack[stack.Count - 1];
                            stack[stack.Count - 1] = entry;
                        }
                        else
                        {
                            stack.Add(entry);
                        }

                        entry.Lifecycle = UIScreenLifecycle.Active;
                        committed = true;
                    }
                }

                if (!committed)
                {
                    await RestoreAfterFailedEntryAsync(previous, navigationEpoch);
                    DisposeEntry(entry);
                    return CancellationResult(request.Screen);
                }

                if (replaced != null)
                {
                    await ExitAsync(replaced, operation.Token, UIScreenLifecycle.Disposed, UITransitionKind.Exit);
                    DisposeEntry(replaced);
                }

                return Result.Success();
            }
            finally
            {
                ClearActiveOperation(operation);
                operation.Dispose();
                _navigation.Release();
            }
        }

        private async Task<Result> RemoveTopAsync(
            UIScreenPresentation presentation,
            CancellationToken cancellationToken)
        {
            var operation = CreateOperation(cancellationToken);
            try
            {
                await _navigation.WaitAsync(operation.Token);
            }
            catch (OperationCanceledException)
            {
                operation.Dispose();
                return CancellationResult(default);
            }

            SetActiveOperation(operation);
            try
            {
                NavigationEntry current;
                NavigationEntry? restored;
                long navigationEpoch;
                lock (_stateGate)
                {
                    if (_isDisposed)
                    {
                        return Result.Failure(UIRouterErrors.RouterDisposed(default));
                    }

                    var stack = presentation == UIScreenPresentation.Page ? _pages : _modals;
                    if (presentation == UIScreenPresentation.Page && _modals.Count > 0)
                    {
                        return Result.Failure(UIRouterErrors.PageNavigationBlockedByModal());
                    }

                    if (stack.Count == 0)
                    {
                        return Result.Failure(UIRouterErrors.EmptyStack(presentation));
                    }

                    current = stack[stack.Count - 1];
                    navigationEpoch = _navigationEpoch;
                    restored = stack.Count > 1
                        ? stack[stack.Count - 2]
                        : presentation == UIScreenPresentation.Modal ? CurrentPageEntryUnsafe() : null;
                }

                var exited = await ExitAsync(current, operation.Token, UIScreenLifecycle.Disposed, UITransitionKind.Exit);
                if (!exited.IsSuccess)
                {
                    return exited;
                }

                if (!StillOwns(current, presentation, navigationEpoch))
                {
                    return CancellationResult(current.Lease.Screen);
                }

                if (restored != null)
                {
                    var entered = await EnterAsync(restored, operation.Token, UITransitionKind.Resume);
                    if (!entered.IsSuccess || operation.IsCancellationRequested)
                    {
                        if (StillOwns(current, presentation, navigationEpoch))
                        {
                            await EnterAsync(current, CancellationToken.None, UITransitionKind.Resume);
                            current.Lifecycle = UIScreenLifecycle.Active;
                        }

                        return entered.IsSuccess ? CancellationResult(current.Lease.Screen) : entered;
                    }
                }

                var removed = false;
                lock (_stateGate)
                {
                    var stack = presentation == UIScreenPresentation.Page ? _pages : _modals;
                    if (navigationEpoch == _navigationEpoch
                        && stack.Count > 0
                        && ReferenceEquals(stack[stack.Count - 1], current))
                    {
                        stack.RemoveAt(stack.Count - 1);
                        if (restored != null)
                        {
                            restored.Lifecycle = UIScreenLifecycle.Active;
                        }

                        removed = true;
                    }
                }

                if (!removed)
                {
                    return CancellationResult(current.Lease.Screen);
                }

                DisposeEntry(current);
                if (restored != null)
                {
                    SetInputBlocked(restored, false);
                    RestoreFocus(restored);
                }

                return Result.Success();
            }
            finally
            {
                ClearActiveOperation(operation);
                operation.Dispose();
                _navigation.Release();
            }
        }

        private async Task<Result<NavigationEntry>> OpenEntryAsync(
            IUIScreenBackend backend,
            UIScreenDefinition definition,
            UIScreenRequest request,
            UIScreenPresentation presentation,
            CancellationToken cancellationToken)
        {
            if (_viewFactory != null && _transitionDriver != null && definition.ContentId.HasValue)
            {
                return await OpenViewEntryAsync(definition.ContentId.Value, request, presentation, cancellationToken);
            }

            var scope = new UIScreenScope();
            Task<Result<IUIScreenLease>> openTask;
            try
            {
                openTask = backend.OpenAsync(request, scope, cancellationToken);
                if (openTask == null)
                {
                    scope.Dispose();
                    return Result<NavigationEntry>.Failure(
                        UIRouterErrors.OpenFailed(request.Screen, "The backend returned no operation."));
                }
            }
            catch (Exception exception)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
            }

            var cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            if (await Task.WhenAny(openTask, cancellationTask) != openTask)
            {
                scope.Dispose();
                _ = ReleaseLateOpenAsync(openTask);
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenCancelled(request.Screen));
            }

            Result<IUIScreenLease> opened;
            try
            {
                opened = await openTask;
            }
            catch (OperationCanceledException)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenCancelled(request.Screen));
            }
            catch (Exception exception)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
            }

            if (!opened.IsSuccess)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(opened.Error);
            }

            var lease = opened.Value;
            if (lease == null || !lease.Screen.Equals(request.Screen))
            {
                lease?.Dispose();
                scope.Dispose();
                return Result<NavigationEntry>.Failure(
                    UIRouterErrors.OpenFailed(request.Screen, "The backend returned an invalid screen lease."));
            }

            return Result<NavigationEntry>.Success(new NavigationEntry(scope, lease, presentation));
        }

        private async Task<Result<NavigationEntry>> OpenViewEntryAsync(
            ContentId contentId,
            UIScreenRequest request,
            UIScreenPresentation presentation,
            CancellationToken cancellationToken)
        {
            var scope = new UIScreenScope();
            Task<Result<IUIViewHandle>> createTask;
            try
            {
                createTask = _viewFactory!.CreateAsync(request, contentId, scope, cancellationToken);
                if (createTask == null)
                {
                    scope.Dispose();
                    return Result<NavigationEntry>.Failure(UIRouterErrors.OpenFailed(request.Screen, "The view factory returned no operation."));
                }
            }
            catch (Exception exception)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
            }

            var cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            if (await Task.WhenAny(createTask, cancellationTask) != createTask)
            {
                scope.Dispose();
                _ = ReleaseLateViewAsync(createTask);
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenCancelled(request.Screen));
            }

            Result<IUIViewHandle> created;
            try
            {
                created = await createTask;
            }
            catch (OperationCanceledException)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenCancelled(request.Screen));
            }
            catch (Exception exception)
            {
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
            }

            if (!created.IsSuccess || created.Value == null || !created.Value.Screen.Equals(request.Screen))
            {
                created.Value?.Dispose();
                scope.Dispose();
                return Result<NavigationEntry>.Failure(created.IsSuccess
                    ? UIRouterErrors.OpenFailed(request.Screen, "The view factory returned an invalid view handle.")
                    : created.Error);
            }

            var view = created.Value;
            try
            {
                scope.Own(view);
                return Result<NavigationEntry>.Success(new NavigationEntry(
                    scope,
                    new UIViewNavigationLease(view, presentation, _transitionDriver!),
                    presentation));
            }
            catch (Exception exception)
            {
                view.Dispose();
                scope.Dispose();
                return Result<NavigationEntry>.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
            }
        }

        private static async Task<Result> EnterAsync(
            NavigationEntry entry,
            CancellationToken cancellationToken,
            UITransitionKind transitionKind = UITransitionKind.Enter)
        {
            entry.Lifecycle = UIScreenLifecycle.Entering;
            if (!(entry.Lease is IUIScreenNavigationLease navigationLease))
            {
                entry.Lifecycle = UIScreenLifecycle.Active;
                return Result.Success();
            }

            try
            {
                var result = entry.Lease is UIViewNavigationLease viewLease
                    ? await viewLease.RunAsync(transitionKind, cancellationToken)
                    : await navigationLease.EnterAsync(cancellationToken);
                if (result.IsSuccess)
                {
                    entry.Lifecycle = UIScreenLifecycle.Active;
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                return Result.Failure(UIRouterErrors.OpenCancelled(entry.Lease.Screen));
            }
            catch (Exception exception)
            {
                return Result.Failure(UIRouterErrors.LifecycleFailed(entry.Lease.Screen, "enter", exception.Message));
            }
        }

        private static async Task<Result> ExitAsync(
            NavigationEntry entry,
            CancellationToken cancellationToken,
            UIScreenLifecycle completedLifecycle,
            UITransitionKind transitionKind = UITransitionKind.Exit)
        {
            entry.Lifecycle = UIScreenLifecycle.Exiting;
            if (entry.Lease is IUIScreenNavigationLease navigationLease)
            {
            try
            {
                var result = entry.Lease is UIViewNavigationLease viewLease
                    ? await viewLease.RunAsync(transitionKind, cancellationToken)
                    : await navigationLease.ExitAsync(cancellationToken);
                    if (!result.IsSuccess)
                    {
                        entry.Lifecycle = UIScreenLifecycle.Active;
                        return result;
                    }
                }
                catch (OperationCanceledException)
                {
                    entry.Lifecycle = UIScreenLifecycle.Active;
                    return Result.Failure(UIRouterErrors.OpenCancelled(entry.Lease.Screen));
                }
                catch (Exception exception)
                {
                    entry.Lifecycle = UIScreenLifecycle.Active;
                    return Result.Failure(UIRouterErrors.LifecycleFailed(entry.Lease.Screen, "exit", exception.Message));
                }
            }

            entry.Lifecycle = completedLifecycle;
            return Result.Success();
        }

        private async Task RestoreAfterFailedEntryAsync(
            NavigationEntry? previous,
            long navigationEpoch)
        {
            if (previous == null)
            {
                return;
            }

            var shouldEnter = false;
            lock (_stateGate)
            {
                if (!StillOwnsUnsafe(previous, navigationEpoch))
                {
                    return;
                }

                shouldEnter = previous.Lifecycle == UIScreenLifecycle.Suspended;
            }

            if (shouldEnter)
            {
                await EnterAsync(previous, CancellationToken.None);
            }

            lock (_stateGate)
            {
                if (!StillOwnsUnsafe(previous, navigationEpoch))
                {
                    return;
                }

                previous.Lifecycle = UIScreenLifecycle.Active;
                SetInputBlocked(previous, false);
                RestoreFocus(previous);
            }
        }

        private bool StillOwnsUnsafe(NavigationEntry entry, long navigationEpoch)
        {
            return navigationEpoch == _navigationEpoch
                && (ContainsReference(_pages, entry) || ContainsReference(_modals, entry));
        }

        private void RestoreFocusIfOwned(NavigationEntry? entry, long navigationEpoch)
        {
            if (entry == null)
            {
                return;
            }

            lock (_stateGate)
            {
                if (StillOwnsUnsafe(entry, navigationEpoch))
                {
                    RestoreFocus(entry);
                }
            }
        }

        private NavigationEntry? CurrentPageEntryUnsafe()
        {
            return _pages.Count == 0 ? null : _pages[_pages.Count - 1];
        }

        private bool StillOwns(
            NavigationEntry entry,
            UIScreenPresentation presentation,
            long navigationEpoch)
        {
            lock (_stateGate)
            {
                var stack = presentation == UIScreenPresentation.Page ? _pages : _modals;
                return navigationEpoch == _navigationEpoch
                    && stack.Count > 0
                    && ReferenceEquals(stack[stack.Count - 1], entry);
            }
        }

        private CancellationTokenSource CreateOperation(CancellationToken cancellationToken)
        {
            return CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        }

        private void SetActiveOperation(CancellationTokenSource operation)
        {
            lock (_stateGate)
            {
                _activeOperation = operation;
            }
        }

        private void ClearActiveOperation(CancellationTokenSource operation)
        {
            lock (_stateGate)
            {
                if (ReferenceEquals(_activeOperation, operation))
                {
                    _activeOperation = null;
                }
            }
        }

        private void CancelActiveOperation()
        {
            CancellationTokenSource? operation;
            lock (_stateGate)
            {
                operation = _activeOperation;
            }

            try
            {
                operation?.Cancel(throwOnFirstException: false);
            }
            catch (AggregateException)
            {
            }
        }

        private Result CancellationResult(UIScreenKey screen)
        {
            lock (_stateGate)
            {
                return _isDisposed
                    ? Result.Failure(UIRouterErrors.RouterDisposed(screen))
                    : Result.Failure(UIRouterErrors.OpenCancelled(screen));
            }
        }

        private static IReadOnlyList<UIScreenDiagnostic> Snapshot(List<NavigationEntry> entries)
        {
            var snapshot = new UIScreenDiagnostic[entries.Count];
            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                snapshot[index] = new UIScreenDiagnostic(entry.Lease.Screen, entry.Presentation, entry.Lifecycle);
            }

            return Array.AsReadOnly(snapshot);
        }

        private static bool Contains(List<NavigationEntry> entries, UIScreenKey screen)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                if (entries[index].Lease.Screen.Equals(screen))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsReference(List<NavigationEntry> entries, NavigationEntry candidate)
        {
            for (var index = 0; index < entries.Count; index++)
            {
                if (ReferenceEquals(entries[index], candidate))
                {
                    return true;
                }
            }

            return false;
        }

        private static void RememberFocus(NavigationEntry? entry)
        {
            if (entry?.Lease is IUIScreenNavigationLease lease)
            {
                lease.RememberFocus();
            }
        }

        private static void RestoreFocus(NavigationEntry? entry)
        {
            if (entry?.Lease is IUIScreenNavigationLease lease)
            {
                lease.RestoreFocus();
            }
        }

        private static void SetInputBlocked(NavigationEntry? entry, bool isBlocked)
        {
            if (entry?.Lease is IUIScreenNavigationLease lease)
            {
                lease.SetInputBlocked(isBlocked);
            }
        }

        private static async Task<Result> ReleaseEntriesAsync(
            List<NavigationEntry> entries,
            CancellationToken cancellationToken)
        {
            Result? firstFailure = null;
            for (var index = entries.Count - 1; index >= 0; index--)
            {
                var exited = await ExitAsync(entries[index], cancellationToken, UIScreenLifecycle.Disposed, UITransitionKind.Exit);
                if (!exited.IsSuccess && firstFailure == null)
                {
                    firstFailure = exited;
                }

                DisposeEntry(entries[index]);
            }

            return firstFailure ?? Result.Success();
        }

        private static void ReleaseEntries(List<NavigationEntry> entries)
        {
            for (var index = entries.Count - 1; index >= 0; index--)
            {
                DisposeEntry(entries[index]);
            }
        }

        private static void DisposeEntry(NavigationEntry entry)
        {
            entry.Lifecycle = UIScreenLifecycle.Disposed;
            Exception? scopeFailure = null;
            try
            {
                entry.Scope.Dispose();
            }
            catch (Exception exception)
            {
                scopeFailure = exception;
            }

            try
            {
                entry.Lease.Dispose();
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
            catch
            {
            }
        }

        private static async Task ReleaseLateViewAsync(Task<Result<IUIViewHandle>> createTask)
        {
            try
            {
                var result = await createTask;
                if (result.IsSuccess)
                {
                    result.Value?.Dispose();
                }
            }
            catch
            {
            }
        }

        private static void AddViewDiagnostics(List<NavigationEntry> entries, List<UIViewDiagnostic> views)
        {
            foreach (var entry in entries)
            {
                if (entry.Lease is UIViewNavigationLease lease)
                {
                    views.Add(lease.CreateDiagnostic(entry.Lifecycle));
                }
            }
        }

        private sealed class UIViewNavigationLease : IUIScreenNavigationLease
        {
            private IUIViewHandle? _view;
            private readonly UIScreenPresentation _presentation;
            private readonly IUITransitionDriver _transitionDriver;

            public UIViewNavigationLease(IUIViewHandle view, UIScreenPresentation presentation, IUITransitionDriver transitionDriver)
            {
                _view = view;
                _presentation = presentation;
                _transitionDriver = transitionDriver;
            }

            public UIScreenKey Screen => _view?.Screen ?? default;

            public async Task<Result> EnterAsync(CancellationToken cancellationToken)
            {
                return await RunAsync(UITransitionKind.Enter, cancellationToken);
            }

            public async Task<Result> ExitAsync(CancellationToken cancellationToken)
            {
                return await RunAsync(UITransitionKind.Exit, cancellationToken);
            }

            public void SetInputBlocked(bool isBlocked) => _view?.SetInputBlocked(isBlocked);

            public void RememberFocus() => _view?.RememberFocus();

            public void RestoreFocus() => _view?.RestoreFocus();

            public UIViewDiagnostic CreateDiagnostic(UIScreenLifecycle lifecycle) =>
                new UIViewDiagnostic(Screen, _presentation, lifecycle, _view == null);

            public void Dispose()
            {
                Interlocked.Exchange(ref _view, null)?.Dispose();
            }

            internal async Task<Result> RunAsync(UITransitionKind kind, CancellationToken cancellationToken)
            {
                var view = _view;
                if (view == null)
                {
                    return Result.Failure(UIRouterErrors.OpenFailed(default, "The view has been released."));
                }

                try
                {
                    var result = await _transitionDriver.RunAsync(
                        view,
                        new UITransitionContext(view.Screen, _presentation, kind),
                        cancellationToken);
                    return result.IsSuccess
                        ? Result.Success()
                        : Result.Failure(result.Error);
                }
                catch (OperationCanceledException)
                {
                    return Result.Failure(UIRouterErrors.OpenCancelled(view.Screen));
                }
                catch (Exception exception)
                {
                    return Result.Failure(UIRouterErrors.LifecycleFailed(view.Screen, kind.ToString(), exception.Message));
                }
            }
        }

        private sealed class NavigationEntry
        {
            public NavigationEntry(
                UIScreenScope scope,
                IUIScreenLease lease,
                UIScreenPresentation presentation)
            {
                Scope = scope;
                Lease = lease;
                Presentation = presentation;
                Lifecycle = UIScreenLifecycle.Opening;
            }

            public UIScreenScope Scope { get; }

            public IUIScreenLease Lease { get; }

            public UIScreenPresentation Presentation { get; }

            public UIScreenLifecycle Lifecycle { get; set; }
        }
    }
}
