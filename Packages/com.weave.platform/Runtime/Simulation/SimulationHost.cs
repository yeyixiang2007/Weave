#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Simulation
{
    public interface ISimulationRuleSet<TState, in TCommand>
        where TCommand : ICommand
    {
        TState CreateState(SimulationSession session);

        void Start(TState state, SimulationContext context);

        void Stop(TState state, SimulationContext context);

        CommandApplication ApplyCommand(TState state, TCommand command, SimulationContext context);

        void AdvancePhase(TState state, TickPhase phase, SimulationContext context);

        byte[] EncodeCanonicalState(TState state);

        TState CopyStateForSnapshot(TState state);
    }

    public interface ITransactionalSimulationRuleSet<TState>
    {
        void RestoreState(TState target, TState checkpoint);
    }

    public sealed class SimulationTransactionCheckpoint<TState>
    {
        internal SimulationTransactionCheckpoint(
            TState state,
            IEnumerable<Guid> commandIds,
            IEnumerable<string> idempotencyKeys,
            SimulationTick tick,
            TickPhase phase,
            long accumulatedTimeTicks,
            DeterministicRandomStreamsCheckpoint randomStreams)
        {
            State = state;
            CommandIds = new List<Guid>(commandIds).AsReadOnly();
            IdempotencyKeys = new List<string>(idempotencyKeys).AsReadOnly();
            Tick = tick;
            Phase = phase;
            AccumulatedTimeTicks = accumulatedTimeTicks;
            RandomStreams = randomStreams;
        }

        internal TState State { get; }
        internal IReadOnlyList<Guid> CommandIds { get; }
        internal IReadOnlyList<string> IdempotencyKeys { get; }
        internal SimulationTick Tick { get; }
        internal TickPhase Phase { get; }
        internal long AccumulatedTimeTicks { get; }
        internal DeterministicRandomStreamsCheckpoint RandomStreams { get; }
    }

    public sealed class SimulationContext
    {
        internal SimulationContext(SimulationSession session, DeterministicRandomStreams randomStreams)
        {
            Session = session;
            RandomStreams = randomStreams;
            Tick = new SimulationTick(0);
            Phase = TickPhase.CommandIngress;
        }

        public SimulationSession Session { get; }

        public SimulationTick Tick { get; internal set; }

        public TickPhase Phase { get; internal set; }

        public DeterministicRandomStreams RandomStreams { get; }
    }

    public sealed class SimulationHost<TState, TCommand>
        where TCommand : ICommand
    {
        private static readonly TickPhase[] PhaseOrder =
        {
            TickPhase.CommandIngress,
            TickPhase.ScheduledEffects,
            TickPhase.RuleEvaluation,
            TickPhase.DomainEvents,
            TickPhase.StateCommit,
            TickPhase.BackgroundSynchronization,
            TickPhase.SnapshotCapture
        };

        private readonly ISimulationRuleSet<TState, TCommand> _ruleSet;
        private readonly HashSet<Guid> _commandIds = new HashSet<Guid>();
        private readonly HashSet<string> _idempotencyKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly int _frameTickBudget;
        private readonly SingleWriterGuard _writer = new SingleWriterGuard();
        private long _accumulatedTimeTicks;

        public SimulationHost(ISimulationRuleSet<TState, TCommand> ruleSet, SimulationSession session, int frameTickBudget)
        {
            _ruleSet = ruleSet ?? throw new ArgumentNullException(nameof(ruleSet));
            if (frameTickBudget <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frameTickBudget));
            }

            Session = session;
            _frameTickBudget = frameTickBudget;
            Context = new SimulationContext(session, new DeterministicRandomStreams());
            State = _ruleSet.CreateState(session);
            if (State is null)
            {
                throw new InvalidOperationException("Rule set returned no initial state.");
            }


            Lifecycle = SimulationLifecycle.Created;
        }

        public SimulationSession Session { get; }

        public SimulationContext Context { get; }

        public TState State { get; }

        public SimulationLifecycle Lifecycle { get; private set; }

        public SimulationTick Tick => Context.Tick;

        public long TickDebt => _accumulatedTimeTicks / Session.TickInterval.Ticks;

        public void Start()
        {
            _writer.VerifyWriter();
            if (Lifecycle != SimulationLifecycle.Created)
            {
                throw new InvalidOperationException("Simulation can only start from the created state.");
            }

            _ruleSet.Start(State, Context);
            Lifecycle = SimulationLifecycle.Running;
        }

        public void Stop()
        {
            _writer.VerifyWriter();
            RequireRunning();
            _ruleSet.Stop(State, Context);
            Lifecycle = SimulationLifecycle.Stopped;
        }

        public CommandApplication Submit(TCommand command)
        {
            _writer.VerifyWriter();
            RequireRunning();
            if (command == null)
            {
                throw new ArgumentNullException(nameof(command));
            }

            var metadata = command.Metadata;
            var idempotencyIdentity = metadata.Source + "\n" + metadata.IdempotencyKey;
            if (_commandIds.Contains(metadata.CommandId.Value) || _idempotencyKeys.Contains(idempotencyIdentity))
            {
                return CommandApplication.Duplicate();
            }

            Context.Phase = TickPhase.CommandIngress;
            var result = _ruleSet.ApplyCommand(State, command, Context);
            if (result.Disposition == CommandDisposition.Applied)
            {
                _commandIds.Add(metadata.CommandId.Value);
                _idempotencyKeys.Add(idempotencyIdentity);
            }

            return result;
        }

        public FrameAdvanceResult AdvanceFrame(TimeSpan elapsed)
        {
            _writer.VerifyWriter();
            RequireRunning();
            if (elapsed < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(elapsed));
            }

            _accumulatedTimeTicks = checked(_accumulatedTimeTicks + elapsed.Ticks);
            var dueTicks = _accumulatedTimeTicks / Session.TickInterval.Ticks;
            var advanceCount = (int)Math.Min(dueTicks, _frameTickBudget);
            for (var tickIndex = 0; tickIndex < advanceCount; tickIndex++)
            {
                Context.Tick = Context.Tick.Next();
                foreach (var phase in PhaseOrder)
                {
                    Context.Phase = phase;
                    _ruleSet.AdvancePhase(State, phase, Context);
                }
            }

            _accumulatedTimeTicks -= advanceCount * Session.TickInterval.Ticks;
            return new FrameAdvanceResult(advanceCount, TickDebt, TimeSpan.FromTicks(_accumulatedTimeTicks));
        }

        public string ComputeStateHash()
        {
            _writer.VerifyWriter();
            RequireRunning();
            return StateHash.Compute(_ruleSet.EncodeCanonicalState(State));
        }

        public SimulationSnapshot<TState> CaptureSnapshot(Guid snapshotId, DateTimeOffset capturedAt)
        {
            _writer.VerifyWriter();
            RequireRunning();
            return new SimulationSnapshot<TState>(Tick, new Snapshot<TState>(
                snapshotId,
                Session.Version,
                capturedAt,
                ComputeStateHash(),
                _ruleSet.CopyStateForSnapshot(State)));
        }

        public SimulationTransactionCheckpoint<TState> CaptureTransactionCheckpoint()
        {
            _writer.VerifyWriter();
            RequireRunning();
            if (!(_ruleSet is ITransactionalSimulationRuleSet<TState>))
                throw new InvalidOperationException("The simulation rule set does not support transaction restoration.");
            return new SimulationTransactionCheckpoint<TState>(
                _ruleSet.CopyStateForSnapshot(State),
                _commandIds,
                _idempotencyKeys,
                Context.Tick,
                Context.Phase,
                _accumulatedTimeTicks,
                Context.RandomStreams.CaptureCheckpoint());
        }

        public void RestoreTransactionCheckpoint(SimulationTransactionCheckpoint<TState> checkpoint)
        {
            _writer.VerifyWriter();
            RequireRunning();
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            if (!(_ruleSet is ITransactionalSimulationRuleSet<TState> transactional))
                throw new InvalidOperationException("The simulation rule set does not support transaction restoration.");
            transactional.RestoreState(State, checkpoint.State);
            _commandIds.Clear();
            foreach (var commandId in checkpoint.CommandIds) _commandIds.Add(commandId);
            _idempotencyKeys.Clear();
            foreach (var idempotencyKey in checkpoint.IdempotencyKeys) _idempotencyKeys.Add(idempotencyKey);
            Context.Tick = checkpoint.Tick;
            Context.Phase = checkpoint.Phase;
            _accumulatedTimeTicks = checkpoint.AccumulatedTimeTicks;
            Context.RandomStreams.RestoreCheckpoint(checkpoint.RandomStreams);
        }

        private void RequireRunning()
        {
            if (Lifecycle != SimulationLifecycle.Running)
            {
                throw new InvalidOperationException("Simulation is not running.");
            }
        }
    }
}
