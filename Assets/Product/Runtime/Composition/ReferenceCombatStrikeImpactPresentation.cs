#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Weave.Accessibility;
using Weave.Contracts;
using Weave.Presentation;
using Weave.ReferenceCombat.Presentation;

namespace Weave.Product.Composition
{
    public static class ReferenceCombatStrikeImpactContent
    {
        public static readonly ContentId Audio = new ContentId("presentation.strike-impact.audio");
        public static readonly ContentId Vfx = new ContentId("presentation.strike-impact.vfx");
    }

    public sealed class ReferenceCombatPresentationPolicy
    {
        public bool AudioMuted { get; private set; }

        public bool VfxEnabled { get; private set; } = true;

        public void SetAudioMuted(bool isMuted) => AudioMuted = isMuted;

        public void SetVfxEnabled(bool isEnabled) => VfxEnabled = isEnabled;
    }

    public readonly struct StrikeImpactPresentationDiagnostics
    {
        public StrikeImpactPresentationDiagnostics(
            int pendingOperations,
            int cancelledOperations,
            int failedOperations)
        {
            PendingOperations = pendingOperations;
            CancelledOperations = cancelledOperations;
            FailedOperations = failedOperations;
        }

        public int PendingOperations { get; }

        public int CancelledOperations { get; }

        public int FailedOperations { get; }
    }

    public sealed class ReferenceCombatStrikeImpactCueSink : IPresentationCueSink<CombatPresentationCue>, IDisposable
    {
        private readonly IAudioService _audio;
        private readonly IVfxService _vfx;
        private readonly AccessibilityPolicyCoordinator _accessibility;
        private readonly ReferenceCombatPresentationPolicy _policy;
        private readonly PresentationCueScope _scope = new PresentationCueScope();
        private int _pendingOperations;
        private int _cancelledOperations;
        private int _failedOperations;
        private bool _disposed;

        public ReferenceCombatStrikeImpactCueSink(
            IAudioService audio,
            IVfxService vfx,
            AccessibilityPolicyCoordinator accessibility,
            ReferenceCombatPresentationPolicy policy)
        {
            _audio = audio ?? throw new ArgumentNullException(nameof(audio));
            _vfx = vfx ?? throw new ArgumentNullException(nameof(vfx));
            _accessibility = accessibility ?? throw new ArgumentNullException(nameof(accessibility));
            _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        }

        public void Present(CombatPresentationCue cue)
        {
            if (_disposed || cue.Kind != CombatCueKind.StrikeImpact) return;
            Observe(PlayAudioAsync(cue));
            Observe(PlayVfxAsync(cue));
        }

        public StrikeImpactPresentationDiagnostics GetDiagnostics() =>
            new StrikeImpactPresentationDiagnostics(
                Volatile.Read(ref _pendingOperations),
                Volatile.Read(ref _cancelledOperations),
                Volatile.Read(ref _failedOperations));

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _scope.Dispose();
        }

        private async Task PlayAudioAsync(CombatPresentationCue cue)
        {
            var result = await _audio.PlayAsync(
                new AudioCue(
                    cue.SourceEventSequence,
                    ReferenceCombatStrikeImpactContent.Audio,
                    cue.Magnitude,
                    _policy.AudioMuted),
                _scope.CancellationToken);
            Own(result);
        }

        private async Task PlayVfxAsync(CombatPresentationCue cue)
        {
            var result = await _vfx.PlayAsync(
                new VfxCue(
                    cue.SourceEventSequence,
                    ReferenceCombatStrikeImpactContent.Vfx,
                    cue.Target,
                    cue.Magnitude,
                    _accessibility.Current.ReduceMotion,
                    _policy.VfxEnabled),
                _scope.CancellationToken);
            Own(result);
        }

        private void Observe(Task operation)
        {
            Interlocked.Increment(ref _pendingOperations);
            _ = ObserveAsync(operation);
        }

        private async Task ObserveAsync(Task operation)
        {
            try
            {
                await operation;
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref _cancelledOperations);
            }
            catch (ObjectDisposedException)
            {
                Interlocked.Increment(ref _cancelledOperations);
            }
            catch
            {
                Interlocked.Increment(ref _failedOperations);
            }
            finally
            {
                Interlocked.Decrement(ref _pendingOperations);
            }
        }

        private void Own(Weave.Kernel.Result<AudioCueHandle> result)
        {
            if (!result.IsSuccess)
            {
                RecordFailure(result.Error.Code);
                return;
            }

            _scope.Own(result.Value);
        }

        private void Own(Weave.Kernel.Result<VfxCueHandle> result)
        {
            if (!result.IsSuccess)
            {
                RecordFailure(result.Error.Code);
                return;
            }

            _scope.Own(result.Value);
        }

        private void RecordFailure(string errorCode)
        {
            if (errorCode.EndsWith(".cancelled", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _cancelledOperations);
            }
            else
            {
                Interlocked.Increment(ref _failedOperations);
            }
        }
    }

    public sealed class ReferenceCombatCueSink : IPresentationCueSink<CombatPresentationCue>, IDisposable
    {
        private readonly ReferenceCombatCueView _view;
        private readonly ReferenceCombatStrikeImpactCueSink _strikeImpact;

        public ReferenceCombatCueSink(ReferenceCombatCueView view, ReferenceCombatStrikeImpactCueSink strikeImpact)
        {
            _view = view ?? throw new ArgumentNullException(nameof(view));
            _strikeImpact = strikeImpact ?? throw new ArgumentNullException(nameof(strikeImpact));
        }

        public void Present(CombatPresentationCue cue)
        {
            _view.Present(cue);
            _strikeImpact.Present(cue);
        }

        public void Dispose() => _strikeImpact.Dispose();
    }
}
