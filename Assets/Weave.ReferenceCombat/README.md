# Reference Combat

`Weave.ReferenceCombat` is the narrow reference product proving composition with Application, GameData, Simulation, Replay, Presentation, UI, and persistence contracts.

## Architecture

The product owns combat definitions, RuleSet state, command handlers, and composition. Shared framework modules remain product-agnostic. Runtime flows from commands into deterministic simulation and committed events; Unity presentation and bootstrap are adapters.

## Boundaries

- Reference Combat is evidence and an integration consumer, not shared framework logic.
- Combat-specific IDs and rules stay under this directory.
- Scenes/assets are composition and presentation fixtures, never authoritative combat state.

## Key files

| File | Responsibility |
| --- | --- |
| `Runtime/ReferenceCombatModel.cs` | Combat state model. |
| `Runtime/ReferenceCombatRuleSet.cs` | Deterministic combat rules. |
| `Runtime/ReferenceCombatApplication.cs` | Product command/application flow. |
| `Runtime/ReferenceCombatDefinitions.cs` | Product content definitions. |
| `Tests/` | Product and integration verification. |

## Testing

Run Reference Combat Headless, EditMode, and PlayMode tests for command flow, deterministic outcomes, persistence/replay, UI composition, and presentation integration.
