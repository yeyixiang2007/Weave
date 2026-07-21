# Unity Adapter

`Weave.Unity.Adapter` bridges Unity's frame lifecycle and thread facilities to pure Application/Simulation contracts.

## Architecture

`WeavePlayerLoop` owns ordered runtime phases. `UnityUnscaledTimeDriver` converts delta into ticks; dispatchers and schedulers marshal work to the owner thread.

## Boundaries

- Unity APIs stay inside this assembly.
- It does not own domain state or product rules.
- Frame order, tick budget, and owner-thread assertions are explicit.

## Key files

| File | Responsibility |
| --- | --- |
| `WeavePlayerLoop.cs` | Ordered player-loop phases. |
| `SimulationFrameSystem.cs` | Frame-to-simulation coordination. |
| `UnityUnscaledTimeDriver.cs` | Delta/tick conversion. |
| `MainThreadDispatcher.cs` | Main-thread dispatch. |

## Testing

Use Unity EditMode tests for phase order, owner-thread behavior, shutdown, and delta partitioning.
