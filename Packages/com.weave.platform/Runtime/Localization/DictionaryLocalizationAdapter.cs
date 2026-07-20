#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Weave.Localization
{
    public sealed class LocalizationEntry
    {
        public LocalizationEntry(LocaleId locale, LocalizationKey key, string template)
        {
            Locale = locale;
            Key = key;
            Template = template ?? throw new ArgumentNullException(nameof(template));
        }

        public LocaleId Locale { get; }
        public LocalizationKey Key { get; }
        public string Template { get; }
    }

    public sealed class DictionaryLocalizationAdapter : ILocalizationAdapter
    {
        private readonly struct CatalogKey : IEquatable<CatalogKey>
        {
            public CatalogKey(LocaleId locale, LocalizationKey key) { Locale = locale; Key = key; }
            public LocaleId Locale { get; }
            public LocalizationKey Key { get; }
            public bool Equals(CatalogKey other) => Locale.Equals(other.Locale) && Key.Equals(other.Key);
            public override bool Equals(object? obj) => obj is CatalogKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked { return (Locale.GetHashCode() * 397) ^ Key.GetHashCode(); }
            }
        }

        private readonly Dictionary<LocaleId, LocaleTextProfile> _profiles;
        private readonly Dictionary<CatalogKey, string> _entries;
        private readonly LocaleId[] _supportedLocales;
        private readonly ILocalizationDiagnostics? _diagnostics;

        public DictionaryLocalizationAdapter(
            LocaleId defaultLocale,
            IEnumerable<LocaleTextProfile> profiles,
            IEnumerable<LocalizationEntry> entries,
            ILocalizationDiagnostics? diagnostics = null)
        {
            if (profiles == null) throw new ArgumentNullException(nameof(profiles));
            if (entries == null) throw new ArgumentNullException(nameof(entries));

            DefaultLocale = defaultLocale;
            _diagnostics = diagnostics;
            _profiles = new Dictionary<LocaleId, LocaleTextProfile>();
            foreach (var profile in profiles)
            {
                if (profile == null) throw new ArgumentException("Locale profile is required.", nameof(profiles));
                if (!_profiles.TryAdd(profile.Locale, profile)) throw new ArgumentException("Locale profiles must be unique.", nameof(profiles));
            }
            if (!_profiles.ContainsKey(defaultLocale)) throw new ArgumentException("The default locale requires a profile.", nameof(defaultLocale));

            _entries = new Dictionary<CatalogKey, string>();
            foreach (var entry in entries)
            {
                if (entry == null) throw new ArgumentException("Localization entry is required.", nameof(entries));
                if (!_profiles.ContainsKey(entry.Locale)) throw new ArgumentException("Every localization entry requires a locale profile.", nameof(entries));
                if (!_entries.TryAdd(new CatalogKey(entry.Locale, entry.Key), entry.Template))
                    throw new ArgumentException("Localization entries must be unique within a locale.", nameof(entries));
            }

            _supportedLocales = new LocaleId[_profiles.Count];
            _profiles.Keys.CopyTo(_supportedLocales, 0);
            Array.Sort(_supportedLocales, (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Value, right.Value));
        }

        public LocaleId DefaultLocale { get; }
        public IReadOnlyList<LocaleId> SupportedLocales => _supportedLocales;

        public bool TryGetProfile(LocaleId locale, out LocaleTextProfile profile) => _profiles.TryGetValue(locale, out profile!);

        public LocalizedText Resolve(LocaleId locale, LocalizationRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            var requestedLocale = locale;
            if (!_profiles.TryGetValue(locale, out var requestedProfile))
            {
                Report(LocalizationDiagnosticKind.LocaleUnavailable, request.Key, requestedLocale, locale.Value);
                locale = DefaultLocale;
                requestedProfile = _profiles[locale];
            }

            var visited = new HashSet<LocaleId>();
            var candidates = new Queue<LocaleId>();
            candidates.Enqueue(locale);
            var usedFallback = !locale.Equals(requestedLocale);
            while (candidates.Count > 0)
            {
                var candidate = candidates.Dequeue();
                if (!visited.Add(candidate) || !_profiles.TryGetValue(candidate, out var profile)) continue;

                if (_entries.TryGetValue(new CatalogKey(candidate, request.Key), out var template))
                {
                    var value = Format(template, request, requestedLocale);
                    return new LocalizedText(value, request.Key, profile, usedFallback || !candidate.Equals(requestedLocale));
                }

                for (var index = 0; index < profile.FallbackLocales.Count; index++) candidates.Enqueue(profile.FallbackLocales[index]);
                if (!candidate.Equals(DefaultLocale)) candidates.Enqueue(DefaultLocale);
                usedFallback = true;
            }

            Report(LocalizationDiagnosticKind.TranslationMissing, request.Key, requestedLocale, request.Key.Value);
            var fallback = request.FallbackText ?? request.Key.Value;
            return new LocalizedText(Format(fallback, request, requestedLocale), request.Key, requestedProfile, true);
        }

        private string Format(string template, LocalizationRequest request, LocaleId requestedLocale)
        {
            var arguments = new Dictionary<string, object>(StringComparer.Ordinal);
            for (var index = 0; index < request.Arguments.Count; index++) arguments.Add(request.Arguments[index].Name, request.Arguments[index].Value);

            var result = new StringBuilder(template.Length);
            for (var cursor = 0; cursor < template.Length; cursor++)
            {
                var character = template[cursor];
                if (character == '{' && cursor + 1 < template.Length && template[cursor + 1] == '{')
                {
                    result.Append('{');
                    cursor++;
                    continue;
                }
                if (character == '}' && cursor + 1 < template.Length && template[cursor + 1] == '}')
                {
                    result.Append('}');
                    cursor++;
                    continue;
                }
                if (character != '{')
                {
                    result.Append(character);
                    continue;
                }

                var closing = template.IndexOf('}', cursor + 1);
                if (closing < 0)
                {
                    Report(LocalizationDiagnosticKind.TemplateInvalid, request.Key, requestedLocale, template);
                    return template;
                }

                var name = template.Substring(cursor + 1, closing - cursor - 1);
                if (name.Length == 0 || name.IndexOf('{') >= 0)
                {
                    Report(LocalizationDiagnosticKind.TemplateInvalid, request.Key, requestedLocale, template);
                    return template;
                }
                if (!arguments.TryGetValue(name, out var value))
                {
                    Report(LocalizationDiagnosticKind.ArgumentMissing, request.Key, requestedLocale, name);
                    result.Append('{').Append(name).Append('}');
                }
                else
                {
                    result.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                }
                cursor = closing;
            }
            return result.ToString();
        }

        private void Report(LocalizationDiagnosticKind kind, LocalizationKey key, LocaleId locale, string detail) =>
            _diagnostics?.Report(new LocalizationDiagnostic(kind, key, locale, detail));
    }

    public sealed class LocalizationSession
    {
        private ILocalizationAdapter _adapter;
        private LocaleId _locale;

        public LocalizationSession(ILocalizationAdapter adapter, LocaleId locale)
        {
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            if (!adapter.TryGetProfile(locale, out _)) throw new ArgumentException("The locale is not supported by the localization adapter.", nameof(locale));
            _locale = locale;
        }

        public event Action? Changed;
        public LocaleId Locale => _locale;
        public ILocalizationAdapter Adapter => _adapter;
        public LocalizedText Resolve(LocalizationRequest request) => _adapter.Resolve(_locale, request);

        public void SetLocale(LocaleId locale)
        {
            if (!_adapter.TryGetProfile(locale, out _)) throw new ArgumentException("The locale is not supported by the localization adapter.", nameof(locale));
            if (_locale.Equals(locale)) return;
            _locale = locale;
            Changed?.Invoke();
        }

        public void ReplaceAdapter(ILocalizationAdapter adapter)
        {
            _adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            if (!_adapter.TryGetProfile(_locale, out _)) _locale = _adapter.DefaultLocale;
            Changed?.Invoke();
        }
    }
}
