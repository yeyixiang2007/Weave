#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Presentation
{
    public sealed class CommittedEventPresenter<TEvent, TCue>
    {
        private readonly IPresentationCueMapper<TEvent, TCue> _mapper;
        private readonly IPresentationCueSink<TCue> _sink;
        private long _observedSequence = -1;

        public CommittedEventPresenter(
            IPresentationCueMapper<TEvent, TCue> mapper,
            IPresentationCueSink<TCue> sink)
        {
            _mapper = mapper ?? throw new ArgumentNullException(nameof(mapper));
            _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        }

        public long? LastObservedSequence => _observedSequence < 0 ? (long?)null : _observedSequence;

        public PresentationDispatchReport Present(IReadOnlyList<CommittedEvent<TEvent>> committedEvents)
        {
            if (committedEvents == null)
            {
                throw new ArgumentNullException(nameof(committedEvents));
            }

            var observedCount = 0;
            var emittedCount = 0;
            var failures = new List<PresentationFailure>();
            foreach (var committedEvent in committedEvents)
            {
                if (committedEvent.Sequence <= _observedSequence)
                {
                    continue;
                }

                _observedSequence = committedEvent.Sequence;
                observedCount++;

                TCue cue;
                try
                {
                    if (!_mapper.TryMap(committedEvent, out cue))
                    {
                        continue;
                    }
                }
                catch (Exception exception)
                {
                    failures.Add(Failure(committedEvent.Sequence, PresentationFailureKind.Mapping, exception));
                    continue;
                }

                try
                {
                    _sink.Present(cue);
                    emittedCount++;
                }
                catch (Exception exception)
                {
                    failures.Add(Failure(committedEvent.Sequence, PresentationFailureKind.Consumption, exception));
                }
            }

            return new PresentationDispatchReport(observedCount, emittedCount, failures.AsReadOnly());
        }

        private static PresentationFailure Failure(
            long eventSequence,
            PresentationFailureKind kind,
            Exception exception) => new PresentationFailure(
                eventSequence,
                kind,
                exception.GetType().FullName ?? exception.GetType().Name,
                exception.Message);
    }
}
