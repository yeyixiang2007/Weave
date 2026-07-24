# Contracts

Weave.Contracts contains the stable identifiers, envelopes, messages, snapshots, version metadata, and ports shared by all framework layers.

## Architecture

### Data flow

Callers provide stable contracts to the module core. The core validates and
transforms them, updates only its documented state/scope, and returns explicit
results or publishes typed events through a declared port.


~~~mermaid
flowchart LR
    Inputs["Inputs and contracts"] --> Core["Contracts core"]
    Core --> State["Owned state or scope"]
    Core --> Outputs["Results, events, or ports"]
    Adapter["Composition or adapter"] --> Core
~~~

Contracts is organized around explicit contracts, one owner for mutable state or
lifetime, and ports for lower-level integrations. The surrounding composition
selects concrete implementations without changing the module protocol.

| Component | Responsibility |
| --- | --- |
| StrongIds.cs | stable entity and content identifiers. |
| Messages.cs | command and event envelopes. |
| Snapshot.cs | snapshot protocol. |
| VersionMetadata.cs | compatibility metadata. |
| StartupDiagnosticsPort.cs | startup diagnostic boundary. |

## Design

### State and ownership

Contracts own the public protocol shape. Implementations own behavior; consumers retain only contract types.

### Boundaries and safety

Strong IDs remain non-interchangeable. Contract changes are compatibility changes: add fields carefully, version breaking changes, and never leak Unity, adapters, or product aggregates.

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

- Public types remain pure C# and free of product or adapter dependencies.
- Equality, ordering, disposal, and error semantics are stable across consumers.
- No global mutable service or ambient configuration controls observable behavior.
- Additive compatibility is preferred over changing existing protocol meaning.


### Operational behavior

Operations are deliberately small, explicit, and stable because higher layers
compose them widely. Ordering, equality, and disposal rules are part of the
public behavior and must not depend on a consumer's runtime environment.

### Failure and recovery

Foundation primitives report invalid arguments or expected result failures at
the boundary where they can be diagnosed. They do not retry I/O, create global
state, or make product recovery decisions.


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

Resolve dependencies from the composition root, choose an explicit owner scope,
and pass stable contract values. Do not use a service locator, ambient mutable
configuration, or a concrete adapter type at this boundary.


Model cross-module input with existing IDs and envelopes.

### 2. Execute

Implement the required port in a lower-level module.

~~~csharp
var command = new CommandEnvelope(commandId, traceId, payload);
var contentId = new ContentId("status.burn");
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


Core and platform protocol tests cover strong IDs, envelopes, version metadata, and dependency boundaries.

Run the relevant Headless tests for pure C# behavior and EditMode/PlayMode tests
where this module owns a Unity adapter. Keep integration tests at composition
boundaries and keep deterministic rule checks independent of Unity.
