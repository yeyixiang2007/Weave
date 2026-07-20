#nullable enable

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Weave.Product.Composition;
using Weave.Presentation;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.Presentation;
using Weave.Simulation;
using Weave.Unity.Adapter;
using Weave.Unity.Input;
using Weave.Unity.Presentation;

namespace Weave.Product.Tests
{
    public sealed class RuntimeChainTests
    {
        [Test]
        public void InputCommandBecomesCommittedEventAndPresentationCue()
        {
            var application = CreateApplication();
            using var dispatcher = new MainThreadDispatcher();
            var inputSystem = new ReferenceCombatInputFrameSystem(application, dispatcher);
            var commandMap = new InputCommandMap();
            commandMap.Register(new InputBinding<StrikeCommand>(
                new InputContextId("gameplay"),
                new InputActionId("strike"),
                InputActionPhase.Performed,
                null,
                _ => ReferenceCombatEvidence.FixedCommand()));
            var input = new InputCommandAdapter(
                commandMap,
                inputSystem,
                new InputContextId("gameplay"),
                true);
            var committedEvents = new ReferenceCombatEventCommitSystem(application.Host.State);
            var cues = new RecordingCueSink();
            var presentation = new PresentationFrameSystem<CombatEvent, CombatPresentationCue>(
                committedEvents,
                new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                    new ReferenceCombatPresentationMapper(),
                    cues),
                dispatcher);
            var loop = new WeavePlayerLoop(new IWeaveFrameSystem[]
            {
                inputSystem,
                new SimulationFrameSystem(
                    new SimulationHostFrameAdvancer<ReferenceCombatState, ReferenceCombatCommand>(application.Host),
                    new RecordingTickDebtObserver()),
                committedEvents,
                presentation
            }, dispatcher);

            var inputOutcome = input.Handle(new InputActionEvent(
                new InputActionId("strike"),
                InputDeviceKind.KeyboardAndMouse,
                InputActionPhase.Performed,
                InputValue.Button(true)));
            loop.Run(TimeSpan.FromMilliseconds(100));

            Assert.That(inputOutcome, Is.EqualTo(InputDispatchOutcome.CommandSubmitted));
            Assert.That(application.ReplaySink.Commands, Has.Count.EqualTo(1));
            Assert.That(application.Host.State.Events, Has.Count.GreaterThan(0));
            Assert.That(cues.Cues, Has.Count.GreaterThan(0));
            Assert.That(cues.Cues[0].SourceEventSequence, Is.EqualTo(application.Host.State.Events[0].Sequence));
            Assert.That(cues.Cues[0].Kind, Is.EqualTo(CombatCueKind.StrikeImpact));
        }

        private static ReferenceCombatApplication CreateApplication()
        {
            var ruleSet = new ReferenceCombatRuleSet(
                ReferenceCombatEvidence.CreateContentRegistry(),
                ReferenceCombatEvidence.CombatId,
                16,
                8);
            return ReferenceCombatApplication.Create(ruleSet, new SimulationSession(
                ReferenceCombatEvidence.Version,
                ReferenceCombatEvidence.Seed,
                TimeSpan.FromMilliseconds(100)));
        }

        private sealed class RecordingCueSink : IPresentationCueSink<CombatPresentationCue>
        {
            public List<CombatPresentationCue> Cues { get; } = new List<CombatPresentationCue>();

            public void Present(CombatPresentationCue cue) => Cues.Add(cue);
        }

        private sealed class RecordingTickDebtObserver : ITickDebtObserver
        {
            public void Observe(TickDebtObservation observation)
            {
            }
        }
    }
}
