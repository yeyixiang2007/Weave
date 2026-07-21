# Binding

`Weave.Binding` provides observable properties, lists, commands, scopes, and schedulers for ViewModels and application surfaces.

## Architecture

Bindings own subscriptions and change notification. `BindingScope` and tokens define lifetime; `BindingScheduler` controls deferred changes. The module does not create views or decide domain state.

## Boundaries

- Pure C#; no Unity lifecycle or widget types.
- Projections expose authoritative state; controls do not mutate it directly.
- Disposal is idempotent and deterministic.

## Key files

| File | Responsibility |
| --- | --- |
| `BindableProperty.cs` | Single-value observation. |
| `BindableList.cs` | Stable list notifications. |
| `BindableCommand.cs` | Command execution and availability. |
| `BindingScope.cs` | Subscription lifetime. |
| `BindingScheduler.cs` | Notification scheduling. |

## Testing

Cover notification order, disposal, reentrancy, and scope cleanup with binding contract tests.
