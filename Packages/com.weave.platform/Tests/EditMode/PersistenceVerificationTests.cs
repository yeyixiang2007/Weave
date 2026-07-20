using System;
using System.IO;
using System.Text;
using System.Threading;
using NUnit.Framework;
using Weave.Platform.Persistence;

namespace Weave.Platform.Tests
{
    public sealed class PersistenceVerificationTests
    {
        private string _directory = string.Empty;

        [SetUp]
        public void SetUp() => _directory = Path.Combine(Path.GetTempPath(), "weave-save-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

        [Test]
        public void SaveRoundTripUsesStableEnvelope()
        {
            var store = CreateStore("current");
            store.SaveAsync("profile", "golden").GetAwaiter().GetResult();
            Assert.That(store.LoadAsync("profile").GetAwaiter().GetResult(), Is.EqualTo("golden"));
        }

        [Test]
        public void EnvelopeCodecMatchesAotGoldenFixture()
        {
            var payload = Encoding.UTF8.GetBytes("golden");
            var validator = new Sha256ContentIntegrityValidator();
            var encoded = SaveEnvelopeCodec.Encode(new SaveEnvelope("current", payload, validator.Compute(payload)));
            var expected = "current\nunspecified\n1970-01-01T00:00:00.0000000+00:00\ndd56de4137951d9c92681b03416ec15f886b4482a27e3a517d32f085244cbe5d\nZ29sZGVu";
            Assert.That(Encoding.UTF8.GetString(encoded), Is.EqualTo(expected));
        }

        [Test]
        public void MigrationFailureLeavesOriginalSaveUntouched()
        {
            var source = CreateStore("legacy");
            source.SaveAsync("profile", "before").GetAwaiter().GetResult();
            var original = File.ReadAllBytes(Path.Combine(_directory, "profile.save"));
            var migrations = new SaveMigrationRegistry();
            migrations.Register(new FailingMigration());
            var current = new LocalFileSaveStore<string>(_directory, "current", new TextCodec(), new Sha256ContentIntegrityValidator(), migrations);
            Assert.Throws<SaveMigrationException>(() => current.LoadAsync("profile").GetAwaiter().GetResult());
            Assert.That(File.ReadAllBytes(Path.Combine(_directory, "profile.save")), Is.EqualTo(original));
        }

        [Test]
        public void SuccessfulMigrationPreservesSourceEnvelope()
        {
            var source = CreateStore("legacy");
            source.SaveAsync("profile", "before").GetAwaiter().GetResult();
            var original = File.ReadAllBytes(Path.Combine(_directory, "profile.save"));
            var migrations = new SaveMigrationRegistry();
            migrations.Register(new IdentityMigration());
            var current = new LocalFileSaveStore<string>(_directory, "current", new TextCodec(), new Sha256ContentIntegrityValidator(), migrations);
            Assert.That(current.LoadAsync("profile").GetAwaiter().GetResult(), Is.EqualTo("before"));
            Assert.That(File.ReadAllBytes(Path.Combine(_directory, "profile.save.pre-migration")), Is.EqualTo(original));
        }

        [Test]
        public void CorruptCommittedEnvelopeRecoversPreviousSave()
        {
            var store = CreateStore("current");
            store.SaveAsync("profile", "before").GetAwaiter().GetResult();
            store.SaveAsync("profile", "after").GetAwaiter().GetResult();
            File.WriteAllText(Path.Combine(_directory, "profile.save"), "corrupt");
            Assert.That(store.LoadAsync("profile").GetAwaiter().GetResult(), Is.EqualTo("before"));
        }

        [Test]
        public void CancellationDoesNotCreatePartialSave()
        {
            var store = CreateStore("current");
            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.That(() => store.SaveAsync("profile", "cancelled", cancellation.Token).GetAwaiter().GetResult(), Throws.InstanceOf<OperationCanceledException>());
            }
            Assert.That(store.Exists("profile"), Is.False);
        }

        [Test]
        public void EnvelopeWriteRejectsInvalidIntegrityBeforeReplacingSave()
        {
            var store = CreateStore("current");
            var envelope = new SaveEnvelope("current", Encoding.UTF8.GetBytes("payload"), "invalid");

            Assert.Throws<SaveIntegrityException>(() => store.SaveEnvelopeAsync("profile", envelope).GetAwaiter().GetResult());
            Assert.That(store.Exists("profile"), Is.False);
        }

        private LocalFileSaveStore<string> CreateStore(string schema) => new LocalFileSaveStore<string>(_directory, schema, new TextCodec(), new Sha256ContentIntegrityValidator(), new SaveMigrationRegistry());

        private sealed class TextCodec : ISaveCodec<string>
        {
            public byte[] Encode(string value) => Encoding.UTF8.GetBytes(value);
            public string Decode(ReadOnlyMemory<byte> payload) => Encoding.UTF8.GetString(payload.ToArray());
        }

        private sealed class FailingMigration : ISaveMigration
        {
            public string SourceSchema => "legacy";
            public string TargetSchema => "current";
            public byte[] Migrate(ReadOnlyMemory<byte> payload) => throw new InvalidDataException("fixture migration failure");
        }

        private sealed class IdentityMigration : ISaveMigration
        {
            public string SourceSchema => "legacy";
            public string TargetSchema => "current";
            public byte[] Migrate(ReadOnlyMemory<byte> payload) => payload.ToArray();
        }
    }
}
