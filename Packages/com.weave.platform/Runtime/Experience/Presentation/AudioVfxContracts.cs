#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Presentation
{
    public readonly struct AudioCue
    {
        public AudioCue(long sourceEventSequence, ContentId contentId, int magnitude, bool isMuted = false)
        {
            SourceEventSequence = sourceEventSequence;
            ContentId = contentId;
            Magnitude = magnitude;
            IsMuted = isMuted;
        }

        public long SourceEventSequence { get; }
        public ContentId ContentId { get; }
        public int Magnitude { get; }
        public bool IsMuted { get; }
    }

    public readonly struct VfxCue
    {
        public VfxCue(
            long sourceEventSequence,
            ContentId contentId,
            EntityId target,
            int magnitude,
            bool reducedMotion,
            bool isEnabled = true)
        {
            SourceEventSequence = sourceEventSequence;
            ContentId = contentId;
            Target = target;
            Magnitude = magnitude;
            ReducedMotion = reducedMotion;
            IsEnabled = isEnabled;
        }

        public long SourceEventSequence { get; }
        public ContentId ContentId { get; }
        public EntityId Target { get; }
        public int Magnitude { get; }
        public bool ReducedMotion { get; }
        public bool IsEnabled { get; }
    }

    public interface IAudioService : IDisposable
    {
        Task<Result<AudioCueHandle>> PlayAsync(AudioCue cue, CancellationToken cancellationToken);
        AudioDiagnostics GetDiagnostics();
    }

    public interface IVfxService : IDisposable
    {
        Task<Result<VfxCueHandle>> PlayAsync(VfxCue cue, CancellationToken cancellationToken);
        VfxDiagnostics GetDiagnostics();
    }

    public interface IAudioBackend : IDisposable
    {
        Task<Result<AudioCueHandle>> PlayAsync(AudioCue cue, CancellationToken cancellationToken);
        AudioDiagnostics GetDiagnostics();
    }

    public interface IVfxBackend : IDisposable
    {
        Task<Result<VfxCueHandle>> PlayAsync(VfxCue cue, CancellationToken cancellationToken);
        VfxDiagnostics GetDiagnostics();
    }

    public abstract class CueHandle : IDisposable
    {
        private Action? _release;

        protected CueHandle(Action release)
        {
            _release = release ?? throw new ArgumentNullException(nameof(release));
        }

        public bool IsReleased => _release == null;

        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }

    public sealed class AudioCueHandle : CueHandle
    {
        public AudioCueHandle(Action release) : base(release) { }
    }

    public sealed class VfxCueHandle : CueHandle
    {
        public VfxCueHandle(Action release) : base(release) { }
    }

    public readonly struct AudioDiagnostics
    {
        public AudioDiagnostics(
            int activeVoices,
            int pendingLoads,
            int pooledVoices,
            int playedCues,
            int rejectedCues,
            int mutedCues,
            int cancelledCues,
            int backendFailures)
        {
            ActiveVoices = activeVoices;
            PendingLoads = pendingLoads;
            PooledVoices = pooledVoices;
            PlayedCues = playedCues;
            RejectedCues = rejectedCues;
            MutedCues = mutedCues;
            CancelledCues = cancelledCues;
            BackendFailures = backendFailures;
        }

        public int ActiveVoices { get; }
        public int PendingLoads { get; }
        public int PooledVoices { get; }
        public int PlayedCues { get; }
        public int RejectedCues { get; }
        public int MutedCues { get; }
        public int CancelledCues { get; }
        public int BackendFailures { get; }
    }

    public readonly struct VfxDiagnostics
    {
        public VfxDiagnostics(
            int activeInstances,
            int pendingLoads,
            int pooledInstances,
            int spawnedInstances,
            int skippedCues,
            int cancelledCues,
            int backendFailures)
        {
            ActiveInstances = activeInstances;
            PendingLoads = pendingLoads;
            PooledInstances = pooledInstances;
            SpawnedInstances = spawnedInstances;
            SkippedCues = skippedCues;
            CancelledCues = cancelledCues;
            BackendFailures = backendFailures;
        }

        public int ActiveInstances { get; }
        public int PendingLoads { get; }
        public int PooledInstances { get; }
        public int SpawnedInstances { get; }
        public int SkippedCues { get; }
        public int CancelledCues { get; }
        public int BackendFailures { get; }
    }

    public static class PresentationCueErrors
    {
        public static Error AudioCapacity() => new Error(
            "presentation.audio.capacity",
            ErrorCategory.Unavailable,
            "Audio voice capacity is exhausted.",
            true);

        public static Error VfxCapacity() => new Error(
            "presentation.vfx.capacity",
            ErrorCategory.Unavailable,
            "VFX instance capacity is exhausted.",
            true);

        public static Error Cancelled(string kind) => new Error(
            $"presentation.{kind}.cancelled",
            ErrorCategory.Unavailable,
            $"The {kind} cue was cancelled.",
            true);

        public static Error Disposed(string kind) => new Error(
            $"presentation.{kind}.disposed",
            ErrorCategory.Unavailable,
            $"The {kind} backend has shut down.",
            false);

        public static Error AnchorUnavailable(EntityId target) => new Error(
            "presentation.vfx.anchor_unavailable",
            ErrorCategory.NotFound,
            $"No presentation anchor is available for target '{target}'.",
            true);

        public static Error BackendFailure(string kind, string reason) => new Error(
            $"presentation.{kind}.backend_failed",
            ErrorCategory.Unavailable,
            reason,
            true);
    }

    public sealed class PresentationCueScope : IDisposable
    {
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly object _gate = new object();
        private List<IDisposable>? _owned = new List<IDisposable>();

        public CancellationToken CancellationToken => _lifetime.Token;

        public T Own<T>(T handle) where T : IDisposable
        {
            if (handle == null) throw new ArgumentNullException(nameof(handle));
            lock (_gate)
            {
                if (_owned != null)
                {
                    _owned.Add(handle);
                    return handle;
                }
            }

            handle.Dispose();
            throw new ObjectDisposedException(nameof(PresentationCueScope));
        }

        public void Dispose()
        {
            List<IDisposable>? owned;
            lock (_gate)
            {
                owned = _owned;
                _owned = null;
            }

            if (owned == null) return;
            List<Exception>? failures = null;
            try
            {
                _lifetime.Cancel(throwOnFirstException: false);
            }
            catch (AggregateException exception)
            {
                failures = new List<Exception>(exception.InnerExceptions);
            }

            for (var index = owned.Count - 1; index >= 0; index--)
            {
                try
                {
                    owned[index].Dispose();
                }
                catch (Exception exception)
                {
                    failures ??= new List<Exception>();
                    failures.Add(exception);
                }
            }

            _lifetime.Dispose();
            if (failures != null)
            {
                throw new AggregateException("Presentation cue cleanup failed.", failures);
            }
        }
    }
}
