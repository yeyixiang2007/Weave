#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Weave.Accessibility;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Product.Composition;
using Weave.Presentation;
using Weave.ReferenceCombat;
using Weave.ReferenceCombat.Presentation;
using Weave.Simulation;
using Weave.Unity.Adapter;
using Weave.Unity.Input;
using Weave.Unity.Presentation;

namespace Weave.Product.Tests
{
    public sealed class RuntimeChainTests
    {
        [Test]
        public void InputCommandBecomesCommittedEventAndPresentationCue()
        {
            var application = CreateApplication();
            using var dispatcher = new MainThreadDispatcher();
            var inputSystem = new ReferenceCombatInputFrameSystem(application, dispatcher);
            var commandMap = new InputCommandMap();
            commandMap.Register(new InputBinding<StrikeCommand>(
                new InputContextId("gameplay"),
                new InputActionId("strike"),
                InputActionPhase.Performed,
                null,
                _ => ReferenceCombatEvidence.FixedCommand()));
            var input = new InputCommandAdapter(
                commandMap,
                inputSystem,
                new InputContextId("gameplay"),
                true);
            var committedEvents = new ReferenceCombatEventCommitSystem(application.Host.State);
            var cues = new RecordingCueSink();
            var presentation = new PresentationFrameSystem<CombatEvent, CombatPresentationCue>(
                committedEvents,
                new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                    new ReferenceCombatPresentationMapper(),
                    cues),
                dispatcher);
            var loop = new WeavePlayerLoop(new IWeaveFrameSystem[]
            {
                inputSystem,
                new SimulationFrameSystem(
                    new SimulationHostFrameAdvancer<ReferenceCombatState, ReferenceCombatCommand>(application.Host),
                    new RecordingTickDebtObserver()),
                committedEvents,
                presentation
            }, dispatcher);

            var inputOutcome = input.Handle(new InputActionEvent(
                new InputActionId("strike"),
                InputDeviceKind.KeyboardAndMouse,
                InputActionPhase.Performed,
                InputValue.Button(true)));
            loop.Run(TimeSpan.FromMilliseconds(100));

            Assert.That(inputOutcome, Is.EqualTo(InputDispatchOutcome.CommandSubmitted));
            Assert.That(application.ReplaySink.Commands, Has.Count.EqualTo(1));
            Assert.That(application.Host.State.Events, Has.Count.GreaterThan(0));
            Assert.That(cues.Cues, Has.Count.GreaterThan(0));
            Assert.That(cues.Cues[0].SourceEventSequence, Is.EqualTo(application.Host.State.Events[0].Sequence));
            Assert.That(cues.Cues[0].Kind, Is.EqualTo(CombatCueKind.StrikeImpact));
        }

        [Test]
        public void StrikeImpactBackendFailuresRemainInPresentationDiagnostics()
        {
            using var accessibility = CreateAccessibility();
            var audio = new FailingAudioService();
            var vfx = new FailingVfxService();
            using var sink = new ReferenceCombatStrikeImpactCueSink(
                audio,
                vfx,
                accessibility,
                new ReferenceCombatPresentationPolicy());
            var presenter = new CommittedEventPresenter<CombatEvent, CombatPresentationCue>(
                new ReferenceCombatPresentationMapper(),
                sink);
            var combatEvent = new CombatEvent(
                sequence: 0,
                tick: 0,
                CombatEventKind.StrikeResolved,
                new EntityId(20),
                ReferenceCombatEvidence.CombatId,
                amount: 1);

            var report = presenter.Present(new[] { new CommittedEvent<CombatEvent>(0, combatEvent) });

            Assert.That(SpinWait.SpinUntil(
                () => sink.GetDiagnostics().PendingOperations == 0,
                TimeSpan.FromSeconds(2)), Is.True);
            Assert.That(report.Failures, Is.Empty);
            Assert.That(sink.GetDiagnostics().FailedOperations, Is.EqualTo(2));
        }

