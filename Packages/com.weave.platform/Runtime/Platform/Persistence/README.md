# Persistence

`Weave.Persistence` owns save envelopes, integrity validation, snapshot codecs, and replaceable local storage ports.

## Architecture

Save contracts carry schema/game-data versions and integrity metadata. The local file store is an adapter; SHA-256 validation happens before data enters application or simulation state.

## Boundaries

- No direct Simulation mutation, Unity types, or cloud SDKs.
- Loading is explicit, versioned, and rejected on integrity mismatch.

## Key files

| File | Responsibility |
| --- | --- |
| `PersistenceContracts.cs` | Save/load protocol. |
| `SessionSnapshotContracts.cs` | Session snapshot envelope. |
| `LocalFileSaveStore.cs` | Local file adapter. |
| `Sha256ContentIntegrityValidator.cs` | Integrity validation. |

## Testing

Cover golden envelopes, corruption, version checks, atomic replacement, and repeated load/save behavior.
