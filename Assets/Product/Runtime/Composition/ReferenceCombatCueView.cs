#nullable enable

using UnityEngine;
using Weave.Presentation;
using Weave.ReferenceCombat.Presentation;
using Weave.Unity.Presentation;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatCueView : MonoBehaviour, IPresentationCueSink<CombatPresentationCue>, IAnchorResolver
    {
        public bool HasCue { get; private set; }

        public CombatPresentationCue LastCue { get; private set; }

        public void Present(CombatPresentationCue cue)
        {
            HasCue = true;
            LastCue = cue;
        }

        public bool TryResolve(Weave.Contracts.EntityId target, out Transform anchor)
        {
            anchor = transform;
            return true;
        }

        private void OnGUI()
        {
            if (!HasCue)
            {
                return;
            }

            var content = LastCue.Kind + "  " + LastCue.Magnitude;
            GUI.Label(new Rect(24f, 24f, 320f, 32f), content);
        }
    }
}
