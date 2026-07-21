# Simulation

`Weave.Simulation` owns deterministic tick/phase progression, simulation state, snapshots, replay-facing boundaries, and shared execution budgets. It is the runtime host for rule modules such as [StatusEffects](StatusEffects/README.md).

## Architecture

`SimulationHost` receives application commands and advances a fixed simulation context. `SimulationPrimitives` defines ticks, phases, seeds, and deterministic services. `SnapshotStore` owns checkpoint storage. Product rules remain in their own RuleSet modules.

## Boundaries

- Pure C#; no UnityEngine, scene objects, frame callbacks, or vendor SDKs.
- Time, randomness, and execution budgets are explicit inputs.
- Events leave simulation through contracts and messaging ports.
- Unity frame conversion belongs to `Weave.Unity.Adapter`.

## Key files

| File | Responsibility |
| --- | --- |
| `SimulationHost.cs` | Command, tick, event, and lifecycle coordination. |
| `SimulationPrimitives.cs` | Tick, phase, seed, and deterministic contracts. |
| `DeterministicServices.cs` | Stable random, clock, and execution budgets. |
| `SnapshotStore.cs` | Snapshot/checkpoint ownership. |

## Testing

Use `SimulationReplayVerificationTests` and Headless tests for tick partitioning, state hash, budget exhaustion, snapshots, and replay.
