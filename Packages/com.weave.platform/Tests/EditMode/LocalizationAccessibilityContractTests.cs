#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Accessibility;
using Weave.Localization;

namespace Weave.Tests
{
    public sealed class LocalizationAccessibilityContractTests
    {
        private static readonly LocaleId English = new LocaleId("en");
        private static readonly LocaleId Arabic = new LocaleId("ar");
        private static readonly LocalizationKey Narrative = new LocalizationKey("combat.narrative");

        [Test]
        public void MissingTranslationUsesDeclaredFallbackAndReportsDiagnostic()
        {
            var diagnostics = new RecordingLocalizationDiagnostics();
            var profile = new LocaleTextProfile(
                English,
                WritingDirection.LeftToRight,
                new[] { new FontResourceId("fonts.latin") });
            var adapter = new DictionaryLocalizationAdapter(
                English,
                new[] { profile },
                Array.Empty<LocalizationEntry>(),
                diagnostics);

            var resolved = adapter.Resolve(
                English,
                new LocalizationRequest(Narrative, fallbackText: "Readable fallback"));

            Assert.That(resolved.Value, Is.EqualTo("Readable fallback"));
            Assert.That(resolved.UsedFallback, Is.True);
            Assert.That(diagnostics.Items, Has.Count.EqualTo(1));
            Assert.That(diagnostics.Items[0].Kind, Is.EqualTo(LocalizationDiagnosticKind.TranslationMissing));
            Assert.That(diagnostics.Items[0].Key, Is.EqualTo(Narrative));
        }

        [Test]
        public void ReplacingLocalizationAdapterPublishesNewLongRtlTextProfile()
        {
            var original = CreateAdapter(English, "A calm harbor");
            var arabicNarrative = string.Concat(new string('م', 180), " {place}");
            var replacement = CreateAdapter(Arabic, arabicNarrative);
            var session = new LocalizationSession(original, English);
            var changes = 0;
            session.Changed += () => changes++;

            session.ReplaceAdapter(replacement);
            var resolved = session.Resolve(new LocalizationRequest(
                Narrative,
                new[] { new LocalizationArgument("place", "الميناء") }));

            Assert.That(changes, Is.EqualTo(1));
            Assert.That(session.Locale, Is.EqualTo(Arabic));
            Assert.That(resolved.Value.Length, Is.GreaterThan(180));
            Assert.That(resolved.Profile.WritingDirection, Is.EqualTo(WritingDirection.RightToLeft));
            Assert.That(resolved.Profile.RequiresContextualShaping, Is.True);
            Assert.That(resolved.Profile.Wrapping, Is.EqualTo(TextWrappingPreference.Word));
        }

        [Test]
        public void UserReducedMotionChoiceSurvivesRemoteDefaultChanges()
        {
            var store = new MemoryPreferenceStore(new UserAccessibilitySelection(reduceMotion: true));
            var remote = new MutableRemoteDefaults(new AccessibilityDefaults(
                reduceMotion: false,
                subtitlesEnabled: false,
                subtitleSpeakerLabels: false,
                colorVisionMode: ColorVisionMode.Standard,
                vibration: VibrationPreference.Full));
            using var coordinator = new AccessibilityPolicyCoordinator(store, remote);

            coordinator.RestoreAsync().GetAwaiter().GetResult();
            remote.Replace(new AccessibilityDefaults(
                reduceMotion: false,
                subtitlesEnabled: true,
                subtitleSpeakerLabels: true,
                colorVisionMode: ColorVisionMode.Deuteranopia,
                vibration: VibrationPreference.Reduced));

            Assert.That(coordinator.Current.ReduceMotion, Is.True);
            Assert.That(coordinator.Current.SubtitlesEnabled, Is.True);
            Assert.That(coordinator.Current.SubtitleSpeakerLabels, Is.True);
            Assert.That(coordinator.Current.ColorVisionMode, Is.EqualTo(ColorVisionMode.Deuteranopia));
        }

