# Contracts

`Weave.Contracts` contains stable identifiers, envelopes, messages, snapshots, version metadata, and startup ports shared across runtime modules.

## Boundaries

Contracts are pure C# data and ports. They do not reference Unity, persistence implementations, network clients, UI, or product rules. Changes require compatibility review because every higher-level module may consume these types.

## Key files

| File | Responsibility |
| --- | --- |
| `StrongIds.cs` | Stable entity/content identifiers. |
| `Messages.cs` | Command and event envelopes. |
| `Snapshot.cs` | Snapshot protocol. |
| `VersionMetadata.cs` | Compatibility metadata. |

## Testing

Use core/platform protocol tests for stable IDs, serialization shape, version metadata, and forbidden dependency checks.
