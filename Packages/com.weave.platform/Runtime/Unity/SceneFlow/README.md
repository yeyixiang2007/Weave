# Scene Flow

`Weave.Unity.SceneFlow` coordinates Unity scene transitions while keeping scene lifecycle separate from application and simulation state.

## Architecture

`SceneFlowCoordinator` owns requests, cancellation, timeout, and recovery. `SceneScope` represents entered-scene lifetime; the backend performs additive load/unload operations.

## Boundaries

- Scene objects and SceneManager remain in the Unity adapter.
- Transitions cannot silently mutate authoritative rules.
- Cancellation, timeout, disposal, and recovery are explicit outcomes.

## Key files

| File | Responsibility |
| --- | --- |
| `SceneFlowContracts.cs` | Transition request/result contracts. |
| `SceneFlowCoordinator.cs` | Transition lifecycle and recovery. |
| `SceneScope.cs` | Entered-scene ownership. |
| `UnityAdditiveSceneBackend.cs` | Unity scene backend. |

## Testing

Use SceneFlow PlayMode tests for cancellation, timeout, disposal, recovery, and additive lifecycle ordering.
