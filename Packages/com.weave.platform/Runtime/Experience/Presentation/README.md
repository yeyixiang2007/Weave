# Presentation

`Weave.Presentation` converts committed domain/application events into semantic presentation cues and coordinates frame-local state.

## Architecture

`CommittedEventPresenter` consumes events only after authoritative simulation state is accepted. Cue policies map semantics to audio/VFX ports; Unity backends live in adapter assemblies.

## Boundaries

- Presentation never writes authoritative Simulation state.
- Core contracts contain no Unity objects, clips, cameras, or prefab references.
- Cue failure cannot roll back committed rules.

## Key files

| File | Responsibility |
| --- | --- |
| `PresentationContracts.cs` | Cue, event, and presenter ports. |
| `CommittedEventPresenter.cs` | Event-to-cue coordination. |
| `AudioVfxContracts.cs` | Framework-neutral effect ports. |
| `AudioCuePolicy.cs` | Deterministic cue selection. |

## Testing

Cover cue mapping, ordering, failure isolation, and backend replacement.
