#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.InputSystem;
using Weave.Application;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Presentation;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.Presentation;
using Weave.ReferenceCombat.UI;
using Weave.Resources;
using Weave.Simulation;
using Weave.UI;
using Weave.Unity.Adapter;
using Weave.Unity.Bootstrap;
using Weave.Unity.Input;
using Weave.Unity.Presentation;
using Weave.Unity.SceneFlow;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatOverviewCommandGateway : IReferenceCombatOverviewCommands
    {
        private IInputCommandSink? _sink;
        private long _commandSequence;

        public void Bind(IInputCommandSink sink)
        {
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        }

        public void Unbind(IInputCommandSink sink)
        {
            if (ReferenceEquals(_sink, sink))
            {
                _sink = null;
            }
        }

        public void RequestStrike(EntityId attacker, EntityId target)
        {
            var sink = _sink ?? throw new InvalidOperationException("Reference combat input is unavailable.");
            sink.Submit(CreateStrikeCommand(attacker, target));
        }

        public StrikeCommand CreateStrikeCommand(EntityId attacker, EntityId target)
        {
            var sequence = Interlocked.Increment(ref _commandSequence);
            var identifierBytes = new byte[16];
            BitConverter.GetBytes(sequence).CopyTo(identifierBytes, 0);
            var identifier = new Guid(identifierBytes);
            return new StrikeCommand(
                new CommandMetadata(
                    new CommandId(identifier),
                    new CorrelationId(identifier),
                    "unity.input",
                    "reference-combat.strike."
                    + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                attacker,
                target,
                12);
        }
    }

    public sealed class ReferenceCombatInputFrameSystem : IInputCommandSink, IWeaveFrameSystem
    {
        private readonly Queue<ReferenceCombatCommand> _pending = new Queue<ReferenceCombatCommand>();
        private readonly ReferenceCombatApplication _application;
        private readonly IMainThreadDispatcher _mainThreadDispatcher;

        public ReferenceCombatInputFrameSystem(
            ReferenceCombatApplication application,
            IMainThreadDispatcher mainThreadDispatcher)
        {
            _application = application ?? throw new ArgumentNullException(nameof(application));
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
        }

        public WeaveFramePhase Phase => WeaveFramePhase.EarlyInput;

        public Error? LastRejection { get; private set; }

        public void Submit(ICommand command)
        {
            _mainThreadDispatcher.VerifyAccess();
            if (!(command is ReferenceCombatCommand combatCommand))
            {
                throw new ArgumentException("Reference combat input requires a combat command.", nameof(command));
            }

            _pending.Enqueue(combatCommand);
        }

        public void Execute(WeaveFrameContext context)
        {
            _mainThreadDispatcher.VerifyAccess();
            while (_pending.Count > 0)
            {
                var command = _pending.Dequeue();
                Result<CommandExecutionReceipt> result;
                if (command is StrikeCommand strike)
                {
                    result = _application.Execute(strike);
                }
                else if (command is ApplyStatusCommand status)
                {
                    result = _application.Execute(status);
                }
                else
                {
                    throw new InvalidOperationException("Reference combat input produced an unsupported command.");
                }

                LastRejection = result.IsSuccess ? null : result.Error;
            }
        }
    }

    public sealed class ReferenceCombatEventCommitSystem : IWeaveFrameSystem, ICommittedEventFeed<CombatEvent>
    {
        private readonly ReferenceCombatState _state;
        private IReadOnlyList<CommittedEvent<CombatEvent>> _committed = Array.Empty<CommittedEvent<CombatEvent>>();

        public ReferenceCombatEventCommitSystem(ReferenceCombatState state)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public WeaveFramePhase Phase => WeaveFramePhase.EventCommit;

        public void Execute(WeaveFrameContext context)
        {
            var events = _state.Events;
            var snapshot = new CommittedEvent<CombatEvent>[events.Count];
            for (var index = 0; index < events.Count; index++)
            {
                snapshot[index] = new CommittedEvent<CombatEvent>(events[index].Sequence, events[index]);
            }

            _committed = snapshot;
        }

        public IReadOnlyList<CommittedEvent<CombatEvent>> ReadCommittedEvents() => _committed;
    }

    public sealed class ReferenceCombatOverviewRefreshSystem : IWeaveFrameSystem
    {
        private readonly ReferenceCombatState _state;
        private readonly ReferenceCombatOverviewPageViewModel _viewModel;
        private readonly ReferenceCombatFlowCoordinator _flow;

        public ReferenceCombatOverviewRefreshSystem(
            ReferenceCombatState state,
            ReferenceCombatOverviewPageViewModel viewModel,
            ReferenceCombatFlowCoordinator flow)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        public WeaveFramePhase Phase => WeaveFramePhase.LatePresentation;

        public void Execute(WeaveFrameContext context)
        {
            _viewModel.Refresh(_state);
            _flow.RefreshActiveDetails();
        }
    }

    public sealed class ReferenceCombatRuntimeCoordinator : IBootstrapRuntime, IDisposable, ITickDebtObserver
    {
        private static readonly InputContextId GameplayContext = new InputContextId("gameplay");
        private static readonly InputActionId StrikeAction = new InputActionId("strike");
        private static readonly SceneRoute ArenaRoute = new SceneRoute("ReferenceCombatArena");
        private static readonly TimeSpan ArenaLoadTimeout = TimeSpan.FromSeconds(10);

        private readonly ReferenceCombatApplication _application;
        private readonly ReferenceCombatCheckpointSystem _checkpoints;
        private readonly IMainThreadDispatcher _mainThreadDispatcher;
        private readonly UnityUnscaledTimeDriver _driver;
        private readonly InputSystemActionAdapter _inputSystem;
        private readonly ReferenceCombatInputBindingService _inputBindings;
        private readonly ReferenceCombatCueSink _cueSink;
        private readonly UnityAudioBackend _audio;
        private readonly UnityVfxBackend _vfx;
        private readonly IAssetProvider _assetProvider;
        private readonly SceneFlowCoordinator _sceneFlow;
        private readonly ReferenceCombatOverviewCommandGateway _overviewCommands;
        private readonly ReferenceCombatOverviewPageViewModel _overviewViewModel;
        private readonly ReferenceCombatFlowCoordinator _flow;
        private readonly IUIScreenBackend _screenBackend;
        private readonly IUIViewFactory _viewFactory;
        private readonly IUITransitionDriver _transitionDriver;
        private InputActionMap? _actionMap;
        private PresentationFrameSystem<CombatEvent, CombatPresentationCue>? _presentation;
        private WeavePlayerLoop? _playerLoop;
        private ReferenceCombatInputFrameSystem? _inputFrameSystem;
        private InputCommandAdapter? _inputCommands;
        private UIRouter? _uiRouter;
        private Task? _overviewOpen;
        private bool _isStarted;
        private bool _isDisposed;

        public ReferenceCombatRuntimeCoordinator(
            ReferenceCombatApplication application,
            ReferenceCombatCheckpointSystem checkpoints,
            IMainThreadDispatcher mainThreadDispatcher,
            UnityUnscaledTimeDriver driver,
            InputSystemActionAdapter inputSystem,
            ReferenceCombatInputBindingService inputBindings,
            ReferenceCombatCueSink cueSink,
            UnityAudioBackend audio,
            UnityVfxBackend vfx,
            IAssetProvider assetProvider,
            SceneFlowCoordinator sceneFlow,
            ReferenceCombatOverviewCommandGateway overviewCommands,
            ReferenceCombatOverviewPageViewModel overviewViewModel,
            ReferenceCombatFlowCoordinator flow,
            IUIScreenBackend screenBackend,
            IUIViewFactory viewFactory,
            IUITransitionDriver transitionDriver)
        {
            _application = application ?? throw new ArgumentNullException(nameof(application));
            _checkpoints = checkpoints ?? throw new ArgumentNullException(nameof(checkpoints));
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
            _driver = driver ?? throw new ArgumentNullException(nameof(driver));
            _inputSystem = inputSystem ?? throw new ArgumentNullException(nameof(inputSystem));
            _inputBindings = inputBindings ?? throw new ArgumentNullException(nameof(inputBindings));
            _cueSink = cueSink ?? throw new ArgumentNullException(nameof(cueSink));
            _audio = audio ?? throw new ArgumentNullException(nameof(audio));
            _vfx = vfx ?? throw new ArgumentNullException(nameof(vfx));
            _assetProvider = assetProvider ?? throw new ArgumentNullException(nameof(assetProvider));
            _sceneFlow = sceneFlow ?? throw new ArgumentNullException(nameof(sceneFlow));
            _overviewCommands = overviewCommands ?? throw new ArgumentNullException(nameof(overviewCommands));
            _overviewViewModel = overviewViewModel ?? throw new ArgumentNullException(nameof(overviewViewModel));
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _screenBackend = screenBackend ?? throw new ArgumentNullException(nameof(screenBackend));
            _viewFactory = viewFactory ?? throw new ArgumentNullException(nameof(viewFactory));
            _transitionDriver = transitionDriver ?? throw new ArgumentNullException(nameof(transitionDriver));
        }

        public TickDebtObservation LastTickDebt { get; private set; }

        public async ValueTask StartRuntimeAsync(CancellationToken cancellationToken)
        {
            if (_isDisposed)
            {
                throw new ObjectDisposedException(nameof(ReferenceCombatRuntimeCoordinator));
            }
            if (_isStarted)
            {
                return;
            }

            _mainThreadDispatcher.VerifyAccess();
            cancellationToken.ThrowIfCancellationRequested();
            _isStarted = true;
            await _checkpoints.RestoreAsync(cancellationToken);
            var arenaEntry = await _sceneFlow.EnterAsync(
                ArenaRoute,
                ArenaLoadTimeout,
                cancellationToken);
            if (!arenaEntry.IsSuccess)
            {
                _isStarted = false;
                throw new InvalidOperationException(arenaEntry.Error.Message);
            }

            var preloaded = await _assetProvider.PreloadScopeAsync(
                new[]
                {
                    ReferenceCombatStrikeImpactContent.Audio,
                    ReferenceCombatStrikeImpactContent.Vfx,
                    ReferenceCombatViewContent.Details,
                    ReferenceCombatViewContent.Confirmation
                },
                cancellationToken,
                TimeSpan.FromSeconds(10));
            if (!preloaded.IsSuccess)
            {
                throw new InvalidOperationException(preloaded.Error.Message);
            }

            var preloadOwnership = _sceneFlow.OwnActive(ArenaRoute, preloaded.Value);
            if (!preloadOwnership.IsSuccess)
            {
                throw new InvalidOperationException(preloadOwnership.Error.Message);
            }

            _inputFrameSystem = new ReferenceCombatInputFrameSystem(_application, _mainThreadDispatcher);
            _overviewCommands.Bind(_inputFrameSystem);
            var inputAdapter = CreateInputAdapter(_inputFrameSystem);
            _inputCommands = inputAdapter;
            _flow.GameplayInputBlockedChanged += HandleGameplayInputBlocked;
            var committedEvents = new ReferenceCombatEventCommitSystem(_application.Host.State);
            var presenter = new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                new ReferenceCombatPresentationMapper(),
                _cueSink);
            _presentation = new PresentationFrameSystem<CombatEvent, CombatPresentationCue>(
                committedEvents,
                presenter,
                _mainThreadDispatcher);
            var simulation = new SimulationFrameSystem(
                new SimulationHostFrameAdvancer<ReferenceCombatState, ReferenceCombatCommand>(_application.Host),
                this);
            _playerLoop = new WeavePlayerLoop(new IWeaveFrameSystem[]
            {
                _inputFrameSystem,
                simulation,
                committedEvents,
                _presentation,
                _audio,
                _vfx,
                new ReferenceCombatOverviewRefreshSystem(
                    _application.Host.State,
                    _overviewViewModel,
                    _flow),
                _checkpoints
            }, _mainThreadDispatcher);
            _actionMap = ReferenceCombatInputBindingService.CreateActionMap();
            _inputBindings.Initialize(_actionMap);
            _inputSystem.Initialize(inputAdapter, _actionMap, GameplayContext);
            _driver.Bind(_playerLoop);
            _overviewViewModel.Refresh(_application.Host.State);
            var catalog = new UIScreenCatalog(new[]
            {
                new UIScreenDefinition(
                    ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                    RequiredPageCapabilities()),
                new UIScreenDefinition(
                    ReferenceCombatDetailsUGUIScreenFactory.DetailsScreen,
                    RequiredPageCapabilities(),
                    ReferenceCombatViewContent.Details),
                new UIScreenDefinition(
                    ReferenceCombatStrikeConfirmationUGUIScreenFactory.ConfirmationScreen,
                    RequiredPageCapabilities(),
                    ReferenceCombatViewContent.Confirmation)
            });
            var router = UIRouter.Create(catalog, _screenBackend, _viewFactory, _transitionDriver);
            if (!router.IsSuccess)
            {
                throw new InvalidOperationException(router.Error.Message);
            }

            _uiRouter = router.Value;
            _flow.Bind(router.Value);
            _overviewOpen = OpenOverviewAsync(cancellationToken);
            await _overviewOpen;
        }

        private static UIBackendCapability[] RequiredPageCapabilities()
        {
            return new[]
            {
                UIBackendCapabilities.DataBinding,
                UIBackendCapabilities.TextRendering,
                UIBackendCapabilities.FocusNavigation,
                UIBackendCapabilities.PointerInput,
                UIBackendCapabilities.GamepadInput,
                UIBackendCapabilities.ReducedMotion,
                UIBackendCapabilities.BidirectionalLayout
            };
        }

        public void Observe(TickDebtObservation observation)
        {
            LastTickDebt = observation;
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
            StopRuntime();
        }

        public void StopRuntime()
        {
            if (!_isStarted)
            {
                return;
            }

            _mainThreadDispatcher.VerifyAccess();
            _isStarted = false;
            var router = _uiRouter;
            if (router != null)
            {
                _flow.Unbind(router);
                router.Dispose();
            }

            _uiRouter = null;
            _overviewOpen = null;
            if (_inputFrameSystem != null)
            {
                _overviewCommands.Unbind(_inputFrameSystem);
                _inputFrameSystem = null;
            }
            _flow.GameplayInputBlockedChanged -= HandleGameplayInputBlocked;
            _inputCommands = null;
            _sceneFlow.Exit();
            _inputSystem.Shutdown();
            _inputBindings.Dispose();
            if (_playerLoop != null)
            {
                _driver.Unbind(_playerLoop);
            }

            _presentation?.Dispose();
            _checkpoints.Dispose();
            _cueSink.Dispose();
            _audio.Dispose();
            _vfx.Dispose();
            _actionMap?.Dispose();
            _actionMap = null;
            _presentation = null;
            _playerLoop = null;
            if (_application.Host.Lifecycle == SimulationLifecycle.Running)
            {
                _application.Host.Stop();
            }
        }

        private InputCommandAdapter CreateInputAdapter(ReferenceCombatInputFrameSystem inputSystem)
        {
            var map = new InputCommandMap();
            map.Register(new InputBinding<StrikeCommand>(
                GameplayContext,
                StrikeAction,
                Weave.Unity.Input.InputActionPhase.Performed,
                null,
                _ => _overviewCommands.CreateStrikeCommand(new EntityId(10), new EntityId(20))));
            return new InputCommandAdapter(map, inputSystem, GameplayContext, true);
        }

        private void HandleGameplayInputBlocked(bool isBlocked)
        {
            _mainThreadDispatcher.VerifyAccess();
            _inputCommands?.SetContextActive(!isBlocked);
        }

        private async Task OpenOverviewAsync(CancellationToken cancellationToken)
        {
            var router = _uiRouter;
            if (router == null)
            {
                return;
            }

            var opened = await router.PushAsync(
                new UIScreenRequest(
                    ReferenceCombatOverviewUGUIScreenFactory.OverviewScreen,
                    _overviewViewModel),
                UIRoutePresencePolicy.Reject,
                cancellationToken);
            if (!opened.IsSuccess && _uiRouter != null)
            {
                throw new InvalidOperationException(opened.Error.Message);
            }
        }
    }
}
