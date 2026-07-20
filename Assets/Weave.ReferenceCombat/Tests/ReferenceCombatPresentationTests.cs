#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Weave.Presentation;
using Weave.ReferenceCombat.Presentation;
using Weave.ReferenceCombat.TestKit;

namespace Weave.ReferenceCombat.Tests
{
    public sealed class ReferenceCombatPresentationTests
    {
        [Test]
        public void CommittedCombatEventsBecomeSemanticPresentationCues()
        {
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            host.Submit(ReferenceCombatEvidence.FixedCommand());
            var sink = new RecordingCueSink();
            var presenter = new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                new ReferenceCombatPresentationMapper(),
                sink);

            var report = presenter.Present(
                new ReferenceCombatCommittedEventFeed(host.State).ReadCommittedEvents());

            Assert.That(report.ObservedEventCount, Is.EqualTo(host.State.Events.Count));
            Assert.That(report.EmittedCueCount, Is.EqualTo(host.State.Events.Count));
            Assert.That(report.Failures, Is.Empty);
            Assert.That(sink.Cues.Select(cue => cue.Kind), Is.EqualTo(new[]
            {
                CombatCueKind.StrikeImpact,
                CombatCueKind.StatusEntered
            }));
            Assert.That(sink.Cues.Select(cue => cue.SourceEventSequence),
                Is.EqualTo(host.State.Events.Select(combatEvent => combatEvent.Sequence)));
        }

        [Test]
        public void PresentationFailureCannotRollbackRulesOrBlockLaterCues()
        {
            var host = ReferenceCombatSimulationTestKit.CreateHost();
            host.Start();
            host.Submit(ReferenceCombatEvidence.FixedCommand());
            var committedHash = host.ComputeStateHash();
            var sink = new SelectivelyFailingCueSink();
            var presenter = new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                new ReferenceCombatPresentationMapper(),
                sink);
            var feed = new ReferenceCombatCommittedEventFeed(host.State);

            var report = presenter.Present(feed.ReadCommittedEvents());
            var repeatedReport = presenter.Present(feed.ReadCommittedEvents());

            Assert.That(report.ObservedEventCount, Is.EqualTo(host.State.Events.Count));
            Assert.That(report.EmittedCueCount, Is.EqualTo(host.State.Events.Count - report.Failures.Count));
            Assert.That(report.Failures.Single().Kind, Is.EqualTo(PresentationFailureKind.Consumption));
            Assert.That(sink.Delivered.Select(cue => cue.Kind), Does.Contain(CombatCueKind.StatusEntered));
            Assert.That(repeatedReport.ObservedEventCount, Is.Zero);
            Assert.That(host.ComputeStateHash(), Is.EqualTo(committedHash));
            Assert.That(host.State.Combatants[ReferenceCombatEvidence.FixedCommand().Target].Health, Is.EqualTo(61));
        }

        private sealed class RecordingCueSink : IPresentationCueSink<CombatPresentationCue>
        {
            public List<CombatPresentationCue> Cues { get; } = new List<CombatPresentationCue>();

            public void Present(CombatPresentationCue cue) => Cues.Add(cue);
        }

        private sealed class SelectivelyFailingCueSink : IPresentationCueSink<CombatPresentationCue>
        {
            public List<CombatPresentationCue> Delivered { get; } = new List<CombatPresentationCue>();

            public void Present(CombatPresentationCue cue)
            {
                if (cue.Kind == CombatCueKind.StrikeImpact)
                {
                    throw new InvalidOperationException("impact view unavailable");
                }

                Delivered.Add(cue);
            }
        }
    }
}
