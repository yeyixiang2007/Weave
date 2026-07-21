# UI

`Weave.UI` owns framework-neutral routes, screen scopes, View contracts, and backend diagnostics. It is the UI protocol, not a widget implementation.

## Architecture

`UIRouter` manages route transitions and stack lifetime. `UIScreenScope` owns screen resources and cancellation. View contracts describe views and ViewModels; a backend creates controls.

## Boundaries

- No UGUI, UI Toolkit, TextMeshPro, or Unity scene object.
- Backends are replaceable without changing routes or ViewModels.
- Async navigation is cancellable and scope-owned.

## Key files

| File | Responsibility |
| --- | --- |
| `UIRouter.cs` | Route and page-stack transitions. |
| `UIScreenScope.cs` | Screen lifetime and cancellation. |
| `UIContracts.cs` | Navigation and backend contracts. |
| `UIViewContracts.cs` | View/ViewModel protocol. |
| `UIBackendValidation.cs` | Backend diagnostics. |

## Testing

Use `UIRouterContractTests` and `UIViewRouterContractTests` for stack order, cancellation, scope disposal, and replacement.
