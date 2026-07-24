# Unity Bootstrap

Weave.Unity.Bootstrap is the Unity composition root for runtime profiles, product composition, adapter wiring, and startup diagnostics.

## Architecture

### Data flow

Unity callbacks, assets, or scene services enter this assembly first. The adapter
maps them into framework contracts, forwards them to the owning pure module, and
maps returned results/diagnostics back to Unity lifecycle behavior.


~~~mermaid
flowchart LR
    Inputs["Inputs and contracts"] --> Core["Unity Bootstrap core"]
    Core --> State["Owned state or scope"]
    Core --> Outputs["Results, events, or ports"]
    Adapter["Composition or adapter"] --> Core
~~~

Unity Bootstrap is organized around explicit contracts, one owner for mutable state or
lifetime, and ports for lower-level integrations. The surrounding composition
selects concrete implementations without changing the module protocol.

| Component | Responsibility |
| --- | --- |
| RootLifetimeScope.cs | root lifetime and dependency scope. |
| BootstrapCoordinator.cs | startup orchestration. |
| RuntimeProfileAsset.cs | runtime profile configuration. |
| ProductCompositionAsset.cs | product composition configuration. |
| BootstrapStartupState.cs | startup state model. |

## Design

### State and ownership

Bootstrap owns assembly and teardown of Unity-facing composition. Product assets supply installers/configuration; pure modules retain their own contracts and state.

### Boundaries and safety

Startup is transactional at the root-scope level. A failed composition publishes diagnostics and releases resources already created; scene search never becomes a hidden dependency source.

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

- Unity objects are created and released only by their declared owner scope.
- Main-thread access occurs through the adapter's documented lifecycle.
- Pure contracts, application, and simulation never receive Unity object types.
- Cancellation or teardown leaves no callback, handle, or view registration behind.


### Operational behavior

Unity callbacks enter only through this adapter's declared lifecycle. The adapter
creates framework scopes at composition, forwards work through its contracts, and
releases subscriptions, handles, and Unity objects in reverse ownership order.
No MonoBehaviour callback is permitted to become an undocumented application or
simulation entry point.

### Failure and recovery

Creation, scene changes, cancellation, and shutdown can occur in any order.
The adapter reports an explicit failure or cancellation result, cleans up its
owned scope, and leaves retry policy to composition. It must never keep a Unity
object alive merely because a framework scope has already ended.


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

Use this module only from Unity composition after its pure dependency contracts
have been registered. The caller must own a Unity lifecycle scope and must not
invoke the adapter from an arbitrary background thread.


Create profile and product composition assets.

### 2. Execute

Start through BootstrapCoordinator and observe its state.

~~~csharp
await coordinator.StartAsync(profile, composition, cancellationToken);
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


Bootstrap EditMode/PlayMode tests cover composition, diagnostics, failure, and clean shutdown.

Run the relevant Headless tests for pure C# behavior and EditMode/PlayMode tests
where this module owns a Unity adapter. Keep integration tests at composition
boundaries and keep deterministic rule checks independent of Unity.
