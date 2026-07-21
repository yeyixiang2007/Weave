# Replay

`Weave.Replay` records and restores deterministic simulation inputs, accepted results, and replay metadata without depending on Unity or transport.

## Architecture

Replay contracts describe the stream and compatibility metadata. The binary codec serializes stable messages; the MessagePack resolver registers explicit AOT formatters.

## Boundaries

- Replay is a record/replay protocol, not a network or cloud service.
- It does not own Simulation state.
- Version and schema metadata travel with every replay artifact.

## Key files

| File | Responsibility |
| --- | --- |
| `ReplayContracts.cs` | Replay envelope and records. |
| `ReplayBinaryCodec.cs` | Deterministic binary encoding. |
| `ReplayMessagePackResolver.cs` | Explicit formatter registration. |

## Testing

Cover round trips, AOT formatter use, version rejection, stable bytes, and state-hash equivalence.
