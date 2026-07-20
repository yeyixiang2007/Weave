#nullable enable

using NUnit.Framework;
using System;
using System.Collections;
using System.Threading;
using UnityEngine;
using UnityEngine.TestTools;
using Weave.Contracts;
using Weave.Presentation;
using Weave.Resources;
using Weave.Unity.Adapter;
using Weave.Unity.Presentation;
using Object = UnityEngine.Object;

namespace Weave.Tests.UnityPresentation
{
    public sealed class UnityAudioVfxBackendTests
    {
        [Test]
        public void AudioVoiceCapacityAndHandleDisposalReleaseTheLoadedAsset()
        {
            using var dispatcher = new MainThreadDispatcher();
            var assets = new MemoryAssetProvider();
            var content = new ContentId("presentation.test.audio");
            var clip = AudioClip.Create("impact", 2205, 1, 22050, false);
            assets.Register(content, clip);
            using var backend = new UnityAudioBackend(assets, dispatcher, 1);

            var first = backend.PlayAsync(new AudioCue(1, content, 1), default).GetAwaiter().GetResult();
            var second = backend.PlayAsync(new AudioCue(2, content, 1), default).GetAwaiter().GetResult();

            Assert.That(first.IsSuccess, Is.True);
            Assert.That(second.IsSuccess, Is.False);
            Assert.That(second.Error.Code, Is.EqualTo("presentation.audio.capacity"));
            Assert.That(backend.GetDiagnostics().ActiveVoices, Is.EqualTo(1));
            Assert.That(backend.GetDiagnostics().RejectedCues, Is.EqualTo(1));
            first.Value.Dispose();
            first.Value.Dispose();
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(clip);
        }

        [Test]
        public void ReducedMotionSkipsVfxBeforeLoadingAnAsset()
        {
            using var dispatcher = new MainThreadDispatcher();
            var anchor = new GameObject("anchor");
            var assets = new MemoryAssetProvider();
            using var backend = new UnityVfxBackend(assets, dispatcher, new FixedAnchor(anchor.transform), 1);
            var cue = new VfxCue(1, new ContentId("presentation.test.vfx"), new EntityId(20), 1, true);

            var result = backend.PlayAsync(cue, default).GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.True);
            using var handle = result.Value;
            Assert.That(backend.GetDiagnostics().ActiveInstances, Is.Zero);
            Assert.That(backend.GetDiagnostics().SkippedCues, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(anchor);
        }

        [Test]
        public void MutedAudioSkipsAssetLoadingWithoutConsumingVoiceCapacity()
        {
            using var dispatcher = new MainThreadDispatcher();
            var assets = new MemoryAssetProvider();
            using var backend = new UnityAudioBackend(assets, dispatcher, 1);
            var cue = new AudioCue(
                1,
                new ContentId("presentation.test.muted"),
                1,
                isMuted: true);

            var result = backend.PlayAsync(cue, default).GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.True);
            result.Value.Dispose();
            Assert.That(backend.GetDiagnostics().MutedCues, Is.EqualTo(1));
            Assert.That(backend.GetDiagnostics().ActiveVoices, Is.Zero);
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
        }

        [Test]
        public void AudioLoadingFailureIsReportedWithoutLeakingCapacity()
        {
            using var dispatcher = new MainThreadDispatcher();
            var assets = new MemoryAssetProvider();
            var content = new ContentId("presentation.test.failed-audio");
            var clip = AudioClip.Create("failed-impact", 2205, 1, 22050, false);
            assets.Register(content, clip);
            assets.InjectFailure(content, new InvalidOperationException("Injected audio failure."));
            using var backend = new UnityAudioBackend(assets, dispatcher, 1);

            var result = backend.PlayAsync(new AudioCue(1, content, 1), default)
                .GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("asset.failed"));
            Assert.That(backend.GetDiagnostics().PendingLoads, Is.Zero);
            Assert.That(backend.GetDiagnostics().BackendFailures, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(clip);
        }

        [UnityTest]
        public IEnumerator CancelledAudioLoadReleasesPendingCapacityAndAssetState()
        {
            using var dispatcher = new MainThreadDispatcher();
            var assets = new MemoryAssetProvider();
            var content = new ContentId("presentation.test.cancelled-audio");
            var clip = AudioClip.Create("cancelled-impact", 2205, 1, 22050, false);
            assets.Register(content, clip);
            assets.InjectDelay(content, TimeSpan.FromSeconds(2));
            using var backend = new UnityAudioBackend(assets, dispatcher, 1);
            using var cancellation = new CancellationTokenSource();

            var playing = backend.PlayAsync(new AudioCue(1, content, 1), cancellation.Token);
            cancellation.Cancel();
            while (!playing.IsCompleted)
            {
                yield return null;
            }

            var result = playing.GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("presentation.audio.cancelled"));
            Assert.That(backend.GetDiagnostics().PendingLoads, Is.Zero);
            Assert.That(backend.GetDiagnostics().CancelledCues, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(clip);
        }

