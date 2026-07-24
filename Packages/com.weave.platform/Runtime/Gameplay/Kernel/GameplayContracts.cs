#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Gameplay
{
    public readonly struct GameplayPhaseId : IEquatable<GameplayPhaseId>
    {
        public GameplayPhaseId(ContentId id) { Id = id; }
        public ContentId Id { get; }
        public bool Equals(GameplayPhaseId other) => Id.Equals(other.Id);
        public override bool Equals(object? obj) => obj is GameplayPhaseId other && Equals(other);
        public override int GetHashCode() => Id.GetHashCode();
    }

    public interface IGameplayRandom
    {
        int NextInt(int exclusiveMax);
    }

    public sealed class GameplayContext
    {
        public GameplayContext(long tick, IGameplayRandom random)
        {
            if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick));
            Tick = tick;
            Random = random ?? throw new ArgumentNullException(nameof(random));
        }

        public long Tick { get; }
        public IGameplayRandom Random { get; }
    }

    public readonly struct OperationKey<TArgs> : IEquatable<OperationKey<TArgs>>
    {
        public OperationKey(ContentId id) { Id = id; }
        public ContentId Id { get; }
        public bool Equals(OperationKey<TArgs> other) => Id.Equals(other.Id);
        public override bool Equals(object? obj) => obj is OperationKey<TArgs> other && Equals(other);
        public override int GetHashCode() => Id.GetHashCode();
        public override string ToString() => Id.Value;
    }

    public readonly struct OperationResult
    {
        private OperationResult(bool succeeded, string reason) { Succeeded = succeeded; Reason = reason; }
        public bool Succeeded { get; }
        public string Reason { get; }
        public static OperationResult Applied() => new OperationResult(true, string.Empty);
        public static OperationResult Rejected(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Operation rejection reason is required.", nameof(reason));
            return new OperationResult(false, reason);
        }
    }

    public enum GameplayCommandDisposition { Applied, Rejected }

    public readonly struct GameplayCommandResult
    {
        private GameplayCommandResult(GameplayCommandDisposition disposition, string reason)
        { Disposition = disposition; Reason = reason; }
        public GameplayCommandDisposition Disposition { get; }
        public string Reason { get; }
        public static GameplayCommandResult Applied() => new GameplayCommandResult(GameplayCommandDisposition.Applied, string.Empty);
        public static GameplayCommandResult Rejected(string reason)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Gameplay rejection reason is required.", nameof(reason));
            return new GameplayCommandResult(GameplayCommandDisposition.Rejected, reason);
        }
    }

    public readonly struct GameplayPhaseResult
    {
        private GameplayPhaseResult(bool succeeded, string reason, int operations)
        { Succeeded = succeeded; Reason = reason; Operations = operations; }
        public bool Succeeded { get; }
        public string Reason { get; }
        public int Operations { get; }
        public static GameplayPhaseResult Success(int operations) => new GameplayPhaseResult(true, string.Empty, operations);
        public static GameplayPhaseResult Rejected(string reason, int operations)
        {
            if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Gameplay phase rejection reason is required.", nameof(reason));
            return new GameplayPhaseResult(false, reason, operations);
        }
    }

    public interface IGameplayEvent
    {
        ContentId EventId { get; }
    }

    public sealed class GameplayEventBuffer
    {
        private readonly List<IGameplayEvent> _events = new List<IGameplayEvent>();
        public IReadOnlyList<IGameplayEvent> Events => _events.AsReadOnly();
        public void Add(IGameplayEvent gameplayEvent)
        {
            if (gameplayEvent == null) throw new ArgumentNullException(nameof(gameplayEvent));
            _events.Add(gameplayEvent);
        }
    }

    public sealed class GameplayBudget
    {
        private readonly int _operationLimit;
        private readonly int _depthLimit;
        public GameplayBudget(int operationLimit = 512, int depthLimit = 32)
        {
            if (operationLimit <= 0) throw new ArgumentOutOfRangeException(nameof(operationLimit));
            if (depthLimit <= 0) throw new ArgumentOutOfRangeException(nameof(depthLimit));
            _operationLimit = operationLimit;
            _depthLimit = depthLimit;
        }
        public int ConsumedOperations { get; private set; }
        public int Depth { get; private set; }
        public bool TryEnter()
        {
            if (ConsumedOperations >= _operationLimit || Depth >= _depthLimit) return false;
            ConsumedOperations++;
            Depth++;
            return true;
        }
        public void Exit()
        {
            if (Depth <= 0) throw new InvalidOperationException("Gameplay operation depth is not balanced.");
            Depth--;
        }
    }

    public interface IGameplayStateAdapter<TState> where TState : class
    {
        TState CopyForTransaction(TState state);
        void Commit(TState target, TState draft);
        byte[] EncodeCanonical(TState state);
    }

    public interface IGameplayOperation<TState, TArgs> where TState : class
    {
        OperationResult Execute(GameplayTransaction<TState> transaction, in TArgs args);
    }

    public interface IGameplayExternalOperation<TState, TArgs> where TState : class
    {
        OperationResult Execute(GameplayTransaction<TState> transaction, in TArgs args);
    }

    public interface IGameplayCommandRule<TState, TCommand> where TState : class
        where TCommand : ICommand
    {
        GameplayCommandResult Execute(GameplayTransaction<TState> transaction, in TCommand command);
    }

    public interface IGameplayPhaseRule<TState> where TState : class
    {
        string StableKey { get; }
        GameplayPhaseResult Execute(GameplayTransaction<TState> transaction, GameplayPhaseId phase);
    }

    public interface IGameplayModule<TState> where TState : class
    {
        void Configure(GameplayRegistry<TState> registry);
    }

    public sealed class GameplayExecution
    {
        internal GameplayExecution(GameplayCommandResult result, IReadOnlyList<IGameplayEvent> events, int operations)
        { Result = result; Events = events; Operations = operations; }
        public GameplayCommandResult Result { get; }
        public IReadOnlyList<IGameplayEvent> Events { get; }
        public int Operations { get; }
    }
}
