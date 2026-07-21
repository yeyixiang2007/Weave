#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Resources;

namespace Weave.Tests
{
    public sealed class AddressablesAssetProviderContractTests
    {
        [Test]
        public void CatalogKeepsContentIdentityStableWhenAddressChanges()
        {
            var id = new ContentId("portrait.hero");
            var movedCatalog = new AddressablesAssetCatalog(new[]
            {
                new AddressablesAssetBinding(id, "ui/portraits/hero")
            });
            var adapter = new RecordingAddressablesAdapter();
            adapter.Add("ui/portraits/hero", "portrait");
            var provider = new AddressablesAssetProvider(movedCatalog, adapter);

            var loaded = provider.LoadAsync<string>(id).GetAwaiter().GetResult();

            Assert.That(loaded.IsSuccess, Is.True);
            Assert.That(loaded.Value.ContentId, Is.EqualTo(id));
            Assert.That(adapter.LastAddress, Is.EqualTo("ui/portraits/hero"));
            loaded.Value.Dispose();
        }

        [Test]
        public void AdapterLeaseIsReleasedExactlyOnceByRepeatedHandleDisposal()
        {
            var id = new ContentId("audio.confirm");
            var catalog = Catalog(id, "audio/confirm");
            var adapter = new RecordingAddressablesAdapter();
            adapter.Add("audio/confirm", "clip");
            var provider = new AddressablesAssetProvider(catalog, adapter);
            var loaded = provider.LoadAsync<string>(id).GetAwaiter().GetResult();

            loaded.Value.Dispose();
            loaded.Value.Dispose();

            Assert.That(adapter.ReleaseCount, Is.EqualTo(1));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [Test]
        public void TypeMismatchReleasesAdapterLease()
        {
            var id = new ContentId("texture.banner");
            var adapter = new RecordingAddressablesAdapter();
            adapter.Add("textures/banner", new object());
            var provider = new AddressablesAssetProvider(Catalog(id, "textures/banner"), adapter);

            var loaded = provider.LoadAsync<string>(id).GetAwaiter().GetResult();

            Assert.That(loaded.IsSuccess, Is.False);
            Assert.That(loaded.Error.Code, Is.EqualTo("asset.type_mismatch"));
            Assert.That(adapter.ReleaseCount, Is.EqualTo(1));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [Test]
        public void CancellationDoesNotProduceOrLeakAHandle()
        {
            var id = new ContentId("scene.cancelled");
            var adapter = new RecordingAddressablesAdapter { WaitForCancellation = true };
            var provider = new AddressablesAssetProvider(Catalog(id, "scenes/cancelled"), adapter);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var loaded = provider.LoadAsync<object>(id, cancellation.Token).GetAwaiter().GetResult();

            Assert.That(loaded.IsSuccess, Is.False);
            Assert.That(loaded.Error.Code, Is.EqualTo("asset.cancelled"));
            Assert.That(adapter.ReleaseCount, Is.Zero);
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [Test]
        public void CancellationAfterAdapterSuccessReleasesReturnedLease()
        {
            var id = new ContentId("scene.late-cancel");
            var adapter = new RecordingAddressablesAdapter { IgnoreCancellation = true };
            adapter.Add("scenes/late-cancel", new object());
            var provider = new AddressablesAssetProvider(Catalog(id, "scenes/late-cancel"), adapter);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var loaded = provider.LoadAsync<object>(id, cancellation.Token).GetAwaiter().GetResult();

            Assert.That(loaded.IsSuccess, Is.False);
            Assert.That(loaded.Error.Code, Is.EqualTo("asset.cancelled"));
            Assert.That(adapter.ReleaseCount, Is.EqualTo(1));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [Test]
        public void PublicResourceProtocolHasNoAddressablesTypes()
        {
            var protocolTypes = new[]
            {
                typeof(IAssetProvider),
                typeof(AssetHandle<>),
                typeof(AssetPreloadScope),
                typeof(AssetProviderDiagnostics)
            };

            foreach (var type in protocolTypes)
            {
                Assert.That(type.FullName, Does.Not.Contain("UnityEngine"));
                foreach (var method in type.GetMethods())
                {
                    Assert.That(method.ReturnType.FullName ?? string.Empty, Does.Not.Contain("AddressableAssets"));
                    foreach (var parameter in method.GetParameters())
                    {
                        Assert.That(parameter.ParameterType.FullName ?? string.Empty, Does.Not.Contain("AddressableAssets"));
                    }
                }
            }
        }

        [Test]
        public void ConcurrentLoadsShareAdapterLeaseUntilEveryHandleReleases()
        {
            var id = new ContentId("shared.fixture");
            var adapter = new RecordingAddressablesAdapter();
            adapter.Add("shared/fixture", "value");
            adapter.DeferLoads();
            var provider = new AddressablesAssetProvider(Catalog(id, "shared/fixture"), adapter);

            var first = provider.LoadAsync<string>(id);
            var second = provider.LoadAsync<string>(id);
            Assert.That(adapter.LoadCount, Is.EqualTo(1));
            adapter.CompleteLoads();
            var firstResult = first.GetAwaiter().GetResult();
            var secondResult = second.GetAwaiter().GetResult();

            Assert.That(firstResult.IsSuccess, Is.True);
            Assert.That(secondResult.IsSuccess, Is.True);
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.EqualTo(2));
            firstResult.Value.Dispose();
            Assert.That(adapter.ReleaseCount, Is.Zero);
            secondResult.Value.Dispose();
            Assert.That(adapter.ReleaseCount, Is.EqualTo(1));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [Test]
        public void CancellingOneSharedWaiterDoesNotCancelTheRemainingLoad()
        {
            var id = new ContentId("shared.cancel.fixture");
            var adapter = new RecordingAddressablesAdapter();
            adapter.Add("shared/cancel", "value");
            adapter.DeferLoads();
            var provider = new AddressablesAssetProvider(Catalog(id, "shared/cancel"), adapter);
            using var cancellation = new CancellationTokenSource();

            var cancelled = provider.LoadAsync<string>(id, cancellation.Token);
            var retained = provider.LoadAsync<string>(id);
            cancellation.Cancel();
            adapter.CompleteLoads();
            var cancelledResult = cancelled.GetAwaiter().GetResult();
            var retainedResult = retained.GetAwaiter().GetResult();

            Assert.That(cancelledResult.Error.Code, Is.EqualTo("asset.cancelled"));
            Assert.That(retainedResult.IsSuccess, Is.True);
            Assert.That(adapter.LoadCount, Is.EqualTo(1));
            Assert.That(adapter.ReleaseCount, Is.Zero);
            retainedResult.Value.Dispose();
            Assert.That(adapter.ReleaseCount, Is.EqualTo(1));
        }

        [Test]
        public void PreloadScopeRetainsDistinctAssetsUntilScopeDisposal()
        {
            var id = new ContentId("preload.fixture");
            var adapter = new RecordingAddressablesAdapter();
            adapter.Add("preload/fixture", "value");
            var provider = new AddressablesAssetProvider(Catalog(id, "preload/fixture"), adapter);

            var preloaded = provider.PreloadScopeAsync(new[] { id, id }).GetAwaiter().GetResult();

            Assert.That(preloaded.IsSuccess, Is.True);
            Assert.That(preloaded.Value.ContentIds, Is.EqualTo(new[] { id }));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.EqualTo(1));
            Assert.That(adapter.LoadCount, Is.EqualTo(1));
            Assert.That(adapter.ReleaseCount, Is.Zero);
            preloaded.Value.Dispose();
            preloaded.Value.Dispose();
            Assert.That(adapter.ReleaseCount, Is.EqualTo(1));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        private static AddressablesAssetCatalog Catalog(ContentId id, string address) =>
            new AddressablesAssetCatalog(new[] { new AddressablesAssetBinding(id, address) });

        private sealed class RecordingAddressablesAdapter : IAddressablesAdapter
        {
            private readonly Dictionary<string, object> _assets = new Dictionary<string, object>();

            public string? LastAddress { get; private set; }

            public int ReleaseCount { get; private set; }

            public int LoadCount { get; private set; }

            public bool WaitForCancellation { get; set; }

            public bool IgnoreCancellation { get; set; }

            private TaskCompletionSource<bool>? _loadGate;

            public void Add(string address, object asset) => _assets.Add(address, asset);

            public void DeferLoads() =>
                _loadGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public void CompleteLoads() => _loadGate?.TrySetResult(true);

            public async Task<Result<AddressablesAssetLease>> LoadAsync(
                string address,
                CancellationToken cancellationToken)
            {
                LastAddress = address;
                LoadCount++;
                if (WaitForCancellation && !IgnoreCancellation)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
                }

                if (_loadGate != null)
                {
                    if (IgnoreCancellation)
                    {
                        await _loadGate.Task.ConfigureAwait(false);
                    }
                    else
                    {
                        var cancelled = Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                        if (await Task.WhenAny(_loadGate.Task, cancelled).ConfigureAwait(false) != _loadGate.Task)
                            cancellationToken.ThrowIfCancellationRequested();
                    }
                }

                if (!_assets.TryGetValue(address, out var asset))
                {
                    return Result<AddressablesAssetLease>.Failure(
                        new Error("addressables.not_found", ErrorCategory.NotFound, address, true));
                }

                return Result<AddressablesAssetLease>.Success(
                    new AddressablesAssetLease(asset, () => ReleaseCount++));
            }
        }
    }
}
