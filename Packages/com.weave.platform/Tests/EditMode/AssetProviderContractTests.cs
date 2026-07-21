#nullable enable

using System;
using System.Threading;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Resources;

namespace Weave.Tests
{
    public sealed class AssetProviderContractTests
    {
        [Test]
        public void LoadsTypedValueAndReleasesReference()
        {
            var provider = new MemoryAssetProvider();
            provider.Register(new ContentId("fixture.asset"), "value", 4);
            var result = provider.LoadAsync<string>(new ContentId("fixture.asset")).GetAwaiter().GetResult();
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Value, Is.EqualTo("value"));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.EqualTo(1));
            result.Value.Dispose();
            result.Value.Dispose();
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.EqualTo(0));
        }

        [Test]
        public void SupportsCancellationAndTimeout()
        {
            var provider = new MemoryAssetProvider();
            var id = new ContentId("slow.asset");
            provider.Register(id, "value");
            provider.InjectDelay(id, TimeSpan.FromMilliseconds(100));
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var cancelled = provider.LoadAsync<string>(id, cancellation.Token).GetAwaiter().GetResult();
            var timedOut = provider.LoadAsync<string>(id, timeout: TimeSpan.FromMilliseconds(1)).GetAwaiter().GetResult();
            Assert.That(cancelled.Error.Code, Is.EqualTo("asset.cancelled"));
            Assert.That(timedOut.Error.Code, Is.EqualTo("asset.timeout"));
        }

        [Test]
        public void EvictsReleasedEntriesWhenBudgetIsExceeded()
        {
            var provider = new MemoryAssetProvider(4);
            provider.Register(new ContentId("a"), "a", 4);
            var handle = provider.LoadAsync<string>(new ContentId("a")).GetAwaiter().GetResult();
            handle.Value.Dispose();
            provider.Register(new ContentId("b"), "b", 4);
            var diagnostics = provider.GetDiagnostics();
            Assert.That(diagnostics.IsWithinBudget, Is.True);
            Assert.That(diagnostics.ActiveHandles, Is.Zero);
        }

        [Test]
        public void LeakDiagnosticsTrackOutstandingContentHandles()
        {
            var provider = new MemoryAssetProvider();
            var id = new ContentId("leak.fixture");
            provider.Register(id, "value");

            var loaded = provider.LoadAsync<string>(id).GetAwaiter().GetResult();

            Assert.That(provider.GetDiagnostics().LeakedContentIds, Does.Contain(id));
            loaded.Value.Dispose();
            Assert.That(provider.GetDiagnostics().LeakedContentIds, Is.Empty);
        }

        [Test]
        public void PreloadScopeKeepsDistinctMemoryAssetsReferencedUntilDisposed()
        {
            var provider = new MemoryAssetProvider();
            var id = new ContentId("preload.memory.fixture");
            provider.Register(id, "value");

            var preloaded = provider.PreloadScopeAsync(new[] { id, id }).GetAwaiter().GetResult();

            Assert.That(preloaded.IsSuccess, Is.True);
            Assert.That(preloaded.Value.ContentIds, Is.EqualTo(new[] { id }));
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.EqualTo(1));
            preloaded.Value.Dispose();
            Assert.That(provider.GetDiagnostics().ActiveHandles, Is.Zero);
        }
    }
}
