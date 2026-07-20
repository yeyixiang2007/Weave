#nullable enable

using System;
using System.Text;
using Weave.Contracts;
using Weave.Simulation;

namespace Weave.ReferenceCombat.ExtensionProof
{
    public sealed class IgniteBeaconCommand : ICommand
    {
        public IgniteBeaconCommand(CommandMetadata metadata, string beaconName)
        {
            Metadata = metadata;
            BeaconName = string.IsNullOrWhiteSpace(beaconName)
                ? throw new ArgumentException("Beacon name is required.", nameof(beaconName))
                : beaconName;
        }

        public CommandMetadata Metadata { get; }

        public string BeaconName { get; }
    }

    public sealed class BeaconState
    {
        public string LitBeacon { get; set; } = string.Empty;

        public long LitAtTick { get; set; } = -1;
    }

    public sealed class BeaconRuleSet : ISimulationRuleSet<BeaconState, IgniteBeaconCommand>
    {
        public BeaconState CreateState(SimulationSession session) => new BeaconState();

        public void Start(BeaconState state, SimulationContext context)
        {
        }

        public void Stop(BeaconState state, SimulationContext context)
        {
        }

        public CommandApplication ApplyCommand(BeaconState state, IgniteBeaconCommand command, SimulationContext context)
        {
            state.LitBeacon = command.BeaconName;
            state.LitAtTick = context.Tick.Value;
            return CommandApplication.Applied();
        }

        public void AdvancePhase(BeaconState state, TickPhase phase, SimulationContext context)
        {
        }

        public byte[] EncodeCanonicalState(BeaconState state) => Encoding.UTF8.GetBytes(
            state.LitBeacon + "\n" + state.LitAtTick.ToString(System.Globalization.CultureInfo.InvariantCulture));

        public BeaconState CopyStateForSnapshot(BeaconState state) => new BeaconState
        {
            LitBeacon = state.LitBeacon,
            LitAtTick = state.LitAtTick
        };
    }
}
