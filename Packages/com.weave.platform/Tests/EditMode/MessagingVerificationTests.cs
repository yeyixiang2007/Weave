#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Messaging;

namespace Weave.Tests
{
    public sealed class MessagingVerificationTests
    {
        [Test]
        public void DomainDispatchUsesEnvelopeAndHandlerStableOrder()
        {
            var dispatcher = new DomainEventDispatcher();
            using var scope = new SubscriptionScope();
            var journal = new List<string>();
            dispatcher.Subscribe<string>(
                new StableOrderKey("handlers", "projection"),
                (envelope, _) => journal.Add($"projection:{envelope.Payload}"),
                scope);
            dispatcher.Subscribe<string>(
                new StableOrderKey("handlers", "audit"),
                (envelope, _) => journal.Add($"audit:{envelope.Payload}"),
                scope);

            dispatcher.Dispatch(new[]
            {
                CreateEnvelope(
                    "published",
                    "00000000-0000-0000-0000-0000000000cc",
                    new StableOrderKey("domain", "published")),
                CreateEnvelope(
                    "accepted-later-id",
                    "00000000-0000-0000-0000-0000000000bb",
                    new StableOrderKey("domain", "accepted")),
                CreateEnvelope(
                    "accepted-earlier-id",
                    "00000000-0000-0000-0000-0000000000aa",
                    new StableOrderKey("domain", "accepted"))
            });

            Assert.That(journal, Is.EqualTo(new[]
            {
                "audit:accepted-earlier-id",
                "projection:accepted-earlier-id",
                "audit:accepted-later-id",
                "projection:accepted-later-id",
                "audit:published",
                "projection:published"
            }));
        }

        [Test]
        public void SubscriptionTokenAndScopeReleaseIdempotently()
        {
            var releaseCount = 0;
            var standalone = new SubscriptionToken(() => releaseCount++);
            standalone.Dispose();
            standalone.Dispose();

            var bus = new RuntimeEventBus();
            var scope = new SubscriptionScope();
            var receivedCount = 0;
            var subscription = bus.Subscribe<string>(
                new StableOrderKey("handlers", "observer"),
                (_, _) => receivedCount++,
                scope);
            bus.Publish(CreateEnvelope("visible", "00000000-0000-0000-0000-0000000000ab"));
            subscription.Dispose();
            subscription.Dispose();
            bus.Publish(CreateEnvelope("hidden-by-token", "00000000-0000-0000-0000-0000000000ac"));
            scope.Dispose();
            scope.Dispose();
            bus.Publish(CreateEnvelope("hidden-by-scope", "00000000-0000-0000-0000-0000000000ad"));

            Assert.That(releaseCount, Is.EqualTo(1));
            Assert.That(standalone.IsDisposed, Is.True);
            Assert.That(subscription.IsDisposed, Is.True);
            Assert.That(scope.IsDisposed, Is.True);
            Assert.That(receivedCount, Is.EqualTo(1));
        }

        [Test]
        public void PreCancelledDispatchPreservesOperationCanceledException()
        {
            var dispatcher = new DomainEventDispatcher();
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var exception = Assert.Throws<OperationCanceledException>(() => dispatcher.Dispatch(
                new[] { CreateEnvelope("ignored", "00000000-0000-0000-0000-0000000000ae") },
                cancellation.Token));

            Assert.That(exception, Is.TypeOf<OperationCanceledException>());
            Assert.That(exception!.CancellationToken, Is.EqualTo(cancellation.Token));
        }

        [Test]
        public void CancellationDuringDispatchPreservesOperationCanceledException()
        {
            var dispatcher = new DomainEventDispatcher();
            using var scope = new SubscriptionScope();
            using var cancellation = new CancellationTokenSource();
            var trailingHandlerCalled = false;
            dispatcher.Subscribe<string>(
                new StableOrderKey("handlers", "canceller"),
                (_, _) => cancellation.Cancel(),
                scope);
            dispatcher.Subscribe<string>(
                new StableOrderKey("handlers", "trailing-observer"),
                (_, _) => trailingHandlerCalled = true,
                scope);

            var exception = Assert.Throws<OperationCanceledException>(() => dispatcher.Dispatch(
                new[] { CreateEnvelope("cancelling", "00000000-0000-0000-0000-0000000000af") },
                cancellation.Token));

            Assert.That(exception, Is.TypeOf<OperationCanceledException>());
            Assert.That(exception!.CancellationToken, Is.EqualTo(cancellation.Token));
            Assert.That(trailingHandlerCalled, Is.False);
        }

        [Test]
        public void RuntimeDispatchAggregatesFailuresAfterHealthyHandlersRun()
        {
            var bus = new RuntimeEventBus();
            using var scope = new SubscriptionScope();
            var healthyHandlerCalled = false;
            var failingKey = new StableOrderKey("handlers", "failure");
            bus.Subscribe<string>(
                failingKey,
                (_, _) => throw new InvalidOperationException("handler failed"),
                scope);
            bus.Subscribe<string>(
                new StableOrderKey("handlers", "healthy"),
                (_, _) => healthyHandlerCalled = true,
                scope);

            var exception = Assert.Throws<EventDispatchException>(() => bus.Publish(
                CreateEnvelope("runtime", "00000000-0000-0000-0000-0000000000ba")));

            Assert.That(healthyHandlerCalled, Is.True);
            Assert.That(exception!.EventType, Is.EqualTo(typeof(string)));
            Assert.That(exception.Failures, Has.Count.EqualTo(1));
            Assert.That(exception.Failures[0].HandlerKey, Is.EqualTo(failingKey));
            Assert.That(exception.Failures[0].Exception, Is.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void MessagingRegistriesRemainOutsideThePublicContract()
        {
            var assembly = typeof(RuntimeEventBus).Assembly;
            var registry = assembly.GetType("Weave.Messaging.SubscriptionRegistry", true);
            var handlerSet = assembly.GetType("Weave.Messaging.HandlerSet`1", true);
            var registration = assembly.GetType("Weave.Messaging.HandlerRegistration`1", true);

            Assert.That(registry!.IsPublic, Is.False);
            Assert.That(handlerSet!.IsPublic, Is.False);
            Assert.That(registration!.IsPublic, Is.False);
        }

        private static EventEnvelope<string> CreateEnvelope(
            string payload,
            string eventId,
            StableOrderKey? orderKey = null)
        {
            return new EventEnvelope<string>(
                Guid.Parse(eventId),
                "verification.v1",
                new CorrelationId(Guid.Parse("d63f1d78-c750-4ae7-a056-baf75bf59a0e")),
                new TraceId(Guid.Parse("75ee0c7e-ceb1-4992-aae4-bdfd95590e50")),
                TimeSpan.Zero,
                "independent-verifier",
                orderKey ?? new StableOrderKey("domain", "event"),
                payload);
        }
    }
}
