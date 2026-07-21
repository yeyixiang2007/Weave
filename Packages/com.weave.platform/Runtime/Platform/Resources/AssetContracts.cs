#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Resources
{
    public interface IAssetProvider
    {
        Task<Result<AssetHandle<T>>> LoadAsync<T>(ContentId contentId, CancellationToken cancellationToken = default, TimeSpan? timeout = null);

        Task<Result<AssetPreloadScope>> PreloadScopeAsync(IEnumerable<ContentId> contentIds, CancellationToken cancellationToken = default, TimeSpan? timeout = null);

        Task<Result> PreloadAsync(IEnumerable<ContentId> contentIds, CancellationToken cancellationToken = default, TimeSpan? timeout = null);

        AssetProviderDiagnostics GetDiagnostics();
    }

    public sealed class AssetHandle<T> : IDisposable
    {
        private Action? _release;

        internal AssetHandle(ContentId contentId, T value, Action release)
        {
            ContentId = contentId;
            Value = value;
            _release = release;
        }

        public ContentId ContentId { get; }

        public T Value { get; }

        public bool IsReleased => _release == null;

        public void Dispose()
        {
            Interlocked.Exchange(ref _release, null)?.Invoke();
        }
    }

    public sealed class AssetPreloadScope : IDisposable
    {
        private List<IDisposable>? _handles;

        internal AssetPreloadScope(
            IReadOnlyList<ContentId> contentIds,
            IEnumerable<IDisposable> handles)
        {
            ContentIds = contentIds ?? throw new ArgumentNullException(nameof(contentIds));
            _handles = handles == null
                ? throw new ArgumentNullException(nameof(handles))
                : new List<IDisposable>(handles);
        }

        public IReadOnlyList<ContentId> ContentIds { get; }

        public bool IsDisposed => _handles == null;

        public void Dispose()
        {
            var handles = Interlocked.Exchange(ref _handles, null);
            if (handles == null) return;
            for (var index = handles.Count - 1; index >= 0; index--)
            {
                handles[index].Dispose();
            }
        }
    }

    public readonly struct AssetProviderDiagnostics
    {
        public AssetProviderDiagnostics(long cachedBytes, long cacheBudgetBytes, int activeHandles, int cachedEntries, IReadOnlyList<ContentId>? leakedContentIds = null)
        {
            CachedBytes = cachedBytes;
            CacheBudgetBytes = cacheBudgetBytes;
            ActiveHandles = activeHandles;
            CachedEntries = cachedEntries;
            LeakedContentIds = leakedContentIds ?? Array.Empty<ContentId>();
        }

        public long CachedBytes { get; }
        public long CacheBudgetBytes { get; }
        public int ActiveHandles { get; }
        public int CachedEntries { get; }
        public IReadOnlyList<ContentId> LeakedContentIds { get; }
        public bool IsWithinBudget => CachedBytes <= CacheBudgetBytes;
    }

    public static class AssetErrors
    {
        public static Error NotFound(ContentId id) => new Error("asset.not_found", ErrorCategory.NotFound, $"Asset '{id}' was not found.", true);
        public static Error Cancelled(ContentId id) => new Error("asset.cancelled", ErrorCategory.Unavailable, $"Loading asset '{id}' was cancelled.", true);
        public static Error Timeout(ContentId id) => new Error("asset.timeout", ErrorCategory.Timeout, $"Loading asset '{id}' timed out.", true);
        public static Error Failed(ContentId id, string message) => new Error("asset.failed", ErrorCategory.Unavailable, message, true);
        public static Error TypeMismatch(ContentId id, Type requested, Type actual) => new Error("asset.type_mismatch", ErrorCategory.Validation, $"Asset '{id}' is {actual.Name}, not {requested.Name}.", false);
    }
}
