#if !UNITY_EDITOR
#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Simulation;
using Weave.Simulation.StatusEffects;

namespace Weave.Tests.EditMode
{
    [TestFixture]
    public sealed class StatusEffectSystemTests
    {
        [Test]
        public void AddStacksRefreshesLifetimeAndInvokesIntervalOperation()
        {
            var burn = new ContentId("status.burn");
            var damage = new ContentId("combat.damage");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [burn] = new StatusEffectDefinition(burn, StatusLifetimeKind.FixedTicks, 3, 1, StatusStackingPolicy.AddStacks, 2,
                    Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Interval, null, 0, new[] { new StatusActionDefinition(StatusActionKind.InvokeOperation, damage, 7, "burn.damage") }) })
            });
            var system = new StatusEffectSystem();
            var context = ContextAt(0);

            Assert.That(system.Apply(new StatusApplyRequest(burn, new EntityId(1), new EntityId(2), "first"), runtime, context).Succeeded, Is.True);
            context.Tick = new SimulationTick(1);
            Assert.That(system.Apply(new StatusApplyRequest(burn, new EntityId(1), new EntityId(2), "second"), runtime, context).Succeeded, Is.True);
            context.Tick = new SimulationTick(2);
            Assert.That(system.Advance(runtime, context).Succeeded, Is.True);

            Assert.That(runtime.StatusEffects.Instances, Has.Count.EqualTo(1));
            Assert.That(runtime.StatusEffects.Instances[0].Stacks, Is.EqualTo(2));
            Assert.That(runtime.Operations, Is.EqualTo(new[] { "combat.damage:7" }));
        }

        [Test]
        public void StatusModifierCollectionUsesStableStagePriorityAndKeyOrder()
        {
            var statusA = new ContentId("status.a"); var statusB = new ContentId("status.b"); var stat = new ContentId("stat.speed");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [statusA] = new StatusEffectDefinition(statusA, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.AddStacks, 2, new[] { new StatusModifier(stat, StatusModifierOperation.AddFlat, 1, 1, 3, "z") }, Array.Empty<StatusTriggerDefinition>()),
                [statusB] = Definition(statusB, new[] { new StatusModifier(stat, StatusModifierOperation.AddFlat, 2, 1, 2, "a") })
            });
            var system = new StatusEffectSystem(); var context = ContextAt(0);
            system.Apply(new StatusApplyRequest(statusA, new EntityId(1), new EntityId(2), "a"), runtime, context);
            system.Apply(new StatusApplyRequest(statusB, new EntityId(1), new EntityId(2), "b"), runtime, context);

            var modifiers = system.CollectModifiers(stat, new EntityId(2), runtime);

            Assert.That(modifiers[0].Value, Is.EqualTo(2));
            Assert.That(modifiers[1].Value, Is.EqualTo(1));

            system.Apply(new StatusApplyRequest(statusA, new EntityId(1), new EntityId(2), "a-refresh"), runtime, context);
            Assert.That(system.CollectModifiers(stat, new EntityId(2), runtime).Single(modifier => modifier.StableKey == "z").Value, Is.EqualTo(2));
        }

        [Test]
        public void AppliedActionCanCreateAnotherStatus()
        {
            var root = new ContentId("status.root"); var child = new ContentId("status.child");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [root] = new StatusEffectDefinition(root, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.UniquePerSource, 1, Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Applied, null, 0, new[] { new StatusActionDefinition(StatusActionKind.ApplyStatus, child, 0, "root.child") }) }),
                [child] = Definition(child, Array.Empty<StatusModifier>())
            });
            var system = new StatusEffectSystem();

            Assert.That(system.Apply(new StatusApplyRequest(root, new EntityId(1), new EntityId(2), "root"), runtime, ContextAt(0)).Succeeded, Is.True);
            Assert.That(runtime.StatusEffects.Instances, Has.Count.EqualTo(2));
        }

        [Test]
        public void DefinitionValidationRejectsMissingOperationAndDuplicateActionKey()
        {
            var status = new ContentId("status.invalid");
            var definition = new StatusEffectDefinition(status, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.UniquePerSource, 1,
                Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Applied, null, 0, new[]
                {
                    new StatusActionDefinition(StatusActionKind.InvokeOperation, new ContentId("operation.missing"), 0, "same"),
                    new StatusActionDefinition(StatusActionKind.EmitSignal, new ContentId("signal.ready"), 0, "same")
                }) });

            var errors = StatusEffectDefinitionValidator.Validate(definition, new StatusOperationRegistry());

            Assert.That(errors, Does.Contain("operation.missing:operation.missing"));
            Assert.That(errors, Does.Contain("action.key.duplicate:same"));
        }

        [Test]
        public void IndirectApplicationCycleIsRejectedAtTheConfiguredDepth()
        {
            var first = new ContentId("status.first"); var second = new ContentId("status.second");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [first] = ChainedDefinition(first, second),
                [second] = ChainedDefinition(second, first)
            });
            var system = new StatusEffectSystem(depthLimit: 3);

            var result = system.Apply(new StatusApplyRequest(first, new EntityId(1), new EntityId(2), "first"), runtime, ContextAt(0));

            Assert.That(result.Succeeded, Is.False);
            Assert.That(runtime.StatusEffects.Instances, Is.Empty);
        }

        [Test]
        public void ExpirationRemovesTheInstanceAndEmitsLifecycleSignal()
        {
            var status = new ContentId("status.short");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [status] = new StatusEffectDefinition(status, StatusLifetimeKind.FixedTicks, 1, 0, StatusStackingPolicy.UniquePerSource, 1, Array.Empty<StatusModifier>(), Array.Empty<StatusTriggerDefinition>())
            });
            var system = new StatusEffectSystem();
            system.Apply(new StatusApplyRequest(status, new EntityId(1), new EntityId(2), "short"), runtime, ContextAt(0));

            Assert.That(system.Advance(runtime, ContextAt(1)).Succeeded, Is.True);
            Assert.That(runtime.StatusEffects.Instances, Is.Empty);
            Assert.That(runtime.Signals, Does.Contain(StatusSignalKind.Expired));
        }

        [Test]
        public void CommitRejectionDoesNotLeakStateSignalsOrOperations()
        {
            var status = new ContentId("status.atomic");
            var operation = new ContentId("operation.atomic");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [status] = new StatusEffectDefinition(status, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.UniquePerSource, 1,
                    Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Applied, null, 0, new[] { new StatusActionDefinition(StatusActionKind.InvokeOperation, operation, 1, "atomic.operation") }) })
            }) { RejectCommit = true };

            var result = new StatusEffectSystem().Apply(new StatusApplyRequest(status, new EntityId(1), new EntityId(2), "atomic"), runtime, ContextAt(0));

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Reason, Is.EqualTo("status.commit.test-rejected"));
            Assert.That(runtime.StatusEffects.Instances, Is.Empty);
            Assert.That(runtime.Operations, Is.Empty);
            Assert.That(runtime.Signals, Is.Empty);
        }

        [Test]
        public void NestedApplicationsShareTheRootOperationBudget()
        {
            var first = new ContentId("status.first"); var second = new ContentId("status.second"); var third = new ContentId("status.third");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [first] = ChainedDefinition(first, second),
                [second] = ChainedDefinition(second, third),
                [third] = Definition(third, Array.Empty<StatusModifier>())
            });

            var result = new StatusEffectSystem(operationLimit: 1).Apply(new StatusApplyRequest(first, new EntityId(1), new EntityId(2), "root"), runtime, ContextAt(0));

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Reason, Is.EqualTo("status.operation.budget.exhausted"));
            Assert.That(runtime.StatusEffects.Instances, Is.Empty);
        }

        [Test]
        public void CustomSignalIsPublishedOnceAfterTheTransactionCommits()
        {
            var status = new ContentId("status.signal"); var custom = new ContentId("signal.ready");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [status] = new StatusEffectDefinition(status, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.UniquePerSource, 1,
                    Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Applied, null, 0, new[] { new StatusActionDefinition(StatusActionKind.EmitSignal, custom, 0, "emit.ready") }) })
            });

            Assert.That(new StatusEffectSystem().Apply(new StatusApplyRequest(status, new EntityId(1), new EntityId(2), "signal"), runtime, ContextAt(0)).Succeeded, Is.True);

            Assert.That(runtime.Signals.Count(kind => kind == StatusSignalKind.Custom), Is.EqualTo(1));
        }

        [Test]
        public void SamePriorityActionsExecuteInStableKeyOrder()
        {
            var status = new ContentId("status.order"); var first = new ContentId("operation.first"); var second = new ContentId("operation.second");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [status] = new StatusEffectDefinition(status, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.UniquePerSource, 1,
                    Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Applied, null, 0, new[]
                    {
                        new StatusActionDefinition(StatusActionKind.InvokeOperation, second, 0, "z.second"),
                        new StatusActionDefinition(StatusActionKind.InvokeOperation, first, 0, "a.first")
                    }) })
            });

            Assert.That(new StatusEffectSystem().Apply(new StatusApplyRequest(status, new EntityId(1), new EntityId(2), "order"), runtime, ContextAt(0)).Succeeded, Is.True);

            Assert.That(runtime.Operations, Is.EqualTo(new[] { "operation.first:0", "operation.second:0" }));
        }

        [Test]
        public void ExpiringIntervalOperationKeepsItsExecutionSnapshot()
        {
            var status = new ContentId("status.expiring"); var operation = new ContentId("operation.interval");
            var runtime = new TestRuntime(new Dictionary<ContentId, StatusEffectDefinition>
            {
                [status] = new StatusEffectDefinition(status, StatusLifetimeKind.FixedTicks, 1, 1, StatusStackingPolicy.UniquePerSource, 1,
                    Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Interval, null, 0, new[] { new StatusActionDefinition(StatusActionKind.InvokeOperation, operation, 3, "interval.operation") }) })
            });
            var system = new StatusEffectSystem();
            Assert.That(system.Apply(new StatusApplyRequest(status, new EntityId(1), new EntityId(2), "expiring"), runtime, ContextAt(0)).Succeeded, Is.True);

            Assert.That(system.Advance(runtime, ContextAt(1)).Succeeded, Is.True);

            Assert.That(runtime.StatusEffects.Instances, Is.Empty);
            Assert.That(runtime.Operations, Is.EqualTo(new[] { "operation.interval:3" }));
        }

        private static StatusEffectDefinition Definition(ContentId id, IEnumerable<StatusModifier> modifiers) => new StatusEffectDefinition(id, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.UniquePerSource, 1, modifiers, Array.Empty<StatusTriggerDefinition>());
        private static StatusEffectDefinition ChainedDefinition(ContentId id, ContentId child) => new StatusEffectDefinition(id, StatusLifetimeKind.Permanent, 0, 0, StatusStackingPolicy.Independent, 16, Array.Empty<StatusModifier>(), new[] { new StatusTriggerDefinition(StatusSignalKind.Applied, null, 0, new[] { new StatusActionDefinition(StatusActionKind.ApplyStatus, child, 0, id.Value + ".apply") }) });
        private static SimulationContext ContextAt(long tick) { var context = new SimulationContext(new SimulationSession(new VersionMetadata("test", "rules", "content", "save", "replay"), 1, TimeSpan.FromMilliseconds(100)), new DeterministicRandomStreams()); context.Tick = new SimulationTick(tick); return context; }

        private sealed class TestRuntime : IStatusEffectRuntime
        {
            private readonly IReadOnlyDictionary<ContentId, StatusEffectDefinition> _definitions;
            public TestRuntime(IReadOnlyDictionary<ContentId, StatusEffectDefinition> definitions) { _definitions = definitions; }
            public StatusEffectState StatusEffects { get; } = new StatusEffectState();
            public List<string> Operations { get; } = new List<string>();
            public List<StatusSignalKind> Signals { get; } = new List<StatusSignalKind>();
            public StatusEffectDefinition ResolveStatus(ContentId definitionId) => _definitions[definitionId];
            public bool Exists(EntityId entity) => entity.Value > 0;
            public bool RejectCommit { get; set; }

            public bool Commit(StatusEffectState nextState, IReadOnlyList<StatusEffectIntent> intents, out string rejectionReason)
            {
                if (RejectCommit)
                {
                    rejectionReason = "status.commit.test-rejected";
                    return false;
                }

                StatusEffects.Restore(nextState);
                foreach (var intent in intents)
                {
                    if (intent.Kind == StatusEffectIntentKind.InvokeOperation) Operations.Add(intent.Operation.OperationId.Value + ":" + intent.Operation.Argument);
                    else if (intent.Kind == StatusEffectIntentKind.PublishSignal) Signals.Add(intent.Signal.Kind);
                }

                rejectionReason = string.Empty;
                return true;
            }
        }
    }
}
#endif
