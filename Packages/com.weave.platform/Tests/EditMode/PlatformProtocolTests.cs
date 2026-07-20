#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Tests
{
    public sealed class PlatformProtocolTests
    {
        [Test]
        public void BootstrapDiagnosticsRemainBoundedAndFlushInOrder()
        {
            var buffer = new BootstrapLogBuffer(2);
            buffer.Write(CreateLogEntry("startup.discover"));
            buffer.Write(CreateLogEntry("startup.validate"));
            buffer.Write(CreateLogEntry("startup.ready"));
            var sink = new RecordingSink();

            var flush = buffer.FlushTo(sink);

            Assert.That(buffer.DroppedCount, Is.EqualTo(1));
            Assert.That(flush.FlushedCount, Is.EqualTo(2));
            Assert.That(flush.RetainedCount, Is.Zero);
            Assert.That(sink.Entries.Select(item => item.EventId.Value), Is.EqualTo(new[]
            {
                "startup.validate",
                "startup.ready"
            }));
        }

        [Test]
        public void MessageMetadataAndSnapshotStateAreExplicit()
        {
            var version = new VersionMetadata("client.v1", "rules.v1", "data.v1", "save.v1", "replay.v1");
            var state = new StateRecord("ready");
            var envelope = new MessageEnvelope<StateRecord>(
                Guid.Parse("9e5296bb-1a21-47ce-b34f-c9060f3e965d"),
                "state-record",
                "state.v1",
                new CorrelationId(Guid.Parse("97262d43-1968-42f8-b7fd-d7fd06ef8f05")),
                new TraceId(Guid.Parse("62a543e4-252a-40f7-bfda-470147061b52")),
                DateTimeOffset.UnixEpoch,
                "headless",
                state);
            var snapshot = new Snapshot<StateRecord>(
                Guid.Parse("31afc843-dd71-4e98-9cef-7f74960ae9c0"),
                version,
                DateTimeOffset.UnixEpoch,
                "stable-hash",
                state);

            Assert.That(envelope.Timestamp, Is.EqualTo(DateTimeOffset.UnixEpoch));
            Assert.That(envelope.MessageVersion, Is.EqualTo("state.v1"));
            Assert.That(snapshot.Version, Is.EqualTo(version));
            Assert.That(snapshot.State, Is.SameAs(state));
        }

        [Test]
        public void StrongIdentifiersDoNotExposeCrossTypeConversions()
        {
            Assert.That(typeof(EntityId).GetMethods().Where(method => method.Name == "op_Implicit"), Is.Empty);
            Assert.That(typeof(ContentId).GetMethods().Where(method => method.Name == "op_Implicit"), Is.Empty);
        }

        [Test]
        public void FailureExceptionAndCancellationRemainDistinct()
        {
            var error = new Error("profile.rejected", ErrorCategory.Validation, "Profile rejected.", true);
            var result = Result.Failure(error);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            var programmingError = Assert.Throws<ArgumentException>(() => new ContentId(" "));
            var cancelled = Assert.Throws<OperationCanceledException>(
                () => cancellation.Token.ThrowIfCancellationRequested());

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error, Is.EqualTo(error));
            Assert.That(programmingError, Is.Not.Null);
            Assert.That(cancelled!.CancellationToken, Is.EqualTo(cancellation.Token));
        }

        private static LogEntry CreateLogEntry(string eventId)
        {
            return new LogEntry(
                DateTimeOffset.UnixEpoch,
                LogLevel.Information,
                new LogEventId(eventId),
                "Weave.Bootstrap",
                "Bootstrap state changed.",
                new TraceContext(
                    Guid.Parse("e9373570-8079-4e79-8b91-9cf26761d82a"),
                    Guid.Empty),
                Array.Empty<LogProperty>());
        }

        private sealed class StateRecord
        {
            public StateRecord(string value)
            {
                Value = value;
            }

            public string Value { get; }
        }

        private sealed class RecordingSink : ILogSink
        {
            public List<LogEntry> Entries { get; } = new List<LogEntry>();

            public void Write(LogEntry entry)
            {
                Entries.Add(entry);
            }
        }
    }
}
