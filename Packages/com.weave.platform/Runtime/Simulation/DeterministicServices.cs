#nullable enable

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Weave.Kernel;

namespace Weave.Simulation
{
    public sealed class StableScheduler<TWork>
    {
        private readonly SortedDictionary<ScheduledKey, TWork> _work = new SortedDictionary<ScheduledKey, TWork>();

        public int Count => _work.Count;

        public void Schedule(SimulationTick dueTick, string stableKey, TWork work)
        {
            if (string.IsNullOrWhiteSpace(stableKey))
            {
                throw new ArgumentException("Stable key is required.", nameof(stableKey));
            }

            if (work is null)
            {
                throw new ArgumentNullException(nameof(work));
            }

            var key = new ScheduledKey(dueTick, stableKey);
            if (_work.ContainsKey(key))
            {
                throw new InvalidOperationException("Scheduled work keys must be unique for a due tick.");
            }

            _work.Add(key, work);
        }

        public IReadOnlyList<TWork> TakeDue(SimulationTick tick)
        {
            var dueKeys = new List<ScheduledKey>();
            var dueWork = new List<TWork>();
            foreach (var item in _work)
            {
                if (item.Key.Tick.CompareTo(tick) > 0)
                {
                    break;
                }

                dueKeys.Add(item.Key);
                dueWork.Add(item.Value);
            }

            foreach (var key in dueKeys)
            {
                _work.Remove(key);
            }

            return dueWork;
        }

        private readonly struct ScheduledKey : IComparable<ScheduledKey>
        {
            public ScheduledKey(SimulationTick tick, string stableKey)
            {
                Tick = tick;
                StableKey = stableKey;
            }

            public SimulationTick Tick { get; }

            public string StableKey { get; }

            public int CompareTo(ScheduledKey other)
            {
                var tickComparison = Tick.CompareTo(other.Tick);
                return tickComparison != 0 ? tickComparison : string.CompareOrdinal(StableKey, other.StableKey);
            }
        }
    }

    public sealed class EffectExecutionBudget
    {
        private readonly int _operationLimit;
        private readonly int _recursionLimit;

        public EffectExecutionBudget(int operationLimit, int recursionLimit)
        {
            if (operationLimit <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(operationLimit));
            }

            if (recursionLimit <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(recursionLimit));
            }

