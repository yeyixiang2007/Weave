# Code-First Gameplay Assembly

## Decision

Weave gameplay is assembled with strongly typed C# modules. The gameplay
runtime does not contain a visual editor, Recipe, node graph, gameplay DSL,
runtime script interpreter, or generic expression language.

The framework provides one deterministic execution kernel. Products provide
commands, state, rules, and typed operations. Status Effects are one source of
operations and signals inside the same gameplay transaction; they are not a
second gameplay language.

This document is the design boundary for the gameplay layer. It does
not make every game share a combat model, entity model, stat model, or world
model.

## Goals

- Make a new product playable by registering C# modules and composing them at
  the product composition root.
- Reuse small, typed gameplay operations without forcing complex rules into a
  generic abstraction.
- Execute product state and Status Effect state under one atomic gameplay
  transaction.
- Preserve the existing Simulation tick, phase, deterministic random, snapshot,
  state-hash, and replay contracts.
- Keep Unity, scenes, assets, frame callbacks, and presentation outside
  authoritative gameplay rules.
- Make every expected failure explicit, bounded, deterministic, and testable.

## Non-goals

The gameplay layer does not provide universal implementations for damage,
healing, movement, inventory, cards, quests, AI, physics, or progression. Those
are product modules. The platform only supplies the execution protocol and
optional low-level utilities.

The new design does not add a data-authored graph format. Existing generic
GameData graph contracts and legacy Status Effect graph sources are not a
dependency of new gameplay modules. They must be migrated or deprecated before
their product-specific use is removed.

## Runtime Shape

```mermaid
flowchart LR
    Input["Application command"] --> Host["SimulationHost"]
    Host --> RuleSet["Product RuleSet"]
    RuleSet --> Kernel["GameplayKernel"]
    Kernel --> Tx["GameplayTransaction"]
    Tx --> Rule["Typed command rule"]
    Tx --> Op["Typed operation"]
    Tx --> Status["StatusEffect bridge"]
    Tx --> Events["Pending domain events"]
    Tx --> Commit["Atomic commit"]
    Commit --> Consumers["Replay / persistence / presentation"]
```

`SimulationHost` remains the simulation owner. The product `RuleSet` delegates
one command or phase to `GameplayKernel`. The Kernel creates one transaction,
executes product code and Status Effect work against drafts, and commits only
after all work succeeds.

## Core Contracts

The core assembly is `Weave.Gameplay`. It references only `Weave.Contracts`.
Historical framework integration lives in `Weave.Gameplay.Adapters`, which
references Simulation and Status Effects. Neither the gameplay core nor
Simulation references the other. Product composition chooses whether to use
the adapters.

### Module

```csharp
public interface IGameplayModule<TState>
{
    void Configure(GameplayRegistry<TState> registry);
}
```

Modules are explicitly registered by the product composition root. There is no
assembly scanning or service locator.

```csharp
var registry = new GameplayRegistry<GameState>();
registry.AddModule(new CombatModule());
registry.AddModule(new InventoryModule());
registry.AddModule(new QuestModule());

var kernel = new GameplayKernel<GameState, GameCommand>(
    registry,
    stateAdapter);
```

### Command rule

```csharp
public interface IGameplayCommandRule<TState, TCommand>
{
    GameplayCommandResult Execute(
        GameplayTransaction<TState> transaction,
        in TCommand command);
}
```

A command rule validates its command, selects targets, invokes operations, and
returns an explicit application result. It does not mutate the authoritative
state directly.

### Typed operation

```csharp
public readonly struct OperationKey<TArgs>
{
    public OperationKey(ContentId id) { Id = id; }
    public ContentId Id { get; }
}

public interface IGameplayOperation<TState, TArgs>
{
    OperationResult Execute(
        GameplayTransaction<TState> transaction,
        in TArgs args);
}
```

The C# API uses `OperationKey<TArgs>` and typed argument records. Stable
`ContentId` values remain available for diagnostics, replay evidence, and the
Status Effect adapter, but product code does not pass untyped dictionaries or
magic string arguments.

