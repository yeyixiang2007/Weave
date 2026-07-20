#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using Weave.Kernel;
using Weave.UI;

namespace Weave.Unity.UI
{
    public interface IUGUIScreenFactory
    {
        UIScreenKey Screen { get; }

        Result<IUIScreenLease> Open(UIScreenRequest request, UIScreenScope scope);
    }

    public sealed class UGUIScreenBackend : IUIScreenBackend, IDisposable
    {
        private readonly Dictionary<UIScreenKey, IUGUIScreenFactory> _factories;
        private GameObject? _eventSystemRoot;

        public UGUIScreenBackend(IEnumerable<IUGUIScreenFactory> factories)
        {
            if (factories == null)
            {
                throw new ArgumentNullException(nameof(factories));
            }

            _factories = new Dictionary<UIScreenKey, IUGUIScreenFactory>();
            foreach (var factory in factories)
            {
                if (factory == null)
                {
                    throw new ArgumentException("A UGUI screen factory is required.", nameof(factories));
                }

                if (!_factories.TryAdd(factory.Screen, factory))
                {
                    throw new ArgumentException($"UGUI screen '{factory.Screen}' is registered more than once.", nameof(factories));
                }
            }
        }

        public UIBackendDescriptor Descriptor { get; } = new UIBackendDescriptor(
            "unity.ugui.tmp",
            new[]
            {
                UIBackendCapabilities.DataBinding,
                UIBackendCapabilities.TextRendering,
                UIBackendCapabilities.FocusNavigation,
                UIBackendCapabilities.PointerInput,
                UIBackendCapabilities.GamepadInput,
                UIBackendCapabilities.ReducedMotion,
                UIBackendCapabilities.BidirectionalLayout
            });

        public Task<Result<IUIScreenLease>> OpenAsync(
            UIScreenRequest request,
            UIScreenScope scope,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (scope == null)
            {
                throw new ArgumentNullException(nameof(scope));
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!_factories.TryGetValue(request.Screen, out var factory))
            {
                return Task.FromResult(Result<IUIScreenLease>.Failure(
                    UIRouterErrors.OpenFailed(request.Screen, "No UGUI page factory is registered.")));
            }

            if (!Application.isPlaying && !Application.isEditor)
            {
                return Task.FromResult(Result<IUIScreenLease>.Failure(
                    UIRouterErrors.OpenFailed(request.Screen, "UGUI is unavailable outside the Unity runtime.")));
            }

            EnsureEventSystem();
            return Task.FromResult(factory.Open(request, scope));
        }

        public void Dispose()
        {
            var root = Interlocked.Exchange(ref _eventSystemRoot, null);
            if (root)
            {
                UnityEngine.Object.Destroy(root);
            }
        }

        private void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }

            var root = new GameObject("UGUI Input Event System");
            root.AddComponent<EventSystem>();
            root.AddComponent<InputSystemUIInputModule>();
            _eventSystemRoot = root;
        }
    }

    public sealed class UGUIScreenLease : IUIScreenLease
    {
        private GameObject? _root;

        public UGUIScreenLease(UIScreenKey screen, GameObject root)
        {
            Screen = screen;
            _root = root ? root : throw new ArgumentNullException(nameof(root));
        }

        public UIScreenKey Screen { get; }

        public void Dispose()
        {
            var root = Interlocked.Exchange(ref _root, null);
            if (root)
            {
                UnityEngine.Object.Destroy(root);
            }
        }
    }
}
