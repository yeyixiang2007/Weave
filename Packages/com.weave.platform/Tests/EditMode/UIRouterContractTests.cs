#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Kernel;
using Weave.UI;

namespace Weave.Tests
{
    public sealed class UIRouterContractTests
    {
        private static readonly UIScreenKey Overview = new UIScreenKey("combat.overview");

        [Test]
        public void MissingRequiredCapabilityRejectsBackendBeforeOpeningAnyScreen()
        {
            var backend = new RecordingBackend();
            var catalog = new UIScreenCatalog(new[]
            {
                new UIScreenDefinition(Overview, new[] { UIBackendCapabilities.BidirectionalLayout })
            });

            var created = UIRouter.Create(catalog, backend);

            Assert.That(created.IsSuccess, Is.False);
            Assert.That(created.Error.Code, Is.EqualTo("ui.backend.capability_missing"));
            Assert.That(backend.OpenCount, Is.Zero);
        }

        [Test]
        public void CancellingOpenReleasesLateBackendLease()
        {
            var backend = new RecordingBackend();
            var pending = backend.DeferOpen();
            using var router = CreateRouter(backend);
            using var cancellation = new CancellationTokenSource();

            var opening = router.OpenAsync(new UIScreenRequest(Overview, new object()), cancellation.Token);
            cancellation.Cancel();
            var result = opening.GetAwaiter().GetResult();
            var lateLease = new RecordingLease(Overview);
            pending.SetResult(Result<IUIScreenLease>.Success(lateLease));
            WaitUntilAsync(() => lateLease.DisposeCount > 0).GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("ui.screen.open_cancelled"));
            Assert.That(lateLease.DisposeCount, Is.EqualTo(1));
            Assert.That(router.ActiveScreen, Is.Null);
        }

        [Test]
        public void ReplacingBackendClosesActiveScreenBeforeNewBackendUse()
        {
            var original = new RecordingBackend();
            var replacement = new RecordingBackend();
            var originalLease = original.CompleteOpen();
            var replacementLease = replacement.CompleteOpen();
            using var router = CreateRouter(original);

            Assert.That(
                router.OpenAsync(new UIScreenRequest(Overview, new object())).GetAwaiter().GetResult().IsSuccess,
                Is.True);
            Assert.That(router.ReplaceBackendAsync(replacement).GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(originalLease.DisposeCount, Is.EqualTo(1));
            Assert.That(router.ActiveScreen, Is.Null);

            Assert.That(
                router.OpenAsync(new UIScreenRequest(Overview, new object())).GetAwaiter().GetResult().IsSuccess,
                Is.True);
            Assert.That(router.Backend.Name, Is.EqualTo("test.replacement"));
            Assert.That(replacementLease.DisposeCount, Is.Zero);
        }

        [Test]
        public void RepeatedPageVisitsReleaseEveryScreenAndScopeResource()
        {
            const int NavigationChurn = 256;
            var backend = new RecordingBackend();
            using var router = CreateRouter(backend);

            for (var visit = 0; visit < NavigationChurn; visit++)
            {
                backend.CompleteOpen();
                var result = router.OpenAsync(new UIScreenRequest(Overview, new object()))
                    .GetAwaiter().GetResult();
                Assert.That(result.IsSuccess, Is.True);
                router.Close();
            }

            Assert.That(backend.OpenCount, Is.EqualTo(NavigationChurn));
            Assert.That(backend.LeaseDisposeCount, Is.EqualTo(NavigationChurn));
            Assert.That(backend.ScopeResourceDisposeCount, Is.EqualTo(NavigationChurn));
            Assert.That(router.ActiveScreen, Is.Null);
        }

        [Test]
        public void ReleasedPageBindingsAreCollectibleAfterNavigationChurn()
        {
            var references = CreateReleasedPageReferences();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.That(references.All(reference => !reference.IsAlive), Is.True);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IReadOnlyList<WeakReference> CreateReleasedPageReferences()
        {
            const int RetentionProbeVisits = 64;
            var references = new List<WeakReference>();
            var backend = new RecordingBackend(references);
            using var router = CreateRouter(backend);
            for (var visit = 0; visit < RetentionProbeVisits; visit++)
            {
                backend.CompleteOpen();
                router.OpenAsync(new UIScreenRequest(Overview, new object())).GetAwaiter().GetResult();
                router.Close();
            }

            return references;
        }

        private static UIRouter CreateRouter(IUIScreenBackend backend)
        {
            var catalog = new UIScreenCatalog(new[]
            {
                new UIScreenDefinition(Overview, new[]
                {
                    UIBackendCapabilities.DataBinding,
                    UIBackendCapabilities.TextRendering
                })
            });
            var created = UIRouter.Create(catalog, backend);
            Assert.That(created.IsSuccess, Is.True);
            return created.Value;
        }

        private static async Task WaitUntilAsync(Func<bool> predicate)
        {
            var timeout = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (!predicate() && DateTime.UtcNow < timeout)
            {
                await Task.Yield();
            }

            Assert.That(predicate(), Is.True);
        }

        private sealed class RecordingBackend : IUIScreenBackend
        {
            private readonly Queue<Task<Result<IUIScreenLease>>> _opens = new Queue<Task<Result<IUIScreenLease>>>();
            private readonly IReadOnlyList<WeakReference>? _references;

            public RecordingBackend(IReadOnlyList<WeakReference>? references = null)
            {
                _references = references;
                Descriptor = new UIBackendDescriptor(
                    references == null ? "test.replacement" : "test.collectibility",
                    new[] { UIBackendCapabilities.DataBinding, UIBackendCapabilities.TextRendering });
            }

            public UIBackendDescriptor Descriptor { get; }
            public int OpenCount { get; private set; }
            public int LeaseDisposeCount { get; private set; }
            public int ScopeResourceDisposeCount { get; private set; }

            public Task<Result<IUIScreenLease>> OpenAsync(UIScreenRequest request, UIScreenScope scope, CancellationToken cancellationToken)
            {
                OpenCount++;
                scope.Own(new DelegateResource(() => ScopeResourceDisposeCount++));
                return _opens.Dequeue();
            }

            public TaskCompletionSource<Result<IUIScreenLease>> DeferOpen()
            {
                var completion = new TaskCompletionSource<Result<IUIScreenLease>>();
                _opens.Enqueue(completion.Task);
                return completion;
            }

            public RecordingLease CompleteOpen()
            {
                var lease = new RecordingLease(Overview, () => LeaseDisposeCount++);
                if (_references is List<WeakReference> references)
                {
                    references.Add(new WeakReference(lease));
                }
                _opens.Enqueue(Task.FromResult(Result<IUIScreenLease>.Success(lease)));
                return lease;
            }
        }

        private sealed class RecordingLease : IUIScreenLease
        {
            private readonly Action? _disposed;

            public RecordingLease(UIScreenKey screen, Action? disposed = null)
            {
                Screen = screen;
                _disposed = disposed;
            }

            public UIScreenKey Screen { get; }
            public int DisposeCount { get; private set; }

            public void Dispose()
            {
                DisposeCount++;
                _disposed?.Invoke();
            }
        }

        private sealed class DelegateResource : IDisposable
        {
            private Action? _dispose;

            public DelegateResource(Action dispose) => _dispose = dispose;

            public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
        }
    }
}
