#nullable enable

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Weave.Localization;

namespace Weave.Unity.UI
{
    public sealed class TMPFontResolver : IDisposable
    {
        private readonly Dictionary<FontResourceId, TMP_FontAsset?> _fonts =
            new Dictionary<FontResourceId, TMP_FontAsset?>();
        private TMP_FontAsset? _runtimeFallback;

        public TMP_FontAsset? Resolve(LocaleTextProfile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            for (var index = 0; index < profile.FontResources.Count; index++)
            {
                var id = profile.FontResources[index];
                if (!_fonts.TryGetValue(id, out var font))
                {
                    font = Resources.Load<TMP_FontAsset>(id.Value);
                    _fonts.Add(id, font);
                }

                if (font != null)
                {
                    return font;
                }
            }

            if (TMP_Settings.defaultFontAsset != null)
            {
                return TMP_Settings.defaultFontAsset;
            }

            if (_runtimeFallback == null)
            {
                var source = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (source != null)
                {
                    _runtimeFallback = TMP_FontAsset.CreateFontAsset(source);
                    _runtimeFallback.name = "Weave Runtime TMP Font";
                }
            }

            return _runtimeFallback;
        }

        public void Dispose()
        {
            if (_runtimeFallback != null)
            {
                UnityEngine.Object.Destroy(_runtimeFallback);
                _runtimeFallback = null;
            }

            _fonts.Clear();
        }
    }
}
