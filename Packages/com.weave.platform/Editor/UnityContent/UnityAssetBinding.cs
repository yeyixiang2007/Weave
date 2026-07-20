#nullable enable

using System;
using Weave.Contracts;
using UnityEditor;
using UnityEngine;

namespace Weave.Editor.UnityContent
{
    [Serializable]
    public sealed class UnityAssetBinding
    {
        [UnityEngine.SerializeField]
        private string contentId = string.Empty;

        [UnityEngine.SerializeField]
        private string assetGuid = string.Empty;

        [UnityEngine.SerializeField]
        private string addressableKey = string.Empty;

        public UnityAssetBinding(string contentId, string assetGuid, string addressableKey)
        {
            this.contentId = contentId ?? throw new ArgumentNullException(nameof(contentId));
            this.assetGuid = assetGuid ?? throw new ArgumentNullException(nameof(assetGuid));
            this.addressableKey = addressableKey ?? throw new ArgumentNullException(nameof(addressableKey));
        }

        public string ContentIdText => contentId;

        public string AssetGuid => assetGuid;

        public string AddressableKey => addressableKey;

        public static UnityAssetBinding FromAsset(
            ContentId contentId,
            UnityEngine.Object asset,
            string addressableKey)
        {
            if (asset == null)
            {
                throw new ArgumentNullException(nameof(asset));
            }

            var path = AssetDatabase.GetAssetPath(asset);
            var guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
            {
                throw new ArgumentException("The asset must be persisted in the Unity asset database.", nameof(asset));
            }

            return new UnityAssetBinding(contentId.Value, guid, addressableKey);
        }

        public bool TryGetContentId(out ContentId id)
        {
            if (string.IsNullOrWhiteSpace(contentId))
            {
                id = default;
                return false;
            }

            id = new ContentId(contentId);
            return true;
        }
    }
}