        [Test]
        public void CancelledAccessibilityRestoreDoesNotPublishPolicy()
        {
            var store = new MemoryPreferenceStore(new UserAccessibilitySelection());
            var remote = new MutableRemoteDefaults(DefaultAccessibility());
            using var coordinator = new AccessibilityPolicyCoordinator(store, remote);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Assert.That(
                () => coordinator.RestoreAsync(cancellation.Token).GetAwaiter().GetResult(),
                Throws.InstanceOf<OperationCanceledException>());
            Assert.That(() => _ = coordinator.Current, Throws.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void DisposedAccessibilityCoordinatorStopsRemotePolicyCallbacks()
        {
            var remote = new MutableRemoteDefaults(DefaultAccessibility());
            var coordinator = new AccessibilityPolicyCoordinator(
                new MemoryPreferenceStore(new UserAccessibilitySelection()),
                remote);
            var changes = 0;
            coordinator.Changed += _ => changes++;
            coordinator.RestoreAsync().GetAwaiter().GetResult();

            coordinator.Dispose();
            remote.Replace(DefaultAccessibility());

            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void DisposingDuringDelayedRestoreCancelsWithoutPublishing()
        {
            var store = new DeferredPreferenceStore(deferLoad: true, deferSave: false);
            var coordinator = new AccessibilityPolicyCoordinator(store, new MutableRemoteDefaults(DefaultAccessibility()));
            var changes = 0;
            coordinator.Changed += _ => changes++;

            var restore = coordinator.RestoreAsync();
            Assert.That(store.LoadStarted.Task.Wait(TimeSpan.FromSeconds(2)), Is.True);
            coordinator.Dispose();

            AssertCancelled(restore);
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void DisposingDuringDelayedSaveCancelsWithoutPublishing()
        {
            var store = new DeferredPreferenceStore(deferLoad: false, deferSave: true);
            var coordinator = new AccessibilityPolicyCoordinator(store, new MutableRemoteDefaults(DefaultAccessibility()));
            coordinator.RestoreAsync().GetAwaiter().GetResult();
            var changes = 0;
            coordinator.Changed += _ => changes++;

            var saving = coordinator.SetUserSelectionAsync(new UserAccessibilitySelection(reduceMotion: true));
            Assert.That(store.SaveStarted.Task.Wait(TimeSpan.FromSeconds(2)), Is.True);
            coordinator.Dispose();

            AssertCancelled(saving);
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void SynchronizationContextDispatcherPostsChangedToOwnerContext()
        {
            var ownerContext = new QueuedSynchronizationContext();
            var dispatcher = new SynchronizationContextAccessibilityEventDispatcher(ownerContext);
            using var coordinator = new AccessibilityPolicyCoordinator(
                new MemoryPreferenceStore(new UserAccessibilitySelection()),
                new MutableRemoteDefaults(DefaultAccessibility()),
                dispatcher);
            SynchronizationContext? notificationContext = null;
            coordinator.Changed += _ => notificationContext = SynchronizationContext.Current;

            coordinator.RestoreAsync().GetAwaiter().GetResult();
            Assert.That(notificationContext, Is.Null);
            ownerContext.Drain();

            Assert.That(notificationContext, Is.SameAs(ownerContext));
        }

        [Test]
        public void DurableSelectionSurvivesCoordinatorRecreation()
        {
            var durable = new MemoryDurableStore();
            var preferenceStore = new DurableAccessibilityPreferenceStore(durable);
            var remote = new MutableRemoteDefaults(DefaultAccessibility());
            using (var coordinator = new AccessibilityPolicyCoordinator(preferenceStore, remote))
            {
                coordinator.RestoreAsync().GetAwaiter().GetResult();
                coordinator.SetUserSelectionAsync(new UserAccessibilitySelection(
                    reduceMotion: true,
                    subtitlesEnabled: true,
                    vibration: VibrationPreference.Disabled)).GetAwaiter().GetResult();
            }

            using var restored = new AccessibilityPolicyCoordinator(preferenceStore, remote);
            restored.RestoreAsync().GetAwaiter().GetResult();

            Assert.That(restored.Current.ReduceMotion, Is.True);
            Assert.That(restored.Current.SubtitlesEnabled, Is.True);
            Assert.That(restored.Current.Vibration, Is.EqualTo(VibrationPreference.Disabled));
        }

        private static DictionaryLocalizationAdapter CreateAdapter(LocaleId locale, string narrative)
        {
            var rtl = locale.Equals(Arabic);
            var profile = new LocaleTextProfile(
                locale,
                rtl ? WritingDirection.RightToLeft : WritingDirection.LeftToRight,
                new[] { new FontResourceId(rtl ? "fonts.arabic" : "fonts.latin") },
                wrapping: TextWrappingPreference.Word,
                expectedExpansion: rtl ? 1.6f : 1f,
                requiresContextualShaping: rtl);
            return new DictionaryLocalizationAdapter(
                locale,
                new[] { profile },
                new[] { new LocalizationEntry(locale, Narrative, narrative) });
        }

        private static AccessibilityDefaults DefaultAccessibility() => new AccessibilityDefaults(
            reduceMotion: false,
            subtitlesEnabled: false,
            subtitleSpeakerLabels: false,
            colorVisionMode: ColorVisionMode.Standard,
            vibration: VibrationPreference.Full);

        private static void AssertCancelled(Task operation)
        {
            Assert.That(
                () => operation.GetAwaiter().GetResult(),
                Throws.InstanceOf<OperationCanceledException>());
        }

        private sealed class MemoryPreferenceStore : IAccessibilityPreferenceStore
        {
            private UserAccessibilitySelection _selection;

            public MemoryPreferenceStore(UserAccessibilitySelection selection) => _selection = selection;

            public Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(_selection);
            }

            public Task SaveAsync(UserAccessibilitySelection selection, CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _selection = selection;
                return Task.CompletedTask;
            }
        }

        private sealed class RecordingLocalizationDiagnostics : ILocalizationDiagnostics
        {
            public List<LocalizationDiagnostic> Items { get; } = new List<LocalizationDiagnostic>();

            public void Report(LocalizationDiagnostic diagnostic)
            {
                Items.Add(diagnostic);
            }
        }

        private sealed class MutableRemoteDefaults : IRemoteAccessibilityDefaults
        {
            private AccessibilityDefaults _current;

            public MutableRemoteDefaults(AccessibilityDefaults current) => _current = current;
            public event Action? Changed;
            public AccessibilityDefaults Read() => _current;

            public void Replace(AccessibilityDefaults current)
            {
                _current = current;
                Changed?.Invoke();
            }
        }

        private sealed class DeferredPreferenceStore : IAccessibilityPreferenceStore
        {
            private readonly bool _deferLoad;
            private readonly bool _deferSave;

            public DeferredPreferenceStore(bool deferLoad, bool deferSave)
            {
                _deferLoad = deferLoad;
                _deferSave = deferSave;
            }

            public TaskCompletionSource<bool> LoadStarted { get; } =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<bool> SaveStarted { get; } =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            public Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default)
            {
                LoadStarted.TrySetResult(true);
                if (!_deferLoad)
                {
                    return Task.FromResult(new UserAccessibilitySelection());
                }

                var completion = new TaskCompletionSource<UserAccessibilitySelection>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
                return completion.Task;
            }

            public Task SaveAsync(UserAccessibilitySelection selection, CancellationToken cancellationToken = default)
            {
                SaveStarted.TrySetResult(true);
                if (!_deferSave)
                {
                    return Task.CompletedTask;
                }

                var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
                return completion.Task;
            }
        }

        private sealed class QueuedSynchronizationContext : SynchronizationContext
        {
            private readonly Queue<Action> _notifications = new Queue<Action>();

            public override void Post(SendOrPostCallback callback, object? state)
            {
                lock (_notifications)
                {
                    _notifications.Enqueue(() => callback(state));
                }
            }

            public void Drain()
            {
                var previous = Current;
                SetSynchronizationContext(this);
                try
                {
                    while (true)
                    {
                        Action notification;
                        lock (_notifications)
                        {
                            if (_notifications.Count == 0) return;
                            notification = _notifications.Dequeue();
                        }
                        notification();
                    }
                }
                finally
                {
                    SetSynchronizationContext(previous);
                }
            }
        }

        private sealed class MemoryDurableStore : IDurablePreferenceStore
        {
            private IReadOnlyDictionary<string, string> _values =
                new Dictionary<string, string>(StringComparer.Ordinal);

            public IReadOnlyDictionary<string, string> ReadNamespace(string preferenceNamespace) => _values;

            public void ReplaceNamespace(string preferenceNamespace, IReadOnlyDictionary<string, string> values)
            {
                _values = new Dictionary<string, string>(values, StringComparer.Ordinal);
            }
        }
    }
}
