# Messaging

`Weave.Messaging` provides deterministic in-process event publication, subscriptions, scopes, and stable ordering.

## Architecture

Publishers enqueue typed events through the runtime bus. Subscription scopes own tokens and release them idempotently; stable order keys make delivery deterministic.

## Boundaries

Messaging is pure C# and does not know Unity, UI, network, or product types. Domain events should cross the commit boundary before presentation subscribers observe them.

## Key files

| File | Responsibility |
| --- | --- |
| `RuntimeEventBus.cs` | Runtime event publication. |
| `SubscriptionRegistry.cs` | Subscription ownership. |
| `StableOrderKey.cs` | Deterministic ordering. |
| `EventEnvelope.cs` | Event metadata. |

## Testing

Use messaging verification tests for ordering, scopes, duplicate disposal, and failure isolation.
