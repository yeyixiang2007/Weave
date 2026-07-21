#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Weave.Kernel;

namespace Weave.Unity.SceneFlow
{
    public readonly struct SceneRoute : IEquatable<SceneRoute>
    {
        public SceneRoute(string sceneName)
        {
            SceneName = string.IsNullOrWhiteSpace(sceneName)
                ? throw new ArgumentException("A scene name is required.", nameof(sceneName))
                : sceneName;
        }

        public string SceneName { get; }

        public bool Equals(SceneRoute other) => string.Equals(SceneName, other.SceneName, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is SceneRoute other && Equals(other);

        public override int GetHashCode() => SceneName == null ? 0 : StringComparer.Ordinal.GetHashCode(SceneName);

        public override string ToString() => SceneName ?? string.Empty;
    }

    public interface ISceneLoadBackend
    {
        Task<Result<ISceneLease>> LoadAdditiveAsync(SceneRoute route, CancellationToken cancellationToken);
    }

    public interface ISceneLease : IDisposable
    {
        SceneRoute Route { get; }

        Result Activate(SceneScope scope);
    }

    public interface ISceneEntryPoint
    {
        Result Activate(SceneScope scope);
    }

    public static class SceneFlowErrors
    {
        public static Error Cancelled(SceneRoute route) => new Error(
            "scene.load.cancelled",
            ErrorCategory.Unavailable,
            $"Loading scene '{route}' was cancelled.",
            true);

        public static Error Timeout(SceneRoute route) => new Error(
            "scene.load.timeout",
            ErrorCategory.Timeout,
            $"Loading scene '{route}' timed out.",
            true);

        public static Error Failed(SceneRoute route, string message) => new Error(
            "scene.load.failed",
            ErrorCategory.Unavailable,
            $"Loading scene '{route}' failed: {message}",
            true);

        public static Error ActivationFailed(SceneRoute route, string message) => new Error(
            "scene.activation.failed",
            ErrorCategory.Internal,
            $"Activating scene '{route}' failed: {message}",
            true);

        public static Error FlowDisposed(SceneRoute route) => new Error(
            "scene.flow.disposed",
            ErrorCategory.Unavailable,
            $"Scene flow cannot load '{route}' after shutdown.",
            false);

        public static Error RouteNotActive(SceneRoute route) => new Error(
            "scene.route.not_active",
            ErrorCategory.Conflict,
            $"Scene route '{route}' is not the active scene scope.",
            true);
    }
}
