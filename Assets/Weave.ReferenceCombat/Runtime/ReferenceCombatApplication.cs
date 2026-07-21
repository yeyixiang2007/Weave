#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Weave.Application;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Replay;
using Weave.Simulation;

namespace Weave.ReferenceCombat
{
    public sealed class ReferenceCombatApplication
    {
        private readonly SessionCoordinator _session;

        private ReferenceCombatApplication(
            SimulationHost<ReferenceCombatState, ReferenceCombatCommand> host,
            SessionCoordinator session,
            ReferenceCombatReplaySink replaySink)
        {
            Host = host;
            _session = session;
            ReplaySink = replaySink;
        }

        public SimulationHost<ReferenceCombatState, ReferenceCombatCommand> Host { get; }

        public ReferenceCombatReplaySink ReplaySink { get; }

        public Result<CommandExecutionReceipt> Execute<TCommand>(TCommand command)
            where TCommand : ReferenceCombatCommand => _session.Execute(command);

        public ReferenceCombatSaveData CaptureSaveData()
        {
            var combatants = new List<SavedCombatant>();
            foreach (var pair in Host.State.Combatants)
            {
                combatants.Add(new SavedCombatant(pair.Key, pair.Value.Health));
            }

            var effects = new List<SavedStatusEffect>();
            foreach (var effect in Host.State.Effects)
            {
                effects.Add(new SavedStatusEffect(
                    effect.DefinitionId,
                    effect.Source,
                    effect.Target,
                    effect.Stacks,
                    effect.RemainingTicks));
            }

            return new ReferenceCombatSaveData(Host.State.NextEventSequence, combatants, effects);
        }

        public void RestoreSaveData(ReferenceCombatSaveData save)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (!save.TryValidate(out var code, out var message))
                throw new InvalidOperationException(code + ": " + message);
            var restored = new ReferenceCombatState { NextEventSequence = save.NextEventSequence };
            foreach (var combatant in save.Combatants)
            {
                restored.AddCombatant(combatant.Id, combatant.Health);
            }

            foreach (var effect in save.Effects)
            {
                restored.AddEffect(new ActiveStatusEffect(
                    effect.DefinitionId,
                    effect.Source,
                    effect.Target,
                    effect.Stacks,
                    effect.RemainingTicks));
            }

            Host.State.ReplaceWith(restored);
        }

        public static ReferenceCombatApplication Create(
            ReferenceCombatRuleSet ruleSet,
            SimulationSession session,
            int frameBudget = 32,
            IReplayCoordinator? replayCoordinator = null)
        {
            var host = new SimulationHost<ReferenceCombatState, ReferenceCombatCommand>(ruleSet, session, frameBudget);
            host.Start();
            var dispatcher = new CommandDispatcher();
            dispatcher.Register(new StrikeApplicationHandler(host));
            dispatcher.Register(new StatusApplicationHandler(host));
            var replayRegistry = Headless.ReferenceCombatHeadlessRunner.CreateReplayRegistry();
            var sink = new ReferenceCombatReplaySink(host, replayRegistry);
            var receipts = new InMemoryCommandReceiptStore();
            var coordinator = new SessionCoordinator(
                dispatcher,
                new CheckpointTransactionBoundary(new ITransactionParticipant[]
                {
                    new ReferenceCombatSimulationTransactionParticipant(host),
                    sink,
                    receipts
                }),
                replayCoordinator ?? new ReplayCoordinator(sink),
                receipts);
            return new ReferenceCombatApplication(host, coordinator, sink);
        }

        private sealed class ReferenceCombatSimulationTransactionParticipant : ITransactionParticipant
        {
            private readonly SimulationHost<ReferenceCombatState, ReferenceCombatCommand> _host;

            public ReferenceCombatSimulationTransactionParticipant(
                SimulationHost<ReferenceCombatState, ReferenceCombatCommand> host)
            {
                _host = host ?? throw new ArgumentNullException(nameof(host));
            }

            public ITransactionCheckpoint CaptureCheckpoint() =>
                new SimulationCheckpoint(_host.CaptureTransactionCheckpoint());

