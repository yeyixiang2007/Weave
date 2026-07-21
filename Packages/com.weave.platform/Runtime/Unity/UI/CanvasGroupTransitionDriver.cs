#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Weave.Kernel;
using Weave.UI;

namespace Weave.Unity.UI
{
    public sealed class CanvasGroupTransitionDriver : IUITransitionDriver
    {
        private readonly Func<bool> _reducedMotion;
        private readonly float _duration;

        public CanvasGroupTransitionDriver(Func<bool> reducedMotion, float duration = 0.16f)
        {
            _reducedMotion = reducedMotion ?? throw new ArgumentNullException(nameof(reducedMotion));
            _duration = Mathf.Max(0f, duration);
        }

        public async Task<Result<UITransitionResult>> RunAsync(
            IUIViewHandle view,
            UITransitionContext context,
            CancellationToken cancellationToken)
        {
            if (view is not AddressablesUGUIViewHandle ugui || ugui.Root is not { } root || !root)
            {
                return Result<UITransitionResult>.Failure(
                    UIRouterErrors.LifecycleFailed(context.Screen, context.Kind.ToString(), "The UGUI view has been released."));
            }

            var group = ugui.CanvasGroup ?? root.AddComponent<CanvasGroup>();
            var entering = context.Kind == UITransitionKind.Enter || context.Kind == UITransitionKind.Resume;
            if (entering)
            {
                root.SetActive(true);
                ugui.SetInputBlocked(true);
            }
            else
            {
                ugui.SetInputBlocked(true);
            }

            var reducedMotion = context.ReducedMotion || _reducedMotion();
            if (reducedMotion || _duration <= 0f)
            {
                group.alpha = entering ? 1f : 0f;
                if (!entering)
                {
                    root.SetActive(false);
                }
                else
                {
                    ugui.SetInputBlocked(false);
                    ugui.RestoreFocus();
                }

                return Result<UITransitionResult>.Success(UITransitionResult.ReducedMotion);
            }

            try
            {
                var from = entering ? 0f : 1f;
                var to = entering ? 1f : 0f;
                group.alpha = from;
                var elapsed = 0f;
                while (elapsed < _duration)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await Task.Yield();
                    elapsed += Mathf.Max(Time.unscaledDeltaTime, 0.001f);
                    group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / _duration));
                }

                group.alpha = to;
                if (entering)
                {
                    ugui.SetInputBlocked(false);
                    ugui.RestoreFocus();
                }
                else
                {
                    root.SetActive(false);
                }

                return Result<UITransitionResult>.Success(UITransitionResult.Completed);
            }
            catch (OperationCanceledException)
            {
                if (entering)
                {
                    group.alpha = 0f;
                    root.SetActive(false);
                }
                else
                {
                    root.SetActive(true);
                    group.alpha = 1f;
                    ugui.SetInputBlocked(false);
                    ugui.RestoreFocus();
                }

                throw;
            }
        }
    }
}
