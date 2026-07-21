#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.Presentation
{
    public readonly struct AudioBusId : IEquatable<AudioBusId>
    {
        public AudioBusId(string value) { Value = string.IsNullOrWhiteSpace(value) ? throw new ArgumentException("An audio bus identifier is required.", nameof(value)) : value; }
        public string Value { get; }
        public bool Equals(AudioBusId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object? obj) => obj is AudioBusId other && Equals(other);
        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);
    }

    public sealed class AudioCuePolicy
    {
        public AudioCuePolicy(ContentId cueId, AudioBusId bus, TimeSpan cooldown, int maximumConcurrent)
        {
            if (cooldown < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(cooldown));
            if (maximumConcurrent <= 0) throw new ArgumentOutOfRangeException(nameof(maximumConcurrent));
            CueId = cueId; Bus = bus; Cooldown = cooldown; MaximumConcurrent = maximumConcurrent;
        }
        public ContentId CueId { get; }
        public AudioBusId Bus { get; }
        public TimeSpan Cooldown { get; }
        public int MaximumConcurrent { get; }
    }

    public readonly struct AudioBusSettings
    {
        public AudioBusSettings(AudioBusId bus, int volumeBasisPoints, bool muted)
        {
            if (volumeBasisPoints < 0 || volumeBasisPoints > 10000) throw new ArgumentOutOfRangeException(nameof(volumeBasisPoints));
            Bus = bus; VolumeBasisPoints = volumeBasisPoints; Muted = muted;
        }
        public AudioBusId Bus { get; }
        public int VolumeBasisPoints { get; }
        public bool Muted { get; }
    }

    public interface IAudioBusSettingsStore
    {
        AudioBusSettings Get(AudioBusId bus);
        void Set(AudioBusSettings settings);
    }

    public sealed class MemoryAudioBusSettingsStore : IAudioBusSettingsStore
    {
        private readonly Dictionary<AudioBusId, AudioBusSettings> _settings = new Dictionary<AudioBusId, AudioBusSettings>();
        public AudioBusSettings Get(AudioBusId bus) => _settings.TryGetValue(bus, out var value) ? value : new AudioBusSettings(bus, 10000, false);
        public void Set(AudioBusSettings settings) => _settings[settings.Bus] = settings;
    }

    public sealed class AudioCuePolicyService : IAudioService
    {
        private readonly IAudioService _backend;
        private readonly IReadOnlyDictionary<ContentId, AudioCuePolicy> _policies;
        private readonly Dictionary<ContentId, int> _active = new Dictionary<ContentId, int>();
        private readonly Dictionary<ContentId, DateTimeOffset> _lastPlayed = new Dictionary<ContentId, DateTimeOffset>();
        private readonly Func<DateTimeOffset> _utcNow;
        private readonly IAudioBusSettingsStore _settings;
        private bool _disposed;
        public AudioCuePolicyService(IAudioService backend, IEnumerable<AudioCuePolicy> policies, IAudioBusSettingsStore? settings = null, Func<DateTimeOffset>? utcNow = null)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
            var map = new Dictionary<ContentId, AudioCuePolicy>(); foreach (var policy in policies ?? throw new ArgumentNullException(nameof(policies))) { if (!map.TryAdd(policy.CueId, policy)) throw new ArgumentException("Audio cue policies must be unique.", nameof(policies)); }
            _policies = map; _settings = settings ?? new MemoryAudioBusSettingsStore(); _utcNow = utcNow ?? (() => DateTimeOffset.UtcNow);
        }
        public async Task<Result<AudioCueHandle>> PlayAsync(AudioCue cue, CancellationToken cancellationToken)
        {
            if (_disposed) return Result<AudioCueHandle>.Failure(PresentationCueErrors.Disposed("audio"));
            if (_policies.TryGetValue(cue.ContentId, out var policy))
            {
                if (_settings.Get(policy.Bus).Muted) cue = new AudioCue(cue.SourceEventSequence, cue.ContentId, cue.Magnitude, true);
                var now = _utcNow();
                if ((_lastPlayed.TryGetValue(cue.ContentId, out var last) && now - last < policy.Cooldown) || (_active.TryGetValue(cue.ContentId, out var active) && active >= policy.MaximumConcurrent)) return Result<AudioCueHandle>.Failure(PresentationCueErrors.AudioCapacity());
                _lastPlayed[cue.ContentId] = now;
            }
            var result = await _backend.PlayAsync(cue, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess) return result;
            if (_policies.ContainsKey(cue.ContentId)) _active[cue.ContentId] = _active.TryGetValue(cue.ContentId, out var count) ? count + 1 : 1;
            return Result<AudioCueHandle>.Success(new AudioCueHandle(() => { result.Value.Dispose(); if (_policies.ContainsKey(cue.ContentId) && _active.TryGetValue(cue.ContentId, out var count) && count > 0) _active[cue.ContentId] = count - 1; }));
        }
        public AudioDiagnostics GetDiagnostics() => _backend.GetDiagnostics();
        public void Dispose() { if (_disposed) return; _disposed = true; _backend.Dispose(); }
    }
}
