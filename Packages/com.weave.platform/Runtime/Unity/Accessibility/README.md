# Unity Accessibility Adapter

`Weave.Unity.Accessibility` adapts Unity/player preference storage to the pure accessibility policy contracts.

## Boundaries

Unity preference APIs remain inside this assembly. The adapter does not own accessibility policy, UI state, or product rules; it persists and retrieves values through the core contract.

## Key files

| File | Responsibility |
| --- | --- |
| `PlayerPrefsPreferenceStore.cs` | Unity preference-store adapter. |

## Testing

Use Unity EditMode tests for persistence, defaults, malformed values, and policy-store replacement.
