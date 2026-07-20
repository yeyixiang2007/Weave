#nullable enable

using System;
using Weave.Contracts;
using Weave.Messaging;

namespace Weave.Tests.SceneFlow
{
    internal static class TestEnvelope
    {
        public static EventEnvelope<string> Create(string payload)
        {
            return new EventEnvelope<string>(
                Guid.NewGuid(),
                "scene-flow.current",
                new CorrelationId(Guid.NewGuid()),
                new TraceId(Guid.NewGuid()),
                TimeSpan.Zero,
                "scene-flow-verifier",
                new StableOrderKey("scene", "cue"),
                payload);
        }
    }
}
