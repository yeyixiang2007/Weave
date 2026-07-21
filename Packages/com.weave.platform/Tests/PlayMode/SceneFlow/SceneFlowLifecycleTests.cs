#nullable enable

using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine.TestTools;
using Weave.Kernel;
using Weave.Messaging;
using Weave.Unity.Adapter;
using Weave.Unity.SceneFlow;

namespace Weave.Tests.SceneFlow
{
    public sealed class SceneFlowLifecycleTests
    {
        [Test]
        public void BackgroundSceneLoadIsRejectedBeforeUnityAccess()
        {
            using var dispatcher = new MainThreadDispatcher();
            var backend = new UnityAdditiveSceneBackend(dispatcher);
            var attempt = Task.Run(async () => await backend.LoadAdditiveAsync(
                new SceneRoute("background-scene"),
                CancellationToken.None));

            Assert.That(
                () => attempt.GetAwaiter().GetResult(),
                Throws.TypeOf<InvalidOperationException>());
        }

        [UnityTest]
        public IEnumerator LoadingCancellationReleasesLateSceneWithoutActivation()
        {
            var backend = new ControlledBackend();
            var pendingLoad = backend.DeferLoad();
            using var coordinator = new SceneFlowCoordinator(backend);
            using var cancellation = new CancellationTokenSource();
            var route = new SceneRoute("cancelled-scene");

            var enterTask = coordinator.EnterAsync(route, TimeSpan.FromSeconds(5), cancellation.Token);
            cancellation.Cancel();
            yield return Await(enterTask);

            Assert.That(enterTask.Result.IsSuccess, Is.False);
            Assert.That(enterTask.Result.Error.Code, Is.EqualTo("scene.load.cancelled"));

            var lateLease = new RecordingLease(route);
            pendingLoad.SetResult(Result<ISceneLease>.Success(lateLease));
            yield return Until(() => lateLease.DisposeCount > 0);

            Assert.That(lateLease.ActivationCount, Is.Zero);
            Assert.That(lateLease.DisposeCount, Is.EqualTo(1));
            Assert.That(coordinator.ActiveRoute, Is.Null);
        }

