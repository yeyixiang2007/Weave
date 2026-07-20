#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;
using Weave.Presentation;

namespace Weave.ReferenceCombat.Presentation
{
    public enum CombatCueKind
    {
        StrikeImpact,
        StatusEntered,
        StatusRenewed,
        PeriodicImpact,
        StatusDeparted
    }

    public readonly struct CombatPresentationCue
    {
        public CombatPresentationCue(
            long sourceEventSequence,
            long simulationTick,
            CombatCueKind kind,
            EntityId target,
            ContentId contentId,
            int magnitude)
        {
            SourceEventSequence = sourceEventSequence;
            SimulationTick = simulationTick;
            Kind = kind;
            Target = target;
            ContentId = contentId;
            Magnitude = magnitude;
        }

        public long SourceEventSequence { get; }

        public long SimulationTick { get; }

        public CombatCueKind Kind { get; }

        public EntityId Target { get; }

        public ContentId ContentId { get; }

        public int Magnitude { get; }
    }

    public sealed class ReferenceCombatPresentationMapper : IPresentationCueMapper<CombatEvent, CombatPresentationCue>
    {
        public bool TryMap(CommittedEvent<CombatEvent> committedEvent, out CombatPresentationCue cue)
        {
            var combatEvent = committedEvent.Payload;
            cue = new CombatPresentationCue(
                committedEvent.Sequence,
                combatEvent.Tick,
                CueKind(combatEvent.Kind),
                combatEvent.Target,
                combatEvent.ContentId,
                combatEvent.Amount);
            return true;
        }

        private static CombatCueKind CueKind(CombatEventKind eventKind)
        {
            switch (eventKind)
            {
                case CombatEventKind.StrikeResolved:
                    return CombatCueKind.StrikeImpact;
                case CombatEventKind.StatusApplied:
                    return CombatCueKind.StatusEntered;
                case CombatEventKind.StatusRefreshed:
                    return CombatCueKind.StatusRenewed;
                case CombatEventKind.PeriodicDamage:
                    return CombatCueKind.PeriodicImpact;
                case CombatEventKind.StatusExpired:
                    return CombatCueKind.StatusDeparted;
                default:
                    throw new ArgumentOutOfRangeException(nameof(eventKind), eventKind, "Unsupported combat event kind.");
            }
        }
    }

    public sealed class ReferenceCombatCommittedEventFeed : ICommittedEventFeed<CombatEvent>
    {
        private readonly ReferenceCombatState _state;

        public ReferenceCombatCommittedEventFeed(ReferenceCombatState state)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public IReadOnlyList<CommittedEvent<CombatEvent>> ReadCommittedEvents()
        {
            var events = _state.Events;
            var committedEvents = new CommittedEvent<CombatEvent>[events.Count];
            for (var index = 0; index < events.Count; index++)
            {
                var combatEvent = events[index];
                committedEvents[index] = new CommittedEvent<CombatEvent>(combatEvent.Sequence, combatEvent);
            }

            return committedEvents;
        }
    }
}
