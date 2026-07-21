#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Kernel;
using Weave.UI;

namespace Weave.Tests
{
    public sealed class UIViewRouterContractTests
    {
        private static readonly UIScreenKey Details = new UIScreenKey("combat.details");
        private static readonly ContentId DetailsView = new ContentId("ui.reference-combat.details");

        [Test]
        public void ContentBackedViewEntersBeforeTheRouteCommitsAndReleasesOnClose()
        {
            var factory = new RecordingViewFactory();
            var transitions = new RecordingTransitionDriver();
            using var router = CreateRouter(factory, transitions);

            var result = router.PushAsync(new UIScreenRequest(Details, new object()), UIRoutePresencePolicy.Reject)
                .GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(factory.Created, Is.EqualTo(1));
            Assert.That(transitions.EnterCount, Is.EqualTo(1));
            Assert.That(router.ActiveScreen, Is.EqualTo(Details));

            router.Close();

            Assert.That(factory.Handle.DisposeCount, Is.EqualTo(1));
            Assert.That(router.ActiveScreen, Is.Null);
        }

        [Test]
        public void CancelledCreationDisposesALateView()
        {
            var factory = new RecordingViewFactory { Deferred = new TaskCompletionSource<Result<IUIViewHandle>>() };
            using var router = CreateRouter(factory, new RecordingTransitionDriver());
            using var cancellation = new CancellationTokenSource();

            var pending = router.PushAsync(new UIScreenRequest(Details, new object()), UIRoutePresencePolicy.Reject, cancellation.Token);
            cancellation.Cancel();
            var result = pending.GetAwaiter().GetResult();
            factory.Deferred!.SetResult(Result<IUIViewHandle>.Success(factory.Handle));

            Assert.That(result.IsSuccess, Is.False);
            SpinWait.SpinUntil(() => factory.Handle.DisposeCount == 1, TimeSpan.FromSeconds(1));
            Assert.That(factory.Handle.DisposeCount, Is.EqualTo(1));
            Assert.That(router.ActiveScreen, Is.Null);
        }

        [Test]
        public void CancelledEnterDoesNotCommitTheRouteAndReleasesTheView()
        {
            var factory = new RecordingViewFactory();
            var transitions = new RecordingTransitionDriver
            {
                DeferredEnter = new TaskCompletionSource<Result<UITransitionResult>>()
            };
            using var router = CreateRouter(factory, transitions);
            using var cancellation = new CancellationTokenSource();

            var opening = router.PushAsync(
                new UIScreenRequest(Details, new object()),
                UIRoutePresencePolicy.Reject,
                cancellation.Token);
            cancellation.Cancel();
            transitions.DeferredEnter.SetResult(
                Result<UITransitionResult>.Success(UITransitionResult.Completed));
            var result = opening.GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(router.ActiveScreen, Is.Null);
            Assert.That(factory.Handle.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void FailedExitKeepsTheCurrentRouteOwned()
        {
            var factory = new RecordingViewFactory();
            var transitions = new RecordingTransitionDriver { FailExit = true };
            using var router = CreateRouter(factory, transitions);
            router.PushAsync(new UIScreenRequest(Details, new object()), UIRoutePresencePolicy.Reject)
                .GetAwaiter().GetResult();

            var result = router.PopAsync().GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(router.ActiveScreen, Is.EqualTo(Details));
            Assert.That(factory.Handle.DisposeCount, Is.Zero);
        }

        [Test]
        public void GracefulCloseExitsBeforeReleasingTheView()
        {
            var factory = new RecordingViewFactory();
            var transitions = new RecordingTransitionDriver();
            using var router = CreateRouter(factory, transitions);
            router.PushAsync(new UIScreenRequest(Details, new object()), UIRoutePresencePolicy.Reject)
                .GetAwaiter().GetResult();

            var result = router.CloseAsync().GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(transitions.ExitCount, Is.EqualTo(1));
            Assert.That(factory.Handle.DisposeCount, Is.EqualTo(1));
            Assert.That(router.ActiveScreen, Is.Null);
        }

        private static UIRouter CreateRouter(RecordingViewFactory factory, RecordingTransitionDriver transitions)
        {
            var definition = new UIScreenDefinition(Details, contentId: DetailsView);
            var catalog = new UIScreenCatalog(new[] { definition });
            var created = UIRouter.Create(catalog, new Backend(), factory, transitions);
            Assert.That(created.IsSuccess, Is.True);
            return created.Value;
        }

        private sealed class Backend : IUIScreenBackend
        {
            public UIBackendDescriptor Descriptor { get; } = new UIBackendDescriptor("test.views", Array.Empty<UIBackendCapability>());

            public Task<Result<IUIScreenLease>> OpenAsync(UIScreenRequest request, UIScreenScope scope, CancellationToken cancellationToken) =>
                Task.FromResult(Result<IUIScreenLease>.Failure(UIRouterErrors.OpenFailed(request.Screen, "The view factory should be used.")));
        }

        private sealed class RecordingViewFactory : IUIViewFactory
        {
            public int Created { get; private set; }
            public RecordingViewHandle Handle { get; } = new RecordingViewHandle();
            public TaskCompletionSource<Result<IUIViewHandle>>? Deferred { get; set; }

            public Task<Result<IUIViewHandle>> CreateAsync(UIScreenRequest request, ContentId contentId, UIScreenScope scope, CancellationToken cancellationToken)
            {
                Created++;
                return Deferred?.Task ?? Task.FromResult(Result<IUIViewHandle>.Success(Handle));
            }
        }

        private sealed class RecordingViewHandle : IUIViewHandle
        {
            public UIScreenKey Screen => Details;
            public int DisposeCount { get; private set; }
            public UIViewDiagnostic Diagnostics => new UIViewDiagnostic(Screen, UIScreenPresentation.Page, UIScreenLifecycle.Active, DisposeCount != 0);
            public void SetInputBlocked(bool isBlocked) { }
            public void RememberFocus() { }
            public void RestoreFocus() { }
            public void Dispose()
            {
                if (DisposeCount == 0)
                {
                    DisposeCount++;
                }
            }
        }

        private sealed class RecordingTransitionDriver : IUITransitionDriver
        {
            public int EnterCount { get; private set; }
            public int ExitCount { get; private set; }
            public bool FailExit { get; set; }
            public TaskCompletionSource<Result<UITransitionResult>>? DeferredEnter { get; set; }

            public Task<Result<UITransitionResult>> RunAsync(IUIViewHandle view, UITransitionContext context, CancellationToken cancellationToken)
            {
                if (context.Kind == UITransitionKind.Enter)
                {
                    EnterCount++;
                    if (DeferredEnter != null)
                    {
                        return DeferredEnter.Task;
                    }
                }

                if (context.Kind == UITransitionKind.Exit)
                {
                    ExitCount++;
                    if (FailExit)
                    {
                        return Task.FromResult(Result<UITransitionResult>.Failure(
                            UIRouterErrors.LifecycleFailed(view.Screen, "exit", "Injected transition failure.")));
                    }
                }

                return Task.FromResult(Result<UITransitionResult>.Success(UITransitionResult.Completed));
            }
        }
    }
}
