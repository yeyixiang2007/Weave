#nullable enable

using System;
using Weave.Contracts;
using Weave.Gameplay;
using Weave.Simulation;
using Weave.Simulation.StatusEffects;

namespace Weave.Gameplay.Adapters
{
    public interface IGameplayStatusAdapter<TState> where TState : class
    {
        StatusEffectState GetStatusEffects(TState state);
        void ReplaceStatusEffects(TState state, StatusEffectState nextState);
        StatusEffectDefinition ResolveStatus(ContentId definitionId);
        bool Exists(TState state, EntityId entity);
    }

    public sealed class StatusEffectGameplayBridge<TState> where TState : class
    {
        private readonly StatusEffectSystem _system;
        private readonly IGameplayStatusAdapter<TState> _adapter;

        public StatusEffectGameplayBridge(StatusEffectSystem system, IGameplayStatusAdapter<TState> adapter)
        {
            _system = system ?? throw new ArgumentNullException(nameof(system));
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        }

        public StatusProcessResult Apply(GameplayTransaction<TState> transaction, in StatusApplyRequest request)
        {
            var runtime = new Runtime(transaction, _adapter);
            var evaluation = _system.Evaluate(request, runtime, new StatusEffectContext(transaction.Context.Tick));
            return Finish(transaction, evaluation);
        }

        public StatusProcessResult Advance(GameplayTransaction<TState> transaction)
        {
            var runtime = new Runtime(transaction, _adapter);
            var evaluation = _system.EvaluateAdvance(runtime, new StatusEffectContext(transaction.Context.Tick));
            return Finish(transaction, evaluation);
        }

        public StatusProcessResult Dispatch(GameplayTransaction<TState> transaction, in StatusSignal signal)
        {
            var runtime = new Runtime(transaction, _adapter);
            var evaluation = _system.Evaluate(signal, runtime, new StatusEffectContext(transaction.Context.Tick));
            return Finish(transaction, evaluation);
        }

        private StatusProcessResult Finish(GameplayTransaction<TState> transaction, StatusEffectEvaluation evaluation)
        {
            if (!evaluation.Succeeded) return evaluation.Result;
            _adapter.ReplaceStatusEffects(transaction.Draft, evaluation.State);
            foreach (var intent in evaluation.Intents)
            {
                if (intent.Kind == StatusEffectIntentKind.InvokeOperation)
                {
                    var result = transaction.ExecuteExternal(intent.Operation.OperationId, intent.Operation);
                    if (!result.Succeeded) return StatusProcessResult.Rejected(result.Reason, evaluation.Result.Operations, evaluation.Result.Signals);
                }
                else if (intent.Kind == StatusEffectIntentKind.PublishSignal)
                {
                    transaction.Events.Add(new StatusSignalEvent(intent.Signal));
                }
            }
            return evaluation.Result;
        }

        private sealed class Runtime : IStatusEffectRuntime
        {
            private readonly GameplayTransaction<TState> _transaction;
            private readonly IGameplayStatusAdapter<TState> _adapter;
            public Runtime(GameplayTransaction<TState> transaction, IGameplayStatusAdapter<TState> adapter) { _transaction = transaction; _adapter = adapter; }
            public StatusEffectState StatusEffects => _adapter.GetStatusEffects(_transaction.Draft);
            public StatusEffectDefinition ResolveStatus(ContentId definitionId) => _adapter.ResolveStatus(definitionId);
            public bool Exists(EntityId entity) => _adapter.Exists(_transaction.Draft, entity);
            public bool Commit(StatusEffectState nextState, System.Collections.Generic.IReadOnlyList<StatusEffectIntent> intents, out string rejectionReason)
            {
                rejectionReason = "status.commit.must-be-owned-by-gameplay-transaction";
                return false;
            }
        }

        private sealed class StatusSignalEvent : IGameplayEvent
        {
            public StatusSignalEvent(in StatusSignal signal) { Signal = signal; }
            public ContentId EventId => new ContentId("status.signal");
            public StatusSignal Signal { get; }
        }
    }
}
