#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Gameplay
{
    public sealed class GameplayRegistry<TState> where TState : class
    {
        private readonly Dictionary<ContentId, IOperationInvoker<TState>> _operations = new Dictionary<ContentId, IOperationInvoker<TState>>();
        private readonly Dictionary<ContentId, IOperationInvoker<TState>> _externalOperations = new Dictionary<ContentId, IOperationInvoker<TState>>();
        private readonly Dictionary<Type, ICommandInvoker<TState>> _commands = new Dictionary<Type, ICommandInvoker<TState>>();
        private readonly Dictionary<GameplayPhaseId, List<IGameplayPhaseRule<TState>>> _phaseRules = new Dictionary<GameplayPhaseId, List<IGameplayPhaseRule<TState>>>();
        private bool _sealed;

        public void AddModule(IGameplayModule<TState> module)
        {
            RequireMutable();
            if (module == null) throw new ArgumentNullException(nameof(module));
            module.Configure(this);
        }

        public void AddOperation<TArgs>(OperationKey<TArgs> key, IGameplayOperation<TState, TArgs> operation)
        {
            RequireMutable();
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            if (!_operations.TryAdd(key.Id, new OperationInvoker<TState, TArgs>(operation))) throw new InvalidOperationException("Gameplay operation identifiers must be unique.");
        }

        public void AddExternalOperation<TArgs>(ContentId key, IGameplayExternalOperation<TState, TArgs> operation)
        {
            RequireMutable();
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            if (!_externalOperations.TryAdd(key, new ExternalOperationInvoker<TState, TArgs>(operation))) throw new InvalidOperationException("External gameplay operation identifiers must be unique.");
        }

        public void AddCommand<TCommand>(IGameplayCommandRule<TState, TCommand> rule) where TCommand : ICommand
        {
            RequireMutable();
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (!_commands.TryAdd(typeof(TCommand), new CommandInvoker<TState, TCommand>(rule))) throw new InvalidOperationException("Gameplay command types must be unique.");
        }

        public void AddPhaseRule(GameplayPhaseId phase, IGameplayPhaseRule<TState> rule)
        {
            RequireMutable();
            if (rule == null) throw new ArgumentNullException(nameof(rule));
            if (!_phaseRules.TryGetValue(phase, out var rules)) _phaseRules.Add(phase, rules = new List<IGameplayPhaseRule<TState>>());
            if (rules.Exists(existing => string.Equals(existing.StableKey, rule.StableKey, StringComparison.Ordinal))) throw new InvalidOperationException("Gameplay phase rule stable keys must be unique per phase.");
            rules.Add(rule);
            rules.Sort((left, right) => string.CompareOrdinal(left.StableKey, right.StableKey));
        }

        internal GameplayCommandResult ExecuteCommand<TCommand>(GameplayTransaction<TState> transaction, TCommand command) where TCommand : ICommand
        {
            if (!_commands.TryGetValue(command.GetType(), out var invoker)) return GameplayCommandResult.Rejected("gameplay.command.unregistered");
            return invoker.Execute(transaction, command);
        }

        internal OperationResult Execute<TArgs>(GameplayTransaction<TState> transaction, OperationKey<TArgs> key, in TArgs args)
        {
            if (!_operations.TryGetValue(key.Id, out var invoker)) return OperationResult.Rejected("gameplay.operation.unregistered:" + key.Id.Value);
            return invoker.Execute(transaction, args!);
        }

        internal OperationResult ExecuteExternal<TArgs>(GameplayTransaction<TState> transaction, ContentId key, in TArgs args)
        {
            if (!_externalOperations.TryGetValue(key, out var invoker)) return OperationResult.Rejected("gameplay.external-operation.unregistered:" + key.Value);
            return invoker.Execute(transaction, args!);
        }

        internal GameplayPhaseResult ExecutePhase(GameplayTransaction<TState> transaction, GameplayPhaseId phase)
        {
            if (!_phaseRules.TryGetValue(phase, out var rules)) return GameplayPhaseResult.Success(0);
            foreach (var rule in rules)
            {
                var result = rule.Execute(transaction, phase);
                if (!result.Succeeded) return result;
            }
            return GameplayPhaseResult.Success(transaction.Budget.ConsumedOperations);
        }

        internal void Seal() => _sealed = true;

        private void RequireMutable()
        {
            if (_sealed) throw new InvalidOperationException("Gameplay registry is sealed after kernel composition.");
        }

        private interface IOperationInvoker<T> where T : class
        {
            OperationResult Execute(GameplayTransaction<T> transaction, object args);
        }

        private sealed class OperationInvoker<T, TArgs> : IOperationInvoker<T> where T : class
        {
            private readonly IGameplayOperation<T, TArgs> _operation;
            public OperationInvoker(IGameplayOperation<T, TArgs> operation) { _operation = operation; }
            public OperationResult Execute(GameplayTransaction<T> transaction, object args)
            {
                if (!(args is TArgs typed)) return OperationResult.Rejected("gameplay.operation.argument.type.mismatch");
                return _operation.Execute(transaction, typed);
            }
        }

        private sealed class ExternalOperationInvoker<T, TArgs> : IOperationInvoker<T> where T : class
        {
            private readonly IGameplayExternalOperation<T, TArgs> _operation;
            public ExternalOperationInvoker(IGameplayExternalOperation<T, TArgs> operation) { _operation = operation; }
            public OperationResult Execute(GameplayTransaction<T> transaction, object args)
            {
                if (!(args is TArgs typed)) return OperationResult.Rejected("gameplay.external-operation.argument.type.mismatch");
                return _operation.Execute(transaction, typed);
            }
        }

        private interface ICommandInvoker<T> where T : class
        {
            GameplayCommandResult Execute(GameplayTransaction<T> transaction, ICommand command);
        }

        private sealed class CommandInvoker<T, TCommand> : ICommandInvoker<T> where T : class where TCommand : ICommand
        {
            private readonly IGameplayCommandRule<T, TCommand> _rule;
            public CommandInvoker(IGameplayCommandRule<T, TCommand> rule) { _rule = rule; }
            public GameplayCommandResult Execute(GameplayTransaction<T> transaction, ICommand command) => _rule.Execute(transaction, (TCommand)command);
        }
    }
}
