# Status Effects

`Weave.Simulation.StatusEffects` is a deterministic status lifecycle and rule
dispatcher. It owns status instances, stacking, timing, trigger ordering,
modifier projection, snapshots, and transaction budgets. It does not define
damage, healing, shields, cards, movement, or any other product outcome.

## Execution Model

Every `Apply`, `Advance`, and external `Dispatch` creates one transaction.
The engine copies the authoritative `StatusEffectState`, evaluates all work in
that copy, and accumulates ordered `StatusEffectIntent` values. The transaction
shares one operation, signal, and depth budget across every nested action.

```mermaid
flowchart LR
    Input["Apply / Advance / Signal"] --> Tx["Status transaction"]
    Tx --> State["Working status state"]
    Tx --> Queue["Stable signal queue"]
    Queue --> Intents["Deferred intents"]
    Intents --> Commit["Host atomic commit"]
    Tx --> Reject["Reject without visible effects"]
```

The engine calls `IStatusEffectRuntime.Commit` only after evaluation succeeds.
The host must atomically replace status state and interpret every Intent. A
commit rejection must leave authoritative status state and product state
unchanged. This makes gameplay operations and lifecycle signals part of the
same decision as the status mutation.

`Evaluate`, `EvaluateAdvance`, and the signal evaluation overload expose the
uncommitted next state and ordered intents for a larger transaction owner.
They accept the minimal `StatusEffectContext` when the caller does not own a
`SimulationContext`. The compatibility `Apply`, `Advance`, and `Dispatch`
methods retain the original evaluate-and-commit behavior.

## Contracts

| Component | Responsibility |
| --- | --- |
| `StatusEffectContracts.cs` | immutable definitions, signals, actions, modifiers, intents, and host protocol |
| `StatusEffectSystem.cs` | transaction execution, state snapshots, stable ordering, timing, and budgets |
| `StatusEffectValidation.cs` | operation registration and content validation |

Definitions are immutable. `StatusEffectState` is the only mutable status
state. Products implement `IStatusEffectRuntime` to resolve definitions,
validate entities, and atomically apply the next state with its intents.

## Ordering And Safety

Instances sort by owner and instance ID. Triggers sort by priority and a stable
key derived from their action keys. Actions sort by `StableKey`. The signal
queue retains this deterministic production order. Operations, signals, and
nested status applications all consume the root transaction budget.

`InvokeOperation` produces an intent; it never calls product code while the
transaction is still evaluating. `EmitSignal` queues one signal and produces
one committed publication. Failed validation, budget exhaustion, rejected
stacking, or a rejected host commit produces a `StatusProcessResult` and no
partial state or product outcome.

## Product Boundary

The reusable surface is deliberately small:

- application, refresh, stacking, replacement, and removal
- fixed-tick expiry and interval processing
- lifecycle and custom signals
- read-only modifier projection
- deterministic snapshots and restore

Tags, dispel behavior, immunity, charges, condition lifetimes, and combat
formulas are not generic runtime behavior until real products establish shared
semantics. Keep them in a RuleSet or add a narrowly specified extension after
that evidence exists.

## Usage

The host owns the authoritative product state and commits both it and status
state together:

```csharp
var result = system.Apply(request, runtime, context);
if (!result.Succeeded)
{
    diagnostics.Record(result.Reason);
}
```

`Commit(nextState, intents, out reason)` should first apply all intents to a
product-state draft, then replace authoritative state only when the full batch
succeeds. Do not execute individual intents directly against committed state.

Gameplay code should use `StatusEffectGameplayBridge`, which calls `Evaluate`
against the gameplay draft, dispatches intents through the gameplay operation
registry, and leaves the final commit to `GameplayKernel`.

## Verification

Tests cover stacking and timing, stable modifier ordering, nested application,
root-budget exhaustion, single signal publication, commit rejection rollback,
and content validation. Add a regression test whenever a new action, lifecycle
rule, or host adapter changes observable order.
