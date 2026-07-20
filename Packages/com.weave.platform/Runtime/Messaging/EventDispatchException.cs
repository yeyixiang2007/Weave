#nullable enable

using System;
using System.Collections.Generic;

namespace Weave.Messaging
{
    public sealed class EventHandlerFailure
    {
        public EventHandlerFailure(StableOrderKey handlerKey, Exception exception)
        {
            HandlerKey = handlerKey;
            Exception = exception ?? throw new ArgumentNullException(nameof(exception));
        }

        public StableOrderKey HandlerKey { get; }

        public Exception Exception { get; }
    }

    public sealed class EventDispatchException : Exception
    {
        public EventDispatchException(Type eventType, IReadOnlyList<EventHandlerFailure> failures)
            : base("One or more runtime event handlers failed.")
        {
            EventType = eventType ?? throw new ArgumentNullException(nameof(eventType));
            if (failures == null)
            {
                throw new ArgumentNullException(nameof(failures));
            }

            if (failures.Count == 0)
            {
                throw new ArgumentException("At least one event handler failure is required.", nameof(failures));
            }

            var copy = new EventHandlerFailure[failures.Count];
            for (var index = 0; index < failures.Count; index++)
            {
                copy[index] = failures[index]
                    ?? throw new ArgumentException("Event handler failures cannot contain null.", nameof(failures));
            }

            Failures = Array.AsReadOnly(copy);
        }

        public Type EventType { get; }

        public IReadOnlyList<EventHandlerFailure> Failures { get; }
    }
}
