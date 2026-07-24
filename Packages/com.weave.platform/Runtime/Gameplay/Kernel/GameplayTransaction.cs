#nullable enable

using System;
using Weave.Contracts;

namespace Weave.Gameplay
{
    public sealed class GameplayTransaction<TState> where TState : class
    {
        private readonly GameplayRegistry<TState> _registry;

        internal GameplayTransaction(TState source, GameplayContext context, GameplayRegistry<TState> registry, IGameplayStateAdapter<TState> adapter, GameplayBudget budget)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            Read = source;
            Draft = adapter.CopyForTransaction(source) ?? throw new InvalidOperationException("Gameplay state adapter returned no draft.");
            Context = context ?? throw new ArgumentNullException(nameof(context));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
            Budget = budget ?? throw new ArgumentNullException(nameof(budget));
        }

        public TState Read { get; }
        public TState Draft { get; }
        public GameplayContext Context { get; }
        public GameplayEventBuffer Events { get; } = new GameplayEventBuffer();
        public GameplayBudget Budget { get; }
        public bool IsFailed => !string.IsNullOrEmpty(FailureReason);
        public string FailureReason { get; private set; } = string.Empty;

        public OperationResult Execute<TArgs>(OperationKey<TArgs> key, in TArgs args)
        {
            if (IsFailed) return OperationResult.Rejected(FailureReason);
            if (!Budget.TryEnter()) return Fail("gameplay.operation.budget.exhausted");
            try
            {
                var result = _registry.Execute(this, key, args);
                return result.Succeeded ? result : Fail(result.Reason);
            }
            finally { Budget.Exit(); }
        }

        public OperationResult ExecuteExternal<TArgs>(ContentId key, in TArgs args)
        {
            if (IsFailed) return OperationResult.Rejected(FailureReason);
            if (!Budget.TryEnter()) return Fail("gameplay.operation.budget.exhausted");
            try
            {
                var result = _registry.ExecuteExternal(this, key, args);
                return result.Succeeded ? result : Fail(result.Reason);
            }
            finally { Budget.Exit(); }
        }

        private OperationResult Fail(string reason)
        {
            if (string.IsNullOrEmpty(FailureReason)) FailureReason = reason;
            return OperationResult.Rejected(FailureReason);
        }
    }
}
