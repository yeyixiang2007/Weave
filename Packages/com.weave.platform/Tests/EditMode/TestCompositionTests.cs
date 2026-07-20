#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Messaging;
using Weave.Modules;

namespace Weave.Tests
{
    public sealed class TestCompositionTests
    {
        [Test]
        public void ProfileRunsWithoutAnEngineContainer()
        {
            var lifecycle = new List<string>();
            var observer = new RecordingObserver(lifecycle);
            var activator = new RecordingActivator(lifecycle);
            var profile = CreateValidProfile();
            var host = new ModuleHost(activator, observer);
            var runtimeEvents = new RuntimeEventBus();
            using var scope = new SubscriptionScope();
            var received = new List<string>();
            runtimeEvents.Subscribe<ReadyEvent>(
                new StableOrderKey("presentation", "ready"),
                (envelope, _) => received.Add(envelope.Payload.ModuleId),
                scope);

            var startResult = host.StartAsync(profile).AsTask().GetAwaiter().GetResult();
            runtimeEvents.Publish(CreateEnvelope(new ReadyEvent("gameplay")));
            var stopResult = host.StopAsync().AsTask().GetAwaiter().GetResult();

            Assert.That(startResult.Succeeded, Is.True);
            Assert.That(stopResult.Succeeded, Is.True);
            Assert.That(received, Is.EqualTo(new[] { "gameplay" }));
            Assert.That(lifecycle, Is.EqualTo(new[]
            {
                "Discover:foundation",
                "Discover:gameplay",
                "Validate:foundation",
                "Validate:gameplay",
                "Configure:foundation",
                "Configure:gameplay",
                "Initialize:foundation",
                "Initialize:gameplay",
                "Start:foundation",
                "Start:gameplay",
                "Stop:gameplay",
                "Stop:foundation",
                "Dispose:gameplay",
                "Dispose:foundation"
            }));
        }

        [Test]
        public void RejectedProfileProducesBufferedStartupDiagnostics()
        {
            var lifecycle = new List<string>();
            var activator = new RecordingActivator(lifecycle);
            var host = new ModuleHost(activator);
            var version = new SemanticVersion(1, 4, 0);
            var missingDependency = new ModuleDependency(
                "foundation",
                new VersionRequirement(version));
            var profile = new ModuleProfile(
                "headless",
                new[]
                {
                    new ModuleManifest(
                        "gameplay",
                        version,
                        typeof(RecordingModule),
                        AuthorityModel.Local,
                        DeterminismLevel.Deterministic,
                        dependencies: new[] { missingDependency })
                });

            var result = host.StartAsync(profile).AsTask().GetAwaiter().GetResult();
            var buffer = new BootstrapLogBuffer(8);
            foreach (var diagnostic in result.Diagnostics)
            {
                buffer.Write(new LogEntry(
                    DateTimeOffset.UnixEpoch,
                    LogLevel.Error,
                    new LogEventId(diagnostic.Code),
                    "Weave.Modules",
                    "Module profile rejected.",
                    new TraceContext(
                        Guid.Parse("d113e8f0-f346-4211-a671-04b3bdb5c47f"),
                        Guid.Parse("c11a452b-d158-496b-9676-e25409f72946")),
                    new[]
                    {
                        new LogProperty("profile", profile.Name),
                        new LogProperty("version", version.ToString())
                    }));
            }

            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.Diagnostics.Select(item => item.Code), Does.Contain("module.missing_dependency"));
            Assert.That(activator.CreatedCount, Is.Zero);
            Assert.That(buffer.Snapshot().Select(item => item.EventId.Value),
                Does.Contain("module.missing_dependency"));
            Assert.That(buffer.Snapshot().Single().Properties.Select(item => item.Name),
                Is.EquivalentTo(new[] { "profile", "version" }));
        }

        private static ModuleProfile CreateValidProfile()
        {
            var version = new SemanticVersion(1, 4, 0);
            var foundation = new ModuleManifest(
                "foundation",
                version,
                typeof(RecordingModule),
                AuthorityModel.Local,
                DeterminismLevel.Deterministic);
            var gameplay = new ModuleManifest(
                "gameplay",
                version,
                typeof(RecordingModule),
                AuthorityModel.Local,
                DeterminismLevel.Deterministic,
                dependencies: new[]
                {
                    new ModuleDependency("foundation", new VersionRequirement(version))
                });
            return new ModuleProfile("headless", new[] { gameplay, foundation });
        }

        private static EventEnvelope<ReadyEvent> CreateEnvelope(ReadyEvent payload)
        {
            return new EventEnvelope<ReadyEvent>(
                Guid.Parse("36aa36a7-8df0-44b6-a82f-c65e2250fd66"),
                "ready.v1",
                new CorrelationId(Guid.Parse("d63f1d78-c750-4ae7-a056-baf75bf59a0e")),
                new TraceId(Guid.Parse("75ee0c7e-ceb1-4992-aae4-bdfd95590e50")),
                TimeSpan.FromSeconds(4),
                "test-composition",
                new StableOrderKey("runtime", "ready"),
                payload);
        }

        private sealed class ReadyEvent
        {
            public ReadyEvent(string moduleId)
            {
                ModuleId = moduleId;
            }

            public string ModuleId { get; }
        }

        private sealed class RecordingActivator : IModuleActivator
        {
            private readonly IList<string> _lifecycle;

            public RecordingActivator(IList<string> lifecycle)
            {
                _lifecycle = lifecycle;
            }

            public int CreatedCount { get; private set; }

            public IModule Create(ModuleManifest manifest)
            {
                CreatedCount++;
                return new RecordingModule(manifest.Id, _lifecycle);
            }
        }

        private sealed class RecordingModule : IModule
        {
            private readonly string _moduleId;
            private readonly IList<string> _lifecycle;

            public RecordingModule(string moduleId, IList<string> lifecycle)
            {
                _moduleId = moduleId;
                _lifecycle = lifecycle;
            }

            public void Configure(ModuleContext context)
            {
            }

            public ValueTask InitializeAsync(CancellationToken cancellationToken) => default;

            public ValueTask StartAsync(CancellationToken cancellationToken) => default;

            public ValueTask StopAsync(CancellationToken cancellationToken) => default;

            public void Dispose()
            {
            }
        }

        private sealed class RecordingObserver : IModuleLifecycleObserver
        {
            private readonly IList<string> _lifecycle;

            public RecordingObserver(IList<string> lifecycle)
            {
                _lifecycle = lifecycle;
            }

            public void OnLifecycleEvent(ModuleLifecycleEvent lifecycleEvent)
            {
                _lifecycle.Add($"{lifecycleEvent.Stage}:{lifecycleEvent.ModuleId}");
            }
        }

    }
}