### Transaction

```csharp
public sealed class GameplayTransaction<TState>
{
    public TState Read { get; }
    public TState Draft { get; }
    public GameplayEventBuffer Events { get; }
    public GameplayContext Context { get; }
    public GameplayBudget Budget { get; }

    public OperationResult Execute<TArgs>(
        OperationKey<TArgs> key,
        in TArgs args);
}
```

`Read` is a stable read view. `Draft` is the only mutable product state for
the transaction. The transaction owns operation, signal, and recursion
budgets. `GameplayContext` contains only a tick and the minimal
`IGameplayRandom` contract. The Simulation adapter supplies those values
without exposing `SimulationContext` to product gameplay code.

### State adapter

Product state remains product-owned:

```csharp
public interface IGameplayStateAdapter<TState>
{
    TState CopyForTransaction(TState state);
    void Commit(TState target, TState draft);
    byte[] EncodeCanonical(TState state);
}
```

The adapter is the product implementation of copy and commit semantics. The
framework does not inspect or serialize arbitrary product fields.

## Existing Framework Integration

| Existing component | Gameplay integration |
| --- | --- |
| `SimulationHost<TState,TCommand>` | Owns lifecycle, command idempotency, tick/phase order, random streams, snapshots, and state hash. It calls the product `RuleSet`. |
| `ISimulationRuleSet<TState,TCommand>` | Product adapter. `ApplyCommand` and `AdvancePhase` delegate to `SimulationGameplayRunner`. |
| `SimulationContext` | Consumed only by `Weave.Gameplay.Adapters`, which projects tick and a deterministic random source into `GameplayContext`. |
| `Gameplay.Application` | Owns command ingress, receipts, outer transaction participants, and replay coordination. It does not implement product rules. |
| `StatusEffectSystem` | Evaluates lifecycle, stacking, timing, signals, modifiers, and deferred intents. It remains reusable and product-agnostic. |
| `IStatusEffectRuntime` | Retained for compatibility. New `StatusEffectSystem.Evaluate` overloads return an uncommitted state and intents for the Gameplay bridge. |
| `StatusEffectIntent` | Converted by the Status bridge into registered typed operations or committed signal events. |
| `GameData` | Supplies stable IDs, definitions, versioning, and serialization where a product chooses to use them. It is not a gameplay execution language. |
| `Replay` | Records accepted commands and committed evidence. It must consume committed gameplay results, never intermediate drafts. |
| Unity adapters | Consume committed events only. They never become a source of gameplay authority. |

The important ownership split is:

```text
Application transaction boundary
  -> receipts, replay metadata, outer participants

Gameplay transaction
  -> product draft, Status draft, operations, domain events

Simulation host
  -> tick, phase, random stream, snapshots, state hash
```

These boundaries compose; they do not independently commit the same product
state.

## Product RuleSet Entry Points

The product RuleSet remains the only authority that knows its state type:

```csharp
public CommandApplication ApplyCommand(
    GameState state,
    GameCommand command,
    SimulationContext context)
{
    return _runner.ApplyCommand(state, command, context).Application;
}

public void AdvancePhase(
    GameState state,
    TickPhase phase,
    SimulationContext context)
{
    _runner.AdvancePhase(state, phase, context);
}
```

`ApplyCommand` creates one transaction. `Advance` creates one transaction per
product-defined phase operation that can mutate state. Frame rate and Unity
callback order cannot be used as business truth.

## Status Effect Bridge

The compatibility Status Effect API still commits through
`IStatusEffectRuntime.Commit`. The Gameplay adapter instead calls the additive
evaluation API, which separates evaluation from commit:

```csharp
var result = statusBridge.Apply(transaction, request);
```

The evaluation result contains the next Status Effect state and ordered
`StatusEffectIntent` values. The bridge interprets `InvokeOperation` intents by
dispatching the registered typed operation into the same Gameplay transaction.
Signals become pending domain events or further Status evaluations in the same
budget scope.

The final commit order is:

