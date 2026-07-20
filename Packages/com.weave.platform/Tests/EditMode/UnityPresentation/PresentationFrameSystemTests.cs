#nullable enable

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Presentation;
using Weave.Unity.Adapter;
using Weave.Unity.Presentation;

namespace Weave.Tests.UnityPresentation
{
    public sealed class PresentationFrameSystemTests
    {
        [Test]
        public void PresentationFrameConsumesCommittedEventsOnTheOwningThread()
        {
            using var dispatcher = new MainThreadDispatcher();
            var delivered = new List<string>();
            using var sink = new UnityPresentationCueSink<string>(dispatcher, delivered.Add);
            var presenter = new CommittedEventPresenter<string, string>(new IdentityMapper(), sink);
            var system = new PresentationFrameSystem<string, string>(
                new FixedFeed(new CommittedEvent<string>(0, "combat.impact")),
                presenter,
                dispatcher);

            system.Execute(new WeaveFrameContext(WeaveFramePhase.Presentation, TimeSpan.Zero));

            Assert.That(delivered, Is.EqualTo(new[] { "combat.impact" }));
            Assert.That(system.LastReport!.EmittedCueCount, Is.EqualTo(delivered.Count));
        }

        [Test]
        public void BackgroundPresentationCannotReachTheUnityConsumer()
        {
            using var dispatcher = new MainThreadDispatcher();
            var delivered = new List<string>();
            using var sink = new UnityPresentationCueSink<string>(dispatcher, delivered.Add);
            var system = new PresentationFrameSystem<string, string>(
                new FixedFeed(new CommittedEvent<string>(0, "combat.impact")),
                new CommittedEventPresenter<string, string>(new IdentityMapper(), sink),
                dispatcher);

            var attempt = Task.Run(() => system.Execute(
                new WeaveFrameContext(WeaveFramePhase.Presentation, TimeSpan.Zero)));

            Assert.That(() => attempt.GetAwaiter().GetResult(), Throws.TypeOf<InvalidOperationException>());
            Assert.That(delivered, Is.Empty);
        }

        [Test]
        public void DisposedPresentationFrameIgnoresLateCommittedEvents()
        {
            using var dispatcher = new MainThreadDispatcher();
            var feed = new CountingFeed();
            var sink = new UnityPresentationCueSink<string>(dispatcher, _ => { });
            var system = new PresentationFrameSystem<string, string>(
                feed,
                new CommittedEventPresenter<string, string>(new IdentityMapper(), sink),
                dispatcher);

            system.Dispose();
            system.Execute(new WeaveFrameContext(WeaveFramePhase.Presentation, TimeSpan.Zero));

            Assert.That(feed.ReadCount, Is.Zero);
            Assert.That(system.LastReport, Is.Null);
            sink.Dispose();
        }

        [Test]
        public void DestroyedConsumerCannotCauseCommittedEventRedelivery()
        {
            using var dispatcher = new MainThreadDispatcher();
            var sink = new UnityPresentationCueSink<string>(dispatcher, _ => { });
            sink.Dispose();
            var presenter = new CommittedEventPresenter<string, string>(new IdentityMapper(), sink);
            var committedEvents = new[] { new CommittedEvent<string>(0, "combat.impact") };

            var report = presenter.Present(committedEvents);
            var repeatedReport = presenter.Present(committedEvents);

            Assert.That(report.Failures.Count, Is.EqualTo(report.ObservedEventCount));
            Assert.That(report.Failures[0].Kind, Is.EqualTo(PresentationFailureKind.Consumption));
            Assert.That(repeatedReport.ObservedEventCount, Is.Zero);
        }

        [Test]
        public void CueScopeReleasesLateHandleAfterShutdown()
        {
            var scope = new PresentationCueScope();
            var releaseCount = 0;
            scope.Dispose();
            var handle = new AudioCueHandle(() => releaseCount++);

            Assert.That(() => scope.Own(handle), Throws.TypeOf<ObjectDisposedException>());
            handle.Dispose();

            Assert.That(releaseCount, Is.EqualTo(1));
        }

        [Test]
        public void CueScopeReportsCleanupFailureAfterReleasingEveryHandle()
        {
            var scope = new PresentationCueScope();
            var releaseCount = 0;
            scope.Own(new AudioCueHandle(() => releaseCount++));
            scope.Own(new AudioCueHandle(() => throw new InvalidOperationException("Injected release failure.")));

            Assert.That(() => scope.Dispose(), Throws.TypeOf<AggregateException>());
            Assert.That(releaseCount, Is.EqualTo(1));
        }

        private sealed class IdentityMapper : IPresentationCueMapper<string, string>
        {
            public bool TryMap(CommittedEvent<string> committedEvent, out string cue)
            {
                cue = committedEvent.Payload;
                return true;
            }
        }

        private sealed class FixedFeed : ICommittedEventFeed<string>
        {
            private readonly IReadOnlyList<CommittedEvent<string>> _events;

            public FixedFeed(params CommittedEvent<string>[] events) => _events = events;

            public IReadOnlyList<CommittedEvent<string>> ReadCommittedEvents() => _events;
        }

        private sealed class CountingFeed : ICommittedEventFeed<string>
        {
            public int ReadCount { get; private set; }

            public IReadOnlyList<CommittedEvent<string>> ReadCommittedEvents()
            {
                ReadCount++;
                return Array.Empty<CommittedEvent<string>>();
            }
        }
    }
}
