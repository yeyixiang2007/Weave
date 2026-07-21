#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Resources
{
    public sealed class FileAssetProvider : IAssetProvider
    {
        private sealed class Definition
        {
            public string Path = string.Empty;
            public Func<ReadOnlyMemory<byte>, object> Decode = null!;
        }

        private readonly object _gate = new object();
        private readonly Dictionary<ContentId, Definition> _definitions = new Dictionary<ContentId, Definition>();
        private readonly MemoryAssetProvider _cache;

        public FileAssetProvider(long cacheBudgetBytes = long.MaxValue)
        {
            _cache = new MemoryAssetProvider(cacheBudgetBytes);
        }

        public void Register<T>(ContentId id, string path, Func<ReadOnlyMemory<byte>, T> decode)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Asset path is required.", nameof(path));
            if (decode == null) throw new ArgumentNullException(nameof(decode));
            lock (_gate)
            {
                _definitions[id] = new Definition { Path = path, Decode = bytes => decode(bytes)! };
            }
        }

        public async Task<Result<AssetHandle<T>>> LoadAsync<T>(ContentId id, CancellationToken cancellationToken = default, TimeSpan? timeout = null)
        {
            var cached = await _cache.LoadAsync<T>(id, cancellationToken, timeout).ConfigureAwait(false);
            if (cached.IsSuccess || cached.Error.Code != "asset.not_found") return cached;

            Definition definition;
            lock (_gate)
            {
                if (!_definitions.TryGetValue(id, out definition!)) return Result<AssetHandle<T>>.Failure(AssetErrors.NotFound(id));
            }

            using var timeoutSource = timeout.HasValue ? new CancellationTokenSource(timeout.Value) : null;
            using var linked = timeoutSource == null ? null : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
            var token = linked?.Token ?? cancellationToken;
            try
            {
                byte[] bytes;
                using (var stream = new FileStream(definition.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true))
                {
                    if (stream.Length > int.MaxValue) return Result<AssetHandle<T>>.Failure(AssetErrors.Failed(id, "Asset file is too large."));
                    bytes = new byte[(int)stream.Length];
                    var offset = 0;
                    while (offset < bytes.Length)
                    {
                        var count = await stream.ReadAsync(bytes, offset, bytes.Length - offset, token).ConfigureAwait(false);
                        if (count == 0) throw new EndOfStreamException("Asset file ended before its declared length.");
                        offset += count;
                    }
                }

                token.ThrowIfCancellationRequested();
                var value = definition.Decode(bytes);
                if (value is not T) return Result<AssetHandle<T>>.Failure(AssetErrors.TypeMismatch(id, typeof(T), value.GetType()));
                _cache.Register(id, value, bytes.LongLength);
                return await _cache.LoadAsync<T>(id, cancellationToken, timeout).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return Result<AssetHandle<T>>.Failure(timeout.HasValue && !cancellationToken.IsCancellationRequested ? AssetErrors.Timeout(id) : AssetErrors.Cancelled(id));
            }
            catch (FileNotFoundException)
            {
                return Result<AssetHandle<T>>.Failure(AssetErrors.NotFound(id));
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

        public AssetProviderDiagnostics GetDiagnostics() => _cache.GetDiagnostics();
    }
}
