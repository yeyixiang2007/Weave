#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using Weave.Contracts;
using Weave.Kernel;

namespace Weave.UI
{
    public readonly struct UIScreenKey : IEquatable<UIScreenKey>
    {
        public UIScreenKey(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("A screen key is required.", nameof(value))
                : value;
        }

        public string Value { get; }

        public bool Equals(UIScreenKey other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is UIScreenKey other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct UIBackendCapability : IEquatable<UIBackendCapability>
    {
        public UIBackendCapability(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("A backend capability is required.", nameof(value))
                : value;
        }

        public string Value { get; }

        public bool Equals(UIBackendCapability other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is UIBackendCapability other && Equals(other);

        public override int GetHashCode() => Value == null ? 0 : StringComparer.Ordinal.GetHashCode(Value);

        public override string ToString() => Value ?? string.Empty;
    }

    public static class UIBackendCapabilities
    {
        public static UIBackendCapability DataBinding { get; } = new UIBackendCapability("data.binding");

        public static UIBackendCapability TextRendering { get; } = new UIBackendCapability("text.rendering");

        public static UIBackendCapability FocusNavigation { get; } = new UIBackendCapability("focus.navigation");

        public static UIBackendCapability PointerInput { get; } = new UIBackendCapability("input.pointer");

        public static UIBackendCapability GamepadInput { get; } = new UIBackendCapability("input.gamepad");

        public static UIBackendCapability ReducedMotion { get; } = new UIBackendCapability("motion.reduced");

        public static UIBackendCapability BidirectionalLayout { get; } = new UIBackendCapability("layout.bidirectional");
    }

    public sealed class UIBackendDescriptor
    {
        private readonly HashSet<UIBackendCapability> _capabilities;
        private readonly ReadOnlyCollection<UIBackendCapability> _declaredCapabilities;

        public UIBackendDescriptor(string name, IEnumerable<UIBackendCapability> capabilities)
        {
            Name = string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("A backend name is required.", nameof(name))
                : name;
            if (capabilities == null)
            {
                throw new ArgumentNullException(nameof(capabilities));
            }

            _capabilities = new HashSet<UIBackendCapability>(capabilities);
            _declaredCapabilities = Array.AsReadOnly(new List<UIBackendCapability>(_capabilities).ToArray());
        }

        public string Name { get; }

        public IReadOnlyCollection<UIBackendCapability> Capabilities => _declaredCapabilities;

        public bool Supports(UIBackendCapability capability) => _capabilities.Contains(capability);
    }

    public class UIScreenDefinition
    {
        private readonly HashSet<UIBackendCapability> _requiredCapabilities;
        private readonly ReadOnlyCollection<UIBackendCapability> _declaredRequirements;

        public UIScreenDefinition(
            UIScreenKey key,
            IEnumerable<UIBackendCapability>? requiredCapabilities = null,
            ContentId? contentId = null)
            : this(key, bindingContextType: null, requiredCapabilities, contentId)
        {
        }

        protected UIScreenDefinition(
            UIScreenKey key,
            Type? bindingContextType,
            IEnumerable<UIBackendCapability>? requiredCapabilities = null,
            ContentId? contentId = null)
        {
            Key = key;
            BindingContextType = bindingContextType;
            ContentId = contentId;
            _requiredCapabilities = requiredCapabilities == null
                ? new HashSet<UIBackendCapability>()
                : new HashSet<UIBackendCapability>(requiredCapabilities);
            _declaredRequirements = Array.AsReadOnly(
                new List<UIBackendCapability>(_requiredCapabilities).ToArray());
        }

        public UIScreenKey Key { get; }

        /// <summary>
        /// The binding-context type required by this screen, or null for a legacy untyped definition.
        /// </summary>
        public Type? BindingContextType { get; }

        public ContentId? ContentId { get; }

        public IReadOnlyCollection<UIBackendCapability> RequiredCapabilities => _declaredRequirements;
    }

    public sealed class UIScreenDefinition<TBindingContext> : UIScreenDefinition
        where TBindingContext : class
    {
        public UIScreenDefinition(
            UIScreenKey key,
            IEnumerable<UIBackendCapability>? requiredCapabilities = null,
            ContentId? contentId = null)
            : base(key, typeof(TBindingContext), requiredCapabilities, contentId)
        {
        }
    }

    public class UIScreenRequest
    {
        public UIScreenRequest(UIScreenKey screen, object bindingContext)
        {
            Screen = screen;
            BindingContext = bindingContext ?? throw new ArgumentNullException(nameof(bindingContext));
        }

        public UIScreenKey Screen { get; }

        public object BindingContext { get; }
    }

    public sealed class UIScreenRequest<TBindingContext> : UIScreenRequest
        where TBindingContext : class
    {
        public UIScreenRequest(UIScreenDefinition<TBindingContext> screen, TBindingContext bindingContext)
            : base((screen ?? throw new ArgumentNullException(nameof(screen))).Key, bindingContext)
        {
            Definition = screen;
        }

        public UIScreenDefinition<TBindingContext> Definition { get; }

        public new TBindingContext BindingContext => (TBindingContext)base.BindingContext;
    }

    public interface IUIScreenLease : IDisposable
    {
        UIScreenKey Screen { get; }
    }

    public interface IUIScreenNavigationLease : IUIScreenLease
    {
        Task<Result> EnterAsync(CancellationToken cancellationToken);

        Task<Result> ExitAsync(CancellationToken cancellationToken);

        void SetInputBlocked(bool isBlocked);

        void RememberFocus();

        void RestoreFocus();
    }

    public enum UIRoutePresencePolicy
    {
        Allow,
        Reject
    }

    public enum UIScreenPresentation
    {
        Page,
        Modal
    }

    public enum UIScreenLifecycle
    {
        Opening,
        Entering,
        Active,
        Exiting,
        Suspended,
        Disposed
    }

    public sealed class UIScreenDiagnostic
    {
        public UIScreenDiagnostic(
            UIScreenKey screen,
            UIScreenPresentation presentation,
            UIScreenLifecycle lifecycle)
        {
            Screen = screen;
            Presentation = presentation;
            Lifecycle = lifecycle;
        }

        public UIScreenKey Screen { get; }

        public UIScreenPresentation Presentation { get; }

        public UIScreenLifecycle Lifecycle { get; }
    }

    public sealed class UINavigationDiagnostics
    {
        public UINavigationDiagnostics(
            IReadOnlyList<UIScreenDiagnostic> pages,
            IReadOnlyList<UIScreenDiagnostic> modals)
        {
            Pages = pages ?? throw new ArgumentNullException(nameof(pages));
            Modals = modals ?? throw new ArgumentNullException(nameof(modals));
        }

        public IReadOnlyList<UIScreenDiagnostic> Pages { get; }

        public IReadOnlyList<UIScreenDiagnostic> Modals { get; }

        public UIScreenDiagnostic? CurrentPage => Pages.Count == 0 ? null : Pages[Pages.Count - 1];

        public UIScreenDiagnostic? CurrentModal => Modals.Count == 0 ? null : Modals[Modals.Count - 1];
    }

    public interface IUIScreenBackend
    {
        UIBackendDescriptor Descriptor { get; }

        Task<Result<IUIScreenLease>> OpenAsync(
            UIScreenRequest request,
            UIScreenScope scope,
            CancellationToken cancellationToken);
    }
}
