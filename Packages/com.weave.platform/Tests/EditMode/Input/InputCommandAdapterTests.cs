#nullable enable

using System;
using System.Collections.Generic;
using NUnit.Framework;
using Weave.Contracts;
using Weave.Unity.Input;

namespace Weave.Tests.Unity.Input
{
    public sealed class InputCommandAdapterTests
    {
        private static readonly InputContextId Exploration = new InputContextId("exploration");
        private static readonly InputContextId Overlay = new InputContextId("overlay");
        private static readonly InputActionId Confirm = new InputActionId("confirm");

        [Test]
        public void FocusedMatchingActionSubmitsMappedCommand()
        {
            var commands = new RecordingCommandSink();
            var map = new InputCommandMap();
            map.Register(new InputBinding<ExampleCommand>(
                Exploration,
                Confirm,
                InputActionPhase.Performed,
                InputDeviceKind.Gamepad,
                inputEvent => new ExampleCommand(inputEvent.Value)));
            var adapter = new InputCommandAdapter(map, commands, Exploration, true);

            var outcome = adapter.Handle(new InputActionEvent(
                Confirm,
                InputDeviceKind.Gamepad,
                InputActionPhase.Performed,
                InputValue.Axis(0.75f)));

            Assert.That(outcome, Is.EqualTo(InputDispatchOutcome.CommandSubmitted));
            Assert.That(commands.Commands, Has.Count.EqualTo(1));
            Assert.That(((ExampleCommand)commands.Commands[0]).Value.Horizontal, Is.EqualTo(0.75f));
        }

        [Test]
        public void DeviceSpecificBindingRejectsAnotherDevice()
        {
            var commands = new RecordingCommandSink();
            var map = CreateMap(Exploration, InputDeviceKind.Gamepad);
            var adapter = new InputCommandAdapter(map, commands, Exploration, true);

            var outcome = adapter.Handle(PerformedConfirm(InputDeviceKind.KeyboardAndMouse));

            Assert.That(outcome, Is.EqualTo(InputDispatchOutcome.BindingUnavailable));
            Assert.That(commands.Commands, Is.Empty);
        }

        [Test]
        public void DeviceAgnosticBindingAcceptsSupportedDevices()
        {
            var commands = new RecordingCommandSink();
            var map = CreateMap(Exploration, null);
            var adapter = new InputCommandAdapter(map, commands, Exploration, true);

            var gamepadOutcome = adapter.Handle(PerformedConfirm(InputDeviceKind.Gamepad));
            var keyboardOutcome = adapter.Handle(PerformedConfirm(InputDeviceKind.KeyboardAndMouse));

            Assert.That(gamepadOutcome, Is.EqualTo(InputDispatchOutcome.CommandSubmitted));
            Assert.That(keyboardOutcome, Is.EqualTo(InputDispatchOutcome.CommandSubmitted));
            Assert.That(commands.Commands, Has.Count.EqualTo(2));
        }

        [Test]
        public void ActiveContextSelectsItsOwnBinding()
        {
            var commands = new RecordingCommandSink();
            var map = new InputCommandMap();
            map.Register(new InputBinding<ExampleCommand>(
                Exploration,
                Confirm,
                InputActionPhase.Performed,
                null,
                inputEvent => new ExampleCommand(InputValue.Axis(0.25f))));
            map.Register(new InputBinding<ExampleCommand>(
                Overlay,
                Confirm,
                InputActionPhase.Performed,
                null,
                inputEvent => new ExampleCommand(InputValue.Axis(0.5f))));
            var adapter = new InputCommandAdapter(map, commands, Exploration, true);

            adapter.Handle(PerformedConfirm(InputDeviceKind.Gamepad));
            adapter.SetActiveContext(Overlay);
            adapter.Handle(PerformedConfirm(InputDeviceKind.Gamepad));

            Assert.That(((ExampleCommand)commands.Commands[0]).Value.Horizontal, Is.EqualTo(0.25f));
            Assert.That(((ExampleCommand)commands.Commands[1]).Value.Horizontal, Is.EqualTo(0.5f));
        }

