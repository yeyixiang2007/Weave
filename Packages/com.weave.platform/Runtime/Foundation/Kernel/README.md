# Kernel

`Weave.Kernel` provides clocks, deterministic random services, diagnostics, logging, errors, and result values used by all runtime layers.

## Boundaries

Kernel is pure C# and has no Unity, vendor, persistence, or product dependencies. It defines primitives and policies, not gameplay or application workflows.

## Key files

| File | Responsibility |
| --- | --- |
| `Clock.cs` | Explicit clock contracts. |
| `Random.cs` | Deterministic random stream. |
| `Result.cs` | Success/failure value protocol. |
| `Diagnostics.cs` | Diagnostic contracts. |
| `Error.cs` | Error categories and identity. |

## Testing

Cover deterministic streams, result/error separation, clock behavior, and diagnostics ordering.
