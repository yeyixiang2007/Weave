# Application

`Weave.Application` is the use-case boundary between commands/queries and the authoritative domain and simulation runtime.

## Architecture

Handlers validate and execute commands through dispatchers and transaction boundaries. `SessionCoordinator` owns session lifecycle; `ReplayCoordinator` bridges accepted results to replay records; receipts make outcomes traceable.

## Boundaries

- Depends on ports and pure runtime contracts, not HTTP, persistence engines, scenes, or UI controls.
- Transactions define rollback ownership.
- Product composition supplies RuleSet handlers and adapters.

## Key files

| File | Responsibility |
| --- | --- |
| `Handlers.cs` | Command use-case execution. |
| `Dispatchers.cs` | Deterministic dispatch. |
| `TransactionBoundary.cs` | State and receipt rollback. |
| `SessionCoordinator.cs` | Session lifecycle. |
| `ReplayCoordinator.cs` | Replay coordination. |

## Testing

Cover acceptance/rejection, rollback, receipts, replay, and event ordering.
