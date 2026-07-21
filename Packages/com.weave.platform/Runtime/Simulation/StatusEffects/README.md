# Status Effects

`Weave.Simulation.StatusEffects` is the deterministic status-effect subsystem for
the simulation layer. It owns status instances, stacking, timed processing,
trigger dispatch, modifier collection, validation, and snapshot restoration.
Game-specific work (content lookup, entity validity, side effects, and event
publication) stays in the host runtime.

## Architecture

```mermaid
flowchart LR
    Definition["StatusEffectDefinition<br/>(immutable content)"] --> System["StatusEffectSystem"]
    System --> State["StatusEffectState"]
    State --> Instance["StatusEffectInstance"]
    State --> Snapshot["StatusEffectSnapshot"]
    System <--> Runtime["IStatusEffectRuntime"]
    Runtime <--> Simulation["Game simulation"]
    Runtime --> Definitions["Definitions and entities"]
    Runtime --> Effects["Operations and signals"]
```

The module is split into three source files:

| Component | Responsibility |
| --- | --- |
| `StatusEffectContracts.cs` | Definitions, identifiers, signals, actions, modifiers, requests, and `IStatusEffectRuntime`. |
| `StatusEffectSystem.cs` | Mutable state, application and advancement logic, trigger dispatch, modifier collection, execution budget, and snapshots. |
| `StatusEffectValidation.cs` | Operation executor registry and static definition validation. |

The host implements `IStatusEffectRuntime` to resolve `ContentId` values, test
whether an entity exists, execute game-specific operations, and publish signals.
The module therefore does not depend on Unity objects or combat-specific code.

## Design

### Content and state

`StatusEffectDefinition` is immutable content: it describes lifetime,
interval, stacking policy, modifiers, and signal-triggered actions.
`StatusEffectState` holds the mutable `StatusEffectInstance` list. Instances
carry a monotonically increasing `StatusInstanceId`, source and owner entities,
stack count, and timing data.

Use `StatusEffectState.Copy` / `Restore` for an in-memory checkpoint, or
restore persisted `StatusEffectSnapshot` values through
`StatusEffectState.Restore(IEnumerable<StatusEffectSnapshot>)`.

### Signals and actions

Applying a status emits `Applied`; refreshing an existing status emits
`Refreshed`. `Advance` emits `Interval` for due intervals and `Expired` before
removing an expired instance. A trigger can apply another status, remove its
own instance, emit a custom signal, or invoke a host operation.

`Dispatch` emits every processed signal to `IStatusEffectRuntime.Emit`, then
evaluates triggers of statuses owned by the signal target. Triggers run in
ascending `Priority` order. Custom signals match both `StatusSignalKind.Custom`
and their `ContentId`.

### Determinism and safety

- Instances are processed by owner entity, then instance ID.
- Collected modifiers are ordered by `Stage`, `Priority`, then ordinal
  `StableKey`; their values are multiplied by the instance stack count.
- A root `Apply` is transactional: a failed nested status application restores
  the full initial `StatusEffectState`.
- `StatusEffectSystem` bounds each dispatch with operation, signal, and nesting
  limits (defaults: 256, 256, and 16). Exhaustion returns a failed
  `StatusProcessResult` instead of continuing an unbounded chain.
- `StableKey` is mandatory for modifiers, actions, and application requests so
  ordering and authored content remain identifiable.

### Stacking and lifetime

For matching status definition and owner, `UniquePerSource` also includes the
source in the match. `Independent` always creates a new instance. `Replace`
removes matches before adding one; `Reject` returns a rejected result;
`Refresh`, `AddStacks`, and `UniquePerSource` refresh timing, with the latter
two increasing stacks up to `MaximumStacks`.

`FixedTicks` is the lifetime automatically expired by `Advance`. `Permanent`,
`UntilSignal`, and `Charges` are represented in the content model, but the
current system does not add automatic expiry or charge consumption for them.
Model their removal explicitly through triggers or host behavior until those
lifecycle rules are added.

## Usage

### 1. Define and validate content

```csharp
var burn = new ContentId("status.burn");
var dealDamage = new ContentId("combat.deal_damage");

var definition = new StatusEffectDefinition(
    burn,
    StatusLifetimeKind.FixedTicks,
    durationTicks: 3,
    intervalTicks: 1,
    stacking: StatusStackingPolicy.AddStacks,
    maximumStacks: 2,
    modifiers: Array.Empty<StatusModifier>(),
    triggers: new[]
    {
        new StatusTriggerDefinition(
            StatusSignalKind.Interval,
            customSignalId: null,
            priority: 0,
            actions: new[]
            {
                new StatusActionDefinition(
                    StatusActionKind.InvokeOperation,
                    dealDamage,
                    argument: 7,
                    stableKey: "burn.damage")
            })
    });

var operations = new StatusOperationRegistry();
operations.Register(new DealDamageStatusOperation(dealDamage));
var errors = StatusEffectDefinitionValidator.Validate(definition, operations);
if (errors.Count != 0) throw new InvalidOperationException(string.Join(", ", errors));
```

`DealDamageStatusOperation` implements `IStatusOperationExecutor`; its
`OperationId` must equal `dealDamage`. Validate all definitions during content
loading, before beginning a simulation.

### 2. Adapt the simulation host

```csharp
sealed class CombatStatusRuntime : IStatusEffectRuntime
{
    public StatusEffectState StatusEffects { get; } = new StatusEffectState();

    public StatusEffectDefinition ResolveStatus(ContentId id) => definitions[id];
    public bool Exists(EntityId entity) => combatants.ContainsKey(entity);
    public void Execute(in StatusOperationRequest request) => operations.Execute(request);
    public void Emit(in StatusSignal signal) => eventLog.Add(signal);
}
```

The dictionaries and event log above belong to the application. Keep their
behavior deterministic because status execution calls them during simulation.

### 3. Apply and advance

```csharp
var system = new StatusEffectSystem();

var applied = system.Apply(
    new StatusApplyRequest(burn, attacker, target, "ability.fireball.burn"),
    runtime,
    context);
if (!applied.Succeeded) HandleRejectedStatus(applied.Reason);

// Call once for each simulation tick after context.Tick has been updated.
var advanced = system.Advance(runtime, context);
if (!advanced.Succeeded) HandleRejectedStatus(advanced.Reason);
```

Call `CollectModifiers(statId, owner, runtime)` while deriving a stat value.
It returns sorted modifiers only; the owning stat system applies their
operations (`SetBase`, `AddFlat`, `AddPercent`, and so on).

To inject a domain event, create a `StatusSignal` and call `Dispatch`:

```csharp
system.Dispatch(
    new StatusSignal(StatusSignalKind.Custom, new ContentId("combat.hit"),
        attacker, target, sequence),
    runtime,
    context);
```

Always inspect `StatusProcessResult.Succeeded`. `Reason` identifies expected
rejections such as an invalid owner, rejected stacking, exhausted depth, or an
exhausted signal/operation budget.