```text
1. Validate the command and all nested operations.
2. Evaluate Status state and collect ordered intents.
3. Apply all intents to product and Status drafts.
4. Validate invariants and budget usage.
5. Replace product and Status authoritative state together.
6. Publish committed events to Application, Replay, and Presentation.
```

A failure at steps 1 through 4 leaves both authoritative states and committed
events unchanged. Presentation or audio failure after step 6 cannot roll back
gameplay authority.

Status operation IDs remain stable `ContentId` values at the generic Status
boundary. Product composition binds those IDs to typed operations:

```csharp
registry.AddExternalOperation(
    new ContentId("combat.damage"),
    new StatusDamageOperation());
```

No Status Effect code needs to know the product damage formula.

## Composition Example

```csharp
public sealed class CombatModule
    : IGameplayModule<GameState>
{
    public void Configure(
        GameplayRegistry<GameState> registry)
    {
        registry.AddCommand(new CastSkillRule());
        registry.AddOperation(OperationKeys.Damage, new DamageOperation());
        registry.AddOperation(OperationKeys.Heal, new HealOperation());
        registry.AddOperation(
            OperationKeys.ApplyStatus,
            new ApplyStatusOperation());
        registry.AddExternalOperation(
            new ContentId("combat.damage"),
            new StatusDamageOperation());
    }
}
```

Simple composition is ordinary C# control flow:

```csharp
var targets = tx.Read.Targets.FindArea(command.Position, radius: 3);
foreach (var target in targets.Take(8))
{
    tx.Execute(
        OperationKeys.Damage,
        new DamageArgs(command.Caster, target, 120, DamageType.Fire));
}
```

Complex mechanics use a dedicated `IGameplayCommandRule` or operation. The
framework does not require every mechanic to be decomposed into smaller
operations; decomposition is useful only where multiple product features share
the same atomic behavior.

## Determinism and Safety Rules

Every gameplay module must follow these rules:

- Read state through the transaction read view.
- Write only the transaction draft.
- Use the transaction random stream.
- Sort all unordered target and collection inputs before observable use.
- Emit immutable events with tick, command, and stable sequence metadata.
- Respect operation, signal, and recursion budgets.
- Do not read Unity objects, wall-clock time, scene state, or global singletons.
- Return expected validation and rule failures as structured results.

## Assembly Layout

```text
Packages/com.weave.platform/Runtime/Gameplay/Kernel/
  Weave.Gameplay.asmdef
  GameplayContracts.cs
  GameplayKernel.cs
  GameplayTransaction.cs
  GameplayRegistry.cs

Packages/com.weave.platform/Runtime/Gameplay/Adapters/
  Weave.Gameplay.Adapters.asmdef
  SimulationGameplayAdapter.cs
  StatusEffectGameplayBridge.cs
```

The adapter assembly is intentionally separate. It is the only new gameplay
assembly allowed to depend on existing Simulation, GameData, or Status Effect
contracts. An architecture test enforces that the core retains only its
`Weave.Contracts` dependency.

## Migration Plan

1. `Weave.Gameplay`, typed operations, command rules, modules, transaction
   budgets, and atomic draft commit are implemented.
2. `SimulationGameplayRunner` maps existing Simulation commands, phases, tick,
   random streams, and results without leaking them into the core.
3. `StatusEffectSystem.Evaluate` and `StatusEffectGameplayBridge` implement
   uncommitted Status evaluation and intent execution inside Gameplay drafts.
4. Core rollback, Status rollback, committed-event visibility, and
   SimulationHost entry points have Headless tests.
5. Remaining work is product migration, richer snapshot/replay evidence, and
   removal of graph-authored gameplay paths after their consumers are migrated.

## Verification Requirements

The first implementation is complete only when tests prove:

- The same command, content, seed, and tick produce the same canonical state.
- A rejected nested operation leaves product and Status state unchanged.
- Status-triggered operations and command-triggered operations share ordering
  and budgets.
- A failed commit produces no committed domain event or replay record.
- Snapshot restore reproduces the same subsequent operation results.
- Unity or presentation failures cannot mutate authoritative gameplay state.
