#nullable enable

using System;
using System.Collections.Generic;
using Weave.Kernel;

namespace Weave.UI
{
    public sealed class UIScreenCatalog
    {
        private readonly Dictionary<UIScreenKey, UIScreenDefinition> _definitions;

        public UIScreenCatalog(IEnumerable<UIScreenDefinition> definitions)
        {
            if (definitions == null)
            {
                throw new ArgumentNullException(nameof(definitions));
            }

            _definitions = new Dictionary<UIScreenKey, UIScreenDefinition>();
            foreach (var definition in definitions)
            {
                if (definition == null)
                {
                    throw new ArgumentException("A screen definition cannot be null.", nameof(definitions));
                }

                if (!_definitions.TryAdd(definition.Key, definition))
                {
                    throw new ArgumentException($"Screen '{definition.Key}' is registered more than once.", nameof(definitions));
                }
            }
        }

        public IReadOnlyCollection<UIScreenDefinition> Definitions => _definitions.Values;

        public bool TryGet(UIScreenKey key, out UIScreenDefinition definition)
        {
            return _definitions.TryGetValue(key, out definition!);
        }
    }

    public static class UIBackendValidator
    {
        public static Result Validate(IUIScreenBackend backend, UIScreenCatalog screens)
        {
            if (backend == null)
            {
                throw new ArgumentNullException(nameof(backend));
            }

            if (screens == null)
            {
                throw new ArgumentNullException(nameof(screens));
            }

            if (backend.Descriptor == null)
            {
                return Result.Failure(UIRouterErrors.InvalidBackend("The backend descriptor is missing."));
            }

            foreach (var screen in screens.Definitions)
            {
                foreach (var capability in screen.RequiredCapabilities)
                {
                    if (!backend.Descriptor.Supports(capability))
                    {
                        return Result.Failure(UIRouterErrors.UnsupportedCapability(
                            backend.Descriptor.Name,
                            screen.Key,
                            capability));
                    }
                }
            }

            return Result.Success();
        }
    }

    public static class UIRouterErrors
    {
        public static Error ScreenNotRegistered(UIScreenKey screen) => new Error(
            "ui.screen.not_registered",
            ErrorCategory.NotFound,
            $"Screen '{screen}' is not registered.",
            false);

        public static Error UnsupportedCapability(
            string backend,
            UIScreenKey screen,
            UIBackendCapability capability) => new Error(
                "ui.backend.capability_missing",
                ErrorCategory.Compatibility,
                $"Backend '{backend}' cannot open screen '{screen}' because capability '{capability}' is unavailable.",
                false);

        public static Error InvalidBackend(string reason) => new Error(
            "ui.backend.invalid",
            ErrorCategory.Compatibility,
            reason,
            false);

        public static Error BindingContextTypeMismatch(
            UIScreenKey screen,
            Type expected,
            Type actual) => new Error(
            "ui.screen.binding_context_type_mismatch",
            ErrorCategory.Compatibility,
            $"Screen '{screen}' requires binding context '{expected.FullName}', but received '{actual.FullName}'.",
            false);

        public static Error OpenCancelled(UIScreenKey screen) => new Error(
            "ui.screen.open_cancelled",
            ErrorCategory.Unavailable,
            $"Opening screen '{screen}' was cancelled.",
            true);

        public static Error OpenFailed(UIScreenKey screen, string reason) => new Error(
            "ui.screen.open_failed",
            ErrorCategory.Unavailable,
            $"Opening screen '{screen}' failed: {reason}",
            true);

        public static Error RouterDisposed(UIScreenKey screen) => new Error(
            "ui.router.disposed",
            ErrorCategory.Unavailable,
            $"Screen '{screen}' cannot be opened after the router has shut down.",
            false);

        public static Error DuplicateRoute(UIScreenKey screen, UIScreenPresentation presentation) => new Error(
            "ui.route.already_present",
            ErrorCategory.Conflict,
            $"{presentation} route '{screen}' is already present.",
            false);

        public static Error EmptyStack(UIScreenPresentation presentation) => new Error(
            "ui.navigation.empty",
            ErrorCategory.NotFound,
            $"The {presentation} stack is empty.",
            false);

        public static Error PageNavigationBlockedByModal() => new Error(
            "ui.navigation.modal_open",
            ErrorCategory.Conflict,
            "Page navigation is unavailable while a modal is open.",
            false);

        public static Error LifecycleFailed(UIScreenKey screen, string activity, string reason) => new Error(
            "ui.screen.lifecycle_failed",
            ErrorCategory.Unavailable,
            $"Screen '{screen}' could not {activity}: {reason}",
            true);
    }
}
