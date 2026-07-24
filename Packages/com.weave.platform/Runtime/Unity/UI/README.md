# Unity UI Adapter

Weave.Unity.UI implements framework UI backend contracts with Unity UGUI, TMP, transitions, safe-area layout, and view factories.

## Architecture

### Data flow

Unity callbacks, assets, or scene services enter this assembly first. The adapter
maps them into framework contracts, forwards them to the owning pure module, and
maps returned results/diagnostics back to Unity lifecycle behavior.


~~~mermaid
flowchart LR
    Inputs["Inputs and contracts"] --> Core["Unity UI Adapter core"]
    Core --> State["Owned state or scope"]
    Core --> Outputs["Results, events, or ports"]
    Adapter["Composition or adapter"] --> Core
~~~

Unity UI Adapter is organized around explicit contracts, one owner for mutable state or
lifetime, and ports for lower-level integrations. The surrounding composition
selects concrete implementations without changing the module protocol.

| Component | Responsibility |
| --- | --- |
| UGUIScreenBackend.cs | routed UGUI screen backend. |
| SafeAreaLayout.cs | safe-area layout adapter. |
| CanvasGroupTransitionDriver.cs | transition driver. |
| TMPFontResolver.cs | TMP font resolution. |
| AddressablesUGUIViewFactory.cs | view factory. |

## Design

### State and ownership

The adapter owns concrete UGUI/TMP objects. Weave.UI remains authoritative for route state, cancellation, and ViewModel lifetime.

### Boundaries and safety

Safe area, transitions, fonts, and view assets are backend concerns. Routed views are released through their screen scope, not manually destroyed by product code.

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


Register UGUIScreenBackend during composition.

### 2. Execute

Let UIRouter drive route changes and release the resulting scopes.

~~~csharp
var backend = new UGUIScreenBackend(viewFactory, transitionDriver);
router.RegisterBackend(backend);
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


Unity UI tests cover backend creation, safe-area behavior, cancellation, and resource ownership.

Run the relevant Headless tests for pure C# behavior and EditMode/PlayMode tests
where this module owns a Unity adapter. Keep integration tests at composition
boundaries and keep deterministic rule checks independent of Unity.
