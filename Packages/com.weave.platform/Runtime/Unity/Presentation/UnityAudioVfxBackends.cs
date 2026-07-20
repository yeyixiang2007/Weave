#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;
using Weave.Presentation;
using Weave.Resources;
using Weave.Kernel;
using Weave.Unity.Adapter;

namespace Weave.Unity.Presentation
{
    public interface IAnchorResolver
    {
        bool TryResolve(Weave.Contracts.EntityId target, out Transform anchor);
    }

    public sealed class UnityAudioBackend : IAudioBackend, IAudioService, IWeaveFrameSystem
    {
        private readonly IAssetProvider _assets;
        private readonly IMainThreadDispatcher _dispatcher;
        private readonly AudioMixerGroup? _mixerGroup;
        private readonly int _capacity;
        private readonly List<AudioSource> _idle = new List<AudioSource>();
        private readonly Dictionary<AudioSource, AssetHandle<AudioClip>> _active = new Dictionary<AudioSource, AssetHandle<AudioClip>>();
        private readonly List<AudioSource> _completed = new List<AudioSource>();
        private bool _disposed;
        private int _pending;
        private int _rejected;
        private int _muted;
        private int _cancelled;
        private int _failures;
        private int _played;

        public UnityAudioBackend(IAssetProvider assets, IMainThreadDispatcher dispatcher, int capacity, AudioMixerGroup? mixerGroup = null)
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
            _mixerGroup = mixerGroup;
        }

        public async Task<Result<AudioCueHandle>> PlayAsync(AudioCue cue, CancellationToken cancellationToken)
        {
            _dispatcher.VerifyAccess();
            if (_disposed)
            {
                return Result<AudioCueHandle>.Failure(PresentationCueErrors.Disposed("audio"));
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _cancelled++;
                return Result<AudioCueHandle>.Failure(PresentationCueErrors.Cancelled("audio"));
            }

            if (cue.IsMuted)
            {
                _muted++;
                return Result<AudioCueHandle>.Success(new AudioCueHandle(() => { }));
            }

            if (_active.Count + _pending >= _capacity)
            {
                _rejected++;
                return Result<AudioCueHandle>.Failure(PresentationCueErrors.AudioCapacity());
            }

            _pending++;
            Result<AssetHandle<AudioClip>> loaded;
            try
            {
                loaded = await _assets.LoadAsync<AudioClip>(cue.ContentId, cancellationToken).ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                _failures++;
                return Result<AudioCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("audio", exception.Message));
            }
            finally
            {
                _pending--;
            }
            _dispatcher.VerifyAccess();
            if (cancellationToken.IsCancellationRequested)
            {
                if (loaded.IsSuccess) loaded.Value.Dispose();
                _cancelled++;
                return Result<AudioCueHandle>.Failure(PresentationCueErrors.Cancelled("audio"));
            }

            if (_disposed)
            {
                if (loaded.IsSuccess) loaded.Value.Dispose();
                return Result<AudioCueHandle>.Failure(PresentationCueErrors.Disposed("audio"));
            }

            if (!loaded.IsSuccess)
            {
                if (loaded.Error.Code == "asset.cancelled") _cancelled++;
                else _failures++;
                return Result<AudioCueHandle>.Failure(loaded.Error);
            }

