#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Simulation;
using Weave.Unity.Adapter;

namespace Weave.Tests.UnityAdapter
{
    public sealed class WeavePlayerLoopTests
    {
        [Test]
        public void SemanticFramePhasesRunInCanonicalOrder()
        {
            var observed = new List<WeaveFramePhase>();
            var systems = Enum.GetValues(typeof(WeaveFramePhase))
                .Cast<WeaveFramePhase>()
                .Reverse()
                .Select(phase => (IWeaveFrameSystem)new RecordingSystem(phase, observed))
                .ToArray();
            using var dispatcher = new MainThreadDispatcher();
            var loop = new WeavePlayerLoop(systems, dispatcher);

            loop.Run(TimeSpan.Zero);

            Assert.That(observed, Is.EqualTo(new[]
            {
                WeaveFramePhase.EarlyInput,
                WeaveFramePhase.NetworkReceive,
                WeaveFramePhase.SimulationTicks,
                WeaveFramePhase.EventCommit,
                WeaveFramePhase.Presentation,
                WeaveFramePhase.LatePresentation,
                WeaveFramePhase.Diagnostics
            }));
        }

        [Test]
        public void UnscaledDeltaReachesEveryFrameSystemUnchanged()
        {
            var deltas = new List<TimeSpan>();
            using var dispatcher = new MainThreadDispatcher();
            var loop = new WeavePlayerLoop(new IWeaveFrameSystem[]
            {
                new DeltaRecordingSystem(WeaveFramePhase.EarlyInput, deltas),
                new DeltaRecordingSystem(WeaveFramePhase.SimulationTicks, deltas),
                new DeltaRecordingSystem(WeaveFramePhase.Presentation, deltas)
            }, dispatcher);
            var unscaledDelta = TimeSpan.FromMilliseconds(175);

            loop.Run(unscaledDelta);

            Assert.That(deltas, Is.EqualTo(Enumerable.Repeat(unscaledDelta, deltas.Count)));
        }

        [Test]
        public void SimulationPublishesRetainedTickDebtAfterItsBudgetIsApplied()
        {
            var advancer = new StubAdvancer(new FrameAdvanceResult(
                advancedTicks: 3,
                tickDebt: 5,
                retainedTime: TimeSpan.FromMilliseconds(60)));
            var observer = new RecordingDebtObserver();
            var system = new SimulationFrameSystem(advancer, observer);
            var unscaledDelta = TimeSpan.FromMilliseconds(450);

            system.Execute(new WeaveFrameContext(WeaveFramePhase.SimulationTicks, unscaledDelta));

            Assert.That(advancer.ReceivedDelta, Is.EqualTo(unscaledDelta));
            Assert.That(observer.Observation.AdvancedTicks, Is.EqualTo(3));
            Assert.That(observer.Observation.PendingTicks, Is.EqualTo(5));
            Assert.That(observer.Observation.RetainedTime, Is.EqualTo(TimeSpan.FromMilliseconds(60)));
        }

        [Test]
        public void PostedUnityWorkWaitsForThePresentationSynchronizationPoint()
        {
            using var dispatcher = new MainThreadDispatcher();
            var observed = new List<string>();
            dispatcher.Post(() => observed.Add("unity.callback"));
            var loop = new WeavePlayerLoop(new IWeaveFrameSystem[]
            {
                new CallbackSystem(WeaveFramePhase.EventCommit, () => observed.Add("event.commit")),
                new CallbackSystem(WeaveFramePhase.Presentation, () => observed.Add("presentation"))
            }, dispatcher);

            loop.Run(TimeSpan.Zero);

            Assert.That(observed, Is.EqualTo(new[]
            {
                "event.commit",
                "unity.callback",
                "presentation"
            }));
        }

        [Test]
        public void BackgroundThreadCannotRunThePlayerLoopOrDrainUnityWork()
        {
            using var dispatcher = new MainThreadDispatcher();
            var loop = new WeavePlayerLoop(Array.Empty<IWeaveFrameSystem>(), dispatcher);

            var loopAttempt = Task.Run(() => loop.Run(TimeSpan.Zero));
            var drainAttempt = Task.Run(dispatcher.Drain);

            Assert.That(() => loopAttempt.GetAwaiter().GetResult(), Throws.TypeOf<InvalidOperationException>());
            Assert.That(() => drainAttempt.GetAwaiter().GetResult(), Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void DisposedDispatcherDropsPendingCallbacksAndRejectsLatePosts()
        {
            var dispatcher = new MainThreadDispatcher();
            var callbackRan = false;
            dispatcher.Post(() => callbackRan = true);

            dispatcher.Dispose();

            Assert.That(callbackRan, Is.False);
            Assert.That(() => dispatcher.Post(() => callbackRan = true), Throws.TypeOf<ObjectDisposedException>());
            Assert.That(() => dispatcher.Drain(), Throws.TypeOf<ObjectDisposedException>());
        }

        private sealed class RecordingSystem : IWeaveFrameSystem
        {
            private readonly IList<WeaveFramePhase> _observed;

            public RecordingSystem(WeaveFramePhase phase, IList<WeaveFramePhase> observed)
            {
                Phase = phase;
                _observed = observed;
            }

            public WeaveFramePhase Phase { get; }

            public void Execute(WeaveFrameContext context) => _observed.Add(context.Phase);
        }

        private sealed class DeltaRecordingSystem : IWeaveFrameSystem
        {
            private readonly IList<TimeSpan> _deltas;

            public DeltaRecordingSystem(WeaveFramePhase phase, IList<TimeSpan> deltas)
            {
                Phase = phase;
                _deltas = deltas;
            }

            public WeaveFramePhase Phase { get; }

            public void Execute(WeaveFrameContext context) => _deltas.Add(context.UnscaledDelta);
        }

        private sealed class CallbackSystem : IWeaveFrameSystem
        {
            private readonly Action _callback;

            public CallbackSystem(WeaveFramePhase phase, Action callback)
            {
                Phase = phase;
                _callback = callback;
            }

            public WeaveFramePhase Phase { get; }

            public void Execute(WeaveFrameContext context) => _callback();
        }

        private sealed class StubAdvancer : ISimulationFrameAdvancer
        {
            private readonly FrameAdvanceResult _result;

            public StubAdvancer(FrameAdvanceResult result) => _result = result;

            public TimeSpan ReceivedDelta { get; private set; }

            public FrameAdvanceResult AdvanceFrame(TimeSpan unscaledDelta)
            {
                ReceivedDelta = unscaledDelta;
                return _result;
            }
        }

        private sealed class RecordingDebtObserver : ITickDebtObserver
        {
            public TickDebtObservation Observation { get; private set; }

            public void Observe(TickDebtObservation observation) => Observation = observation;
        }
    }
}
