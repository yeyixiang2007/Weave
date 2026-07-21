# Unity Resources Adapter

`Weave.Unity.Resources` connects Unity Addressables to framework resource contracts without exposing Addressables types to core modules.

## Architecture

`UnityAddressablesAdapter` resolves an address and returns an owned lease. Public callers use `Weave.Resources.IAssetProvider` and stable `ContentId`.

## Boundaries

- Addressables APIs are isolated here.
- Cancellation, release, type checks, and diagnostics follow resource contracts.
- No domain or product rule logic belongs here.

## Key files

| File | Responsibility |
| --- | --- |
| `UnityAddressablesAdapter.cs` | Addressables API bridge. |

## Testing

Use Unity resource tests for catalog resolution, release, missing assets, and lifecycle.
