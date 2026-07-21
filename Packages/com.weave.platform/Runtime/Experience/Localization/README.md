# Localization

`Weave.Localization` defines localization lookup contracts and a deterministic dictionary adapter for tests, tools, and offline composition.

## Architecture

Callers resolve a locale/key through the contract. The dictionary adapter is in-memory and explicit; product or platform catalogs are injected adapters. Missing keys remain diagnosable.

## Boundaries

- No Unity, resource, network, or SDK types.
- Localization is presentation/application data; Simulation never depends on it.

## Key files

| File | Responsibility |
| --- | --- |
| `LocalizationContracts.cs` | Locale, key, and lookup contracts. |
| `DictionaryLocalizationAdapter.cs` | Deterministic in-memory lookup. |

## Testing

Cover locale fallback, missing-key diagnostics, replacement, and stable lookup with `LocalizationAccessibilityContractTests`.
