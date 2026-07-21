#nullable enable

using System;

namespace Weave.Platform.Persistence
{
    public sealed class SessionSnapshot<TState>
    {
        public SessionSnapshot(string ruleSetVersion, string gameDataVersion, long tick, ulong seed, TState state)
        {
            if (string.IsNullOrWhiteSpace(ruleSetVersion)) throw new ArgumentException("Rule set version is required.", nameof(ruleSetVersion));
            if (string.IsNullOrWhiteSpace(gameDataVersion)) throw new ArgumentException("Game data version is required.", nameof(gameDataVersion));
            if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick));
            RuleSetVersion = ruleSetVersion; GameDataVersion = gameDataVersion; Tick = tick; Seed = seed; State = state;
        }
        public string RuleSetVersion { get; }
        public string GameDataVersion { get; }
        public long Tick { get; }
        public ulong Seed { get; }
        public TState State { get; }
    }

    public interface ISessionSnapshotCodec<TState> : ISaveCodec<SessionSnapshot<TState>>
    {
        string Schema { get; }
    }
}
