# Unity Presentation Adapter

`Weave.Unity.Presentation` implements presentation ports with Unity audio/VFX backends and frame coordination.

## Architecture

`PresentationFrameSystem` consumes semantic cues from `Weave.Presentation`. Unity backends resolve assets and schedule them without becoming authoritative over Simulation state.

## Boundaries

- Unity objects remain inside this assembly.
- Presentation failure cannot roll back committed rules.
- Resource ownership is delegated to resource contracts.

## Key files

| File | Responsibility |
| --- | --- |
| `PresentationFrameSystem.cs` | Frame-scoped cue processing. |
| `UnityAudioVfxBackends.cs` | Unity audio/VFX implementations. |

## Testing

Use EditMode tests for cue ordering, backend replacement, lifecycle cleanup, and resource ownership.
