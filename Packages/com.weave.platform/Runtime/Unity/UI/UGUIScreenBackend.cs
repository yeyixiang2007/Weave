#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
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

    public sealed class UGUIScreenLease : IUIScreenNavigationLease
    {
        private GameObject? _root;
        private GameObject? _defaultFocus;
        private GameObject? _rememberedFocus;
        private CanvasGroup? _inputGroup;
        private Dictionary<Selectable, bool>? _blockedSelectables;
        private Dictionary<GraphicRaycaster, bool>? _blockedRaycasters;

        public UGUIScreenLease(
            UIScreenKey screen,
            GameObject root,
            GameObject? defaultFocus = null)
        {
            Screen = screen;
            _root = root ? root : throw new ArgumentNullException(nameof(root));
            if (defaultFocus != null && !IsDescendant(root, defaultFocus))
            {
                throw new ArgumentException("Default focus must belong to the screen root.", nameof(defaultFocus));
            }

            _defaultFocus = defaultFocus;
            _inputGroup = root.GetComponent<CanvasGroup>() ?? root.AddComponent<CanvasGroup>();
            root.SetActive(false);
        }

        public UIScreenKey Screen { get; }

        public Task<Result> EnterAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = _root;
            if (root is not null && root)
            {
                root.SetActive(true);
                RestoreFocus();
            }

            return Task.FromResult(Result.Success());
        }

        public Task<Result> ExitAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = _root;
            if (root is not null && root)
            {
                RememberFocus();
                root.SetActive(false);
            }

            return Task.FromResult(Result.Success());
        }

        public void SetInputBlocked(bool isBlocked)
        {
            var root = _root;
            var inputGroup = _inputGroup;
            if (root is null || !root || inputGroup is null || !inputGroup)
            {
                return;
            }

            inputGroup.interactable = !isBlocked;
            inputGroup.blocksRaycasts = !isBlocked;
            if (isBlocked)
            {
                if (_blockedSelectables == null)
                {
                    _blockedSelectables = new Dictionary<Selectable, bool>();
                    foreach (var selectable in root.GetComponentsInChildren<Selectable>(true))
                    {
                        _blockedSelectables.Add(selectable, selectable.interactable);
                        selectable.interactable = false;
                    }
                }

                if (_blockedRaycasters == null)
                {
                    _blockedRaycasters = new Dictionary<GraphicRaycaster, bool>();
                    foreach (var raycaster in root.GetComponentsInChildren<GraphicRaycaster>(true))
                    {
                        _blockedRaycasters.Add(raycaster, raycaster.enabled);
                        raycaster.enabled = false;
                    }
                }

                ClearFocusWithin(root);
                return;
            }

            if (_blockedSelectables != null)
            {
                foreach (var pair in _blockedSelectables)
                {
                    if (pair.Key)
                    {
                        pair.Key.interactable = pair.Value;
                    }
                }

                _blockedSelectables = null;
            }

            if (_blockedRaycasters != null)
            {
                foreach (var pair in _blockedRaycasters)
                {
                    if (pair.Key)
                    {
                        pair.Key.enabled = pair.Value;
                    }
                }

                _blockedRaycasters = null;
            }
        }

        public void RememberFocus()
        {
            var root = _root;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (root is not null
                && root
                && selected is not null
                && selected
                && IsDescendant(root, selected))
            {
                _rememberedFocus = selected;
            }
        }

        public void RestoreFocus()
        {
            var root = _root;
            if (root is null || !root || !root.activeInHierarchy)
            {
                return;
            }

            var rememberedFocus = _rememberedFocus;
            var defaultFocus = _defaultFocus;
            var target = IsFocusable(root, rememberedFocus)
                ? rememberedFocus
                : IsFocusable(root, defaultFocus)
                    ? defaultFocus
                    : null;
            if (target is not null && target)
            {
                EventSystem.current?.SetSelectedGameObject(target);
            }
        }

        public void Dispose()
        {
            var root = Interlocked.Exchange(ref _root, null);
            if (root is not null && root)
            {
                ClearFocusWithin(root);
                UnityEngine.Object.Destroy(root);
            }

            _defaultFocus = null;
            _rememberedFocus = null;
            _inputGroup = null;
            _blockedSelectables = null;
            _blockedRaycasters = null;
        }

        private static bool IsFocusable(GameObject root, GameObject? candidate)
        {
            return candidate is not null
                && candidate
                && candidate.activeInHierarchy
                && IsDescendant(root, candidate)
                && candidate.TryGetComponent<Selectable>(out var selectable)
                && selectable.IsInteractable();
        }

        private static bool IsDescendant(GameObject root, GameObject candidate)
        {
            return candidate.transform == root.transform
                || candidate.transform.IsChildOf(root.transform);
        }

        private static void ClearFocusWithin(GameObject root)
        {
            var eventSystem = EventSystem.current;
            var selected = eventSystem?.currentSelectedGameObject;
            if (eventSystem != null
                && selected is not null
                && selected
                && IsDescendant(root, selected))
            {
                eventSystem.SetSelectedGameObject(null);
            }
        }
    }
}
