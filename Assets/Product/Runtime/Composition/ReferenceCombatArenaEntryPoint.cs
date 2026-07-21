#nullable enable

using System;
using UnityEngine;
using Weave.Kernel;
using Weave.Unity.SceneFlow;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatArenaEntryPoint : MonoBehaviour, ISceneEntryPoint
    {
        public bool IsScopeActive { get; private set; }

        public int ScopeActivationCount { get; private set; }

        public int ScopeReleaseCount { get; private set; }

        public Result Activate(SceneScope scope)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            if (IsScopeActive)
            {
                return Result.Failure(SceneFlowErrors.ActivationFailed(
                    new SceneRoute(gameObject.scene.name),
                    "The combat arena scope is already active."));
            }

            IsScopeActive = true;
            ScopeActivationCount++;
            scope.Own(new ArenaScopeLease(this));
            return Result.Success();
        }

        private void ReleaseScope()
        {
            if (!IsScopeActive) return;
            IsScopeActive = false;
            ScopeReleaseCount++;
        }

        private sealed class ArenaScopeLease : IDisposable
        {
            private ReferenceCombatArenaEntryPoint? _owner;

            public ArenaScopeLease(ReferenceCombatArenaEntryPoint owner)
            {
                _owner = owner;
            }

            public void Dispose()
            {
                var owner = _owner;
                _owner = null;
                if (owner != null) owner.ReleaseScope();
            }
        }
    }
}
