# Serialization

`Weave.Serialization` encodes runtime content manifests, settings, game-data bundles, and binary payloads using deterministic formats.

## Architecture

Codecs validate contracts and produce stable bytes. Authoring and artifact selection stay in Editor Build; runtime only reads validated artifacts.

## Boundaries

- No Unity Editor APIs or file discovery.
- Formats are versioned compatibility contracts.
- AOT registrations are explicit where required.

## Key files

| File | Responsibility |
| --- | --- |
| `GameDataBinaryCodec.cs` | Definitions bundle encoding/decoding. |
| `ContentManifestJsonCodec.cs` | Manifest JSON encoding/decoding. |
| `SettingsJsonCodec.cs` | Settings encoding/decoding. |

## Testing

Cover deterministic bytes, round trips, malformed payloads, version metadata, and manifest dependencies.
