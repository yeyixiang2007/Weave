#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Weave.Editor.Build;

namespace Weave.Editor.UnityContent
{
    public static class UnityAssetBindingExporter
    {
        public static IReadOnlyList<AssetBindingRecord> Export(UnityAssetBindingCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var validation = UnityAssetBindingCatalogValidator.Validate(catalog);
            if (!validation.IsValid)
            {
                throw new InvalidOperationException("Invalid Unity asset bindings cannot be exported.");
            }

            return catalog.Bindings
                .Select(binding =>
                {
                    if (!binding.TryGetContentId(out var contentId))
                    {
                        throw new InvalidOperationException("Asset binding content identifier is missing.");
                    }

                    return new AssetBindingRecord(contentId, binding.AssetGuid, binding.AddressableKey);
                })
                .OrderBy(binding => binding.ContentId)
                .ToArray();
        }
    }
}
