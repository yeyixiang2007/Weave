#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Gameplay
{
    public sealed class GameplayKernel<TState, TCommand> where TState : class where TCommand : ICommand
    {
        private readonly GameplayRegistry<TState> _registry;
        private readonly IGameplayStateAdapter<TState> _adapter;
        private readonly int _operationLimit;
        private readonly int _depthLimit;

        public GameplayKernel(GameplayRegistry<TState> registry, IGameplayStateAdapter<TState> adapter, int operationLimit = 512, int depthLimit = 32)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            if (operationLimit <= 0) throw new ArgumentOutOfRangeException(nameof(operationLimit));
            if (depthLimit <= 0) throw new ArgumentOutOfRangeException(nameof(depthLimit));
            _operationLimit = operationLimit;
            _depthLimit = depthLimit;
            _registry.Seal();
        }

        public GameplayExecution Execute(TState state, TCommand command, GameplayContext context)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (command == null) throw new ArgumentNullException(nameof(command));
            var transaction = CreateTransaction(state, context);
            var result = _registry.ExecuteCommand(transaction, command);
            if (transaction.IsFailed) result = GameplayCommandResult.Rejected(transaction.FailureReason);
            if (result.Disposition != GameplayCommandDisposition.Applied) return new GameplayExecution(result, EmptyEvents, transaction.Budget.ConsumedOperations);
            _adapter.Commit(state, transaction.Draft);
            return new GameplayExecution(result, transaction.Events.Events, transaction.Budget.ConsumedOperations);
        }

        public GameplayPhaseResult Advance(TState state, GameplayPhaseId phase, GameplayContext context)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var transaction = CreateTransaction(state, context);
            var result = _registry.ExecutePhase(transaction, phase);
            if (transaction.IsFailed) return GameplayPhaseResult.Rejected(transaction.FailureReason, transaction.Budget.ConsumedOperations);
            if (!result.Succeeded) return result;
            _adapter.Commit(state, transaction.Draft);
            return result;
        }

        private GameplayTransaction<TState> CreateTransaction(TState state, GameplayContext context) =>
            new GameplayTransaction<TState>(state, context, _registry, _adapter, new GameplayBudget(_operationLimit, _depthLimit));

        private static readonly IReadOnlyList<IGameplayEvent> EmptyEvents = Array.Empty<IGameplayEvent>();
    }
}
