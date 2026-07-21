#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

        [Test]
        public void SaveCoordinatorRejectsInvalidDataBeforeWriting()
        {
            var store = new RecordingSaveStore<string>();
            using (var coordinator = new SaveCoordinator<string>(
                store,
                new NonEmptySaveValidator(),
                TimeSpan.Zero))
            {
                var exception = Assert.Throws<SaveValidationException>(() =>
                    coordinator.SaveAsync("profile", string.Empty).GetAwaiter().GetResult());

                Assert.That(exception!.Code, Is.EqualTo("save.profile.empty"));
                Assert.That(store.Writes, Is.Empty);
            }
        }

        [Test]
        public void SaveCoordinatorValidatesLoadedDataAfterMigrationAndDecode()
        {
            var store = new RecordingSaveStore<string> { LoadedValue = string.Empty };
            using (var coordinator = new SaveCoordinator<string>(
                store,
                new NonEmptySaveValidator(),
                TimeSpan.Zero))
            {
                var exception = Assert.Throws<SaveValidationException>(() =>
                    coordinator.LoadAsync("profile").GetAwaiter().GetResult());

                Assert.That(exception!.Code, Is.EqualTo("save.profile.empty"));
            }
        }

        [Test]
        public void SaveCoordinatorSerializesWritesAndAppliesMinimumInterval()
        {
            var store = new RecordingSaveStore<string>();
            var now = DateTimeOffset.UnixEpoch;
            var delays = new List<TimeSpan>();
            using (var coordinator = new SaveCoordinator<string>(
                store,
                new NonEmptySaveValidator(),
                TimeSpan.FromSeconds(5),
                () => now,
                (duration, cancellationToken) =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    delays.Add(duration);
                    now += duration;
                    return Task.CompletedTask;
                }))
            {
                coordinator.SaveAsync("profile", "before").GetAwaiter().GetResult();
                coordinator.SaveAsync("profile", "after").GetAwaiter().GetResult();
            }

            Assert.That(store.Writes, Is.EqualTo(new[] { "before", "after" }));
            Assert.That(delays, Is.EqualTo(new[] { TimeSpan.FromSeconds(5) }));
        }

        [Test]
        public void SaveConflictResolverSelectsNewerDataAndEscalatesAmbiguousTies()
        {
            var resolver = new NewestSaveConflictResolver<string>();
            var local = new SaveConflictCandidate<string>("local", DateTimeOffset.UnixEpoch, "local-data");
            var remote = new SaveConflictCandidate<string>("cloud", DateTimeOffset.UnixEpoch.AddMinutes(1), "cloud-data");

            var newer = resolver.Resolve(local, remote);
            var ambiguous = resolver.Resolve(
                local,
                new SaveConflictCandidate<string>("cloud", local.CreatedUtc, "different-data"));

            Assert.That(newer.Disposition, Is.EqualTo(SaveConflictDisposition.UseRemote));
            Assert.That(newer.Value, Is.EqualTo("cloud-data"));
            Assert.That(ambiguous.Disposition, Is.EqualTo(SaveConflictDisposition.RequiresUserDecision));
            Assert.That(ambiguous.HasValue, Is.False);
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

        private sealed class NonEmptySaveValidator : ISaveValidator<string>
        {
            public SaveValidation Validate(string value) => string.IsNullOrWhiteSpace(value)
                ? SaveValidation.Invalid("save.profile.empty", "A saved profile must contain data.")
                : SaveValidation.Valid();
        }

        private sealed class RecordingSaveStore<T> : ISaveStore<T>
        {
            public List<T> Writes { get; } = new List<T>();
            public T? LoadedValue { get; set; }

            public Task SaveAsync(string slot, T value, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Writes.Add(value);
                LoadedValue = value;
                return Task.CompletedTask;
            }

            public Task<T?> LoadAsync(string slot, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(LoadedValue);
            }

            public Task SaveEnvelopeAsync(
                string slot,
                SaveEnvelope envelope,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public Task<SaveEnvelope?> LoadEnvelopeAsync(
                string slot,
                CancellationToken cancellationToken = default) =>
                throw new NotSupportedException();

            public bool Exists(string slot) => LoadedValue != null;
        }
    }
}
