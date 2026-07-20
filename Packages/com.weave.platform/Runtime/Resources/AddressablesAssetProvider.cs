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
        private readonly AddressablesAssetCatalog _catalog;
        private readonly IAddressablesAdapter _adapter;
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

            CancellationTokenSource? timeoutSource = null;
            CancellationTokenSource? linkedSource = null;
            AddressablesAssetLease? lease = null;
            try
            {
                if (timeout.HasValue)
                {
                    if (timeout.Value <= TimeSpan.Zero)
                    {
                        return Result<AssetHandle<T>>.Failure(AssetErrors.Timeout(contentId));
                    }

                    timeoutSource = new CancellationTokenSource(timeout.Value);
                    linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
                }

                var loaded = await _adapter
                    .LoadAsync(address, linkedSource?.Token ?? cancellationToken)
                    .ConfigureAwait(false);
                if (!loaded.IsSuccess)
                {
                    return Result<AssetHandle<T>>.Failure(loaded.Error);
                }

                lease = loaded.Value;
                var operationToken = linkedSource?.Token ?? cancellationToken;
                operationToken.ThrowIfCancellationRequested();
                if (lease.Value is not T value)
                {
                    var actualType = lease.Value.GetType();
                    lease.Dispose();
                    lease = null;
                    return Result<AssetHandle<T>>.Failure(AssetErrors.TypeMismatch(contentId, typeof(T), actualType));
                }

                Interlocked.Increment(ref _activeHandles);
                return Result<AssetHandle<T>>.Success(
                    new AssetHandle<T>(contentId, value, () => Release(lease)));
            }
            catch (OperationCanceledException)
            {
                lease?.Dispose();
                var error = timeoutSource?.IsCancellationRequested == true
                    && !cancellationToken.IsCancellationRequested
                    ? AssetErrors.Timeout(contentId)
                    : AssetErrors.Cancelled(contentId);
                return Result<AssetHandle<T>>.Failure(error);
            }
            catch (Exception exception)
            {
                lease?.Dispose();
                return Result<AssetHandle<T>>.Failure(AssetErrors.Failed(contentId, exception.Message));
            }
            finally
            {
                linkedSource?.Dispose();
                timeoutSource?.Dispose();
            }
        }

        public async Task<Result> PreloadAsync(
            IEnumerable<ContentId> contentIds,
            CancellationToken cancellationToken = default,
            TimeSpan? timeout = null)
        {
            if (contentIds == null) throw new ArgumentNullException(nameof(contentIds));

            foreach (var contentId in contentIds.Distinct())
            {
                var loaded = await LoadAsync<object>(contentId, cancellationToken, timeout).ConfigureAwait(false);
                if (!loaded.IsSuccess)
                {
                    return Result.Failure(loaded.Error);
                }

                loaded.Value.Dispose();
            }

            return Result.Success();
        }

        public AssetProviderDiagnostics GetDiagnostics() =>
            new AssetProviderDiagnostics(0, long.MaxValue, Volatile.Read(ref _activeHandles), 0);

        private void Release(AddressablesAssetLease lease)
        {
            try { lease.Dispose(); }
            finally { Interlocked.Decrement(ref _activeHandles); }
        }
    }
}
