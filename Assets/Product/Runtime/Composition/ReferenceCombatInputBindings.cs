#nullable enable

using System;
using UnityEngine.InputSystem;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Unity.Input;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatInputBindingService : IDisposable
    {
        public const string OverridesSetting = "input.reference-combat.gameplay.overrides";
        private const string StrikeAction = "strike";
        private const string ActionMapDocument = @"{
            ""maps"": [{
                ""name"": ""gameplay"",
                ""id"": ""b7dc0fd2-69aa-4a13-bddd-a45904fb287d"",
                ""actions"": [{
                    ""name"": ""strike"",
                    ""type"": ""Button"",
                    ""id"": ""f623909b-9e6e-48f8-85ed-9ae220b9c133"",
                    ""expectedControlType"": ""Button""
                }],
                ""bindings"": [{
                    ""id"": ""a2b333c5-dbd0-4801-9105-f5af12dbd0a8"",
                    ""path"": ""<Keyboard>/space"",
                    ""action"": ""strike""
                }, {
                    ""id"": ""2097fdc3-e117-4554-b8f1-1f7c6db6a6aa"",
                    ""path"": ""<Gamepad>/buttonSouth"",
                    ""action"": ""strike""
                }]
            }]
        }";

        private readonly LayeredSettings _settings;
        private InputActionMap? _actionMap;
        private bool _isDisposed;

        public ReferenceCombatInputBindingService(LayeredSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public event Action? BindingsChanged;

        public Exception? LastRestoreFailure { get; private set; }

        public static InputActionMap CreateActionMap()
        {
            var maps = InputActionMap.FromJson(ActionMapDocument);
            if (maps.Length != 1) throw new InvalidOperationException("Reference combat input map document is invalid.");
            return maps[0];
        }

        public void Initialize(InputActionMap actionMap)
        {
            ThrowIfDisposed();
            if (actionMap == null) throw new ArgumentNullException(nameof(actionMap));
            if (_actionMap != null) throw new InvalidOperationException("Reference combat input bindings are already initialized.");
            _actionMap = actionMap;
            if (!_settings.TryGet(OverridesSetting, out var document) || string.IsNullOrWhiteSpace(document)) return;
            try
            {
                actionMap.LoadBindingOverridesFromJson(document);
                LastRestoreFailure = null;
            }
            catch (Exception exception)
            {
                actionMap.RemoveAllBindingOverrides();
                _settings.Update(SettingScope.Device, new System.Collections.Generic.Dictionary<string, string>(), new[] { OverridesSetting });
                LastRestoreFailure = exception;
            }
        }

        public string EffectiveStrikePath(InputDeviceKind device)
        {
            var action = RequireStrikeAction();
            return action.bindings[FindBindingIndex(action, device)].effectivePath;
        }

        public void ApplyStrikeOverride(InputDeviceKind device, string controlPath)
        {
            if (string.IsNullOrWhiteSpace(controlPath) || controlPath[0] != '<')
                throw new ArgumentException("A valid Input System control path is required.", nameof(controlPath));
            var action = RequireStrikeAction();
            action.ApplyBindingOverride(FindBindingIndex(action, device), controlPath);
            Persist();
        }

        public IDisposable BeginStrikeRebind(
            InputDeviceKind device,
            Action<Result<string>> completion)
        {
            if (completion == null) throw new ArgumentNullException(nameof(completion));
            var action = RequireStrikeAction();
            var actionMap = _actionMap!;
            var wasEnabled = actionMap.enabled;
            if (wasEnabled) actionMap.Disable();
            var session = new InteractiveRebindingSession(actionMap, wasEnabled);
            var requiredDevice = BindingDevicePath(device);
            var operation = action.PerformInteractiveRebinding(FindBindingIndex(action, device))
                .WithControlsHavingToMatchPath(requiredDevice)
                .WithCancelingThrough("<Keyboard>/escape")
                .OnComplete(_ =>
                {
                    try
                    {
                        Persist();
                        completion(Result<string>.Success(EffectiveStrikePath(device)));
                    }
                    catch (Exception exception)
                    {
                        completion(Result<string>.Failure(RebindingFailure(exception.Message)));
                    }
                    finally
                    {
                        session.Complete();
                    }
                })
                .OnCancel(_ =>
                {
                    completion(Result<string>.Failure(RebindingCancelled()));
                    session.Complete();
                });
            session.Attach(operation);
            operation.Start();
            return session;
        }

        public void ResetOverrides()
        {
            var actionMap = RequireActionMap();
            actionMap.RemoveAllBindingOverrides();
            _settings.Update(
                SettingScope.Device,
                new System.Collections.Generic.Dictionary<string, string>(),
                new[] { OverridesSetting });
            BindingsChanged?.Invoke();
        }

        public void Dispose()
        {
            _isDisposed = true;
            _actionMap = null;
        }

        private void Persist()
        {
            var actionMap = RequireActionMap();
            _settings.Set(SettingScope.Device, OverridesSetting, actionMap.SaveBindingOverridesAsJson());
            BindingsChanged?.Invoke();
        }

        private InputAction RequireStrikeAction()
        {
            var action = RequireActionMap().FindAction(StrikeAction, true);
            return action ?? throw new InvalidOperationException("Reference combat strike action is unavailable.");
        }

        private InputActionMap RequireActionMap()
        {
            ThrowIfDisposed();
            return _actionMap ?? throw new InvalidOperationException("Reference combat input bindings are not initialized.");
        }

        private static int FindBindingIndex(InputAction action, InputDeviceKind device)
        {
            var devicePath = BindingDevicePath(device);
            for (var index = 0; index < action.bindings.Count; index++)
            {
                if (action.bindings[index].path.StartsWith(devicePath, StringComparison.OrdinalIgnoreCase)) return index;
            }

            throw new InvalidOperationException("Reference combat has no binding for the requested device.");
        }

        private static string BindingDevicePath(InputDeviceKind device)
        {
            switch (device)
            {
                case InputDeviceKind.KeyboardAndMouse:
                    return "<Keyboard>";
                case InputDeviceKind.Gamepad:
                    return "<Gamepad>";
                default:
                    throw new ArgumentOutOfRangeException(nameof(device), "Reference combat supports keyboard and gamepad rebinding.");
            }
        }

        private static Error RebindingCancelled() => new Error(
            "input.rebinding.cancelled",
            ErrorCategory.Unavailable,
            "Input rebinding was cancelled.",
            true);

        private static Error RebindingFailure(string message) => new Error(
            "input.rebinding.failed",
            ErrorCategory.Internal,
            "Input rebinding failed: " + message,
            true);

        private void ThrowIfDisposed()
        {
            if (_isDisposed) throw new ObjectDisposedException(nameof(ReferenceCombatInputBindingService));
        }

        private sealed class InteractiveRebindingSession : IDisposable
        {
            private readonly InputActionMap _actionMap;
            private readonly bool _restoreEnabled;
            private InputActionRebindingExtensions.RebindingOperation? _operation;
            private bool _isComplete;

            public InteractiveRebindingSession(InputActionMap actionMap, bool restoreEnabled)
            {
                _actionMap = actionMap;
                _restoreEnabled = restoreEnabled;
            }

            public void Attach(InputActionRebindingExtensions.RebindingOperation operation)
            {
                _operation = operation ?? throw new ArgumentNullException(nameof(operation));
            }

            public void Complete()
            {
                if (_isComplete) return;
                _isComplete = true;
                _operation?.Dispose();
                _operation = null;
                if (_restoreEnabled) _actionMap.Enable();
            }

            public void Dispose()
            {
                if (_isComplete) return;
                _operation?.Cancel();
                Complete();
            }
        }
    }
}
