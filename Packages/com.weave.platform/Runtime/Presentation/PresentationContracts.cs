#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Presentation
{
    public readonly struct CommittedEvent<TEvent>
    {
        public CommittedEvent(long sequence, TEvent payload)
        {
            if (sequence < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sequence));
            }

            Sequence = sequence;
            Payload = payload;
        }

        public long Sequence { get; }

        public TEvent Payload { get; }
    }

    public interface ICommittedEventFeed<TEvent>
    {
        IReadOnlyList<CommittedEvent<TEvent>> ReadCommittedEvents();
    }

    public interface IPresentationCueMapper<TEvent, TCue>
    {
        bool TryMap(CommittedEvent<TEvent> committedEvent, out TCue cue);
    }

    public interface IPresentationCueSink<TCue>
    {
        void Present(TCue cue);
    }

    public enum PresentationFailureKind
    {
        Mapping,
        Consumption
    }

    public readonly struct PresentationFailure
    {
        public PresentationFailure(
            long eventSequence,
            PresentationFailureKind kind,
            string exceptionType,
            string message)
        {
            EventSequence = eventSequence;
            Kind = kind;
            ExceptionType = exceptionType ?? string.Empty;
            Message = message ?? string.Empty;
        }

        public long EventSequence { get; }

        public PresentationFailureKind Kind { get; }

        public string ExceptionType { get; }

        public string Message { get; }
    }

    public sealed class PresentationDispatchReport
    {
        internal PresentationDispatchReport(
            int observedEventCount,
            int emittedCueCount,
            IReadOnlyList<PresentationFailure> failures)
        {
            ObservedEventCount = observedEventCount;
            EmittedCueCount = emittedCueCount;
            Failures = failures;
        }

        public int ObservedEventCount { get; }

        public int EmittedCueCount { get; }

        public IReadOnlyList<PresentationFailure> Failures { get; }
    }
}