        [UnityTest]
        public IEnumerator LoadingTimeoutReleasesLateSceneWithoutActivation()
        {
            var backend = new ControlledBackend();
            var pendingLoad = backend.DeferLoad();
            using var coordinator = new SceneFlowCoordinator(backend);
            var route = new SceneRoute("timed-out-scene");

            var enterTask = coordinator.EnterAsync(route, TimeSpan.FromMilliseconds(20));
            yield return Await(enterTask);

            Assert.That(enterTask.Result.IsSuccess, Is.False);
            Assert.That(enterTask.Result.Error.Code, Is.EqualTo("scene.load.timeout"));

            var lateLease = new RecordingLease(route);
            pendingLoad.SetResult(Result<ISceneLease>.Success(lateLease));
            yield return Until(() => lateLease.DisposeCount > 0);

            Assert.That(lateLease.ActivationCount, Is.Zero);
            Assert.That(lateLease.DisposeCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator DisposedFlowReleasesLateSceneWithoutActivation()
        {
            var backend = new ControlledBackend();
            var pendingLoad = backend.DeferLoad();
            var coordinator = new SceneFlowCoordinator(backend);
            var route = new SceneRoute("abandoned-scene");

            var enterTask = coordinator.EnterAsync(route, TimeSpan.FromSeconds(5));
            coordinator.Dispose();
            yield return Await(enterTask);

            Assert.That(enterTask.Result.IsSuccess, Is.False);
            Assert.That(enterTask.Result.Error.Code, Is.EqualTo("scene.flow.disposed"));

            var lateLease = new RecordingLease(route);
            pendingLoad.SetResult(Result<ISceneLease>.Success(lateLease));
            yield return Until(() => lateLease.DisposeCount > 0);

            Assert.That(lateLease.ActivationCount, Is.Zero);
            Assert.That(lateLease.DisposeCount, Is.EqualTo(1));
            Assert.That(coordinator.ActiveRoute, Is.Null);
        }

        [UnityTest]
        public IEnumerator FailedReplacementPreservesActiveSceneAndAllowsRecovery()
        {
            var backend = new ControlledBackend();
            var activeRoute = new SceneRoute("stable-scene");
            var failedRoute = new SceneRoute("missing-scene");
            var recoveredRoute = new SceneRoute("recovered-scene");
            var activeLease = backend.CompleteLoad(activeRoute);
            backend.FailLoad(failedRoute);
            var recoveredLease = backend.CompleteLoad(recoveredRoute);
            using var coordinator = new SceneFlowCoordinator(backend);

            var activeEntry = coordinator.EnterAsync(activeRoute, TimeSpan.FromSeconds(5));
            yield return Await(activeEntry);
            var failedEntry = coordinator.EnterAsync(failedRoute, TimeSpan.FromSeconds(5));
            yield return Await(failedEntry);

            Assert.That(failedEntry.Result.IsSuccess, Is.False);
            Assert.That(coordinator.ActiveRoute, Is.EqualTo(activeRoute));
            Assert.That(activeLease.DisposeCount, Is.Zero);

            var recoveredEntry = coordinator.EnterAsync(recoveredRoute, TimeSpan.FromSeconds(5));
            yield return Await(recoveredEntry);

            Assert.That(recoveredEntry.Result.IsSuccess, Is.True);
            Assert.That(coordinator.ActiveRoute, Is.EqualTo(recoveredRoute));
            Assert.That(activeLease.DisposeCount, Is.EqualTo(1));
            Assert.That(recoveredLease.ActivationCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ActivationFailurePreservesActiveScene()
        {
            var backend = new ControlledBackend();
            var activeRoute = new SceneRoute("safe-scene");
            var rejectedRoute = new SceneRoute("rejected-scene");
            var activeLease = backend.CompleteLoad(activeRoute);
            var rejectedLease = backend.CompleteLoad(rejectedRoute, _ => Result.Failure(
                SceneFlowErrors.ActivationFailed(rejectedRoute, "Entry point rejected activation.")));
            using var coordinator = new SceneFlowCoordinator(backend);

            var activeEntry = coordinator.EnterAsync(activeRoute, TimeSpan.FromSeconds(5));
            yield return Await(activeEntry);
            var rejectedEntry = coordinator.EnterAsync(rejectedRoute, TimeSpan.FromSeconds(5));
            yield return Await(rejectedEntry);

            Assert.That(rejectedEntry.Result.IsSuccess, Is.False);
            Assert.That(coordinator.ActiveRoute, Is.EqualTo(activeRoute));
            Assert.That(activeLease.DisposeCount, Is.Zero);
            Assert.That(rejectedLease.DisposeCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ScopeDisposalStopsCallbacksAndReleasesViewsAndResources()
        {
            var backend = new ControlledBackend();
            var route = new SceneRoute("owned-scene");
            var eventBus = new RuntimeEventBus();
            var view = new RecordingResource();
            var asset = new RecordingResource();
            var callbackCount = 0;
            SceneScope? activatedScope = null;
            var lease = backend.CompleteLoad(route, scope =>
            {
                activatedScope = scope;
                scope.Own(view);
                scope.Own(asset);
                eventBus.Subscribe<string>(
                    new StableOrderKey("presentation", "scene-cue"),
                    (_, _) => callbackCount++,
                    scope.Subscriptions);
                return Result.Success();
            });
            using var coordinator = new SceneFlowCoordinator(backend);

            var enterTask = coordinator.EnterAsync(route, TimeSpan.FromSeconds(5));
            yield return Await(enterTask);
            eventBus.Publish(TestEnvelope.Create("visible"));
            coordinator.Exit();
            eventBus.Publish(TestEnvelope.Create("ignored"));

            Assert.That(callbackCount, Is.EqualTo(1));
            Assert.That(view.DisposeCount, Is.EqualTo(1));
            Assert.That(asset.DisposeCount, Is.EqualTo(1));
            Assert.That(lease.DisposeCount, Is.EqualTo(1));
            Assert.That(activatedScope!.TryInvoke(() => callbackCount++), Is.False);
            Assert.That(callbackCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator DisposedScopeRejectsAndReleasesNewResources()
        {
            var scope = new SceneScope();
            var lateResource = new RecordingResource();
            scope.Dispose();

            Assert.That(() => scope.Own(lateResource), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(lateResource.DisposeCount, Is.EqualTo(1));
            Assert.That(scope.TryInvoke(() => Assert.Fail("Disposed scope invoked a callback.")), Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ActiveRouteOwnsLateResourcesAndRejectsMismatchedRoutes()
        {
            var backend = new ControlledBackend();
            var route = new SceneRoute("active-owned-scene");
            backend.CompleteLoad(route);
            using var coordinator = new SceneFlowCoordinator(backend);
            var enterTask = coordinator.EnterAsync(route, TimeSpan.FromSeconds(5));
            yield return Await(enterTask);
            var owned = new RecordingResource();
            var rejected = new RecordingResource();

            var ownership = coordinator.OwnActive(route, owned);
            var rejection = coordinator.OwnActive(new SceneRoute("inactive-scene"), rejected);
            coordinator.Exit();

            Assert.That(ownership.IsSuccess, Is.True);
            Assert.That(rejection.IsSuccess, Is.False);
            Assert.That(rejection.Error.Code, Is.EqualTo("scene.route.not_active"));
            Assert.That(rejected.DisposeCount, Is.EqualTo(1));
            Assert.That(owned.DisposeCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator RepeatedEntryLeavesOnlyTheCurrentScopeAlive()
        {
            var backend = new ControlledBackend();
            var eventBus = new RuntimeEventBus();
            var routes = new[]
            {
                new SceneRoute("harbor"),
                new SceneRoute("workshop"),
                new SceneRoute("harbor")
            };
            var leases = new List<RecordingLease>();
            var callbackCount = 0;
            foreach (var route in routes)
            {
                leases.Add(backend.CompleteLoad(route, scope =>
                {
                    eventBus.Subscribe<string>(
                        new StableOrderKey("presentation", route.SceneName),
                        (_, _) => callbackCount++,
                        scope.Subscriptions);
                    return Result.Success();
                }));
            }

            using var coordinator = new SceneFlowCoordinator(backend);
            foreach (var route in routes)
            {
                var enterTask = coordinator.EnterAsync(route, TimeSpan.FromSeconds(5));
                yield return Await(enterTask);
                Assert.That(enterTask.Result.IsSuccess, Is.True);
                eventBus.Publish(TestEnvelope.Create(route.SceneName));
            }

            Assert.That(callbackCount, Is.EqualTo(routes.Length));
            Assert.That(leases[0].DisposeCount, Is.EqualTo(1));
            Assert.That(leases[1].DisposeCount, Is.EqualTo(1));
            Assert.That(leases[2].DisposeCount, Is.Zero);

            coordinator.Exit();
            eventBus.Publish(TestEnvelope.Create("after-exit"));
            Assert.That(callbackCount, Is.EqualTo(routes.Length));
            Assert.That(leases[2].DisposeCount, Is.EqualTo(1));
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted)
            {
                yield return null;
            }

            if (task.IsFaulted)
            {
                throw task.Exception!;
            }
        }

        private static IEnumerator Until(Func<bool> predicate)
        {
            while (!predicate())
            {
                yield return null;
            }
        }

        private sealed class ControlledBackend : ISceneLoadBackend
        {
            private readonly Queue<Task<Result<ISceneLease>>> _loads = new Queue<Task<Result<ISceneLease>>>();

            public Task<Result<ISceneLease>> LoadAdditiveAsync(SceneRoute route, CancellationToken cancellationToken)
            {
                return _loads.Dequeue();
            }

            public TaskCompletionSource<Result<ISceneLease>> DeferLoad()
            {
                var completion = new TaskCompletionSource<Result<ISceneLease>>();
                _loads.Enqueue(completion.Task);
                return completion;
            }

            public RecordingLease CompleteLoad(SceneRoute route, Func<SceneScope, Result>? activation = null)
            {
                var lease = new RecordingLease(route, activation);
                _loads.Enqueue(Task.FromResult(Result<ISceneLease>.Success(lease)));
                return lease;
            }

            public void FailLoad(SceneRoute route)
            {
                _loads.Enqueue(Task.FromResult(Result<ISceneLease>.Failure(
                    SceneFlowErrors.Failed(route, "Scene fixture is unavailable."))));
            }
        }

        private sealed class RecordingLease : ISceneLease
        {
            private readonly Func<SceneScope, Result> _activation;

            public RecordingLease(SceneRoute route, Func<SceneScope, Result>? activation = null)
            {
                Route = route;
                _activation = activation ?? (_ => Result.Success());
            }

            public SceneRoute Route { get; }

            public int ActivationCount { get; private set; }

            public int DisposeCount { get; private set; }

            public Result Activate(SceneScope scope)
            {
                ActivationCount++;
                return _activation(scope);
            }

            public void Dispose()
            {
                DisposeCount++;
            }
        }

        private sealed class RecordingResource : IDisposable
        {
            public int DisposeCount { get; private set; }

            public void Dispose()
            {
                DisposeCount++;
            }
        }
    }
}
