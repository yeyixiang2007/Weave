# Unity Input

`Weave.Unity.Input` maps Unity-facing input events to stable application command identifiers and explicit input contexts.

## Architecture

Mappings are data-driven and resolved by context. `InputCommandAdapter` emits application commands; it never mutates Simulation state or interprets gameplay rules.

## Boundaries

- Unity input objects stop at this adapter.
- Commands are stable contracts validated before dispatch.
- Context shutdown and rebinding release subscriptions.

## Key files

| File | Responsibility |
| --- | --- |
| `InputContracts.cs` | Input command/context protocol. |
| `InputCommandMapping.cs` | Stable mapping data. |
| `InputCommandAdapter.cs` | Unity-to-command adapter. |

## Testing

Use input EditMode tests for mapping, context precedence, rebinding, cancellation, and shutdown.
