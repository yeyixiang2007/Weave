#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;
using Weave.Gameplay;
using Weave.Kernel;
using Weave.Simulation;

namespace Weave.Gameplay.Adapters
{
    public sealed class SimulationGameplayRandom : IGameplayRandom
    {
        private readonly IRandomSource _source;
        public SimulationGameplayRandom(IRandomSource source) { _source = source ?? throw new ArgumentNullException(nameof(source)); }
        public int NextInt(int exclusiveMax)
        {
            if (exclusiveMax <= 0) throw new ArgumentOutOfRangeException(nameof(exclusiveMax));
            return _source.NextInt32(0, exclusiveMax);
        }
    }

    public static class SimulationGameplayContext
    {
        public static GameplayContext Create(SimulationContext context, IRandomSource random)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            return new GameplayContext(context.Tick.Value, new SimulationGameplayRandom(random));
        }

        public static CommandApplication ToSimulationResult(GameplayCommandResult result)
        {
            return result.Disposition == GameplayCommandDisposition.Applied
                ? CommandApplication.Applied()
                : CommandApplication.Rejected(result.Reason);
        }
    }

    public sealed class SimulationGameplayExecution
    {
        internal SimulationGameplayExecution(CommandApplication application, IReadOnlyList<IGameplayEvent> events, int operations)
        {
            Application = application;
            Events = events;
            Operations = operations;
        }

        public CommandApplication Application { get; }
        public IReadOnlyList<IGameplayEvent> Events { get; }
        public int Operations { get; }
    }

    public sealed class SimulationGameplayRunner<TState, TCommand>
        where TState : class
        where TCommand : ICommand
    {
        private readonly GameplayKernel<TState, TCommand> _kernel;
        private readonly RandomStreamName _randomStream;
        private readonly Func<TickPhase, GameplayPhaseId> _phaseMap;

        public SimulationGameplayRunner(
            GameplayKernel<TState, TCommand> kernel,
            RandomStreamName randomStream,
            Func<TickPhase, GameplayPhaseId>? phaseMap = null)
        {
            _kernel = kernel ?? throw new ArgumentNullException(nameof(kernel));
            _randomStream = randomStream;
            _phaseMap = phaseMap ?? DefaultPhaseMap;
        }

        public SimulationGameplayExecution ApplyCommand(TState state, TCommand command, SimulationContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var random = context.RandomStreams.GetStream(_randomStream, context.Session.Seed);
            var execution = _kernel.Execute(state, command, SimulationGameplayContext.Create(context, random));
            return new SimulationGameplayExecution(
                SimulationGameplayContext.ToSimulationResult(execution.Result),
                execution.Events,
                execution.Operations);
        }

        public GameplayPhaseResult AdvancePhase(TState state, TickPhase phase, SimulationContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            var random = context.RandomStreams.GetStream(_randomStream, context.Session.Seed);
            return _kernel.Advance(state, _phaseMap(phase), SimulationGameplayContext.Create(context, random));
        }

        private static GameplayPhaseId DefaultPhaseMap(TickPhase phase) =>
            new GameplayPhaseId(new ContentId("simulation." + phase.ToString().ToLowerInvariant()));
    }
}
