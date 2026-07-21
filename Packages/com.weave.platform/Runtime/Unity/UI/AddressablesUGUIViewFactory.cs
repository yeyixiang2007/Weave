#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Resources;
using Weave.UI;
using Weave.Unity.Adapter;

namespace Weave.Unity.UI
{
    public interface IUGUIViewBinder
    {
        UIScreenKey Screen { get; }

        Result<UGUIViewBinding> Bind(UIScreenRequest request, GameObject root, UIScreenScope scope);
    }

    public sealed class UGUIViewBinding
    {
        public UGUIViewBinding(UIScreenPresentation presentation, GameObject? defaultFocus)
        {
            Presentation = presentation;
            DefaultFocus = defaultFocus;
        }

        public UIScreenPresentation Presentation { get; }

        public GameObject? DefaultFocus { get; }
    }

    public sealed class AddressablesUGUIViewFactory : IUIViewFactory
    {
        private readonly IAssetProvider _assets;
        private readonly IMainThreadDispatcher _dispatcher;
        private readonly Dictionary<UIScreenKey, IUGUIViewBinder> _binders;

        public AddressablesUGUIViewFactory(
            IAssetProvider assets,
            IMainThreadDispatcher dispatcher,
            IEnumerable<IUGUIViewBinder> binders)
        {
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            if (binders == null)
            {
                throw new ArgumentNullException(nameof(binders));
            }

            _binders = new Dictionary<UIScreenKey, IUGUIViewBinder>();
            foreach (var binder in binders)
            {
                if (binder == null || !_binders.TryAdd(binder.Screen, binder))
                {
                    throw new ArgumentException("Each UGUI view requires one binder.", nameof(binders));
                }
            }
        }

        public async Task<Result<IUIViewHandle>> CreateAsync(
            UIScreenRequest request,
            ContentId contentId,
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

            if (!_binders.TryGetValue(request.Screen, out var binder))
            {
                return Result<IUIViewHandle>.Failure(UIRouterErrors.OpenFailed(request.Screen, "No UGUI binder is registered."));
            }

            var loaded = await _assets.LoadAsync<GameObject>(contentId, cancellationToken).ConfigureAwait(true);
            if (!loaded.IsSuccess)
            {
                return Result<IUIViewHandle>.Failure(loaded.Error);
            }

            AssetHandle<GameObject>? asset = loaded.Value;
            GameObject? root = null;
            try
            {
                _dispatcher.VerifyAccess();
                cancellationToken.ThrowIfCancellationRequested();
                root = UnityEngine.Object.Instantiate(asset.Value);
                var bound = binder.Bind(request, root, scope);
                if (!bound.IsSuccess)
                {
                    UnityEngine.Object.Destroy(root);
                    asset.Dispose();
                    return Result<IUIViewHandle>.Failure(bound.Error);
                }

                return Result<IUIViewHandle>.Success(new AddressablesUGUIViewHandle(
                    request.Screen,
                    bound.Value.Presentation,
                    root,
                    asset,
                    bound.Value.DefaultFocus));
            }
            catch (OperationCanceledException)
            {
                if (root)
                {
                    UnityEngine.Object.Destroy(root);
                }

                asset.Dispose();
                return Result<IUIViewHandle>.Failure(UIRouterErrors.OpenCancelled(request.Screen));
            }
            catch (Exception exception)
            {
                if (root)
                {
                    UnityEngine.Object.Destroy(root);
                }

                asset.Dispose();
                return Result<IUIViewHandle>.Failure(UIRouterErrors.OpenFailed(request.Screen, exception.Message));
            }
        }
    }

    public sealed class AddressablesUGUIViewHandle : IUIViewHandle
    {
        private readonly UGUIScreenLease _lease;
        private readonly UIScreenPresentation _presentation;
        private AssetHandle<GameObject>? _asset;
        private GameObject? _root;

        public AddressablesUGUIViewHandle(
            UIScreenKey screen,
            UIScreenPresentation presentation,
            GameObject root,
            AssetHandle<GameObject> asset,
            GameObject? defaultFocus = null)
        {
            _root = root ? root : throw new ArgumentNullException(nameof(root));
            _asset = asset ?? throw new ArgumentNullException(nameof(asset));
            _presentation = presentation;
            _lease = new UGUIScreenLease(screen, root, defaultFocus);
        }

        public UIScreenKey Screen => _lease.Screen;

        public UIViewDiagnostic Diagnostics => new UIViewDiagnostic(Screen, _presentation, UIScreenLifecycle.Opening, _root == null);

        internal GameObject? Root => _root;

        internal CanvasGroup? CanvasGroup => _root != null && _root ? _root.GetComponent<CanvasGroup>() : null;

        public void SetInputBlocked(bool isBlocked) => _lease.SetInputBlocked(isBlocked);

        public void RememberFocus() => _lease.RememberFocus();

        public void RestoreFocus() => _lease.RestoreFocus();

        public void Dispose()
        {
            _lease.Dispose();
            Interlocked.Exchange(ref _asset, null)?.Dispose();
            _root = null;
        }
    }
}
