#nullable enable

using System;
using Weave.Contracts;
using Weave.Simulation;

namespace Weave.Unity.Adapter
{
    public interface ISimulationFrameAdvancer
    {
        FrameAdvanceResult AdvanceFrame(TimeSpan unscaledDelta);
    }

    public readonly struct TickDebtObservation
    {
        public TickDebtObservation(long pendingTicks, int advancedTicks, TimeSpan retainedTime)
        {
            PendingTicks = pendingTicks;
            AdvancedTicks = advancedTicks;
            RetainedTime = retainedTime;
        }

        public long PendingTicks { get; }

        public int AdvancedTicks { get; }

        public TimeSpan RetainedTime { get; }
    }

    public interface ITickDebtObserver
    {
        void Observe(TickDebtObservation observation);
    }

    public sealed class SimulationHostFrameAdvancer<TState, TCommand> : ISimulationFrameAdvancer
        where TCommand : ICommand
    {
        private readonly SimulationHost<TState, TCommand> _host;

        public SimulationHostFrameAdvancer(SimulationHost<TState, TCommand> host)
        {
            _host = host ?? throw new ArgumentNullException(nameof(host));
        }

        public FrameAdvanceResult AdvanceFrame(TimeSpan unscaledDelta) => _host.AdvanceFrame(unscaledDelta);
    }

    public sealed class SimulationFrameSystem : IWeaveFrameSystem
    {
        private readonly ISimulationFrameAdvancer _advancer;
        private readonly ITickDebtObserver _observer;

        public SimulationFrameSystem(ISimulationFrameAdvancer advancer, ITickDebtObserver observer)
        {
            _advancer = advancer ?? throw new ArgumentNullException(nameof(advancer));
            _observer = observer ?? throw new ArgumentNullException(nameof(observer));
        }

        public WeaveFramePhase Phase => WeaveFramePhase.SimulationTicks;

        public void Execute(WeaveFrameContext context)
        {
            if (context.Phase != Phase)
            {
                throw new ArgumentException("Simulation received a different frame phase.", nameof(context));
            }

            var result = _advancer.AdvanceFrame(context.UnscaledDelta);
            _observer.Observe(new TickDebtObservation(
                result.TickDebt,
                result.AdvancedTicks,
                result.RetainedTime));
        }
    }
}
