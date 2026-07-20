#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;
using UnityEngine;

namespace Weave.Unity.Content
{
    [CreateAssetMenu(menuName = "Weave/Content/Unity Asset Binding Catalog")]
    public sealed class UnityAssetBindingCatalog : ScriptableObject
    {
        [SerializeField]
        private List<UnityAssetBinding> bindings = new List<UnityAssetBinding>();

        public IReadOnlyList<UnityAssetBinding> Bindings =>
            new System.Collections.ObjectModel.ReadOnlyCollection<UnityAssetBinding>(bindings);

        public void ReplaceBindings(IEnumerable<UnityAssetBinding> replacement)
        {
            if (replacement == null)
            {
                throw new ArgumentNullException(nameof(replacement));
            }

            bindings = new List<UnityAssetBinding>(replacement);
            if (bindings.Exists(binding => binding == null))
            {
                throw new ArgumentException("Asset bindings cannot contain null entries.", nameof(replacement));
            }
        }

        public bool TryFind(ContentId contentId, out UnityAssetBinding binding)
        {
            foreach (var candidate in bindings)
            {
                if (candidate.TryGetContentId(out var candidateId) && candidateId.Equals(contentId))
                {
                    binding = candidate;
                    return true;
                }
            }

            binding = null!;
            return false;
        }
    }
}
