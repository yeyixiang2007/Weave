#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.UI;
using Weave.UI;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatFlowCoordinator : IReferenceCombatFlowActions, IDisposable
    {
        private static readonly EntityId Attacker = new EntityId(10);

        private readonly object _gate = new object();
        private readonly ReferenceCombatState _state;
        private readonly IReferenceCombatOverviewCommands _commands;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private UIRouter? _router;
        private ReferenceCombatDetailsPageViewModel? _activeDetails;
        private StrikeConfirmationViewModel? _activeConfirmation;
        private Task _pendingNavigation = Task.CompletedTask;
        private Error? _lastNavigationError;
        private bool _isGameplayInputBlocked;
        private bool _isDisposed;

        public event Action<bool>? GameplayInputBlockedChanged;

        public ReferenceCombatFlowCoordinator(
            ReferenceCombatApplication application,
            ReferenceCombatOverviewCommandGateway commands)
        {
            _state = (application ?? throw new ArgumentNullException(nameof(application))).Host.State;
            _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        }

        public Task PendingNavigation
        {
            get
            {
                lock (_gate)
                {
                    return _pendingNavigation;
                }
            }
        }

        public Error? LastNavigationError
        {
            get
            {
                lock (_gate)
                {
                    return _lastNavigationError;
                }
            }
        }

        public UINavigationDiagnostics? Diagnostics
        {
            get
            {
                lock (_gate)
                {
                    return _router?.Diagnostics;
                }
            }
        }

        public void Bind(UIRouter router)
        {
            if (router == null)
            {
                throw new ArgumentNullException(nameof(router));
            }

            lock (_gate)
            {
                ThrowIfDisposed();
                if (_router != null && !ReferenceEquals(_router, router))
                {
                    throw new InvalidOperationException("Reference combat navigation is already bound.");
                }

                _router = router;
                _lastNavigationError = null;
            }
        }

        public void Unbind(UIRouter router)
        {
            lock (_gate)
            {
                if (!ReferenceEquals(_router, router))
                {
                    return;
                }

                _router = null;
                _activeDetails = null;
                _activeConfirmation = null;
            }
        }

        public void RefreshActiveDetails()
        {
            ReferenceCombatDetailsPageViewModel? details;
            lock (_gate)
            {
                details = _activeDetails;
            }

            details?.Refresh(_state);
        }

        public void RequestCombatantDetails(EntityId combatantId)
        {
            var router = RequireRouter();
            var details = new ReferenceCombatDetailsPageViewModel(Attacker, combatantId, this);
            details.Refresh(_state);
            Track(OpenDetailsAsync(router, details));
        }

        public void RequestDetailsBack()
        {
            var router = RequireRouter();
            ReferenceCombatDetailsPageViewModel? details;
            lock (_gate)
            {
                details = _activeDetails;
                _activeDetails = null;
            }

            Track(CloseDetailsAsync(router, details));
        }

        public void RequestStrikeConfirmation(EntityId attacker, EntityId target)
        {
            var router = RequireRouter();
            var confirmation = new StrikeConfirmationViewModel(attacker, target, _commands, this);
            SetGameplayInputBlocked(true);
            Track(OpenConfirmationAsync(router, confirmation));
        }

        public void CompleteStrikeConfirmation(StrikeConfirmationResult result)
        {
            if (result == null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            var router = RequireRouter();
            StrikeConfirmationViewModel? confirmation;
            lock (_gate)
            {
                confirmation = _activeConfirmation;
                _activeConfirmation = null;
            }

            Track(CloseConfirmationAsync(router, confirmation));
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;
                _router = null;
                _activeDetails = null;
                _activeConfirmation = null;
            }

            _lifetime.Cancel();
            _lifetime.Dispose();
        }

        private async Task OpenDetailsAsync(
            UIRouter router,
            ReferenceCombatDetailsPageViewModel details)
        {
            var result = await router.PushAsync(
                new UIScreenRequest(ReferenceCombatDetailsUGUIScreenFactory.DetailsScreen, details),
                UIRoutePresencePolicy.Reject,
                _lifetime.Token);
            if (!result.IsSuccess)
            {
                details.Dispose();
                SetNavigationResult(result);
                return;
            }

            lock (_gate)
            {
                if (!_isDisposed && ReferenceEquals(_router, router))
                {
                    _activeDetails = details;
                }
            }

            SetNavigationResult(result);
        }

        private async Task CloseDetailsAsync(
            UIRouter router,
            ReferenceCombatDetailsPageViewModel? details)
        {
            var result = await router.PopAsync(_lifetime.Token);
            if (!result.IsSuccess && details != null)
            {
                lock (_gate)
                {
                    if (!_isDisposed && ReferenceEquals(_router, router) && _activeDetails == null)
                    {
                        _activeDetails = details;
                    }
                }
            }

            SetNavigationResult(result);
        }

        private async Task OpenConfirmationAsync(
            UIRouter router,
            StrikeConfirmationViewModel confirmation)
        {
            Result result;
            try
            {
                result = await router.ShowModalAsync(
                    new UIScreenRequest(
                        ReferenceCombatStrikeConfirmationUGUIScreenFactory.ConfirmationScreen,
                        confirmation),
                    UIRoutePresencePolicy.Reject,
                    _lifetime.Token);
            }
            catch
            {
                confirmation.Dispose();
                SetGameplayInputBlocked(false);
                throw;
            }

            if (!result.IsSuccess)
            {
                confirmation.Dispose();
                SetGameplayInputBlocked(false);
                SetNavigationResult(result);
                return;
            }

            lock (_gate)
            {
                if (!_isDisposed && ReferenceEquals(_router, router))
                {
                    _activeConfirmation = confirmation;
                }
            }

            SetNavigationResult(result);
        }

        private async Task CloseConfirmationAsync(
            UIRouter router,
            StrikeConfirmationViewModel? confirmation)
        {
            var result = await router.CloseModalAsync(_lifetime.Token);
            if (!result.IsSuccess && confirmation != null)
            {
                lock (_gate)
                {
                    if (!_isDisposed && ReferenceEquals(_router, router) && _activeConfirmation == null)
                    {
                        _activeConfirmation = confirmation;
                    }
                }
            }
            else if (result.IsSuccess)
            {
                SetGameplayInputBlocked(false);
            }

            SetNavigationResult(result);
        }

        private void SetGameplayInputBlocked(bool isBlocked)
        {
            Action<bool>? changed;
            lock (_gate)
            {
                if (_isGameplayInputBlocked == isBlocked)
                {
                    return;
                }

                _isGameplayInputBlocked = isBlocked;
                changed = GameplayInputBlockedChanged;
            }

            changed?.Invoke(isBlocked);
        }

        private UIRouter RequireRouter()
        {
            lock (_gate)
            {
                ThrowIfDisposed();
                return _router
                    ?? throw new InvalidOperationException("Reference combat navigation is unavailable.");
            }
        }

        private void Track(Task navigation)
        {
            lock (_gate)
            {
                _pendingNavigation = navigation;
            }

            _ = ObserveAsync(navigation);
        }

        private async Task ObserveAsync(Task navigation)
        {
            try
            {
                await navigation;
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                UnityEngine.Debug.LogError("Reference combat navigation failed: " + exception.Message);
            }
        }

        private void SetNavigationResult(Result result)
        {
            lock (_gate)
            {
                _lastNavigationError = result.IsSuccess ? null : result.Error;
            }

            if (!result.IsSuccess && !_lifetime.IsCancellationRequested)
            {
                UnityEngine.Debug.LogError(result.Error.Message);
            }
        }

        private void ThrowIfDisposed()
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(ReferenceCombatFlowCoordinator));
            }
        }
    }
}
