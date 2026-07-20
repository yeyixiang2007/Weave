#nullable enable

using System;

namespace Weave.Unity.Input
{
    public readonly struct InputActionId : IEquatable<InputActionId>
    {
        public InputActionId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Input action identity is required.", nameof(value))
                : value;
        }

        public string Value { get; }

        public bool Equals(InputActionId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is InputActionId other && Equals(other);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);

        public override string ToString() => Value ?? string.Empty;
    }

    public readonly struct InputContextId : IEquatable<InputContextId>
    {
        public InputContextId(string value)
        {
            Value = string.IsNullOrWhiteSpace(value)
                ? throw new ArgumentException("Input context identity is required.", nameof(value))
                : value;
        }

        public string Value { get; }

        public bool Equals(InputContextId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is InputContextId other && Equals(other);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value ?? string.Empty);

        public override string ToString() => Value ?? string.Empty;
    }

    public enum InputDeviceKind
    {
        Unknown,
        KeyboardAndMouse,
        Gamepad,
        Touch
    }

    public enum InputActionPhase
    {
        Began,
        Performed,
        Ended
    }

    public readonly struct InputValue : IEquatable<InputValue>
    {
        public InputValue(float horizontal, float vertical)
        {
            Horizontal = horizontal;
            Vertical = vertical;
        }

        public float Horizontal { get; }

        public float Vertical { get; }

        public static InputValue Button(bool pressed) => new InputValue(pressed ? 1f : 0f, 0f);

        public static InputValue Axis(float value) => new InputValue(value, 0f);

        public bool Equals(InputValue other) => Horizontal.Equals(other.Horizontal) && Vertical.Equals(other.Vertical);

        public override bool Equals(object? obj) => obj is InputValue other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (Horizontal.GetHashCode() * 397) ^ Vertical.GetHashCode();
            }
        }
    }

    public readonly struct InputActionEvent
    {
        public InputActionEvent(
            InputActionId action,
            InputDeviceKind device,
            InputActionPhase phase,
            InputValue value)
        {
            Action = action;
            Device = device;
            Phase = phase;
            Value = value;
        }

        public InputActionId Action { get; }

        public InputDeviceKind Device { get; }

        public InputActionPhase Phase { get; }

        public InputValue Value { get; }
    }
}
