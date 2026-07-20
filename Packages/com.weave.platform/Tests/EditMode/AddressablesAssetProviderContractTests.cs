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
            var protocolTypes = new[] { typeof(IAssetProvider), typeof(AssetHandle<>), typeof(AssetProviderDiagnostics) };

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

        private static AddressablesAssetCatalog Catalog(ContentId id, string address) =>
            new AddressablesAssetCatalog(new[] { new AddressablesAssetBinding(id, address) });

        private sealed class RecordingAddressablesAdapter : IAddressablesAdapter
        {
            private readonly Dictionary<string, object> _assets = new Dictionary<string, object>();

            public string? LastAddress { get; private set; }

            public int ReleaseCount { get; private set; }

            public bool WaitForCancellation { get; set; }

            public bool IgnoreCancellation { get; set; }

            public void Add(string address, object asset) => _assets.Add(address, asset);

            public async Task<Result<AddressablesAssetLease>> LoadAsync(
                string address,
                CancellationToken cancellationToken)
            {
                LastAddress = address;
                if (WaitForCancellation && !IgnoreCancellation)
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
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
