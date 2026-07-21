# Accessibility

`Weave.Accessibility` models accessibility preferences, policy decisions, and events without depending on a concrete UI or platform.

## Architecture

Contracts describe preference keys and policy state. The coordinator applies deterministic changes and emits typed events. Durable storage is supplied through an application-owned port; Unity persistence is an adapter.

## Boundaries

- No Unity UI, PlayerPrefs, localization backend, or SDK types.
- Presentation consumes policy/events; it does not own preference state.

## Key files

| File | Responsibility |
| --- | --- |
| `AccessibilityContracts.cs` | Preference and policy contracts. |
| `AccessibilityPolicyCoordinator.cs` | Deterministic policy transitions. |
| `AccessibilityEventDispatch.cs` | Typed event dispatch. |
| `DurableAccessibilityPreferenceStore.cs` | Storage boundary. |

## Testing

Cover policy transitions, persistence, defaults, and event ordering with `LocalizationAccessibilityContractTests`.
