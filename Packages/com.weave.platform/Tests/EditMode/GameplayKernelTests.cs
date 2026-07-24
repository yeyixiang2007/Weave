#nullable enable

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Gameplay;
using Weave.Gameplay.Adapters;
using Weave.Kernel;
using Weave.Simulation;
using Weave.Simulation.StatusEffects;

namespace Weave.Tests
{
    public sealed class GameplayKernelTests
    {
        private static readonly OperationKey<DamageArgs> DamageKey = new OperationKey<DamageArgs>(new ContentId("test.damage"));
        private static readonly OperationKey<DamageArgs> MissingKey = new OperationKey<DamageArgs>(new ContentId("test.missing"));
        private static readonly ContentId StatusDamageId = new ContentId("test.status-damage");
        private static readonly ContentId BurningId = new ContentId("test.burning");

        [Test]
        public void AppliedCommandCommitsDraftAndEvents()
        {
            var adapter = new TestStateAdapter();
            var registry = CreateRegistry(adapter);
            registry.AddCommand(new DamageRule());
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var state = new TestState(100);

            var execution = kernel.Execute(state, new DamageCommand(10), Context());

            Assert.That(execution.Result.Disposition, Is.EqualTo(GameplayCommandDisposition.Applied));
            Assert.That(state.Health, Is.EqualTo(90));
            Assert.That(execution.Events, Has.Count.EqualTo(1));
            Assert.That(execution.Operations, Is.EqualTo(1));
        }

        [Test]
        public void NestedOperationFailureRejectsAndDiscardsDraftAndEvents()
        {
            var adapter = new TestStateAdapter();
            var registry = CreateRegistry(adapter);
            registry.AddCommand(new BrokenRule());
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var state = new TestState(100);

            var execution = kernel.Execute(state, new BrokenCommand(), Context());

            Assert.That(execution.Result.Disposition, Is.EqualTo(GameplayCommandDisposition.Rejected));
            Assert.That(execution.Result.Reason, Is.EqualTo("gameplay.operation.unregistered:test.missing"));
            Assert.That(state.Health, Is.EqualTo(100));
            Assert.That(execution.Events, Is.Empty);
        }

        [Test]
        public void StatusIntentRunsInsideGameplayTransaction()
        {
            var adapter = new TestStateAdapter();
            var registry = CreateRegistry(adapter);
            var bridge = new StatusEffectGameplayBridge<TestState>(new StatusEffectSystem(), adapter);
            registry.AddCommand(new ApplyStatusRule(bridge));
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var state = new TestState(100);

            var execution = kernel.Execute(state, new ApplyStatusCommand(), Context());

            Assert.That(execution.Result.Disposition, Is.EqualTo(GameplayCommandDisposition.Applied));
            Assert.That(state.Health, Is.EqualTo(93));
            Assert.That(state.StatusEffects.Instances, Has.Count.EqualTo(1));
            Assert.That(execution.Events, Has.Count.EqualTo(2));
        }

        [Test]
        public void RejectedStatusOperationRollsBackProductAndStatusState()
        {
            var adapter = new TestStateAdapter { RejectStatusDamage = true };
            var registry = CreateRegistry(adapter);
            var bridge = new StatusEffectGameplayBridge<TestState>(new StatusEffectSystem(), adapter);
            registry.AddCommand(new ApplyStatusRule(bridge));
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var state = new TestState(100);

            var execution = kernel.Execute(state, new ApplyStatusCommand(), Context());

            Assert.That(execution.Result.Disposition, Is.EqualTo(GameplayCommandDisposition.Rejected));
            Assert.That(execution.Result.Reason, Is.EqualTo("test.status-damage.rejected"));
            Assert.That(state.Health, Is.EqualTo(100));
            Assert.That(state.StatusEffects.Instances, Is.Empty);
            Assert.That(execution.Events, Is.Empty);
        }

        [Test]
        public void SimulationHostDelegatesCommandsToGameplayRunner()
        {
            var adapter = new TestStateAdapter();
            var registry = CreateRegistry(adapter);
            registry.AddCommand(new DamageRule());
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var runner = new SimulationGameplayRunner<TestState, TestCommand>(kernel, new RandomStreamName("gameplay.test"));
            var ruleSet = new GameplayRuleSet(runner, adapter);
            var session = new SimulationSession(
                new VersionMetadata("release.1", "rules.1", "data.1", "save.1", "replay.1"),
                42,
                TimeSpan.FromMilliseconds(16));
            var host = new SimulationHost<TestState, TestCommand>(ruleSet, session, 4);
            host.Start();

            var application = host.Submit(new DamageCommand(15));

            Assert.That(application.Disposition, Is.EqualTo(CommandDisposition.Applied));
            Assert.That(host.State.Health, Is.EqualTo(85));
            Assert.That(ruleSet.LastEvents, Has.Count.EqualTo(1));
        }

