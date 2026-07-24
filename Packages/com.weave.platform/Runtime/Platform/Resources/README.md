# Resources

Weave.Resources defines asynchronous asset lookup, typed ownership handles, preload scopes, cancellation, cache policy, and leak diagnostics.

## Architecture

### Data flow

A caller supplies a validated contract and cancellation policy. The platform
adapter performs the concrete operation, maps implementation failures into
framework errors, and returns bytes, handles, or results to the caller-owned
scope.


~~~mermaid
flowchart LR
    Inputs["Inputs and contracts"] --> Core["Resources core"]
    Core --> State["Owned state or scope"]
    Core --> Outputs["Results, events, or ports"]
    Adapter["Composition or adapter"] --> Core
~~~

Resources is organized around explicit contracts, one owner for mutable state or
lifetime, and ports for lower-level integrations. The surrounding composition
selects concrete implementations without changing the module protocol.

| Component | Responsibility |
| --- | --- |
| AssetContracts.cs | provider, handle, preload, diagnostics contracts. |
| MemoryAssetProvider.cs | deterministic provider. |
| FileAssetProvider.cs | file-backed provider. |
| AddressablesAssetProvider.cs | vendor-neutral Addressables boundary. |

## Design

### State and ownership

A handle represents ownership, not just a value. Providers own deduplication, reference counts, and one-time adapter release.

### Boundaries and safety

ContentId is public identity; asset addresses and file paths are adapter details. Resource latency/failure cannot change authoritative simulation decisions.

The module treats cancellation, validation failure, and expected operational
failure as explicit results. It does not use global state, scene lookup, or
implicit adapter behavior as a source of business truth.

### Extension rules

### Compatibility and evolution

The public types, stable identifiers, ordering rules, and lifecycle outcomes in
this module form a contract for its consumers. Prefer additive changes and
preserve existing semantics. When a persisted, replayed, or serialized value
changes shape, introduce explicit versioning and migration at the appropriate
boundary rather than silently reinterpreting old data.


### Invariants

- Public identity is a stable framework contract, never a platform implementation key.
- A failed platform operation does not partially mutate caller-owned state.
- Resources, streams, and leases are released by the owner that acquired them.
- Error, cancellation, and integrity outcomes remain distinguishable.


### Operational behavior

This module runs at an explicit application or adapter boundary. Calls consume
validated contracts, perform the platform concern, and return a result that
preserves error category, cancellation, and diagnostic identity. State remains
owned by the caller unless a contract explicitly grants ownership here.

### Failure and recovery

I/O, malformed data, cancellation, type mismatch, and capacity limits are
expected outcomes. The module cleans up only resources it acquired, reports a
stable error, and never partially mutates application or simulation state.


Add a capability by extending the existing contract and supplying an adapter or
product implementation at composition. Do not introduce product IDs, Unity
objects, or vendor SDK types into the public protocol unless this module is
itself the dedicated Unity adapter.

## Usage

### Integration sequence

~~~mermaid
sequenceDiagram
    participant C as Composition
    participant O as Owner scope
    participant M as Module
    participant P as Port or consumer
    C->>O: create owned scope
    O->>M: invoke with validated contract
    M->>P: return result or publish event
    O->>M: dispose at lifecycle end
~~~


### 1. Compose

### Prerequisites

Provide a concrete platform adapter, explicit cancellation policy, and an
application-owned scope for any returned handle, stream, or loaded envelope.
Validate version/content metadata before passing data to authoritative state.


Resolve an IAssetProvider from composition.

### 2. Execute

Load a typed handle, retain it only in its owner scope, then dispose it.

~~~csharp
var loaded = await provider.LoadAsync<AudioClip>(cueId, cancellationToken);
using var handle = loaded.Value;
backend.Play(handle.Value);
~~~

### 3. Observe and release

### 4. Diagnose and verify

Record the stable error/diagnostic code at the caller boundary, together with
trace/session/content identifiers supplied by the surrounding contracts. For a
failure, verify ownership first: check whether the current scope still owns the
resource or subscription, then inspect the module-specific tests and the
composition adapter. Do not compensate for a contract failure by mutating
internal state from outside the module.


Inspect the returned result or diagnostic at every boundary. Dispose the owning
scope, handle, subscription, or module when its session/screen/root lifetime
ends; do not rely on finalizers or Unity object destruction to release a
framework resource.

## Testing

## Lifecycle

| Phase | Owner | Required behavior |
| --- | --- | --- |
| Compose | Composition root or parent scope | Validate dependencies and create the module/adapter explicitly. |
| Execute | Module core | Process only validated contracts and publish explicit results. |
| Failure | Caller and owner scope | Preserve diagnostics, release acquired resources, and choose retry/fallback policy. |
| Teardown | Owning session, screen, module, or root | Dispose scopes, subscriptions, handles, and adapter resources deterministically. |


Asset provider tests cover ownership, timeout, cancellation, cache policy, deduplication, and leaks.

Run the relevant Headless tests for pure C# behavior and EditMode/PlayMode tests
where this module owns a Unity adapter. Keep integration tests at composition
boundaries and keep deterministic rule checks independent of Unity.
