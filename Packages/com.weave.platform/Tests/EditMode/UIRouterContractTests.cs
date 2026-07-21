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
        private static readonly UIScreenKey Details = new UIScreenKey("combat.details");
        private static readonly UIScreenKey Confirmation = new UIScreenKey("combat.strike.confirmation");

        private sealed class OverviewContext
        {
        }

        private sealed class DetailsContext
        {
        }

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
        public void TypedDefinitionRejectsWrongBindingContextBeforeBackendOpen()
        {
            var backend = new RecordingBackend();
            var definition = new UIScreenDefinition<OverviewContext>(Overview, new[]
            {
                UIBackendCapabilities.DataBinding,
                UIBackendCapabilities.TextRendering
            });
            var catalog = new UIScreenCatalog(new UIScreenDefinition[] { definition });
            var created = UIRouter.Create(catalog, backend);

            Assert.That(created.IsSuccess, Is.True);
            using var router = created.Value;
            var result = router.OpenAsync(new UIScreenRequest(Overview, new DetailsContext()))
                .GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("ui.screen.binding_context_type_mismatch"));
            Assert.That(backend.OpenCount, Is.Zero);
        }

        [Test]
        public void TypedRequestCarriesItsDeclaredBindingContextToTheBackend()
        {
            var backend = new RecordingBackend();
            var definition = new UIScreenDefinition<OverviewContext>(Overview, new[]
            {
                UIBackendCapabilities.DataBinding,
                UIBackendCapabilities.TextRendering
            });
            var catalog = new UIScreenCatalog(new UIScreenDefinition[] { definition });
            var created = UIRouter.Create(catalog, backend);
            backend.CompleteOpen(Overview);

            Assert.That(created.IsSuccess, Is.True);
            using var router = created.Value;
            var request = new UIScreenRequest<OverviewContext>(definition, new OverviewContext());
            var result = router.OpenAsync(request).GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(backend.OpenCount, Is.EqualTo(1));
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
        public void PushAndPopPreservePageStateAndRestoreFocus()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var detailsLease = backend.CompleteOpen(Details);
            using var router = CreateRouter(backend);

            Assert.That(router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult().IsSuccess, Is.True);

            Assert.That(router.Diagnostics.Pages.Select(page => page.Screen), Is.EqualTo(new[] { Overview, Details }));
            Assert.That(router.Diagnostics.Pages[0].Lifecycle, Is.EqualTo(UIScreenLifecycle.Suspended));
            Assert.That(overviewLease.DisposeCount, Is.Zero);
            Assert.That(overviewLease.IsInputBlocked, Is.True);

            Assert.That(router.PopAsync().GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.ActiveScreen, Is.EqualTo(Overview));
            Assert.That(detailsLease.DisposeCount, Is.EqualTo(1));
            Assert.That(overviewLease.IsInputBlocked, Is.False);
            Assert.That(overviewLease.RestoreFocusCount, Is.EqualTo(1));
            Assert.That(overviewLease.EnterCount, Is.EqualTo(2));
        }

        [Test]
        public void ReplaceReleasesOnlyCurrentPage()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var detailsLease = backend.CompleteOpen(Details);
            var replacementLease = backend.CompleteOpen(Overview);
            using var router = CreateRouter(backend);

            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            var result = router.ReplaceAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.True);
            Assert.That(router.Diagnostics.Pages.Select(page => page.Screen), Is.EqualTo(new[] { Overview, Overview }));
            Assert.That(detailsLease.DisposeCount, Is.EqualTo(1));
            Assert.That(overviewLease.DisposeCount, Is.Zero);
            Assert.That(replacementLease.DisposeCount, Is.Zero);
        }

        [Test]
        public void ResetReleasesEveryPageAndModal()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var detailsLease = backend.CompleteOpen(Details);
            var modalLease = backend.CompleteOpen(Confirmation);
            using var router = CreateRouter(backend);

            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            Assert.That(router.ResetAsync().GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.Diagnostics.Pages, Is.Empty);
            Assert.That(router.Diagnostics.Modals, Is.Empty);
            Assert.That(new[] { overviewLease, detailsLease, modalLease }.All(lease => lease.DisposeCount == 1), Is.True);
        }

        [Test]
        public void CancelledOrFailedPushLeavesCurrentPageActive()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var cancelledOpen = backend.DeferOpen();
            using var router = CreateRouter(backend);

            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            using var cancellation = new CancellationTokenSource();
            var pushing = router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow, cancellation.Token);
            cancellation.Cancel();
            var cancelled = pushing.GetAwaiter().GetResult();
            var lateLease = new RecordingLease(Details);
            cancelledOpen.SetResult(Result<IUIScreenLease>.Success(lateLease));
            WaitUntilAsync(() => lateLease.DisposeCount == 1).GetAwaiter().GetResult();

            backend.FailOpen(Details);
            var failed = router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            Assert.That(cancelled.IsSuccess, Is.False);
            Assert.That(failed.IsSuccess, Is.False);
            Assert.That(router.ActiveScreen, Is.EqualTo(Overview));
            Assert.That(router.Diagnostics.Pages.Count, Is.EqualTo(1));
            Assert.That(overviewLease.DisposeCount, Is.Zero);
            Assert.That(overviewLease.IsInputBlocked, Is.False);
        }

        [Test]
        public void RejectPresencePolicyAndEmptyPopReturnStableErrors()
        {
            var backend = new RecordingBackend();
            backend.CompleteOpen(Overview);
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            var duplicate = router.PushAsync(Request(Overview), UIRoutePresencePolicy.Reject).GetAwaiter().GetResult();
            router.ResetAsync().GetAwaiter().GetResult();
            var empty = router.PopAsync().GetAwaiter().GetResult();

            Assert.That(duplicate.Error.Code, Is.EqualTo("ui.route.already_present"));
            Assert.That(empty.Error.Code, Is.EqualTo("ui.navigation.empty"));
            Assert.That(backend.OpenCount, Is.EqualTo(1));
        }

        [Test]
        public void ModalBlocksInputAndBackRestoresFocusBeforePoppingPage()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var modalLease = backend.CompleteOpen(Confirmation);
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            Assert.That(router.Diagnostics.CurrentModal?.Screen, Is.EqualTo(Confirmation));
            Assert.That(overviewLease.IsInputBlocked, Is.True);
            Assert.That(overviewLease.RememberFocusCount, Is.EqualTo(1));
            Assert.That(
                backend.Activity.IndexOf("remember:combat.overview"),
                Is.LessThan(backend.Activity.IndexOf("enter:combat.strike.confirmation")));

            Assert.That(router.HandleBackAsync().GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.ActiveScreen, Is.EqualTo(Overview));
            Assert.That(router.Diagnostics.Modals, Is.Empty);
            Assert.That(overviewLease.IsInputBlocked, Is.False);
            Assert.That(overviewLease.RestoreFocusCount, Is.EqualTo(1));
            Assert.That(modalLease.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void StackedModalsRestoreThePreviousModalBeforeThePage()
        {
            var backend = new RecordingBackend();
            var pageLease = backend.CompleteOpen(Overview);
            var confirmationLease = backend.CompleteOpen(Confirmation);
            var detailsModalLease = backend.CompleteOpen(Details);
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            Assert.That(router.Diagnostics.Modals.Select(item => item.Screen),
                Is.EqualTo(new[] { Confirmation, Details }));
            Assert.That(confirmationLease.IsInputBlocked, Is.True);
            Assert.That(pageLease.IsInputBlocked, Is.True);

            Assert.That(router.HandleBackAsync().GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.Diagnostics.CurrentModal?.Screen, Is.EqualTo(Confirmation));
            Assert.That(detailsModalLease.DisposeCount, Is.EqualTo(1));
            Assert.That(confirmationLease.IsInputBlocked, Is.False);
            Assert.That(pageLease.IsInputBlocked, Is.True);

            Assert.That(router.HandleBackAsync().GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.Diagnostics.Modals, Is.Empty);
            Assert.That(confirmationLease.DisposeCount, Is.EqualTo(1));
            Assert.That(pageLease.IsInputBlocked, Is.False);
            Assert.That(pageLease.RestoreFocusCount, Is.EqualTo(1));
        }

        [Test]
        public void OpenModalRejectsPageStackMutationUntilModalCloses()
        {
            var backend = new RecordingBackend();
            var pageLease = backend.CompleteOpen(Overview);
            backend.CompleteOpen(Confirmation);
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            var pushed = router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            var replaced = router.ReplaceAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            var popped = router.PopAsync().GetAwaiter().GetResult();

            Assert.That(new[] { pushed, replaced, popped }.All(result => !result.IsSuccess), Is.True);
            Assert.That(new[] { pushed, replaced, popped }.All(
                result => result.Error.Code == "ui.navigation.modal_open"), Is.True);
            Assert.That(router.Diagnostics.Pages.Select(item => item.Screen), Is.EqualTo(new[] { Overview }));
            Assert.That(router.Diagnostics.Modals.Select(item => item.Screen), Is.EqualTo(new[] { Confirmation }));
            Assert.That(pageLease.IsInputBlocked, Is.True);
            Assert.That(backend.OpenCount, Is.EqualTo(2));
        }

        [Test]
        public void FailedModalEnterRestoresPageFocus()
        {
            var backend = new RecordingBackend();
            var pageLease = backend.CompleteOpen(Overview);
            var modalLease = backend.CompleteOpen(Confirmation);
            modalLease.FailNextEnter();
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            var result = router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow)
                .GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("ui.screen.lifecycle_failed"));
            Assert.That(router.Diagnostics.Modals, Is.Empty);
            Assert.That(pageLease.RememberFocusCount, Is.EqualTo(1));
            Assert.That(pageLease.RestoreFocusCount, Is.EqualTo(1));
            Assert.That(pageLease.IsInputBlocked, Is.False);
            Assert.That(modalLease.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void ScreenLifecycleOwnsCreateBindEnterExitUnbindAndDisposeOrder()
        {
            var backend = new RecordingBackend();
            backend.CompleteOpen(Overview);
            using var router = CreateRouter(backend);

            Assert.That(router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow)
                .GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.Diagnostics.CurrentPage?.Lifecycle, Is.EqualTo(UIScreenLifecycle.Active));
            Assert.That(router.PopAsync().GetAwaiter().GetResult().IsSuccess, Is.True);

            Assert.That(backend.Activity, Is.EqualTo(new[]
            {
                "create:combat.overview",
                "bind:combat.overview",
                "enter:combat.overview",
                "exit:combat.overview",
                "unbind:combat.overview",
                "dispose:combat.overview"
            }));
        }

        [Test]
        public void BackendReplacementAndDisposeReleaseCompleteNavigationState()
        {
            var original = new RecordingBackend();
            var replacement = new RecordingBackend();
            var overviewLease = original.CompleteOpen(Overview);
            var modalLease = original.CompleteOpen(Confirmation);
            var router = CreateRouter(original);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();

            Assert.That(router.ReplaceBackendAsync(replacement).GetAwaiter().GetResult().IsSuccess, Is.True);
            Assert.That(router.Diagnostics.Pages, Is.Empty);
            Assert.That(router.Diagnostics.Modals, Is.Empty);
            Assert.That(overviewLease.DisposeCount, Is.EqualTo(1));
            Assert.That(modalLease.DisposeCount, Is.EqualTo(1));

            router.Dispose();
            router.Dispose();

            var pushAfterDispose = router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow)
                .GetAwaiter().GetResult();
            var popAfterDispose = router.PopAsync().GetAwaiter().GetResult();
            Assert.That(pushAfterDispose.Error.Code, Is.EqualTo("ui.router.disposed"));
            Assert.That(popAfterDispose.Error.Code, Is.EqualTo("ui.router.disposed"));
        }

        [Test]
        public void CloseDuringDeferredPopDoesNotReviveOrReleaseEntriesTwice()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var detailsLease = backend.CompleteOpen(Details);
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            var exit = detailsLease.DeferNextExit();

            var popping = router.PopAsync();
            router.Close();
            exit.SetResult(Result.Success());
            var result = popping.GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(router.Diagnostics.Pages, Is.Empty);
            Assert.That(overviewLease.DisposeCount, Is.EqualTo(1));
            Assert.That(detailsLease.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void DisposeDuringDeferredRestoreDoesNotCommitLateNavigation()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var detailsLease = backend.CompleteOpen(Details);
            var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.PushAsync(Request(Details), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            var enter = overviewLease.DeferNextEnter();

            var popping = router.PopAsync();
            router.Dispose();
            enter.SetResult(Result.Success());
            var result = popping.GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(router.Diagnostics.Pages, Is.Empty);
            Assert.That(overviewLease.DisposeCount, Is.EqualTo(1));
            Assert.That(detailsLease.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void CloseDuringDeferredModalEnterDoesNotRestoreReleasedPageFocus()
        {
            var backend = new RecordingBackend();
            var pageLease = backend.CompleteOpen(Overview);
            var modalLease = backend.CompleteOpen(Confirmation);
            pageLease.ThrowOnRestoreAfterDispose = true;
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            var enter = modalLease.DeferNextEnter();

            var opening = router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow);
            router.Close();
            enter.SetResult(Result.Success());
            var result = opening.GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(router.Diagnostics.Pages, Is.Empty);
            Assert.That(router.Diagnostics.Modals, Is.Empty);
            Assert.That(pageLease.DisposeCount, Is.EqualTo(1));
            Assert.That(pageLease.RestoreFocusCount, Is.Zero);
            Assert.That(modalLease.DisposeCount, Is.EqualTo(1));
        }

        [Test]
        public void ResetReportsLifecycleFailureAfterReleasingAllEntries()
        {
            var backend = new RecordingBackend();
            var overviewLease = backend.CompleteOpen(Overview);
            var modalLease = backend.CompleteOpen(Confirmation);
            using var router = CreateRouter(backend);
            router.PushAsync(Request(Overview), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            router.ShowModalAsync(Request(Confirmation), UIRoutePresencePolicy.Allow).GetAwaiter().GetResult();
            modalLease.FailNextExit();

            var result = router.ResetAsync().GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("ui.screen.lifecycle_failed"));
            Assert.That(overviewLease.DisposeCount, Is.EqualTo(1));
            Assert.That(modalLease.DisposeCount, Is.EqualTo(1));
            Assert.That(router.Diagnostics.Pages, Is.Empty);
            Assert.That(router.Diagnostics.Modals, Is.Empty);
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
                Definition(Overview),
                Definition(Details),
                Definition(Confirmation)
            });
            var created = UIRouter.Create(catalog, backend);
            Assert.That(created.IsSuccess, Is.True);
            return created.Value;
        }

        private static UIScreenDefinition Definition(UIScreenKey screen) => new UIScreenDefinition(screen, new[]
        {
            UIBackendCapabilities.DataBinding,
            UIBackendCapabilities.TextRendering
        });

        private static UIScreenRequest Request(UIScreenKey screen) => new UIScreenRequest(screen, new object());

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
            public List<string> Activity { get; } = new List<string>();
            public int OpenCount { get; private set; }
            public int LeaseDisposeCount { get; private set; }
            public int ScopeResourceDisposeCount { get; private set; }

            public Task<Result<IUIScreenLease>> OpenAsync(UIScreenRequest request, UIScreenScope scope, CancellationToken cancellationToken)
            {
                OpenCount++;
                Activity.Add($"create:{request.Screen}");
                scope.Own(new DelegateResource(() => ScopeResourceDisposeCount++));
                scope.Own(new DelegateResource(() => Activity.Add($"unbind:{request.Screen}")));
                Activity.Add($"bind:{request.Screen}");
                return _opens.Dequeue();
            }

            public TaskCompletionSource<Result<IUIScreenLease>> DeferOpen()
            {
                var completion = new TaskCompletionSource<Result<IUIScreenLease>>();
                _opens.Enqueue(completion.Task);
                return completion;
            }

            public RecordingLease CompleteOpen(UIScreenKey? screen = null)
            {
                var lease = new RecordingLease(
                    screen ?? Overview,
                    () => LeaseDisposeCount++,
                    activity => Activity.Add(activity));
                if (_references is List<WeakReference> references)
                {
                    references.Add(new WeakReference(lease));
                }
                _opens.Enqueue(Task.FromResult(Result<IUIScreenLease>.Success(lease)));
                return lease;
            }

            public void FailOpen(UIScreenKey screen)
            {
                _opens.Enqueue(Task.FromResult(Result<IUIScreenLease>.Failure(
                    UIRouterErrors.OpenFailed(screen, "Injected backend failure."))));
            }
        }

        private sealed class RecordingLease : IUIScreenNavigationLease
        {
            private readonly Action? _disposed;
            private readonly Action<string>? _activity;
            private TaskCompletionSource<Result>? _deferredEnter;
            private TaskCompletionSource<Result>? _deferredExit;
            private bool _failExit;
            private bool _failEnter;

            public RecordingLease(
                UIScreenKey screen,
                Action? disposed = null,
                Action<string>? activity = null)
            {
                Screen = screen;
                _disposed = disposed;
                _activity = activity;
            }

            public UIScreenKey Screen { get; }
            public int DisposeCount { get; private set; }
            public int EnterCount { get; private set; }
            public int ExitCount { get; private set; }
            public int RememberFocusCount { get; private set; }
            public int RestoreFocusCount { get; private set; }
            public bool IsInputBlocked { get; private set; }
            public bool ThrowOnRestoreAfterDispose { get; set; }

            public Task<Result> EnterAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnterCount++;
                _activity?.Invoke($"enter:{Screen}");
                if (_deferredEnter != null)
                {
                    var deferred = _deferredEnter;
                    _deferredEnter = null;
                    return deferred.Task;
                }

                if (_failEnter)
                {
                    _failEnter = false;
                    return Task.FromResult(Result.Failure(
                        UIRouterErrors.LifecycleFailed(Screen, "enter", "Injected lifecycle failure.")));
                }

                return Task.FromResult(Result.Success());
            }

            public Task<Result> ExitAsync(CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ExitCount++;
                _activity?.Invoke($"exit:{Screen}");
                if (_deferredExit != null)
                {
                    var deferred = _deferredExit;
                    _deferredExit = null;
                    return deferred.Task;
                }

                if (_failExit)
                {
                    _failExit = false;
                    return Task.FromResult(Result.Failure(
                        UIRouterErrors.LifecycleFailed(Screen, "exit", "Injected lifecycle failure.")));
                }

                return Task.FromResult(Result.Success());
            }

            public TaskCompletionSource<Result> DeferNextEnter()
            {
                _deferredEnter = new TaskCompletionSource<Result>();
                return _deferredEnter;
            }

            public TaskCompletionSource<Result> DeferNextExit()
            {
                _deferredExit = new TaskCompletionSource<Result>();
                return _deferredExit;
            }

            public void FailNextExit() => _failExit = true;

            public void FailNextEnter() => _failEnter = true;

            public void SetInputBlocked(bool isBlocked) => IsInputBlocked = isBlocked;

            public void RememberFocus()
            {
                RememberFocusCount++;
                _activity?.Invoke($"remember:{Screen}");
            }

            public void RestoreFocus()
            {
                if (ThrowOnRestoreAfterDispose && DisposeCount > 0)
                {
                    throw new InvalidOperationException("Cannot restore focus after release.");
                }

                RestoreFocusCount++;
            }

            public void Dispose()
            {
                DisposeCount++;
                _activity?.Invoke($"dispose:{Screen}");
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
