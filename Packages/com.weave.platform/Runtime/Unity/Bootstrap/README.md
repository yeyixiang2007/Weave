# Unity Bootstrap

`Weave.Unity.Bootstrap` assembles product composition and runtime profiles into the application, simulation, and Unity adapter graph.

## Architecture

`RootLifetimeScope` owns composition lifetime. Profile and composition assets describe configuration; `BootstrapCoordinator` transitions startup state and publishes diagnostics.

## Boundaries

- Composition is Unity-facing; rules remain in pure assemblies.
- Assets configure ports and adapters, not authoritative rule state.
- Startup failures are explicit and diagnosable.

## Key files

| File | Responsibility |
| --- | --- |
| `RootLifetimeScope.cs` | Root lifetime and dependency scope. |
| `BootstrapCoordinator.cs` | Startup orchestration. |
| `RuntimeProfileAsset.cs` | Runtime profile configuration. |
| `ProductCompositionAsset.cs` | Product composition configuration. |

## Testing

Use bootstrap EditMode/PlayMode tests for composition, diagnostics, startup failure, and shutdown.
