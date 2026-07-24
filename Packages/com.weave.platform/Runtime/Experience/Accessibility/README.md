# Accessibility

Weave.Accessibility models accessibility preferences, policy decisions, and typed change events without committing to a particular UI or platform store.

## Architecture

### Data flow

Callers provide stable contracts to the module core. The core validates and
transforms them, updates only its documented state/scope, and returns explicit
results or publishes typed events through a declared port.


~~~mermaid
flowchart LR
    Inputs["Inputs and contracts"] --> Core["Accessibility core"]
    Core --> State["Owned state or scope"]
    Core --> Outputs["Results, events, or ports"]
    Adapter["Composition or adapter"] --> Core
~~~

Accessibility is organized around explicit contracts, one owner for mutable state or
lifetime, and ports for lower-level integrations. The surrounding composition
selects concrete implementations without changing the module protocol.

| Component | Responsibility |
| --- | --- |
| AccessibilityContracts.cs | preference, policy, and storage contracts. |
| AccessibilityPolicyCoordinator.cs | validates and applies policy changes. |
| AccessibilityEventDispatch.cs | publishes typed accessibility updates. |
| DurableAccessibilityPreferenceStore.cs | durable store boundary. |

## Design

### State and ownership

AccessibilityPolicyCoordinator owns the normalized preference state; UI and platform stores only project or persist it.

### Boundaries and safety

Policy changes are validated before publication. Storage failure is diagnostic and cannot silently replace accepted in-memory policy.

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

- Public contracts use stable identifiers rather than concrete implementation references.
- State/lifetime has one documented owner at every phase.
- Expected failure is explicit and diagnostic, never silently ignored.
- Product policy remains outside this reusable module.


### Operational behavior

Operations execute through explicit contracts and owned scopes. The module
publishes only validated results or events; consumers do not observe an
intermediate mutable implementation state.

### Failure and recovery

Expected validation, cancellation, and lifecycle failures are returned with
stable diagnostics. The owner releases resources it acquired and leaves retry,
fallback, and product policy to the calling composition.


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


Initialize the coordinator with a store and event publisher.

### 2. Execute

Apply user preferences through the coordinator, not directly through UI controls.

~~~csharp
await coordinator.InitializeAsync(cancellationToken);
await coordinator.SetAsync(AccessibilityPreferenceKey.ReduceMotion, true, cancellationToken);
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


LocalizationAccessibilityContractTests cover policy transitions, defaults, persistence, and event delivery.

Run the relevant Headless tests for pure C# behavior and EditMode/PlayMode tests
where this module owns a Unity adapter. Keep integration tests at composition
boundaries and keep deterministic rule checks independent of Unity.
