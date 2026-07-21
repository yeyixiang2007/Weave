# Resources

`Weave.Resources` defines asynchronous asset lookup, typed handles, preload scopes, cancellation, cache budgets, and leak diagnostics.

## Architecture

`IAssetProvider` is the public protocol. Memory and file providers support tests and tools; Addressables is wrapped behind `IAddressablesAdapter`.

## Boundaries

- Domain and Simulation do not load resources.
- Every successful load returns an owned, idempotently disposable handle.
- Cancellation, timeout, type mismatch, and missing content are distinct errors.

## Key files

| File | Responsibility |
| --- | --- |
| `AssetContracts.cs` | Provider, handle, preload, and diagnostics protocol. |
| `MemoryAssetProvider.cs` | Deterministic test provider. |
| `FileAssetProvider.cs` | File-backed provider. |
| `AddressablesAssetProvider.cs` | Addressables boundary. |

## Testing

Cover ownership, cancellation, timeout, cache budget, deduplication, and leaks.