        [Test]
        public void UnfocusedActionIsDiscardedWithoutReplay()
        {
            var commands = new RecordingCommandSink();
            var adapter = new InputCommandAdapter(CreateMap(Exploration, null), commands, Exploration, false);

            var unfocusedOutcome = adapter.Handle(PerformedConfirm(InputDeviceKind.Gamepad));
            adapter.SetApplicationFocus(true);

            Assert.That(unfocusedOutcome, Is.EqualTo(InputDispatchOutcome.ApplicationUnfocused));
            Assert.That(commands.Commands, Is.Empty);
        }

        [Test]
        public void InactiveContextDiscardsActionWithoutReplayingWhenRestored()
        {
            var commands = new RecordingCommandSink();
            var adapter = new InputCommandAdapter(CreateMap(Exploration, null), commands, Exploration, true);

            adapter.SetContextActive(false);
            var inactiveOutcome = adapter.Handle(PerformedConfirm(InputDeviceKind.KeyboardAndMouse));
            adapter.SetContextActive(true);

            Assert.That(inactiveOutcome, Is.EqualTo(InputDispatchOutcome.ContextInactive));
            Assert.That(commands.Commands, Is.Empty);
            Assert.That(
                adapter.Handle(PerformedConfirm(InputDeviceKind.KeyboardAndMouse)),
                Is.EqualTo(InputDispatchOutcome.CommandSubmitted));
            Assert.That(commands.Commands, Has.Count.EqualTo(1));
        }

        [Test]
        public void ActionPhaseMustMatchBinding()
        {
            var commands = new RecordingCommandSink();
            var adapter = new InputCommandAdapter(CreateMap(Exploration, null), commands, Exploration, true);

            var outcome = adapter.Handle(new InputActionEvent(
                Confirm,
                InputDeviceKind.Touch,
                InputActionPhase.Began,
                InputValue.Button(true)));

            Assert.That(outcome, Is.EqualTo(InputDispatchOutcome.BindingUnavailable));
            Assert.That(commands.Commands, Is.Empty);
        }

        [Test]
        public void DuplicateRouteIsRejected()
        {
            var map = CreateMap(Exploration, InputDeviceKind.Gamepad);

            Assert.That(
                () => map.Register(new InputBinding<ExampleCommand>(
                    Exploration,
                    Confirm,
                    InputActionPhase.Performed,
                    InputDeviceKind.Gamepad,
                    inputEvent => new ExampleCommand(inputEvent.Value))),
                Throws.InvalidOperationException);
        }

        private static InputCommandMap CreateMap(InputContextId context, InputDeviceKind? device)
        {
            var map = new InputCommandMap();
            map.Register(new InputBinding<ExampleCommand>(
                context,
                Confirm,
                InputActionPhase.Performed,
                device,
                inputEvent => new ExampleCommand(inputEvent.Value)));
            return map;
        }

        private static InputActionEvent PerformedConfirm(InputDeviceKind device)
        {
            return new InputActionEvent(Confirm, device, InputActionPhase.Performed, InputValue.Button(true));
        }

        private sealed class RecordingCommandSink : IInputCommandSink
        {
            public List<ICommand> Commands { get; } = new List<ICommand>();

            public void Submit(ICommand command)
            {
                Commands.Add(command);
            }
        }

        private sealed class ExampleCommand : ICommand
        {
            public ExampleCommand(InputValue value)
            {
                Value = value;
                Metadata = new CommandMetadata(
                    new CommandId(Guid.Empty),
                    new CorrelationId(Guid.Empty),
                    "input",
                    "input-command");
            }

            public CommandMetadata Metadata { get; }

            public InputValue Value { get; }
        }
    }
}
