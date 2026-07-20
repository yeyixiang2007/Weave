#nullable enable

using System;
using System.Collections.Generic;
using Weave.Contracts;

namespace Weave.Unity.Input
{
    public sealed class InputBinding<TCommand>
        where TCommand : class, ICommand
    {
        private readonly Func<InputActionEvent, TCommand> _commandFactory;

        public InputBinding(
            InputContextId context,
            InputActionId action,
            InputActionPhase phase,
            InputDeviceKind? device,
            Func<InputActionEvent, TCommand> commandFactory)
        {
            Context = context;
            Action = action;
            Phase = phase;
            Device = device;
            _commandFactory = commandFactory ?? throw new ArgumentNullException(nameof(commandFactory));
        }

        public InputContextId Context { get; }

        public InputActionId Action { get; }

        public InputActionPhase Phase { get; }

        public InputDeviceKind? Device { get; }

        internal ICommand CreateCommand(InputActionEvent inputEvent)
        {
            return _commandFactory(inputEvent)
                ?? throw new InvalidOperationException("Input command factory returned no command.");
        }
    }

    public sealed class InputCommandMap
    {
        private readonly Dictionary<InputRoute, Func<InputActionEvent, ICommand>> _bindings =
            new Dictionary<InputRoute, Func<InputActionEvent, ICommand>>();

        public void Register<TCommand>(InputBinding<TCommand> binding)
            where TCommand : class, ICommand
        {
            if (binding == null)
            {
                throw new ArgumentNullException(nameof(binding));
            }

            var route = new InputRoute(binding.Context, binding.Action, binding.Phase, binding.Device);
            if (_bindings.ContainsKey(route))
            {
                throw new InvalidOperationException("An input command binding is already registered for this route.");
            }

            _bindings.Add(route, binding.CreateCommand);
        }

        public bool TryMap(InputContextId context, InputActionEvent inputEvent, out ICommand command)
        {
            var exactRoute = new InputRoute(context, inputEvent.Action, inputEvent.Phase, inputEvent.Device);
            if (_bindings.TryGetValue(exactRoute, out var factory))
            {
                command = factory(inputEvent);
                return true;
            }

            var deviceAgnosticRoute = new InputRoute(context, inputEvent.Action, inputEvent.Phase, null);
            if (_bindings.TryGetValue(deviceAgnosticRoute, out factory))
            {
                command = factory(inputEvent);
                return true;
            }

            command = null!;
            return false;
        }

        private readonly struct InputRoute : IEquatable<InputRoute>
        {
            public InputRoute(
                InputContextId context,
                InputActionId action,
                InputActionPhase phase,
                InputDeviceKind? device)
            {
                Context = context;
                Action = action;
                Phase = phase;
                Device = device;
            }

            private InputContextId Context { get; }

            private InputActionId Action { get; }

            private InputActionPhase Phase { get; }

            private InputDeviceKind? Device { get; }

            public bool Equals(InputRoute other)
            {
                return Context.Equals(other.Context)
                    && Action.Equals(other.Action)
                    && Phase == other.Phase
                    && Device == other.Device;
            }

            public override bool Equals(object? obj) => obj is InputRoute other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    var hashCode = Context.GetHashCode();
                    hashCode = (hashCode * 397) ^ Action.GetHashCode();
                    hashCode = (hashCode * 397) ^ (int)Phase;
                    hashCode = (hashCode * 397) ^ (Device?.GetHashCode() ?? 0);
                    return hashCode;
                }
            }
        }
    }
}