        [UnityTest]
        public IEnumerator CancelledVfxLoadReleasesPendingCapacityAndAssetState()
        {
            using var dispatcher = new MainThreadDispatcher();
            var anchor = new GameObject("cancelled vfx anchor");
            var template = new GameObject("cancelled vfx template");
            template.AddComponent<ParticleSystem>();
            var assets = new MemoryAssetProvider();
            var content = new ContentId("presentation.test.cancelled-vfx");
            assets.Register(content, template);
            assets.InjectDelay(content, TimeSpan.FromSeconds(2));
            using var backend = new UnityVfxBackend(
                assets,
                dispatcher,
                new FixedAnchor(anchor.transform),
                1);
            using var cancellation = new CancellationTokenSource();

            var playing = backend.PlayAsync(
                new VfxCue(1, content, new EntityId(20), 1, reducedMotion: false),
                cancellation.Token);
            cancellation.Cancel();
            while (!playing.IsCompleted)
            {
                yield return null;
            }

            var result = playing.GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("presentation.vfx.cancelled"));
            Assert.That(backend.GetDiagnostics().PendingLoads, Is.Zero);
            Assert.That(backend.GetDiagnostics().CancelledCues, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(template);
            Object.DestroyImmediate(anchor);
        }

        [Test]
        public void VfxPoolReusesInstanceAndReleasesAssetWhenBackendDisposes()
        {
            using var dispatcher = new MainThreadDispatcher();
            var anchor = new GameObject("vfx anchor");
            var template = new GameObject("vfx template");
            template.AddComponent<ParticleSystem>();
            var assets = new MemoryAssetProvider();
            var content = new ContentId("presentation.test.pooled-vfx");
            assets.Register(content, template);
            var backend = new UnityVfxBackend(assets, dispatcher, new FixedAnchor(anchor.transform), 1);
            var cue = new VfxCue(1, content, new EntityId(20), 1, reducedMotion: false);

            var first = backend.PlayAsync(cue, default).GetAwaiter().GetResult();
            Assert.That(first.IsSuccess, Is.True);
            first.Value.Dispose();
            Assert.That(backend.GetDiagnostics().PooledInstances, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.EqualTo(1));

            var second = backend.PlayAsync(cue, default).GetAwaiter().GetResult();
            Assert.That(second.IsSuccess, Is.True);
            Assert.That(backend.GetDiagnostics().PooledInstances, Is.Zero);
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.EqualTo(1));
            second.Value.Dispose();

            backend.Dispose();
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(template);
            Object.DestroyImmediate(anchor);
        }

        [Test]
        public void InvalidVfxPrefabReleasesLoadedAssetAndReportsBackendFailure()
        {
            using var dispatcher = new MainThreadDispatcher();
            var anchor = new GameObject("invalid vfx anchor");
            var template = new GameObject("invalid vfx template");
            var assets = new MemoryAssetProvider();
            var content = new ContentId("presentation.test.invalid-vfx");
            assets.Register(content, template);
            using var backend = new UnityVfxBackend(
                assets,
                dispatcher,
                new FixedAnchor(anchor.transform),
                1);

            var result = backend.PlayAsync(
                new VfxCue(1, content, new EntityId(20), 1, reducedMotion: false),
                default).GetAwaiter().GetResult();

            Assert.That(result.IsSuccess, Is.False);
            Assert.That(result.Error.Code, Is.EqualTo("presentation.vfx.backend_failed"));
            Assert.That(backend.GetDiagnostics().BackendFailures, Is.EqualTo(1));
            Assert.That(assets.GetDiagnostics().ActiveHandles, Is.Zero);
            Object.DestroyImmediate(template);
            Object.DestroyImmediate(anchor);
        }

        private sealed class FixedAnchor : IAnchorResolver
        {
            private readonly Transform _anchor;

            public FixedAnchor(Transform anchor) => _anchor = anchor;

            public bool TryResolve(EntityId target, out Transform anchor)
            {
                anchor = _anchor;
                return true;
            }
        }
    }
}
