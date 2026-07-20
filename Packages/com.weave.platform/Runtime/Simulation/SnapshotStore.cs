#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Simulation
{
    public readonly struct SimulationSnapshot<TState>
    {
        public SimulationSnapshot(SimulationTick tick, Snapshot<TState> snapshot)
        {
            Tick = tick;
            Snapshot = snapshot;
        }

        public SimulationTick Tick { get; }

        public Snapshot<TState> Snapshot { get; }
    }

    public sealed class SnapshotStore<TState>
    {
        private readonly int _capacity;
        private readonly SortedDictionary<long, SimulationSnapshot<TState>> _snapshots = new SortedDictionary<long, SimulationSnapshot<TState>>();

        public SnapshotStore(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }

            _capacity = capacity;
        }

        public int Count => _snapshots.Count;

        public void Save(SimulationSnapshot<TState> snapshot)
        {
            _snapshots[snapshot.Tick.Value] = snapshot;
            while (_snapshots.Count > _capacity)
            {
                using var keys = _snapshots.Keys.GetEnumerator();
                keys.MoveNext();
                _snapshots.Remove(keys.Current);
            }
        }

        public bool TryGetLatest(out SimulationSnapshot<TState> snapshot)
        {
            if (_snapshots.Count == 0)
            {
                snapshot = default;
                return false;
            }

            using var values = _snapshots.Values.GetEnumerator();
            var latest = default(SimulationSnapshot<TState>);
            while (values.MoveNext())
            {
                latest = values.Current;
            }

            snapshot = latest;
            return true;
        }
    }
}
