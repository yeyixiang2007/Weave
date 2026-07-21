#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Resources
{
    public sealed class MemoryAssetProvider : IAssetProvider
    {
        private sealed class Entry
        {
            public object Value = null!;
            public long Size;
            public int References;
            public DateTime LastUsedUtc;
        }

        private sealed class Definition
        {
            public object Value = null!;
            public long Size;
        }

        private readonly object _gate = new object();
        private readonly Dictionary<ContentId, Definition> _definitions = new Dictionary<ContentId, Definition>();
        private readonly Dictionary<ContentId, Entry> _entries = new Dictionary<ContentId, Entry>();
        private readonly Dictionary<ContentId, Exception> _failures = new Dictionary<ContentId, Exception>();
        private readonly Dictionary<ContentId, TimeSpan> _delays = new Dictionary<ContentId, TimeSpan>();
        private long _cachedBytes;
        private long _budget;
        private int _activeHandles;

        public MemoryAssetProvider(long cacheBudgetBytes = long.MaxValue)
        {
            if (cacheBudgetBytes < 0) throw new ArgumentOutOfRangeException(nameof(cacheBudgetBytes));
            _budget = cacheBudgetBytes;
        }

        public long CacheBudgetBytes { get { lock (_gate) return _budget; } set { lock (_gate) { _budget = value < 0 ? throw new ArgumentOutOfRangeException(nameof(value)) : value; Evict(); } } }

        public void Register<T>(ContentId id, T value, long sizeBytes = 1)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (sizeBytes < 0) throw new ArgumentOutOfRangeException(nameof(sizeBytes));
            lock (_gate)
            {
                if (_entries.TryGetValue(id, out var active) && active.References > 0)
                {
                    throw new InvalidOperationException($"Asset '{id}' cannot be replaced while handles are active.");
                }
                _definitions[id] = new Definition { Value = value!, Size = sizeBytes };
                if (_entries.TryGetValue(id, out var previous) && previous.References == 0)
                {
                    _entries.Remove(id);
                    _cachedBytes -= previous.Size;
                }
            }
        }

        public void InjectFailure(ContentId id, Exception failure) { lock (_gate) _failures[id] = failure ?? throw new ArgumentNullException(nameof(failure)); }
        public void InjectDelay(ContentId id, TimeSpan delay) { lock (_gate) _delays[id] = delay; }

        public async Task<Result<AssetHandle<T>>> LoadAsync<T>(ContentId id, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
        {
            try
            {
                TimeSpan delay;
                Exception failure;
                lock (_gate)
                {
                    if (!_definitions.TryGetValue(id, out var definition)) return Result<AssetHandle<T>>.Failure(AssetErrors.NotFound(id));
                    if (definition.Value is not T) return Result<AssetHandle<T>>.Failure(AssetErrors.TypeMismatch(id, typeof(T), definition.Value.GetType()));
                    delay = _delays.TryGetValue(id, out var configured) ? configured : TimeSpan.Zero;
                    _failures.TryGetValue(id, out failure!);
                }

                using var timeoutSource = timeout.HasValue ? new CancellationTokenSource(timeout.Value) : null;
                using var linked = timeoutSource == null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
                var token = linked?.Token ?? cancellationToken;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (failure != null) return Result<AssetHandle<T>>.Failure(AssetErrors.Failed(id, failure.Message));
                lock (_gate)
                {
                    var definition = _definitions[id];
                    if (!_entries.TryGetValue(id, out var entry))
                    {
                        entry = new Entry { Value = definition.Value, Size = definition.Size, LastUsedUtc = DateTime.UtcNow };
                        _entries.Add(id, entry);
                        _cachedBytes += entry.Size;
                    }
                    entry.References++; entry.LastUsedUtc = DateTime.UtcNow; _activeHandles++; Evict();
                    return Result<AssetHandle<T>>.Success(new AssetHandle<T>(id, (T)entry.Value, () => Release(id)));
                }
            }
            catch (OperationCanceledException)
            {
                return Result<AssetHandle<T>>.Failure(timeout.HasValue && !cancellationToken.IsCancellationRequested ? AssetErrors.Timeout(id) : AssetErrors.Cancelled(id));
            }
            catch (Exception ex)
            {
                return Result<AssetHandle<T>>.Failure(AssetErrors.Failed(id, ex.Message));
            }
        }

        public async Task<Result<AssetPreloadScope>> PreloadScopeAsync(
            IEnumerable<ContentId> ids,
            CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
        {
            if (ids == null) throw new ArgumentNullException(nameof(ids));
            var distinct = new List<ContentId>();
            var seen = new HashSet<ContentId>();
            foreach (var id in ids) if (seen.Add(id)) distinct.Add(id);
            var handles = new List<IDisposable>();
            foreach (var id in distinct)
            {
                var loaded = await LoadAsync<object>(id, cancellationToken, timeout).ConfigureAwait(false);
                if (!loaded.IsSuccess)
                {
                    for (var index = handles.Count - 1; index >= 0; index--) handles[index].Dispose();
                    return Result<AssetPreloadScope>.Failure(loaded.Error);
                }
                handles.Add(loaded.Value);
            }
            return Result<AssetPreloadScope>.Success(new AssetPreloadScope(distinct.AsReadOnly(), handles));
        }

        public async Task<Result> PreloadAsync(IEnumerable<ContentId> ids, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
        {
            var preloaded = await PreloadScopeAsync(ids, cancellationToken, timeout).ConfigureAwait(false);
            if (!preloaded.IsSuccess) return Result.Failure(preloaded.Error);
            preloaded.Value.Dispose();
            return Result.Success();
        }

        public AssetProviderDiagnostics GetDiagnostics()
        {
            lock (_gate)
            {
                var leaked = new List<ContentId>();
                foreach (var pair in _entries) if (pair.Value.References > 0) leaked.Add(pair.Key);
                return new AssetProviderDiagnostics(_cachedBytes, _budget, _activeHandles, _entries.Count, leaked);
            }
        }

        private void Release(ContentId id)
        {
            lock (_gate)
            {
                if (!_entries.TryGetValue(id, out var entry) || entry.References <= 0) return;
                entry.References--; _activeHandles--; entry.LastUsedUtc = DateTime.UtcNow; Evict();
            }
        }

        private void Evict()
        {
            while (_cachedBytes > _budget)
            {
                ContentId candidate = default; Entry? selected = null;
                foreach (var pair in _entries) if (pair.Value.References == 0 && (selected == null || pair.Value.LastUsedUtc < selected.LastUsedUtc)) { candidate = pair.Key; selected = pair.Value; }
                if (selected == null) break;
                _entries.Remove(candidate); _cachedBytes -= selected.Size;
            }
        }
    }
}