        [Test]
        public void DisposingStrikeImpactSinkCancelsPendingBackendWork()
        {
            using var accessibility = CreateAccessibility();
            var audio = new CancellableAudioService();
            var vfx = new CancellableVfxService();
            var sink = new ReferenceCombatStrikeImpactCueSink(
                audio,
                vfx,
                accessibility,
                new ReferenceCombatPresentationPolicy());
            sink.Present(new CombatPresentationCue(
                sourceEventSequence: 0,
                simulationTick: 0,
                CombatCueKind.StrikeImpact,
                new EntityId(20),
                ReferenceCombatEvidence.CombatId,
                magnitude: 1));

            sink.Dispose();

            Assert.That(SpinWait.SpinUntil(
                () => sink.GetDiagnostics().PendingOperations == 0,
                TimeSpan.FromSeconds(2)), Is.True);
            Assert.That(sink.GetDiagnostics().CancelledOperations, Is.EqualTo(2));
            Assert.That(sink.GetDiagnostics().FailedOperations, Is.Zero);
        }

        private static ReferenceCombatApplication CreateApplication()
        {
            var ruleSet = new ReferenceCombatRuleSet(
                ReferenceCombatEvidence.CreateContentRegistry(),
                ReferenceCombatEvidence.CombatId,
                16,
                8);
            return ReferenceCombatApplication.Create(ruleSet, new SimulationSession(
                ReferenceCombatEvidence.Version,
                ReferenceCombatEvidence.Seed,
                TimeSpan.FromMilliseconds(100)));
        }

        private static AccessibilityPolicyCoordinator CreateAccessibility()
        {
            var coordinator = new AccessibilityPolicyCoordinator(
                new EmptyAccessibilityStore(),
                new FixedAccessibilityDefaults());
            coordinator.RestoreAsync().GetAwaiter().GetResult();
            return coordinator;
        }

        private sealed class RecordingCueSink : IPresentationCueSink<CombatPresentationCue>
        {
            public List<CombatPresentationCue> Cues { get; } = new List<CombatPresentationCue>();

            public void Present(CombatPresentationCue cue) => Cues.Add(cue);
        }

        private sealed class RecordingTickDebtObserver : ITickDebtObserver
        {
            public void Observe(TickDebtObservation observation)
            {
            }
        }

        private sealed class FailingAudioService : IAudioService
        {
            public Task<Result<AudioCueHandle>> PlayAsync(AudioCue cue, CancellationToken cancellationToken) =>
                Task.FromResult(Result<AudioCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("audio", "Injected audio failure.")));

            public AudioDiagnostics GetDiagnostics() => default;

            public void Dispose() { }
        }

        private sealed class FailingVfxService : IVfxService
        {
            public Task<Result<VfxCueHandle>> PlayAsync(VfxCue cue, CancellationToken cancellationToken) =>
                Task.FromResult(Result<VfxCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("vfx", "Injected VFX failure.")));

            public VfxDiagnostics GetDiagnostics() => default;

            public void Dispose() { }
        }

        private sealed class CancellableAudioService : IAudioService
        {
            public async Task<Result<AudioCueHandle>> PlayAsync(AudioCue cue, CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return Result<AudioCueHandle>.Success(new AudioCueHandle(() => { }));
            }

            public AudioDiagnostics GetDiagnostics() => default;

            public void Dispose() { }
        }

        private sealed class CancellableVfxService : IVfxService
        {
            public async Task<Result<VfxCueHandle>> PlayAsync(VfxCue cue, CancellationToken cancellationToken)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return Result<VfxCueHandle>.Success(new VfxCueHandle(() => { }));
            }

            public VfxDiagnostics GetDiagnostics() => default;

            public void Dispose() { }
        }

        private sealed class EmptyAccessibilityStore : IAccessibilityPreferenceStore
        {
            public Task<UserAccessibilitySelection> LoadAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new UserAccessibilitySelection());

            public Task SaveAsync(
                UserAccessibilitySelection selection,
                CancellationToken cancellationToken = default) => Task.CompletedTask;
        }

        private sealed class FixedAccessibilityDefaults : IRemoteAccessibilityDefaults
        {
            public event Action? Changed
            {
                add { }
                remove { }
            }

            public AccessibilityDefaults Read() => new AccessibilityDefaults(
                reduceMotion: false,
                subtitlesEnabled: true,
                subtitleSpeakerLabels: true,
                ColorVisionMode.Standard,
                VibrationPreference.Reduced);
        }
    }
}
