#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer.Unity;
using Weave.Application;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Presentation;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.Presentation;
using Weave.Simulation;
using Weave.Unity.Adapter;
using Weave.Unity.Input;
using Weave.Unity.Presentation;
using Weave.Unity.SceneFlow;

namespace Weave.Product.Composition
{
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

    public sealed class ReferenceCombatCueView : MonoBehaviour, IPresentationCueSink<CombatPresentationCue>
    {
        public bool HasCue { get; private set; }

        public CombatPresentationCue LastCue { get; private set; }

        public void Present(CombatPresentationCue cue)
        {
            HasCue = true;
            LastCue = cue;
        }

        private void OnGUI()
        {
            if (!HasCue)
            {
                return;
            }

            var content = LastCue.Kind + "  " + LastCue.Magnitude;
            GUI.Label(new Rect(24f, 24f, 320f, 32f), content);
        }
    }

    public sealed class ReferenceCombatRuntimeCoordinator : IStartable, IDisposable, ITickDebtObserver
    {
        private static readonly InputContextId GameplayContext = new InputContextId("gameplay");
        private static readonly InputActionId StrikeAction = new InputActionId("strike");

        private readonly ReferenceCombatApplication _application;
        private readonly IMainThreadDispatcher _mainThreadDispatcher;
        private readonly UnityUnscaledTimeDriver _driver;
        private readonly InputSystemActionAdapter _inputSystem;
        private readonly ReferenceCombatCueView _cueView;
        private readonly SceneFlowCoordinator _sceneFlow;
        private InputActionMap? _actionMap;
        private PresentationFrameSystem<CombatEvent, CombatPresentationCue>? _presentation;
        private WeavePlayerLoop? _playerLoop;
        private long _commandSequence;

        public ReferenceCombatRuntimeCoordinator(
            ReferenceCombatApplication application,
            IMainThreadDispatcher mainThreadDispatcher,
            UnityUnscaledTimeDriver driver,
            InputSystemActionAdapter inputSystem,
            ReferenceCombatCueView cueView,
            SceneFlowCoordinator sceneFlow)
        {
            _application = application ?? throw new ArgumentNullException(nameof(application));
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
            _driver = driver ?? throw new ArgumentNullException(nameof(driver));
            _inputSystem = inputSystem ?? throw new ArgumentNullException(nameof(inputSystem));
            _cueView = cueView ?? throw new ArgumentNullException(nameof(cueView));
            _sceneFlow = sceneFlow ?? throw new ArgumentNullException(nameof(sceneFlow));
        }

        public TickDebtObservation LastTickDebt { get; private set; }

        public void Start()
        {
            _mainThreadDispatcher.VerifyAccess();
            var inputSystem = new ReferenceCombatInputFrameSystem(_application, _mainThreadDispatcher);
            var inputAdapter = CreateInputAdapter(inputSystem);
            var committedEvents = new ReferenceCombatEventCommitSystem(_application.Host.State);
            var presenter = new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                new ReferenceCombatPresentationMapper(),
                _cueView);
            _presentation = new PresentationFrameSystem<CombatEvent, CombatPresentationCue>(
                committedEvents,
                presenter,
                _mainThreadDispatcher);
            var simulation = new SimulationFrameSystem(
                new SimulationHostFrameAdvancer<ReferenceCombatState, ReferenceCombatCommand>(_application.Host),
                this);
            _playerLoop = new WeavePlayerLoop(new IWeaveFrameSystem[]
            {
                inputSystem,
                simulation,
                committedEvents,
                _presentation
            }, _mainThreadDispatcher);
            _actionMap = new InputActionMap("gameplay");
            _actionMap.AddAction("strike", InputActionType.Button, "<Keyboard>/space");
            _inputSystem.Initialize(inputAdapter, _actionMap, GameplayContext);
            _driver.Bind(_playerLoop);
        }

        public void Observe(TickDebtObservation observation)
        {
            LastTickDebt = observation;
        }

        public void Dispose()
        {
            _mainThreadDispatcher.VerifyAccess();
            _sceneFlow.Dispose();
            _inputSystem.Shutdown();
            if (_playerLoop != null)
            {
                _driver.Unbind(_playerLoop);
            }

            _presentation?.Dispose();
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
                _ => CreateStrikeCommand()));
            return new InputCommandAdapter(map, inputSystem, GameplayContext, true);
        }

        private StrikeCommand CreateStrikeCommand()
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
                new EntityId(10),
                new EntityId(20),
                12);
        }
    }
}