        [Test]
        public void PhaseRulesRunInStableKeyOrderAndRegistrySealsAtComposition()
        {
            var adapter = new TestStateAdapter();
            var registry = CreateRegistry(adapter);
            var phase = new GameplayPhaseId(new ContentId("test.phase"));
            registry.AddPhaseRule(phase, new TracePhaseRule("b"));
            registry.AddPhaseRule(phase, new TracePhaseRule("a"));
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var state = new TestState(100);

            var result = kernel.Advance(state, phase, Context());

            Assert.That(result.Succeeded, Is.True);
            Assert.That(state.Trace, Is.EqualTo(new[] { "a", "b" }));
            Assert.Throws<InvalidOperationException>(() => registry.AddCommand(new DamageRule()));
        }

        [Test]
        public void SimulationCheckpointRestoresGameplayStateAndRandomStream()
        {
            var adapter = new TestStateAdapter();
            var registry = CreateRegistry(adapter);
            registry.AddCommand(new RandomDamageRule());
            var kernel = new GameplayKernel<TestState, TestCommand>(registry, adapter);
            var runner = new SimulationGameplayRunner<TestState, TestCommand>(kernel, new RandomStreamName("gameplay.random"));
            var session = new SimulationSession(
                new VersionMetadata("release.1", "rules.1", "data.1", "save.1", "replay.1"),
                99,
                TimeSpan.FromMilliseconds(16));
            var host = new SimulationHost<TestState, TestCommand>(new GameplayRuleSet(runner, adapter), session, 4);
            host.Start();
            var checkpoint = host.CaptureTransactionCheckpoint();
            var command = new RandomDamageCommand(20);

            host.Submit(command);
            var firstHealth = host.State.Health;
            host.RestoreTransactionCheckpoint(checkpoint);
            var replayed = host.Submit(command);

            Assert.That(replayed.Disposition, Is.EqualTo(CommandDisposition.Applied));
            Assert.That(host.State.Health, Is.EqualTo(firstHealth));
        }

        private static GameplayRegistry<TestState> CreateRegistry(TestStateAdapter adapter)
        {
            var registry = new GameplayRegistry<TestState>();
            registry.AddOperation(DamageKey, new DamageOperation());
            registry.AddExternalOperation(StatusDamageId, new StatusDamageOperation(adapter));
            return registry;
        }

        private static GameplayContext Context() => new GameplayContext(4, new FixedRandom());

        private abstract class TestCommand : ICommand
        {
            protected TestCommand()
            {
                Metadata = new CommandMetadata(new CommandId(Guid.NewGuid()), new CorrelationId(Guid.NewGuid()), "gameplay-test", Guid.NewGuid().ToString("N"));
            }
            public CommandMetadata Metadata { get; }
        }

        private sealed class DamageCommand : TestCommand
        {
            public DamageCommand(int amount) { Amount = amount; }
            public int Amount { get; }
        }

        private sealed class BrokenCommand : TestCommand { }
        private sealed class ApplyStatusCommand : TestCommand { }
        private sealed class RandomDamageCommand : TestCommand
        {
            public RandomDamageCommand(int maximum) { Maximum = maximum; }
            public int Maximum { get; }
        }

        private readonly struct DamageArgs
        {
            public DamageArgs(int amount) { Amount = amount; }
            public int Amount { get; }
        }

        private sealed class DamageEvent : IGameplayEvent
        {
            public DamageEvent(int amount) { Amount = amount; }
            public ContentId EventId => new ContentId("test.damage-resolved");
            public int Amount { get; }
        }

        private sealed class DamageOperation : IGameplayOperation<TestState, DamageArgs>
        {
            public OperationResult Execute(GameplayTransaction<TestState> transaction, in DamageArgs args)
            {
                transaction.Draft.Health -= args.Amount;
                transaction.Events.Add(new DamageEvent(args.Amount));
                return OperationResult.Applied();
            }
        }

        private sealed class DamageRule : IGameplayCommandRule<TestState, DamageCommand>
        {
            public GameplayCommandResult Execute(GameplayTransaction<TestState> transaction, in DamageCommand command)
            {
                transaction.Execute(DamageKey, new DamageArgs(command.Amount));
                return GameplayCommandResult.Applied();
            }
        }

        private sealed class BrokenRule : IGameplayCommandRule<TestState, BrokenCommand>
        {
            public GameplayCommandResult Execute(GameplayTransaction<TestState> transaction, in BrokenCommand command)
            {
                transaction.Execute(DamageKey, new DamageArgs(25));
                transaction.Execute(MissingKey, new DamageArgs(1));
                return GameplayCommandResult.Applied();
            }
        }

        private sealed class RandomDamageRule : IGameplayCommandRule<TestState, RandomDamageCommand>
        {
            public GameplayCommandResult Execute(GameplayTransaction<TestState> transaction, in RandomDamageCommand command)
            {
                transaction.Execute(DamageKey, new DamageArgs(transaction.Context.Random.NextInt(command.Maximum) + 1));
                return GameplayCommandResult.Applied();
            }
        }

        private sealed class ApplyStatusRule : IGameplayCommandRule<TestState, ApplyStatusCommand>
        {
            private readonly StatusEffectGameplayBridge<TestState> _bridge;
            public ApplyStatusRule(StatusEffectGameplayBridge<TestState> bridge) { _bridge = bridge; }
            public GameplayCommandResult Execute(GameplayTransaction<TestState> transaction, in ApplyStatusCommand command)
            {
                var result = _bridge.Apply(transaction, new StatusApplyRequest(BurningId, new EntityId(1), new EntityId(2), "test.apply"));
                return result.Succeeded ? GameplayCommandResult.Applied() : GameplayCommandResult.Rejected(result.Reason);
            }
        }

