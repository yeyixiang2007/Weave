#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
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

    public sealed class UIScreenDefinition
    {
        private readonly HashSet<UIBackendCapability> _requiredCapabilities;
        private readonly ReadOnlyCollection<UIBackendCapability> _declaredRequirements;

        public UIScreenDefinition(UIScreenKey key, IEnumerable<UIBackendCapability>? requiredCapabilities = null)
        {
            Key = key;
            _requiredCapabilities = requiredCapabilities == null
                ? new HashSet<UIBackendCapability>()
                : new HashSet<UIBackendCapability>(requiredCapabilities);
            _declaredRequirements = Array.AsReadOnly(
                new List<UIBackendCapability>(_requiredCapabilities).ToArray());
        }

        public UIScreenKey Key { get; }

        public IReadOnlyCollection<UIBackendCapability> RequiredCapabilities => _declaredRequirements;
    }

    public sealed class UIScreenRequest
    {
        public UIScreenRequest(UIScreenKey screen, object bindingContext)
        {
            Screen = screen;
            BindingContext = bindingContext ?? throw new ArgumentNullException(nameof(bindingContext));
        }

        public UIScreenKey Screen { get; }

        public object BindingContext { get; }
    }

    public interface IUIScreenLease : IDisposable
    {
        UIScreenKey Screen { get; }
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
