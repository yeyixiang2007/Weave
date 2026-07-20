#nullable enable

using System;
using Weave.Contracts;

namespace Weave.Unity.Input
{
    public interface IInputCommandSink
    {
        void Submit(ICommand command);
    }

    public enum InputDispatchOutcome
    {
        CommandSubmitted,
        ApplicationUnfocused,
        BindingUnavailable
    }

    public sealed class InputCommandAdapter
    {
        private readonly InputCommandMap _commandMap;
        private readonly IInputCommandSink _commandSink;
        private InputContextId _activeContext;
        private bool _hasFocus;

        public InputCommandAdapter(
            InputCommandMap commandMap,
            IInputCommandSink commandSink,
            InputContextId activeContext,
            bool hasFocus)
        {
            _commandMap = commandMap ?? throw new ArgumentNullException(nameof(commandMap));
            _commandSink = commandSink ?? throw new ArgumentNullException(nameof(commandSink));
            _activeContext = activeContext;
            _hasFocus = hasFocus;
        }

        public InputContextId ActiveContext => _activeContext;

        public bool HasFocus => _hasFocus;

        public void SetActiveContext(InputContextId context)
        {
            _activeContext = context;
        }

        public void SetApplicationFocus(bool hasFocus)
        {
            _hasFocus = hasFocus;
        }

        public InputDispatchOutcome Handle(InputActionEvent inputEvent)
        {
            if (!_hasFocus)
            {
                return InputDispatchOutcome.ApplicationUnfocused;
            }

            if (!_commandMap.TryMap(_activeContext, inputEvent, out var command))
            {
                return InputDispatchOutcome.BindingUnavailable;
            }

            _commandSink.Submit(command);
            return InputDispatchOutcome.CommandSubmitted;
        }
    }
}
