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
            var fixturePath = FindFixture("save-golden.fixture");
            var expected = File.ReadAllText(fixturePath).Trim();
            Assert.That(ToHex(encoded), Is.EqualTo(expected), "AOT save bytes changed.");
            Assert.That(SaveEnvelopeCodec.Decode(encoded).Payload, Is.EqualTo(payload));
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
        public void LegacyAotFixtureMigratesAndPreservesSourceBytes()
        {
            var fixture = FromHex(File.ReadAllText(FindFixture("save-legacy.fixture")).Trim());
            Directory.CreateDirectory(_directory);
            File.WriteAllBytes(Path.Combine(_directory, "profile.save"), fixture);
            var migrations = new SaveMigrationRegistry();
            migrations.Register(new IdentityMigration());
            var store = new LocalFileSaveStore<string>(_directory, "current", new TextCodec(), new Sha256ContentIntegrityValidator(), migrations);

            Assert.That(store.LoadAsync("profile").GetAwaiter().GetResult(), Is.EqualTo("before"));
            Assert.That(File.ReadAllBytes(Path.Combine(_directory, "profile.save.pre-migration")), Is.EqualTo(fixture));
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

        private static string ToHex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", string.Empty).ToLowerInvariant();

        private static byte[] FromHex(string value)
        {
            if (value.Length % 2 != 0) throw new InvalidDataException("Hex fixture length is invalid.");
            var bytes = new byte[value.Length / 2];
            for (var index = 0; index < bytes.Length; index++)
                bytes[index] = Convert.ToByte(value.Substring(index * 2, 2), 16);
            return bytes;
        }

        private static string FindFixture(string name)
        {
            var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, "Packages", "com.weave.platform", "Tests", "Fixtures", name);
                if (File.Exists(candidate)) return candidate;
                directory = directory.Parent;
            }
            throw new FileNotFoundException("Persistence fixture was not found.", name);
        }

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
