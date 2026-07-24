# Simulation

Weave.Simulation owns deterministic tick/phase progression, state, snapshots, execution budgets, and shared simulation facilities.

## Architecture

### Data flow

Validated application commands enter the host with an explicit context. The host
advances state through a stable phase/tick sequence, captures commit evidence,
then makes committed events available to downstream messaging and presentation.


~~~mermaid
flowchart LR
    Inputs["Inputs and contracts"] --> Core["Simulation core"]
    Core --> State["Owned state or scope"]
    Core --> Outputs["Results, events, or ports"]
    Adapter["Composition or adapter"] --> Core
~~~

Simulation is organized around explicit contracts, one owner for mutable state or
lifetime, and ports for lower-level integrations. The surrounding composition
selects concrete implementations without changing the module protocol.

| Component | Responsibility |
| --- | --- |
| SimulationHost.cs | command, tick, event, and lifecycle coordination. |
| SimulationPrimitives.cs | ticks, phases, seeds, and contracts. |
| DeterministicServices.cs | clocks, random, and budgets. |
| SnapshotStore.cs | checkpoint ownership. |
| StatusEffects/ | focused status-effect subsystem. |

## Design

### State and ownership

SimulationHost is the authoritative writer for a session. RuleSets own product state transitions; shared facilities own only reusable deterministic behavior.

### Boundaries and safety

Every result derives from explicit commands, deterministic services, and immutable content. Frame rate, Unity callbacks, and asset timing cannot affect outcomes; product branching stays outside the framework host.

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

- A session has one authoritative writer and one explicit tick/phase order.
- Equivalent command, content, seed, and tick input produces equivalent state.
- State hash, snapshot, and replay evidence describe the same committed state.
- Simulation does not read clocks, randomness, or state from Unity globals.


### Operational behavior

The simulation loop accepts a bounded set of inputs, advances explicit tick
context, commits state, then exposes committed events and snapshot evidence.
Stable ordering is mandatory wherever collections, subscriptions, or random
draws can affect an observable result.

### Failure and recovery

A rejected command, exhausted budget, or invalid invariant returns a structured
failure before commit. Session owners decide whether to restore a snapshot,
retry with a later input, or terminate the session; simulation never hides a
failed transition.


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

Supply immutable definitions, explicit deterministic services, a valid session
state, and an application-level owner for committed events and snapshots. Do
not create a second writer for the same simulation state.


Compose a host with RuleSet, state, and deterministic services.

### 2. Execute

Advance with explicit context and capture evidence at commit points.

~~~csharp
var result = host.Advance(context);
if (!result.IsSuccess) diagnostics.Report(result.Error);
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


SimulationReplayVerificationTests cover ticks, budgets, snapshots, state hashes, and replay.

Run the relevant Headless tests for pure C# behavior and EditMode/PlayMode tests
where this module owns a Unity adapter. Keep integration tests at composition
boundaries and keep deterministic rule checks independent of Unity.
