#nullable enable

using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Weave.Unity.Input
{
    public sealed class InputSystemActionAdapter : MonoBehaviour
    {
        private InputCommandAdapter? _commandAdapter;
        private InputActionMap? _actionMap;
        private bool _listening;

        public void Initialize(
            InputCommandAdapter commandAdapter,
            InputActionMap actionMap,
            InputContextId context)
        {
            if (_commandAdapter != null)
            {
                throw new InvalidOperationException("Input System action adapter is already initialized.");
            }

            _commandAdapter = commandAdapter ?? throw new ArgumentNullException(nameof(commandAdapter));
            _actionMap = actionMap ?? throw new ArgumentNullException(nameof(actionMap));
            _commandAdapter.SetActiveContext(context);
            _commandAdapter.SetApplicationFocus(Application.isFocused);

            if (isActiveAndEnabled)
            {
                StartListening();
            }
        }

        public void SetActiveContext(InputActionMap actionMap, InputContextId context)
        {
            if (_commandAdapter == null)
            {
                throw new InvalidOperationException("Input System action adapter is not initialized.");
            }

            if (actionMap == null)
            {
                throw new ArgumentNullException(nameof(actionMap));
            }

            StopListening();
            _actionMap = actionMap;
            _commandAdapter.SetActiveContext(context);

            if (isActiveAndEnabled)
            {
                StartListening();
            }
        }

        private void OnEnable()
        {
            StartListening();
        }

        private void OnDisable()
        {
            StopListening();
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        public void Shutdown()
        {
            StopListening();
            _commandAdapter = null;
            _actionMap = null;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            _commandAdapter?.SetApplicationFocus(hasFocus);
        }

        private void StartListening()
        {
            if (_listening || _commandAdapter == null || _actionMap == null)
            {
                return;
            }

            foreach (var action in _actionMap.actions)
            {
                action.started += HandleAction;
                action.performed += HandleAction;
                action.canceled += HandleAction;
            }

            _actionMap.Enable();
            _listening = true;
        }

        private void StopListening()
        {
            if (!_listening || _actionMap == null)
            {
                return;
            }

            foreach (var action in _actionMap.actions)
            {
                action.started -= HandleAction;
                action.performed -= HandleAction;
                action.canceled -= HandleAction;
            }

            _actionMap.Disable();
            _listening = false;
        }

        private void HandleAction(InputAction.CallbackContext callbackContext)
        {
            if (_commandAdapter == null)
            {
                return;
            }

            var inputEvent = new InputActionEvent(
                new InputActionId(callbackContext.action.name),
                ClassifyDevice(callbackContext.control?.device),
                TranslatePhase(callbackContext.phase),
                ReadValue(callbackContext));
            _commandAdapter.Handle(inputEvent);
        }

        private static InputDeviceKind ClassifyDevice(InputDevice? device)
        {
            if (device is Keyboard || device is Mouse)
            {
                return InputDeviceKind.KeyboardAndMouse;
            }

            if (device is Gamepad)
            {
                return InputDeviceKind.Gamepad;
            }

            if (device is Touchscreen)
            {
                return InputDeviceKind.Touch;
            }

            return InputDeviceKind.Unknown;
        }

        private static InputActionPhase TranslatePhase(UnityEngine.InputSystem.InputActionPhase phase)
        {
            switch (phase)
            {
                case UnityEngine.InputSystem.InputActionPhase.Started:
                    return InputActionPhase.Began;
                case UnityEngine.InputSystem.InputActionPhase.Canceled:
                    return InputActionPhase.Ended;
                default:
                    return InputActionPhase.Performed;
            }
        }

        private static InputValue ReadValue(InputAction.CallbackContext callbackContext)
        {
            var valueType = callbackContext.control?.valueType;
            if (valueType == typeof(Vector2))
            {
                var value = callbackContext.ReadValue<Vector2>();
                return new InputValue(value.x, value.y);
            }

            if (valueType == typeof(float))
            {
                return InputValue.Axis(callbackContext.ReadValue<float>());
            }

            return default;
        }
    }
}
