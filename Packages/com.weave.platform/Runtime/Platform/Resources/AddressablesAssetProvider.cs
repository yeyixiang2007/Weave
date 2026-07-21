#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Resources
{
    public readonly struct AddressablesAssetBinding
    {
        public AddressablesAssetBinding(ContentId contentId, string address)
        {
            ContentId = contentId;
            Address = string.IsNullOrWhiteSpace(address)
                ? throw new ArgumentException("An Addressables address is required.", nameof(address))
                : address;
        }

        public ContentId ContentId { get; }

        public string Address { get; }
    }

    public sealed class AddressablesAssetCatalog
    {
        private readonly IReadOnlyDictionary<ContentId, string> _addresses;

        public AddressablesAssetCatalog(IEnumerable<AddressablesAssetBinding> bindings)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));

            var addresses = new Dictionary<ContentId, string>();
            var usedAddresses = new HashSet<string>(StringComparer.Ordinal);
            foreach (var binding in bindings)
            {
                if (!addresses.TryAdd(binding.ContentId, binding.Address))
                {
                    throw new ArgumentException($"Content id '{binding.ContentId}' is bound more than once.", nameof(bindings));
                }

                if (!usedAddresses.Add(binding.Address))
                {
                    throw new ArgumentException($"Address '{binding.Address}' is bound more than once.", nameof(bindings));
                }
            }

            _addresses = new ReadOnlyDictionary<ContentId, string>(addresses);
        }

        public bool TryResolve(ContentId contentId, out string address) =>
            _addresses.TryGetValue(contentId, out address!);
    }

    public interface IAddressablesAdapter
    {
        Task<Result<AddressablesAssetLease>> LoadAsync(string address, CancellationToken cancellationToken);
    }

    public sealed class AddressablesAssetLease : IDisposable
    {
        private Action? _release;

        public AddressablesAssetLease(object value, Action release, long sizeBytes = 0)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
            _release = release ?? throw new ArgumentNullException(nameof(release));
            SizeBytes = sizeBytes >= 0
                ? sizeBytes
                : throw new ArgumentOutOfRangeException(nameof(sizeBytes));
        }

        public object Value { get; }

        public long SizeBytes { get; }

        public bool IsReleased => _release == null;

        public void Dispose()
        {
            Interlocked.Exchange(ref _release, null)?.Invoke();
        }
    }

    public sealed class AddressablesAssetProvider : IAssetProvider
    {
        private sealed class SharedLoad
        {
            public SharedLoad(Task<Result<AddressablesAssetLease>> loadTask, CancellationTokenSource lifetime)
            {
                LoadTask = loadTask;
                Lifetime = lifetime;
            }

            public Task<Result<AddressablesAssetLease>> LoadTask { get; }
            public CancellationTokenSource Lifetime { get; }
            public int Waiters;
            public int References;
            public bool IsDetached;
            public bool LeaseReleased;
        }

        private readonly AddressablesAssetCatalog _catalog;
        private readonly IAddressablesAdapter _adapter;
        private readonly object _gate = new object();
        private readonly Dictionary<ContentId, SharedLoad> _loads = new Dictionary<ContentId, SharedLoad>();
        private int _activeHandles;

        public AddressablesAssetProvider(AddressablesAssetCatalog catalog, IAddressablesAdapter adapter)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
        }

        public async Task<Result<AssetHandle<T>>> LoadAsync<T>(
            ContentId contentId,
            CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
        {
            if (!_catalog.TryResolve(contentId, out var address))
            {
                return Result<AssetHandle<T>>.Failure(AssetErrors.NotFound(contentId));
            }

            if (timeout.HasValue && timeout.Value <= TimeSpan.Zero)
            {
                return Result<AssetHandle<T>>.Failure(AssetErrors.Timeout(contentId));
            }

            CancellationTokenSource? timeoutSource = null;
            CancellationTokenSource? linkedSource = null;
            SharedLoad? sharedLoad = null;
            var waiterCompleted = false;
            try
            {
                if (timeout.HasValue)
                {
                    timeoutSource = new CancellationTokenSource(timeout.Value);
                    linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
                }

                sharedLoad = ReserveLoad(contentId, address, out var created);
                if (created) _ = ObserveCompletionAsync(contentId, sharedLoad);
                var operationToken = linkedSource?.Token ?? cancellationToken;
                if (operationToken.CanBeCanceled)
                {
                    var cancellationTask = Task.Delay(Timeout.InfiniteTimeSpan, operationToken);
                    if (await Task.WhenAny(sharedLoad.LoadTask, cancellationTask).ConfigureAwait(false) != sharedLoad.LoadTask)
                    {
                        throw new OperationCanceledException(operationToken);
                    }
                }

                var loaded = await sharedLoad.LoadTask.ConfigureAwait(false);
                operationToken.ThrowIfCancellationRequested();
                if (!loaded.IsSuccess)
                {
                    CompleteWaiter(contentId, sharedLoad, acquireReference: false)?.Dispose();
                    waiterCompleted = true;
                    return Result<AssetHandle<T>>.Failure(loaded.Error);
                }

                if (loaded.Value.Value is not T value)
                {
                    var actualType = loaded.Value.Value.GetType();
                    CompleteWaiter(contentId, sharedLoad, acquireReference: false)?.Dispose();
                    waiterCompleted = true;
                    return Result<AssetHandle<T>>.Failure(AssetErrors.TypeMismatch(contentId, typeof(T), actualType));
                }

                CompleteWaiter(contentId, sharedLoad, acquireReference: true)?.Dispose();
                waiterCompleted = true;
                return Result<AssetHandle<T>>.Success(
                    new AssetHandle<T>(contentId, value, () => Release(contentId, sharedLoad)));
            }
            catch (OperationCanceledException)
            {
                if (sharedLoad != null && !waiterCompleted)
                {
                    CompleteWaiter(contentId, sharedLoad, acquireReference: false)?.Dispose();
                    waiterCompleted = true;
                }
                var error = timeoutSource?.IsCancellationRequested == true
                    && !cancellationToken.IsCancellationRequested
                    ? AssetErrors.Timeout(contentId)
                    : AssetErrors.Cancelled(contentId);
                return Result<AssetHandle<T>>.Failure(error);
            }
            catch (Exception exception)
            {
                if (sharedLoad != null && !waiterCompleted)
                {
                    CompleteWaiter(contentId, sharedLoad, acquireReference: false)?.Dispose();
                    waiterCompleted = true;
                }
                return Result<AssetHandle<T>>.Failure(AssetErrors.Failed(contentId, exception.Message));
            }
            finally
            {
                linkedSource?.Dispose();
                timeoutSource?.Dispose();
            }
        }

        public async Task<Result<AssetPreloadScope>> PreloadScopeAsync(
            IEnumerable<ContentId> contentIds,
            CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
        {
            if (contentIds == null) throw new ArgumentNullException(nameof(contentIds));

            var distinct = new List<ContentId>();
            var seen = new HashSet<ContentId>();
            foreach (var contentId in contentIds) if (seen.Add(contentId)) distinct.Add(contentId);
            var handles = new List<IDisposable>();
            foreach (var contentId in distinct)
            {
                var loaded = await LoadAsync<object>(contentId, cancellationToken, timeout).ConfigureAwait(false);
                if (!loaded.IsSuccess)
                {
                    for (var index = handles.Count - 1; index >= 0; index--) handles[index].Dispose();
                    return Result<AssetPreloadScope>.Failure(loaded.Error);
                }

                handles.Add(loaded.Value);
            }

            return Result<AssetPreloadScope>.Success(new AssetPreloadScope(distinct.AsReadOnly(), handles));
        }

        public async Task<Result> PreloadAsync(
            IEnumerable<ContentId> contentIds,
            CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
        {
            var preloaded = await PreloadScopeAsync(contentIds, cancellationToken, timeout).ConfigureAwait(false);
            if (!preloaded.IsSuccess) return Result.Failure(preloaded.Error);
            preloaded.Value.Dispose();
            return Result.Success();
        }

        public AssetProviderDiagnostics GetDiagnostics()
        {
            lock (_gate)
            {
                long retainedBytes = 0;
                var retainedEntries = 0;
                var leakedContentIds = new List<ContentId>();
                foreach (var pair in _loads)
                {
                    if (pair.Value.References > 0) leakedContentIds.Add(pair.Key);
                    if (!pair.Value.LoadTask.IsCompleted || pair.Value.LeaseReleased) continue;
                    var result = pair.Value.LoadTask.GetAwaiter().GetResult();
                    if (!result.IsSuccess) continue;
                    retainedEntries++;
                    retainedBytes += result.Value.SizeBytes;
                }

                return new AssetProviderDiagnostics(
                    retainedBytes,
                    long.MaxValue,
                    _activeHandles,
                    retainedEntries,
                    leakedContentIds);
            }
        }

        private SharedLoad ReserveLoad(ContentId contentId, string address, out bool created)
        {
            lock (_gate)
            {
                if (!_loads.TryGetValue(contentId, out var sharedLoad))
                {
                    var lifetime = new CancellationTokenSource();
                    sharedLoad = new SharedLoad(LoadAdapterAsync(contentId, address, lifetime.Token), lifetime);
                    _loads.Add(contentId, sharedLoad);
                    created = true;
                }
                else
                {
                    created = false;
                }

                sharedLoad.Waiters++;
                return sharedLoad;
            }
        }

        private async Task<Result<AddressablesAssetLease>> LoadAdapterAsync(
            ContentId contentId,
            string address,
            CancellationToken cancellationToken)
        {
            try
            {
                return await _adapter.LoadAsync(address, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return Result<AddressablesAssetLease>.Failure(AssetErrors.Cancelled(contentId));
            }
            catch (Exception exception)
            {
                return Result<AddressablesAssetLease>.Failure(AssetErrors.Failed(contentId, exception.Message));
            }
        }

        private async Task ObserveCompletionAsync(ContentId contentId, SharedLoad sharedLoad)
        {
            await sharedLoad.LoadTask.ConfigureAwait(false);
            AddressablesAssetLease? release;
            lock (_gate)
            {
                sharedLoad.Lifetime.Dispose();
                release = TryDetach(contentId, sharedLoad);
            }
            release?.Dispose();
        }

        private AddressablesAssetLease? CompleteWaiter(
            ContentId contentId,
            SharedLoad sharedLoad,
            bool acquireReference)
        {
            lock (_gate)
            {
                if (sharedLoad.Waiters <= 0)
                    throw new InvalidOperationException("Addressables shared load has no reserved waiter.");
                sharedLoad.Waiters--;
                if (acquireReference)
                {
                    sharedLoad.References++;
                    _activeHandles++;
                }
                return TryDetach(contentId, sharedLoad);
            }
        }

        private void Release(ContentId contentId, SharedLoad sharedLoad)
        {
            AddressablesAssetLease? release;
            lock (_gate)
            {
                if (sharedLoad.References <= 0) return;
                sharedLoad.References--;
                _activeHandles--;
                release = TryDetach(contentId, sharedLoad);
            }
            release?.Dispose();
        }

        private AddressablesAssetLease? TryDetach(ContentId contentId, SharedLoad sharedLoad)
        {
            if (sharedLoad.Waiters > 0 || sharedLoad.References > 0) return null;
            if (!sharedLoad.IsDetached)
            {
                if (_loads.TryGetValue(contentId, out var current) && ReferenceEquals(current, sharedLoad))
                {
                    _loads.Remove(contentId);
                }
                sharedLoad.IsDetached = true;
            }

            if (!sharedLoad.LoadTask.IsCompleted)
            {
                sharedLoad.Lifetime.Cancel();
                return null;
            }
            if (sharedLoad.LeaseReleased) return null;
            var result = sharedLoad.LoadTask.GetAwaiter().GetResult();
            if (!result.IsSuccess) return null;
            sharedLoad.LeaseReleased = true;
            return result.Value;
        }
    }
}
