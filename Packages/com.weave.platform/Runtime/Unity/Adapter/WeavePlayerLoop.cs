#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Weave.Unity.Adapter
{
    public enum WeaveFramePhase
    {
        EarlyInput,
        NetworkReceive,
        SimulationTicks,
        EventCommit,
        Presentation,
        LatePresentation,
        Diagnostics
    }

    public readonly struct WeaveFrameContext
    {
        public WeaveFrameContext(WeaveFramePhase phase, TimeSpan unscaledDelta)
        {
            Phase = phase;
            UnscaledDelta = unscaledDelta;
        }

        public WeaveFramePhase Phase { get; }

        public TimeSpan UnscaledDelta { get; }
    }

    public interface IWeaveFrameSystem
    {
        WeaveFramePhase Phase { get; }

        void Execute(WeaveFrameContext context);
    }

    public readonly struct FramePhaseObservation
    {
        public FramePhaseObservation(WeaveFramePhase phase, TimeSpan elapsed)
        {
            Phase = phase;
            Elapsed = elapsed;
        }

        public WeaveFramePhase Phase { get; }

        public TimeSpan Elapsed { get; }
    }

    public interface IFramePhaseObserver
    {
        void Observe(FramePhaseObservation observation);
    }

    public sealed class WeavePlayerLoop
    {
        private static readonly WeaveFramePhase[] CanonicalPhases =
        {
            WeaveFramePhase.EarlyInput,
            WeaveFramePhase.NetworkReceive,
            WeaveFramePhase.SimulationTicks,
            WeaveFramePhase.EventCommit,
            WeaveFramePhase.Presentation,
            WeaveFramePhase.LatePresentation,
            WeaveFramePhase.Diagnostics
        };

        private readonly IReadOnlyList<IWeaveFrameSystem> _systems;
        private readonly IFramePhaseObserver? _observer;
        private readonly IMainThreadDispatcher _mainThreadDispatcher;

        public WeavePlayerLoop(
            IReadOnlyList<IWeaveFrameSystem> systems,
            IMainThreadDispatcher mainThreadDispatcher,
            IFramePhaseObserver? observer = null)
        {
            _systems = systems ?? throw new ArgumentNullException(nameof(systems));
            _mainThreadDispatcher = mainThreadDispatcher
                ?? throw new ArgumentNullException(nameof(mainThreadDispatcher));
            _observer = observer;

            foreach (var system in _systems)
            {
                if (system == null)
                {
                    throw new ArgumentException("Frame systems cannot contain null.", nameof(systems));
                }
            }
        }

        public void Run(TimeSpan unscaledDelta)
        {
            _mainThreadDispatcher.VerifyAccess();
            if (unscaledDelta < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(unscaledDelta));
            }

            foreach (var phase in CanonicalPhases)
            {
                var startedAt = Stopwatch.GetTimestamp();
                if (phase == WeaveFramePhase.Presentation)
                {
                    _mainThreadDispatcher.Drain();
                }

                var context = new WeaveFrameContext(phase, unscaledDelta);
                foreach (var system in _systems)
                {
                    if (system.Phase == phase)
                    {
                        system.Execute(context);
                    }
                }

                var elapsed = TimeSpan.FromSeconds(
                    (Stopwatch.GetTimestamp() - startedAt) / (double)Stopwatch.Frequency);
                _observer?.Observe(new FramePhaseObservation(phase, elapsed));
            }
        }
    }
}
