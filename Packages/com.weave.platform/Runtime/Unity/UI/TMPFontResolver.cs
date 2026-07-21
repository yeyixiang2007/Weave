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
        public static FontResourceId BuiltinRuntimeFont { get; } =
            new FontResourceId("unity.builtin.legacy-runtime");

        private readonly Dictionary<FontResourceId, TMP_FontAsset?> _fonts =
            new Dictionary<FontResourceId, TMP_FontAsset?>();
        private readonly List<TMP_FontAsset> _ownedFonts = new List<TMP_FontAsset>();
        private TMP_FontAsset? _runtimeFallback;

        public TMP_FontAsset? Resolve(LocaleTextProfile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            TMP_FontAsset? primary = null;
            var fallbacks = new List<TMP_FontAsset>();
            for (var index = 0; index < profile.FontResources.Count; index++)
            {
                var font = ResolveResource(profile.FontResources[index]);
                if (font == null)
                {
                    continue;
                }

                if (primary == null)
                {
                    primary = font;
                }
                else if (!ReferenceEquals(primary, font))
                {
                    fallbacks.Add(font);
                }
            }

            if (primary != null)
            {
                primary.fallbackFontAssetTable = fallbacks;
                return primary;
            }

            if (TMP_Settings.instance != null && TMP_Settings.defaultFontAsset != null)
            {
                return TMP_Settings.defaultFontAsset;
            }

            return ResolveRuntimeFont();
        }

        private TMP_FontAsset? ResolveResource(FontResourceId id)
        {
            if (id.Equals(BuiltinRuntimeFont))
            {
                return ResolveRuntimeFont();
            }

            if (_fonts.TryGetValue(id, out var cached))
            {
                return cached;
            }

            var font = UnityEngine.Resources.Load<TMP_FontAsset>(id.Value);
            if (font == null)
            {
                var source = UnityEngine.Resources.Load<Font>(id.Value);
                if (source != null)
                {
                    font = TMP_FontAsset.CreateFontAsset(source);
                    if (font != null)
                    {
                        font.name = id.Value + " TMP";
                        _ownedFonts.Add(font);
                    }
                }
            }

            _fonts.Add(id, font);
            return font;
        }

        private TMP_FontAsset? ResolveRuntimeFont()
        {
            if (_runtimeFallback == null)
            {
                var source = UnityEngine.Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (source != null)
                {
                    _runtimeFallback = TMP_FontAsset.CreateFontAsset(source);
                    if (_runtimeFallback != null)
                    {
                        _runtimeFallback.name = "Weave Runtime TMP Font";
                    }
                }
            }

            return _runtimeFallback;
        }

        public void Dispose()
        {
            foreach (var font in _ownedFonts)
            {
                if (font != null)
                {
                    UnityEngine.Object.Destroy(font);
                }
            }

            _ownedFonts.Clear();
            if (_runtimeFallback != null)
            {
                UnityEngine.Object.Destroy(_runtimeFallback);
                _runtimeFallback = null;
            }

            _fonts.Clear();
        }
    }
}
