# Unity Input System Adapter

`Weave.Unity.InputSystem` adapts the optional Unity Input System package to the stable input-command protocol.

## Architecture

`InputSystemActionAdapter` translates action callbacks and values into contracts from `Weave.Unity.Input`. Product code consumes command identifiers, not Input System objects.

## Boundaries

- The package is optional and isolated from pure C# modules.
- Device/action lifecycle is owned by the adapter scope.
- No gameplay rule or handler logic belongs here.

## Key files

| File | Responsibility |
| --- | --- |
| `InputSystemActionAdapter.cs` | Input System action translation. |

## Testing

Cover action mapping, enable/disable lifecycle, value conversion, and command emission.
