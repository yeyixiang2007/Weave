#nullable enable

using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatCancelInputHandler : MonoBehaviour, ICancelHandler
    {
        public Action? Callback { get; set; }

        public void OnCancel(BaseEventData eventData)
        {
            Callback?.Invoke();
            eventData.Use();
        }
    }
}