            AudioSource? source = null;
            try
            {
                source = _idle.Count > 0 ? TakeIdle() : CreateSource();
                source.clip = loaded.Value.Value;
                source.outputAudioMixerGroup = _mixerGroup;
                source.Play();
                _active.Add(source, loaded.Value);
                _played++;
                return Result<AudioCueHandle>.Success(
                    new AudioCueHandle(() => Release(source, loaded.Value)));
            }
            catch (Exception exception)
            {
                if (source != null)
                {
                    source.Stop();
                    source.clip = null;
                    DestroyObject(source.gameObject);
                }

                loaded.Value.Dispose();
                _failures++;
                return Result<AudioCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("audio", exception.Message));
            }
        }

        public AudioDiagnostics GetDiagnostics() => new AudioDiagnostics(
            _active.Count,
            _pending,
            _idle.Count,
            _played,
            _rejected,
            _muted,
            _cancelled,
            _failures);

        public WeaveFramePhase Phase => WeaveFramePhase.LatePresentation;

        public void Execute(WeaveFrameContext context)
        {
            _dispatcher.VerifyAccess();
            if (_disposed || _active.Count == 0) return;
            _completed.Clear();
            foreach (var pair in _active)
            {
                if (!pair.Key.isPlaying) _completed.Add(pair.Key);
            }

            foreach (var source in _completed) Release(source, _active[source]);
            _completed.Clear();
        }

        public void Dispose()
        {
            _dispatcher.VerifyAccess();
            if (_disposed) return;
            _disposed = true;
            var active = new List<KeyValuePair<AudioSource, AssetHandle<AudioClip>>>(_active);
            foreach (var pair in active) Release(pair.Key, pair.Value);
            foreach (var source in _idle) DestroyObject(source.gameObject);
            _active.Clear();
            _idle.Clear();
        }

        private AudioSource CreateSource()
        {
            var source = new GameObject("Weave Audio Voice").AddComponent<AudioSource>();
            source.playOnAwake = false;
            return source;
        }

        private AudioSource TakeIdle()
        {
            var index = _idle.Count - 1;
            var source = _idle[index];
            _idle.RemoveAt(index);
            return source;
        }

        private void Release(AudioSource source, AssetHandle<AudioClip> asset)
        {
            _dispatcher.VerifyAccess();
            if (_active.Remove(source))
            {
                source.Stop();
                source.clip = null;
                if (!_disposed) _idle.Add(source); else DestroyObject(source.gameObject);
            }

            asset.Dispose();
        }

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }

    public sealed class UnityVfxBackend : IVfxBackend, IVfxService, IWeaveFrameSystem
    {
        private readonly IAssetProvider _assets;
        private readonly IMainThreadDispatcher _dispatcher;
        private readonly IAnchorResolver _anchors;
        private readonly int _capacity;
        private readonly Dictionary<ParticleSystem, VfxInstance> _active = new Dictionary<ParticleSystem, VfxInstance>();
        private readonly Dictionary<Weave.Contracts.ContentId, Stack<VfxInstance>> _idle =
            new Dictionary<Weave.Contracts.ContentId, Stack<VfxInstance>>();
        private readonly List<ParticleSystem> _completed = new List<ParticleSystem>();
        private bool _disposed;
        private int _pending;
        private int _pooled;
        private int _skipped;
        private int _cancelled;
        private int _failures;
        private int _spawned;

        public UnityVfxBackend(IAssetProvider assets, IMainThreadDispatcher dispatcher, IAnchorResolver anchors, int capacity)
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _anchors = anchors ?? throw new ArgumentNullException(nameof(anchors));
            _capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        public async Task<Result<VfxCueHandle>> PlayAsync(VfxCue cue, CancellationToken cancellationToken)
        {
            _dispatcher.VerifyAccess();
            if (_disposed)
            {
                return Result<VfxCueHandle>.Failure(PresentationCueErrors.Disposed("vfx"));
            }

            if (cancellationToken.IsCancellationRequested)
            {
                _cancelled++;
                return Result<VfxCueHandle>.Failure(PresentationCueErrors.Cancelled("vfx"));
            }

            if (!cue.IsEnabled || cue.ReducedMotion)
            {
                _skipped++;
                return Result<VfxCueHandle>.Success(new VfxCueHandle(() => { }));
            }

            if (!_anchors.TryResolve(cue.Target, out var anchor))
            {
                _failures++;
                return Result<VfxCueHandle>.Failure(PresentationCueErrors.AnchorUnavailable(cue.Target));
            }

            if (_active.Count + _pending >= _capacity)
            {
                _skipped++;
                return Result<VfxCueHandle>.Failure(PresentationCueErrors.VfxCapacity());
            }

            if (TryTakeIdle(cue.ContentId, out var pooled))
            {
                return ActivateSafely(pooled, anchor);
            }

            if (_active.Count + _pooled + _pending >= _capacity)
            {
                ReleaseOneIdle();
            }

            _pending++;
            Result<AssetHandle<GameObject>> loaded;
            try
            {
                loaded = await _assets.LoadAsync<GameObject>(cue.ContentId, cancellationToken).ConfigureAwait(true);
            }
            catch (Exception exception)
            {
                _failures++;
                return Result<VfxCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("vfx", exception.Message));
            }
            finally
            {
                _pending--;
            }
            _dispatcher.VerifyAccess();
            if (cancellationToken.IsCancellationRequested)
            {
                if (loaded.IsSuccess) loaded.Value.Dispose();
                _cancelled++;
                return Result<VfxCueHandle>.Failure(PresentationCueErrors.Cancelled("vfx"));
            }

            if (_disposed)
            {
                if (loaded.IsSuccess) loaded.Value.Dispose();
                return Result<VfxCueHandle>.Failure(PresentationCueErrors.Disposed("vfx"));
            }

            if (!loaded.IsSuccess)
            {
                if (loaded.Error.Code == "asset.cancelled") _cancelled++;
                else _failures++;
                return Result<VfxCueHandle>.Failure(loaded.Error);
            }

            GameObject? instance = null;
            try
            {
                instance = UnityEngine.Object.Instantiate(loaded.Value.Value, anchor.position, anchor.rotation);
                var system = instance.GetComponent<ParticleSystem>();
                if (system == null)
                {
                    throw new InvalidOperationException("The loaded prefab has no ParticleSystem.");
                }

                var created = new VfxInstance(cue.ContentId, system, loaded.Value);
                return ActivateSafely(created, anchor);
            }
            catch (Exception exception)
            {
                if (instance != null) DestroyObject(instance);
                loaded.Value.Dispose();
                _failures++;
                return Result<VfxCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("vfx", exception.Message));
            }
        }

        public VfxDiagnostics GetDiagnostics() => new VfxDiagnostics(
            _active.Count,
            _pending,
            _pooled,
            _spawned,
            _skipped,
            _cancelled,
            _failures);

        public WeaveFramePhase Phase => WeaveFramePhase.LatePresentation;

        public void Execute(WeaveFrameContext context)
        {
            _dispatcher.VerifyAccess();
            if (_disposed || _active.Count == 0) return;
            _completed.Clear();
            foreach (var pair in _active)
            {
                if (!pair.Key.IsAlive(true)) _completed.Add(pair.Key);
            }

            foreach (var system in _completed) Release(system);
            _completed.Clear();
        }

        public void Dispose()
        {
            _dispatcher.VerifyAccess();
            if (_disposed) return;
            _disposed = true;
            var active = new List<ParticleSystem>(_active.Keys);
            foreach (var system in active) Release(system);
            _active.Clear();
            foreach (var pool in _idle.Values)
            {
                while (pool.Count > 0) DestroyInstance(pool.Pop());
            }

            _idle.Clear();
            _pooled = 0;
        }

        private VfxCueHandle Activate(VfxInstance instance, Transform anchor)
        {
            var system = instance.System;
            system.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
            system.gameObject.SetActive(true);
            system.Clear(true);
            _active.Add(system, instance);
            system.Play(true);
            _spawned++;
            return new VfxCueHandle(() => Release(system));
        }

        private Result<VfxCueHandle> ActivateSafely(VfxInstance instance, Transform anchor)
        {
            try
            {
                return Result<VfxCueHandle>.Success(Activate(instance, anchor));
            }
            catch (Exception exception)
            {
                DestroyInstance(instance);
                _failures++;
                return Result<VfxCueHandle>.Failure(
                    PresentationCueErrors.BackendFailure("vfx", exception.Message));
            }
        }

        private void Release(ParticleSystem system)
        {
            _dispatcher.VerifyAccess();
            if (!_active.TryGetValue(system, out var instance)) return;
            _active.Remove(system);
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_disposed)
            {
                DestroyInstance(instance);
                return;
            }

            system.gameObject.SetActive(false);
            if (!_idle.TryGetValue(instance.ContentId, out var pool))
            {
                pool = new Stack<VfxInstance>();
                _idle.Add(instance.ContentId, pool);
            }

            pool.Push(instance);
            _pooled++;
        }

        private bool TryTakeIdle(Weave.Contracts.ContentId contentId, out VfxInstance instance)
        {
            if (_idle.TryGetValue(contentId, out var pool) && pool.Count > 0)
            {
                instance = pool.Pop();
                _pooled--;
                return true;
            }

            instance = null!;
            return false;
        }

        private void ReleaseOneIdle()
        {
            foreach (var pool in _idle.Values)
            {
                if (pool.Count == 0) continue;
                DestroyInstance(pool.Pop());
                _pooled--;
                return;
            }
        }

        private static void DestroyInstance(VfxInstance instance)
        {
            DestroyObject(instance.System.gameObject);
            instance.Asset.Dispose();
        }

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }

        private sealed class VfxInstance
        {
            public VfxInstance(
                Weave.Contracts.ContentId contentId,
                ParticleSystem system,
                AssetHandle<GameObject> asset)
            {
                ContentId = contentId;
                System = system;
                Asset = asset;
            }

            public Weave.Contracts.ContentId ContentId { get; }
            public ParticleSystem System { get; }
            public AssetHandle<GameObject> Asset { get; }
        }
    }
}
