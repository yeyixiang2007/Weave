#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Weave.Contracts;
using UnityEditor;

namespace Weave.Unity.Content
{
    public static class UnityAssetBindingDiagnosticCodes
    {
        public const string ContentIdentifierMissing = "content.binding.content_id_missing";
        public const string ContentIdentifierDuplicate = "content.binding.content_id_duplicate";
        public const string AssetGuidMissing = "content.binding.asset_guid_missing";
        public const string AssetGuidDuplicate = "content.binding.asset_guid_duplicate";
        public const string AssetGuidUnresolved = "content.binding.asset_guid_unresolved";
        public const string AddressableKeyMissing = "content.binding.addressable_key_missing";
        public const string AddressableKeyDuplicate = "content.binding.addressable_key_duplicate";
    }

    public sealed class UnityAssetBindingDiagnostic
    {
        public UnityAssetBindingDiagnostic(string code, string contentId, string message)
        {
            Code = code ?? throw new ArgumentNullException(nameof(code));
            ContentId = contentId ?? throw new ArgumentNullException(nameof(contentId));
            Message = message ?? throw new ArgumentNullException(nameof(message));
        }

        public string Code { get; }

        public string ContentId { get; }

        public string Message { get; }
    }

    public sealed class UnityAssetBindingValidationResult
    {
        public UnityAssetBindingValidationResult(IReadOnlyList<UnityAssetBindingDiagnostic> diagnostics)
        {
            Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        }

        public bool IsValid => Diagnostics.Count == 0;

        public IReadOnlyList<UnityAssetBindingDiagnostic> Diagnostics { get; }
    }

    public sealed class ResolvedUnityAssetBinding
    {
        public ResolvedUnityAssetBinding(
            ContentId contentId,
            string assetGuid,
            string addressableKey,
            string currentAssetPath)
        {
            ContentId = contentId;
            AssetGuid = assetGuid ?? throw new ArgumentNullException(nameof(assetGuid));
            AddressableKey = addressableKey ?? throw new ArgumentNullException(nameof(addressableKey));
            CurrentAssetPath = currentAssetPath ?? throw new ArgumentNullException(nameof(currentAssetPath));
        }

        public ContentId ContentId { get; }

        public string AssetGuid { get; }

        public string AddressableKey { get; }

        public string CurrentAssetPath { get; }
    }

    public static class UnityAssetBindingCatalogValidator
    {
        public static UnityAssetBindingValidationResult Validate(UnityAssetBindingCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var diagnostics = new List<UnityAssetBindingDiagnostic>();
            var contentIds = new HashSet<ContentId>();
            var assetGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var addressableKeys = new HashSet<string>(StringComparer.Ordinal);

            foreach (var binding in catalog.Bindings)
            {
                if (binding == null)
                {
                    diagnostics.Add(new UnityAssetBindingDiagnostic(
                        "content.binding.entry_missing",
                        string.Empty,
                        "An asset binding entry is missing."));
                    continue;
                }

                ValidateBinding(binding, contentIds, assetGuids, addressableKeys, diagnostics);
            }

            diagnostics.Sort(CompareDiagnostics);
            return new UnityAssetBindingValidationResult(
                new ReadOnlyCollection<UnityAssetBindingDiagnostic>(diagnostics));
        }

        public static bool TryResolve(
            UnityAssetBindingCatalog catalog,
            ContentId contentId,
            out ResolvedUnityAssetBinding resolved)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (!catalog.TryFind(contentId, out var binding))
            {
                resolved = null!;
                return false;
            }

            var path = AssetDatabase.GUIDToAssetPath(binding.AssetGuid);
            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) == null)
            {
                resolved = null!;
                return false;
            }

            resolved = new ResolvedUnityAssetBinding(
                contentId,
                binding.AssetGuid,
                binding.AddressableKey,
                path);
            return true;
        }

        private static void ValidateBinding(
            UnityAssetBinding binding,
            ISet<ContentId> contentIds,
            ISet<string> assetGuids,
            ISet<string> addressableKeys,
            ICollection<UnityAssetBindingDiagnostic> diagnostics)
        {
            if (!binding.TryGetContentId(out var contentId))
            {
                diagnostics.Add(new UnityAssetBindingDiagnostic(
                    UnityAssetBindingDiagnosticCodes.ContentIdentifierMissing,
                    string.Empty,
                    "A stable content identifier is required."));
            }
            else if (!contentIds.Add(contentId))
            {
                diagnostics.Add(new UnityAssetBindingDiagnostic(
                    UnityAssetBindingDiagnosticCodes.ContentIdentifierDuplicate,
                    contentId.Value,
                    $"Content identifier '{contentId.Value}' is bound more than once."));
            }

            var diagnosticContentId = binding.TryGetContentId(out contentId)
                ? contentId.Value
                : string.Empty;
            if (string.IsNullOrWhiteSpace(binding.AssetGuid))
            {
                diagnostics.Add(new UnityAssetBindingDiagnostic(
                    UnityAssetBindingDiagnosticCodes.AssetGuidMissing,
                    diagnosticContentId,
                    "An asset GUID is required."));
            }
            else
            {
                if (!assetGuids.Add(binding.AssetGuid))
                {
                    diagnostics.Add(new UnityAssetBindingDiagnostic(
                        UnityAssetBindingDiagnosticCodes.AssetGuidDuplicate,
                        diagnosticContentId,
                        $"Asset GUID '{binding.AssetGuid}' is bound more than once."));
                }

                var path = AssetDatabase.GUIDToAssetPath(binding.AssetGuid);
                if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) == null)
                {
                    diagnostics.Add(new UnityAssetBindingDiagnostic(
                        UnityAssetBindingDiagnosticCodes.AssetGuidUnresolved,
                        diagnosticContentId,
                        $"Asset GUID '{binding.AssetGuid}' does not resolve to an asset."));
                }
            }

            if (string.IsNullOrWhiteSpace(binding.AddressableKey))
            {
                diagnostics.Add(new UnityAssetBindingDiagnostic(
                    UnityAssetBindingDiagnosticCodes.AddressableKeyMissing,
                    diagnosticContentId,
                    "An Addressables key is required."));
            }
            else if (!addressableKeys.Add(binding.AddressableKey))
            {
                diagnostics.Add(new UnityAssetBindingDiagnostic(
                    UnityAssetBindingDiagnosticCodes.AddressableKeyDuplicate,
                    diagnosticContentId,
                    $"Addressables key '{binding.AddressableKey}' is bound more than once."));
            }
        }

        private static int CompareDiagnostics(
            UnityAssetBindingDiagnostic left,
            UnityAssetBindingDiagnostic right)
        {
            var contentComparison = string.CompareOrdinal(left.ContentId, right.ContentId);
            return contentComparison != 0
                ? contentComparison
                : string.CompareOrdinal(left.Code, right.Code);
        }
    }
}
