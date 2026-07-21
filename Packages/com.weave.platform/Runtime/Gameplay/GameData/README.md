# Game Data

`Weave.GameData` defines versioned content schemas, definitions, manifests, and runtime loading contracts. Git source is compiled by the Editor pipeline; runtime consumes immutable artifacts.

## Architecture

Schema and compatibility versions describe the wire contract. Definitions are loaded into a registry and resolved by `ContentId`. Manifest entries carry hashes, versions, and dependencies.

## Boundaries

- Runtime does not parse authoring CSV or invoke AssetDatabase.
- IDs and schema/game-data versions are explicit and validated.
- Editor compilation uses this contract through `ContentArtifactBuilder`.

## Key files

| File | Responsibility |
| --- | --- |
| `Schema.cs` | Schema and field contracts. |
| `Definition.cs` | Immutable definition model. |
| `CompiledDefinitions.cs` | Structured and graph definitions. |
| `ContentRegistry.cs` | Runtime lookup. |
| `ContentManifest.cs` | Artifact metadata. |

## Testing

Use game-data and content pipeline tests for compatibility, deterministic ordering, manifest integrity, and missing-version rejection.