            _operationLimit = operationLimit;
            _recursionLimit = recursionLimit;
        }

        public int ConsumedOperations { get; private set; }

        public bool IsExhausted { get; private set; }

        public bool TryConsume(int recursionDepth)
        {
            if (recursionDepth < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(recursionDepth));
            }

            if (IsExhausted || recursionDepth >= _recursionLimit || ConsumedOperations >= _operationLimit)
            {
                IsExhausted = true;
                return false;
            }

            ConsumedOperations++;
            return true;
        }
    }

    public sealed class SingleWriterGuard
    {
        private readonly int _writerThreadId;

        public SingleWriterGuard()
        {
            _writerThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        public void VerifyWriter()
        {
            if (Thread.CurrentThread.ManagedThreadId != _writerThreadId)
            {
                throw new InvalidOperationException("Authoritative state can only be changed by its owning thread.");
            }
        }
    }

    public sealed class BackgroundResultMailbox<TResult>
    {
        private readonly object _gate = new object();
        private readonly SortedDictionary<string, TResult> _pending =
            new SortedDictionary<string, TResult>(StringComparer.Ordinal);

        public void Post(string stableKey, TResult result)
        {
            if (string.IsNullOrWhiteSpace(stableKey))
            {
                throw new ArgumentException("A stable background result key is required.", nameof(stableKey));
            }

            if (result is null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            lock (_gate)
            {
                if (_pending.ContainsKey(stableKey))
                {
                    throw new InvalidOperationException("Background result keys must be unique between synchronization points.");
                }

                _pending.Add(stableKey, result);
            }
        }

        public IReadOnlyList<TResult> DrainAtSynchronizationPoint(SingleWriterGuard writer)
        {
            if (writer == null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            writer.VerifyWriter();
            lock (_gate)
            {
                var results = new List<TResult>(_pending.Values);
                _pending.Clear();
                return results;
            }
        }
    }

    public static class StateHash
    {
        public static string Compute(byte[] canonicalState)
        {
            if (canonicalState == null)
            {
                throw new ArgumentNullException(nameof(canonicalState));
            }

            using var algorithm = SHA256.Create();
            var hash = algorithm.ComputeHash(canonicalState);
            var text = new StringBuilder(hash.Length * 2);
            foreach (var value in hash)
            {
                text.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }
    }

    public sealed class DeterministicRandomStreams : IRandomStreamProvider
    {
        private readonly Dictionary<StreamKey, DeterministicRandomSource> _streams = new Dictionary<StreamKey, DeterministicRandomSource>();

        public IRandomSource GetStream(RandomStreamName streamName, ulong seed)
        {
            var key = new StreamKey(streamName, seed);
            if (!_streams.TryGetValue(key, out var stream))
            {
                stream = new DeterministicRandomSource(streamName, DeriveSeed(streamName, seed));
                _streams.Add(key, stream);
            }

            return stream;
        }

        public IReadOnlyList<RandomStreamState> CaptureStates()
        {
            var states = new List<RandomStreamState>();
            foreach (var stream in _streams.Values)
            {
                states.Add(stream.CaptureState());
            }

            states.Sort((left, right) => string.CompareOrdinal(left.StreamName.Value, right.StreamName.Value));
            return states;
        }

        public DeterministicRandomStreamsCheckpoint CaptureCheckpoint()
        {
            var entries = new List<DeterministicRandomStreamCheckpointEntry>(_streams.Count);
            foreach (var pair in _streams)
            {
                entries.Add(new DeterministicRandomStreamCheckpointEntry(
                    pair.Key.Name,
                    pair.Key.Seed,
                    pair.Value.CaptureState()));
            }

            entries.Sort((left, right) =>
            {
                var nameComparison = string.CompareOrdinal(left.StreamName.Value, right.StreamName.Value);
                return nameComparison != 0 ? nameComparison : left.RequestedSeed.CompareTo(right.RequestedSeed);
            });
            return new DeterministicRandomStreamsCheckpoint(entries);
        }

        public void RestoreCheckpoint(DeterministicRandomStreamsCheckpoint checkpoint)
        {
            if (checkpoint == null) throw new ArgumentNullException(nameof(checkpoint));
            _streams.Clear();
            foreach (var entry in checkpoint.Entries)
            {
                var key = new StreamKey(entry.StreamName, entry.RequestedSeed);
                if (_streams.ContainsKey(key))
                    throw new ArgumentException("Random stream checkpoint contains a duplicate stream.", nameof(checkpoint));
                var stream = new DeterministicRandomSource(entry.State.StreamName, entry.State.Seed);
                stream.RestoreState(entry.State);
                _streams.Add(key, stream);
            }
        }

        private static ulong DeriveSeed(RandomStreamName name, ulong seed)
        {
            var hash = 14695981039346656037UL ^ seed;
            foreach (var value in Encoding.UTF8.GetBytes(name.Value))
            {
                hash ^= value;
                hash *= 1099511628211UL;
            }

            return hash == 0 ? 0x9e3779b97f4a7c15UL : hash;
        }

        private readonly struct StreamKey : IEquatable<StreamKey>
        {
            public StreamKey(RandomStreamName name, ulong seed)
            {
                Name = name;
                Seed = seed;
            }

            public RandomStreamName Name { get; }

            public ulong Seed { get; }

            public bool Equals(StreamKey other) => Name.Equals(other.Name) && Seed == other.Seed;

            public override bool Equals(object? obj) => obj is StreamKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    return (Name.GetHashCode() * 397) ^ Seed.GetHashCode();
                }
            }
        }
    }

    public sealed class DeterministicRandomStreamsCheckpoint
    {
        internal DeterministicRandomStreamsCheckpoint(
            IReadOnlyList<DeterministicRandomStreamCheckpointEntry> entries)
        {
            Entries = entries ?? throw new ArgumentNullException(nameof(entries));
        }

        internal IReadOnlyList<DeterministicRandomStreamCheckpointEntry> Entries { get; }
    }

    internal sealed class DeterministicRandomStreamCheckpointEntry
    {
        public DeterministicRandomStreamCheckpointEntry(
            RandomStreamName streamName,
            ulong requestedSeed,
            RandomStreamState state)
        {
            StreamName = streamName;
            RequestedSeed = requestedSeed;
            State = state;
        }

        public RandomStreamName StreamName { get; }

        public ulong RequestedSeed { get; }

        public RandomStreamState State { get; }
    }

    internal sealed class DeterministicRandomSource : IRandomSource
    {
        private ulong _state;

        public DeterministicRandomSource(RandomStreamName streamName, ulong seed)
        {
            StreamName = streamName;
            Seed = seed;
            _state = seed;
        }

        public RandomStreamName StreamName { get; }

        public ulong Seed { get; }

        public uint NextUInt32()
        {
            var value = _state;
            value ^= value >> 12;
            value ^= value << 25;
            value ^= value >> 27;
            _state = value;
            return (uint)((value * 2685821657736338717UL) >> 32);
        }

        public int NextInt32(int minimumInclusive, int maximumExclusive)
        {
            if (maximumExclusive <= minimumInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumExclusive));
            }

            var range = (uint)(maximumExclusive - minimumInclusive);
            return minimumInclusive + (int)(NextUInt32() % range);
        }

        public double NextUnitDouble() => NextUInt32() / ((double)uint.MaxValue + 1d);

        public RandomStreamState CaptureState() => new RandomStreamState(StreamName, Seed, _state);

        public void RestoreState(RandomStreamState state)
        {
            if (!state.StreamName.Equals(StreamName) || state.Seed != Seed)
            {
                throw new ArgumentException("Random stream state does not belong to this stream.", nameof(state));
            }

            _state = state.State;
        }
    }
}
