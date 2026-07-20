#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Localization
{
    public readonly struct LocalizationKey : IEquatable<LocalizationKey>
    {
        public LocalizationKey(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Localization key is required.", nameof(value))
                : value;
        }

        public string Value { get; }
        public bool Equals(LocalizationKey other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is LocalizationKey other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);
        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct LocaleId : IEquatable<LocaleId>
    {
        public LocaleId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Locale identity is required.", nameof(value))
                : value;
        }

        public string Value { get; }
        public bool Equals(LocaleId other) => string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
        public override bool Equals(object? obj) => obj is LocaleId other && Equals(other);
        public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Value ?? string.Empty);
        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct FontResourceId : IEquatable<FontResourceId>
    {
        public FontResourceId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Font resource identity is required.", nameof(value))
                : value;
        }

        public string Value { get; }
        public bool Equals(FontResourceId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is FontResourceId other && Equals(other);
        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);
        public override string ToString() => Value ?? string.Empty;
    }

    public enum WritingDirection
    {
        LeftToRight,
        RightToLeft
    }

    public enum TextWrappingPreference
    {
        Natural,
        Word,
        Character
    }

    public sealed class LocaleTextProfile
    {
        private readonly FontResourceId[] _fontResources;
        private readonly LocaleId[] _fallbackLocales;

        public LocaleTextProfile(
            LocaleId locale,
            WritingDirection writingDirection,
            IReadOnlyList<FontResourceId> fontResources,
            IReadOnlyList<LocaleId>? fallbackLocales = null,
            TextWrappingPreference wrapping = TextWrappingPreference.Natural,
            float expectedExpansion = 1f,
            bool requiresContextualShaping = false)
        {
            if (fontResources == null) throw new ArgumentNullException(nameof(fontResources));
            if (fontResources.Count == 0) throw new ArgumentException("At least one font resource is required.", nameof(fontResources));
            if (expectedExpansion < 1f) throw new ArgumentOutOfRangeException(nameof(expectedExpansion));

            Locale = locale;
            WritingDirection = writingDirection;
            Wrapping = wrapping;
            ExpectedExpansion = expectedExpansion;
            RequiresContextualShaping = requiresContextualShaping;
            _fontResources = Copy(fontResources);
            _fallbackLocales = fallbackLocales == null ? Array.Empty<LocaleId>() : Copy(fallbackLocales);
        }

        public LocaleId Locale { get; }
        public WritingDirection WritingDirection { get; }
        public IReadOnlyList<FontResourceId> FontResources => _fontResources;
        public IReadOnlyList<LocaleId> FallbackLocales => _fallbackLocales;
        public TextWrappingPreference Wrapping { get; }
        public float ExpectedExpansion { get; }
        public bool RequiresContextualShaping { get; }

        private static T[] Copy<T>(IReadOnlyList<T> source)
        {
            var copy = new T[source.Count];
            for (var index = 0; index < source.Count; index++) copy[index] = source[index];
            return copy;
        }
    }

    public readonly struct LocalizationArgument
    {
        public LocalizationArgument(string name, object value)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("Localization argument name is required.", nameof(name))
                : name;
            Value = value ?? throw new ArgumentNullException(nameof(value));
        }

        public string Name { get; }
        public object Value { get; }
    }

    public sealed class LocalizationRequest
    {
        private readonly LocalizationArgument[] _arguments;

        public LocalizationRequest(LocalizationKey key, IReadOnlyList<LocalizationArgument>? arguments = null, string? fallbackText = null)
        {
            Key = key;
            FallbackText = fallbackText;
            if (arguments == null)
            {
                _arguments = Array.Empty<LocalizationArgument>();
                return;
            }

            _arguments = new LocalizationArgument[arguments.Count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < arguments.Count; index++)
            {
                if (!names.Add(arguments[index].Name))
                    throw new ArgumentException("Localization argument names must be unique.", nameof(arguments));
                _arguments[index] = arguments[index];
            }
        }

        public LocalizationKey Key { get; }
        public IReadOnlyList<LocalizationArgument> Arguments => _arguments;
        public string? FallbackText { get; }
    }

    public sealed class LocalizedText
    {
        public LocalizedText(string value, LocalizationKey key, LocaleTextProfile profile, bool usedFallback)
        {
            Value = value ?? throw new ArgumentNullException(nameof(value));
            Key = key;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            UsedFallback = usedFallback;
        }

        public string Value { get; }
        public LocalizationKey Key { get; }
        public LocaleTextProfile Profile { get; }
        public bool UsedFallback { get; }
    }

    public enum LocalizationDiagnosticKind
    {
        LocaleUnavailable,
        TranslationMissing,
        TemplateInvalid,
        ArgumentMissing
    }

    public readonly struct LocalizationDiagnostic
    {
        public LocalizationDiagnostic(LocalizationDiagnosticKind kind, LocalizationKey key, LocaleId requestedLocale, string detail)
        {
            Kind = kind;
            Key = key;
            RequestedLocale = requestedLocale;
            Detail = detail ?? string.Empty;
        }

        public LocalizationDiagnosticKind Kind { get; }
        public LocalizationKey Key { get; }
        public LocaleId RequestedLocale { get; }
        public string Detail { get; }
    }

    public interface ILocalizationDiagnostics
    {
        void Report(LocalizationDiagnostic diagnostic);
    }

    public interface ILocalizationAdapter
    {
        LocaleId DefaultLocale { get; }
        IReadOnlyList<LocaleId> SupportedLocales { get; }
        bool TryGetProfile(LocaleId locale, out LocaleTextProfile profile);
        LocalizedText Resolve(LocaleId locale, LocalizationRequest request);
    }
}
