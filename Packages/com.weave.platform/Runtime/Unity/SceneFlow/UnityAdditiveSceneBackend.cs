#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Weave.Kernel;
using Weave.Unity.Adapter;

namespace Weave.Unity.SceneFlow
{
    public sealed class UnityAdditiveSceneBackend : ISceneLoadBackend
    {
        private readonly IMainThreadDispatcher _mainThreadDispatcher;

        public UnityAdditiveSceneBackend(IMainThreadDispatcher mainThreadDispatcher)
        {
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
        }

        public async Task<Result<ISceneLease>> LoadAdditiveAsync(
            SceneRoute route,
            CancellationToken cancellationToken)
        {
            _mainThreadDispatcher.VerifyAccess();
            cancellationToken.ThrowIfCancellationRequested();
            var knownHandles = CaptureLoadedSceneHandles();
            AsyncOperation? operation;
            try
            {
                operation = SceneManager.LoadSceneAsync(route.SceneName, LoadSceneMode.Additive);
            }
            catch (Exception exception)
            {
                return Result<ISceneLease>.Failure(SceneFlowErrors.Failed(route, exception.Message));
            }

            if (operation == null)
            {
                return Result<ISceneLease>.Failure(SceneFlowErrors.Failed(route, "Unity did not create a load operation."));
            }

            await AwaitCompletionAsync(operation);
            Scene scene = default;
            _mainThreadDispatcher.Invoke(() => scene = FindLoadedScene(route, knownHandles));
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return Result<ISceneLease>.Failure(SceneFlowErrors.Failed(route, "The additive scene was not available after loading."));
            }

            return Result<ISceneLease>.Success(new UnitySceneLease(route, scene, _mainThreadDispatcher));
        }

        private static HashSet<int> CaptureLoadedSceneHandles()
        {
            var handles = new HashSet<int>();
            for (var index = 0; index < SceneManager.sceneCount; index++)
            {
                handles.Add(SceneManager.GetSceneAt(index).handle);
            }

            return handles;
        }

        private static Scene FindLoadedScene(SceneRoute route, HashSet<int> knownHandles)
        {
            for (var index = 0; index < SceneManager.sceneCount; index++)
            {
                var scene = SceneManager.GetSceneAt(index);
                if (!knownHandles.Contains(scene.handle)
                    && (string.Equals(scene.name, route.SceneName, StringComparison.Ordinal)
                        || string.Equals(scene.path, route.SceneName, StringComparison.Ordinal)))
                {
                    return scene;
                }
            }

            return default;
        }

        private static Task AwaitCompletionAsync(AsyncOperation operation)
        {
            if (operation.isDone)
            {
                return Task.CompletedTask;
            }

            var completion = new TaskCompletionSource<bool>();
            operation.completed += _ => completion.TrySetResult(true);
            return completion.Task;
        }

        private sealed class UnitySceneLease : ISceneLease
        {
            private Scene _scene;
            private readonly IMainThreadDispatcher _mainThreadDispatcher;

            public UnitySceneLease(
                SceneRoute route,
                Scene scene,
                IMainThreadDispatcher mainThreadDispatcher)
            {
                Route = route;
                _scene = scene;
                _mainThreadDispatcher = mainThreadDispatcher;
            }

            public SceneRoute Route { get; }

            public Result Activate(SceneScope scope)
            {
                if (scope == null)
                {
                    throw new ArgumentNullException(nameof(scope));
                }

                Result activation = Result.Success();
                _mainThreadDispatcher.Invoke(() => activation = ActivateOnOwnerThread(scope));
                return activation;
            }

            private Result ActivateOnOwnerThread(SceneScope scope)
            {
                _mainThreadDispatcher.VerifyAccess();
                var entryPoints = new List<ISceneEntryPoint>();
                foreach (var root in _scene.GetRootGameObjects())
                {
                    foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (behaviour is ISceneEntryPoint entryPoint)
                        {
                            entryPoints.Add(entryPoint);
                        }
                    }
                }

                foreach (var entryPoint in entryPoints)
                {
                    var result = entryPoint.Activate(scope);
                    if (!result.IsSuccess)
                    {
                        return result;
                    }
                }

                return Result.Success();
            }

            public void Dispose()
            {
                _mainThreadDispatcher.Invoke(DisposeOnOwnerThread);
            }

            private void DisposeOnOwnerThread()
            {
                _mainThreadDispatcher.VerifyAccess();
                if (!_scene.IsValid())
                {
                    return;
                }

                var scene = _scene;
                _scene = default;
                if (scene.isLoaded)
                {
                    SceneManager.UnloadSceneAsync(scene);
                }
            }
        }
    }
}
