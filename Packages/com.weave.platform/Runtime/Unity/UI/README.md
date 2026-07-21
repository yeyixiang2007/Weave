# Unity UI Adapter

`Weave.Unity.UI` implements UI backend contracts with Unity UGUI/TMP and safe-area behavior.

## Architecture

UGUI views and transitions consume framework UI routes and View contracts. Addressables and font resolution stay behind adapter ports; route and screen state remain in `Weave.UI`.

## Boundaries

Unity components never become public Application, Domain, or Simulation contracts. Backend failure is diagnostic and does not mutate authoritative state.

## Key files

| File | Responsibility |
| --- | --- |
| `UGUIScreenBackend.cs` | UGUI screen backend. |
| `SafeAreaLayout.cs` | Safe-area layout adapter. |
| `CanvasGroupTransitionDriver.cs` | Transition driver. |
| `TMPFontResolver.cs` | TMP font resolution. |

## Testing

Use Unity EditMode tests for backend creation, safe-area layout, transition cancellation, and font/resource ownership.