        private sealed class StatusDamageOperation : IGameplayExternalOperation<TestState, StatusOperationRequest>
        {
            private readonly TestStateAdapter _adapter;
            public StatusDamageOperation(TestStateAdapter adapter) { _adapter = adapter; }
            public OperationResult Execute(GameplayTransaction<TestState> transaction, in StatusOperationRequest args)
            {
                if (_adapter.RejectStatusDamage) return OperationResult.Rejected("test.status-damage.rejected");
                transaction.Draft.Health -= args.Argument;
                transaction.Events.Add(new DamageEvent(args.Argument));
                return OperationResult.Applied();
            }
        }

        private sealed class TestState
        {
            public TestState(int health) { Health = health; }
            public int Health { get; set; }
            public StatusEffectState StatusEffects { get; } = new StatusEffectState();
            public List<string> Trace { get; } = new List<string>();
            public TestState Copy()
            {
                var copy = new TestState(Health);
                copy.StatusEffects.Restore(StatusEffects);
                copy.Trace.AddRange(Trace);
                return copy;
            }
            public void ReplaceWith(TestState source)
            {
                Health = source.Health;
                StatusEffects.Restore(source.StatusEffects);
                Trace.Clear();
                Trace.AddRange(source.Trace);
            }
        }

        private sealed class TestStateAdapter : IGameplayStateAdapter<TestState>, IGameplayStatusAdapter<TestState>
        {
            public bool RejectStatusDamage { get; set; }
            public TestState CopyForTransaction(TestState state) => state.Copy();
            public void Commit(TestState target, TestState draft) => target.ReplaceWith(draft);
            public byte[] EncodeCanonical(TestState state) => BitConverter.GetBytes(state.Health);
            public StatusEffectState GetStatusEffects(TestState state) => state.StatusEffects;
            public void ReplaceStatusEffects(TestState state, StatusEffectState nextState) => state.StatusEffects.Restore(nextState);
            public bool Exists(TestState state, EntityId entity) => entity.Value == 1 || entity.Value == 2;
            public StatusEffectDefinition ResolveStatus(ContentId definitionId)
            {
                if (!definitionId.Equals(BurningId)) throw new KeyNotFoundException(definitionId.Value);
                return new StatusEffectDefinition(
                    BurningId,
                    StatusLifetimeKind.FixedTicks,
                    3,
                    0,
                    StatusStackingPolicy.AddStacks,
                    3,
                    Array.Empty<StatusModifier>(),
                    new[]
                    {
                        new StatusTriggerDefinition(
                            StatusSignalKind.Applied,
                            null,
                            0,
                            new[] { new StatusActionDefinition(StatusActionKind.InvokeOperation, StatusDamageId, 7, "test.status-damage") })
                    });
            }
        }

        private sealed class GameplayRuleSet : ISimulationRuleSet<TestState, TestCommand>, ITransactionalSimulationRuleSet<TestState>
        {
            private readonly SimulationGameplayRunner<TestState, TestCommand> _runner;
            private readonly TestStateAdapter _adapter;
            public GameplayRuleSet(SimulationGameplayRunner<TestState, TestCommand> runner, TestStateAdapter adapter) { _runner = runner; _adapter = adapter; }
            public IReadOnlyList<IGameplayEvent> LastEvents { get; private set; } = Array.Empty<IGameplayEvent>();
            public TestState CreateState(SimulationSession session) => new TestState(100);
            public void Start(TestState state, SimulationContext context) { }
            public void Stop(TestState state, SimulationContext context) { }
            public CommandApplication ApplyCommand(TestState state, TestCommand command, SimulationContext context)
            {
                var execution = _runner.ApplyCommand(state, command, context);
                LastEvents = execution.Events;
                return execution.Application;
            }
            public void AdvancePhase(TestState state, TickPhase phase, SimulationContext context) => _runner.AdvancePhase(state, phase, context);
            public byte[] EncodeCanonicalState(TestState state) => _adapter.EncodeCanonical(state);
            public TestState CopyStateForSnapshot(TestState state) => state.Copy();
            public void RestoreState(TestState target, TestState checkpoint) => target.ReplaceWith(checkpoint);
        }

        private sealed class TracePhaseRule : IGameplayPhaseRule<TestState>
        {
            public TracePhaseRule(string stableKey) { StableKey = stableKey; }
            public string StableKey { get; }
            public GameplayPhaseResult Execute(GameplayTransaction<TestState> transaction, GameplayPhaseId phase)
            {
                transaction.Draft.Trace.Add(StableKey);
                return GameplayPhaseResult.Success(transaction.Budget.ConsumedOperations);
            }
        }

        private sealed class FixedRandom : IGameplayRandom
        {
            public int NextInt(int exclusiveMax) => exclusiveMax - 1;
        }
    }
}