            public void RestoreCheckpoint(ITransactionCheckpoint checkpoint)
            {
                if (!(checkpoint is SimulationCheckpoint simulationCheckpoint))
                    throw new ArgumentException("Reference combat simulation checkpoint type is invalid.", nameof(checkpoint));
                _host.RestoreTransactionCheckpoint(simulationCheckpoint.Checkpoint);
            }

            private sealed class SimulationCheckpoint : ITransactionCheckpoint
            {
                public SimulationCheckpoint(SimulationTransactionCheckpoint<ReferenceCombatState> checkpoint)
                {
                    Checkpoint = checkpoint;
                }

                public SimulationTransactionCheckpoint<ReferenceCombatState> Checkpoint { get; }
            }
        }

        private sealed class StrikeApplicationHandler : ICommandHandler<StrikeCommand>
        {
            private readonly SimulationHost<ReferenceCombatState, ReferenceCombatCommand> _host;

            public StrikeApplicationHandler(SimulationHost<ReferenceCombatState, ReferenceCombatCommand> host) => _host = host;

            public Result Handle(StrikeCommand command, CancellationToken cancellationToken) => Apply(_host, command);
        }

        private sealed class StatusApplicationHandler : ICommandHandler<ApplyStatusCommand>
        {
            private readonly SimulationHost<ReferenceCombatState, ReferenceCombatCommand> _host;

            public StatusApplicationHandler(SimulationHost<ReferenceCombatState, ReferenceCombatCommand> host) => _host = host;

            public Result Handle(ApplyStatusCommand command, CancellationToken cancellationToken) => Apply(_host, command);
        }

        private static Result Apply(
            SimulationHost<ReferenceCombatState, ReferenceCombatCommand> host,
            ReferenceCombatCommand command)
        {
            var application = host.Submit(command);
            return application.Disposition == CommandDisposition.Applied
                ? Result.Success()
                : Result.Failure(new Error(
                    "reference-combat.command." + application.Disposition.ToString().ToLowerInvariant(),
                    ErrorCategory.Validation,
                    application.Reason,
                    false));
        }
    }

    public sealed class ReferenceCombatReplaySink : IReplayCommandSink, ITransactionParticipant
    {
        private readonly SimulationHost<ReferenceCombatState, ReferenceCombatCommand> _host;
        private readonly ReplayCommandRegistry _registry;
        private readonly List<ReplayCommandEnvelope> _commands = new List<ReplayCommandEnvelope>();

        internal ReferenceCombatReplaySink(
            SimulationHost<ReferenceCombatState, ReferenceCombatCommand> host,
            ReplayCommandRegistry registry)
        {
            _host = host;
            _registry = registry;
        }

        public IReadOnlyList<ReplayCommandEnvelope> Commands => _commands.AsReadOnly();

        public Result Append(ICommand command, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _commands.Add(_registry.Encode(_host.Tick.Value, command));
            return Result.Success();
        }

        public ITransactionCheckpoint CaptureCheckpoint() => new ReplayCheckpoint(_commands.Count);

        public void RestoreCheckpoint(ITransactionCheckpoint checkpoint)
        {
            if (!(checkpoint is ReplayCheckpoint replayCheckpoint))
                throw new ArgumentException("Reference combat replay checkpoint type is invalid.", nameof(checkpoint));
            if (replayCheckpoint.CommandCount < 0 || replayCheckpoint.CommandCount > _commands.Count)
                throw new InvalidOperationException("Reference combat replay checkpoint is outside the current stream.");
            if (_commands.Count > replayCheckpoint.CommandCount)
            {
                _commands.RemoveRange(
                    replayCheckpoint.CommandCount,
                    _commands.Count - replayCheckpoint.CommandCount);
            }
        }

        private sealed class ReplayCheckpoint : ITransactionCheckpoint
        {
            public ReplayCheckpoint(int commandCount)
            {
                CommandCount = commandCount;
            }

            public int CommandCount { get; }
        }
    }
}
