#nullable enable

using System;
using RTLTMPro;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Weave.Accessibility;
using Weave.Binding;
using Weave.Contracts;
using Weave.Kernel;
using Weave.Localization;
using Weave.ReferenceCombat.UI;
using Weave.UI;
using Weave.Unity.UI;

namespace Weave.Product.Composition
{
    public sealed class ReferenceCombatDetailsUGUIScreenFactory : IUGUIScreenFactory, IUGUIViewBinder, IDisposable
    {
        public static UIScreenKey DetailsScreen { get; } = new UIScreenKey("reference-combat.details");

        private static readonly Color PageBackground = new Color32(20, 24, 27, 255);
        private static readonly Color Surface = new Color32(35, 42, 46, 255);
        private static readonly Color Primary = new Color32(25, 156, 125, 255);
        private static readonly Color Focused = new Color32(255, 201, 71, 255);
        private static readonly Color TextPrimary = new Color32(245, 247, 248, 255);
        private static readonly Color TextSecondary = new Color32(194, 204, 209, 255);

        private readonly LocalizationSession _localization;
        private readonly AccessibilityPolicy _accessibility;
        private readonly TMPFontResolver _fontResolver = new TMPFontResolver();

        public ReferenceCombatDetailsUGUIScreenFactory(
            LocalizationSession localization,
            AccessibilityPolicy accessibility)
        {
            _localization = localization ?? throw new ArgumentNullException(nameof(localization));
            _accessibility = accessibility ?? throw new ArgumentNullException(nameof(accessibility));
        }

        public UIScreenKey Screen => DetailsScreen;

        public Result<IUIScreenLease> Open(UIScreenRequest request, UIScreenScope scope)
        {
            var root = new GameObject("Reference Combat Details UGUI Page", typeof(RectTransform));
            try
            {
                var bound = Bind(request, root, scope);
                if (!bound.IsSuccess)
                {
                    UnityEngine.Object.Destroy(root);
                    return Result<IUIScreenLease>.Failure(bound.Error);
                }

                return Result<IUIScreenLease>.Success(new UGUIScreenLease(
                    request.Screen,
                    root,
                    bound.Value.DefaultFocus));
            }
            catch
            {
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        public Result<UGUIViewBinding> Bind(UIScreenRequest request, GameObject root, UIScreenScope scope)
        {
            if (!(request.BindingContext is ReferenceCombatDetailsPageViewModel viewModel))
            {
                return Result<UGUIViewBinding>.Failure(UIRouterErrors.OpenFailed(request.Screen, "Reference combat details requires a details view model."));
            }

            root.name = "Reference Combat Details UGUI Page";
            scope.Own(viewModel);
            var binding = scope.Own(new BindingScope());
            var page = BuildPage(root, binding, viewModel);
            scope.Own(viewModel.Details.Observe(page.RenderSnapshot));
            scope.Own(viewModel.BackCommand.ObserveCanExecute(canExecute =>
            {
                if (!viewModel.BackCommand.IsExecuting || canExecute)
                {
                    page.SetBackInteractable(canExecute);
                }
            }));
            scope.Own(viewModel.RequestStrikeCommand.ObserveCanExecute(canExecute =>
            {
                if (!viewModel.RequestStrikeCommand.IsExecuting || canExecute)
                {
                    page.SetStrikeInteractable(canExecute);
                }
            }));
            scope.Own(new CallbackSubscription(
                subscribe: () => _localization.Changed += page.RenderLocalizedContent,
                unsubscribe: () => _localization.Changed -= page.RenderLocalizedContent));
            page.RenderLocalizedContent();
            return Result<UGUIViewBinding>.Success(new UGUIViewBinding(UIScreenPresentation.Page, page.DefaultFocus));
        }

        public void Dispose()
        {
            _fontResolver.Dispose();
        }

        private PageElements BuildPage(
            GameObject root,
            BindingScope binding,
            ReferenceCombatDetailsPageViewModel viewModel)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 60;
            ConfigureCanvas(root);
            var background = root.AddComponent<Image>();
            background.color = PageBackground;

            var safeArea = CreateObject("Safe Area", root.transform);
            Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaLayout>();

            var content = CreateObject("Details Content", safeArea);
            SetContentBounds(content, rightToLeft: false);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 22f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;

            var title = CreateText("Title", content, 44f, FontStyles.Bold, TextPrimary);
            var identity = CreateText("Combatant Identity", content, 30f, FontStyles.Bold, TextPrimary);
            var health = CreateText("Combatant Health", content, 27f, FontStyles.Normal, TextSecondary);
            var availability = CreateText("Combatant Availability", content, 23f, FontStyles.Normal, TextSecondary);
            var actions = CreateObject("Details Actions", content);
            actions.gameObject.AddComponent<LayoutElement>().preferredHeight = 72f;
            var actionsLayout = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            actionsLayout.spacing = 16f;
            actionsLayout.childControlWidth = true;
            actionsLayout.childForceExpandWidth = false;
            actionsLayout.childAlignment = TextAnchor.MiddleLeft;
            var back = CreateButton("Back", actions, 260f);
            var strike = CreateButton("Open Strike Confirmation", actions, 440f);
            var motionNotice = CreateText("Motion Policy", content, 20f, FontStyles.Normal, TextSecondary);

            var page = new PageElements(
                this,
                viewModel,
                content,
                title,
                identity,
                health,
                availability,
                actions,
                back,
                strike,
                motionNotice);
            back.onClick.AddListener(page.RequestBack);
            strike.onClick.AddListener(page.RequestStrikeConfirmation);
            binding.Lifetime.Register(() => back.onClick.RemoveListener(page.RequestBack));
            binding.Lifetime.Register(() => strike.onClick.RemoveListener(page.RequestStrikeConfirmation));
            BindCancel(back, page.RequestBack, binding);
            BindCancel(strike, page.RequestBack, binding);
            return page;
        }

        private static void ConfigureCanvas(GameObject root)
        {
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<CanvasGroup>();
            Stretch((RectTransform)root.transform);
        }

        private TMP_Text CreateText(
            string name,
            Transform parent,
            float fontSize,
            FontStyles fontStyle,
            Color color)
        {
            var rect = CreateObject(name, parent);
            var text = rect.gameObject.AddComponent<RTLTextMeshPro>();
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.color = color;
            text.raycastTarget = false;
            text.enableWordWrapping = true;
            text.margin = new Vector4(4f, 2f, 4f, 2f);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = fontSize * 1.55f;
            return text;
        }

        private Button CreateButton(string name, Transform parent, float width)
        {
            var rect = CreateObject(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Surface;
            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Surface;
            colors.highlightedColor = new Color32(48, 60, 65, 255);
            colors.selectedColor = Focused;
            colors.pressedColor = Primary;
            colors.disabledColor = new Color32(54, 59, 61, 160);
            colors.fadeDuration = _accessibility.ReduceMotion ? 0f : 0.16f;
            button.colors = colors;
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = 64f;
            var labelRect = CreateObject("Label", rect);
            Stretch(labelRect, new Vector2(18f, 8f), new Vector2(-18f, -8f));
            var label = labelRect.gameObject.AddComponent<RTLTextMeshPro>();
            label.fontSize = 23f;
            label.fontStyle = FontStyles.Bold;
            label.color = TextPrimary;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = true;
            label.raycastTarget = false;
            return button;
        }

        private LocalizedText Resolve(string key, string fallback, params LocalizationArgument[] arguments)
        {
            return _localization.Resolve(new LocalizationRequest(
                new LocalizationKey(key),
                arguments,
                fallback));
        }

        private sealed class PageElements
        {
            private readonly ReferenceCombatDetailsUGUIScreenFactory _owner;
            private readonly ReferenceCombatDetailsPageViewModel _viewModel;
            private readonly RectTransform _content;
            private readonly TMP_Text _title;
            private readonly TMP_Text _identity;
            private readonly TMP_Text _health;
            private readonly TMP_Text _availability;
            private readonly RectTransform _actions;
            private readonly Button _back;
            private readonly Button _strike;
            private readonly TMP_Text _motionNotice;
            private CombatantDetailsSnapshot? _snapshot;

            public PageElements(
                ReferenceCombatDetailsUGUIScreenFactory owner,
                ReferenceCombatDetailsPageViewModel viewModel,
                RectTransform content,
                TMP_Text title,
                TMP_Text identity,
                TMP_Text health,
                TMP_Text availability,
                RectTransform actions,
                Button back,
                Button strike,
                TMP_Text motionNotice)
            {
                _owner = owner;
                _viewModel = viewModel;
                _content = content;
                _title = title;
                _identity = identity;
                _health = health;
                _availability = availability;
                _actions = actions;
                _back = back;
                _strike = strike;
                _motionNotice = motionNotice;
            }

            public GameObject DefaultFocus => _back.gameObject;

            public void RenderLocalizedContent()
            {
                var title = _owner.Resolve("reference-combat.details.title", "Combatant details");
                ApplyText(_title, title);
                SetLabel(_back, _owner.Resolve("navigation.back", "Back"));
                SetLabel(
                    _strike,
                    _owner.Resolve("reference-combat.details.strike", "Review strike"));
                ApplyText(
                    _motionNotice,
                    _owner.Resolve(
                        _owner._accessibility.ReduceMotion
                            ? "accessibility.motion.reduced"
                            : "accessibility.motion.standard",
                        _owner._accessibility.ReduceMotion ? "Reduced motion" : "Standard motion"));
                ApplyDirection(title.Profile);
                if (_snapshot != null)
                {
                    RenderSnapshot(_snapshot);
                }
            }

            public void RenderSnapshot(CombatantDetailsSnapshot snapshot)
            {
                _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
                ApplyText(
                    _identity,
                    _owner.Resolve(
                        "reference-combat.details.identity",
                        "Combatant {combatant}",
                        new LocalizationArgument("combatant", snapshot.CombatantId.Value)));
                ApplyText(
                    _health,
                    _owner.Resolve(
                        "reference-combat.details.health",
                        "Current health: {health}",
                        new LocalizationArgument("health", snapshot.Health)));
                ApplyText(
                    _availability,
                    snapshot.IsAvailable
                        ? _owner.Resolve("reference-combat.details.available", "Available for combat")
                        : _owner.Resolve("reference-combat.details.unavailable", "Combatant unavailable"));
                _strike.interactable = snapshot.CanRequestStrike;
            }

            public void RequestBack()
            {
                _ = _viewModel.BackCommand.ExecuteAsync();
            }

            public void RequestStrikeConfirmation()
            {
                _ = _viewModel.RequestStrikeCommand.ExecuteAsync();
            }

            public void SetBackInteractable(bool canExecute) => _back.interactable = canExecute;

            public void SetStrikeInteractable(bool canExecute) => _strike.interactable = canExecute;

            private void ApplyDirection(LocaleTextProfile profile)
            {
                var rtl = profile.WritingDirection == WritingDirection.RightToLeft;
                SetContentBounds(_content, rtl);
                var alignment = rtl ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
                _title.alignment = alignment;
                _identity.alignment = alignment;
                _health.alignment = alignment;
                _availability.alignment = alignment;
                _motionNotice.alignment = alignment;
                _content.GetComponent<VerticalLayoutGroup>().childAlignment =
                    rtl ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                _actions.GetComponent<HorizontalLayoutGroup>().reverseArrangement = rtl;
            }

            private void ApplyText(TMP_Text target, LocalizedText localized)
            {
                target.font = _owner._fontResolver.Resolve(localized.Profile);
                target.enableWordWrapping = localized.Profile.Wrapping != TextWrappingPreference.Character;
                var shapedText = (RTLTextMeshPro)target;
                shapedText.Farsi = false;
                shapedText.ForceFix = localized.Profile.RequiresContextualShaping;
                shapedText.text = localized.Value;
            }

            private void SetLabel(Button button, LocalizedText localized)
            {
                var label = button.GetComponentInChildren<TMP_Text>();
                ApplyText(label, localized);
                label.alignment = localized.Profile.WritingDirection == WritingDirection.RightToLeft
                    ? TextAlignmentOptions.MidlineRight
                    : TextAlignmentOptions.MidlineLeft;
            }
        }

        private static RectTransform CreateObject(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)gameObject.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(
            RectTransform rect,
            Vector2? offsetMin = null,
            Vector2? offsetMax = null)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin ?? Vector2.zero;
            rect.offsetMax = offsetMax ?? Vector2.zero;
        }

        private static void BindCancel(Button button, Action callback, BindingScope binding)
        {
            var input = button.gameObject.AddComponent<ReferenceCombatCancelInputHandler>();
            input.Callback = callback;
            binding.Lifetime.Register(() => input.Callback = null);
        }

        private static void SetContentBounds(RectTransform content, bool rightToLeft)
        {
            content.anchorMin = rightToLeft
                ? new Vector2(0.30f, 0.10f)
                : new Vector2(0.08f, 0.10f);
            content.anchorMax = rightToLeft
                ? new Vector2(0.92f, 0.90f)
                : new Vector2(0.70f, 0.90f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
        }
    }

    public sealed class ReferenceCombatStrikeConfirmationUGUIScreenFactory : IUGUIScreenFactory, IUGUIViewBinder, IDisposable
    {
        public static UIScreenKey ConfirmationScreen { get; } =
            new UIScreenKey("reference-combat.strike-confirmation");

        private static readonly Color Scrim = new Color32(5, 8, 10, 190);
        private static readonly Color Surface = new Color32(35, 42, 46, 255);
        private static readonly Color Primary = new Color32(25, 156, 125, 255);
        private static readonly Color Focused = new Color32(255, 201, 71, 255);
        private static readonly Color TextPrimary = new Color32(245, 247, 248, 255);
        private static readonly Color TextSecondary = new Color32(194, 204, 209, 255);

        private readonly LocalizationSession _localization;
        private readonly AccessibilityPolicy _accessibility;
        private readonly TMPFontResolver _fontResolver = new TMPFontResolver();

        public ReferenceCombatStrikeConfirmationUGUIScreenFactory(
            LocalizationSession localization,
            AccessibilityPolicy accessibility)
        {
            _localization = localization ?? throw new ArgumentNullException(nameof(localization));
            _accessibility = accessibility ?? throw new ArgumentNullException(nameof(accessibility));
        }

        public UIScreenKey Screen => ConfirmationScreen;

        public Result<IUIScreenLease> Open(UIScreenRequest request, UIScreenScope scope)
        {
            var root = new GameObject("Reference Combat Strike Confirmation UGUI Modal", typeof(RectTransform));
            try
            {
                var bound = Bind(request, root, scope);
                if (!bound.IsSuccess)
                {
                    UnityEngine.Object.Destroy(root);
                    return Result<IUIScreenLease>.Failure(bound.Error);
                }

                return Result<IUIScreenLease>.Success(new UGUIScreenLease(
                    request.Screen,
                    root,
                    bound.Value.DefaultFocus));
            }
            catch
            {
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        public Result<UGUIViewBinding> Bind(UIScreenRequest request, GameObject root, UIScreenScope scope)
        {
            if (!(request.BindingContext is StrikeConfirmationViewModel viewModel))
            {
                return Result<UGUIViewBinding>.Failure(UIRouterErrors.OpenFailed(request.Screen, "Reference combat confirmation requires a confirmation view model."));
            }

            root.name = "Reference Combat Strike Confirmation UGUI Modal";
            scope.Own(viewModel);
            var binding = scope.Own(new BindingScope());
            var modal = BuildModal(root, binding, viewModel);
            scope.Own(viewModel.CancelCommand.ObserveCanExecute(canExecute =>
            {
                if (!viewModel.CancelCommand.IsExecuting || canExecute)
                {
                    modal.SetCancelInteractable(canExecute);
                }
            }));
            scope.Own(viewModel.ConfirmCommand.ObserveCanExecute(canExecute =>
            {
                if (!viewModel.ConfirmCommand.IsExecuting || canExecute)
                {
                    modal.SetConfirmInteractable(canExecute);
                }
            }));
            scope.Own(new CallbackSubscription(
                subscribe: () => _localization.Changed += modal.RenderLocalizedContent,
                unsubscribe: () => _localization.Changed -= modal.RenderLocalizedContent));
            modal.RenderLocalizedContent();
            return Result<UGUIViewBinding>.Success(new UGUIViewBinding(UIScreenPresentation.Modal, modal.DefaultFocus));
        }

        public void Dispose()
        {
            _fontResolver.Dispose();
        }

        private ModalElements BuildModal(
            GameObject root,
            BindingScope binding,
            StrikeConfirmationViewModel viewModel)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<CanvasGroup>();
            Stretch((RectTransform)root.transform);
            var blocker = root.AddComponent<Image>();
            blocker.color = Scrim;
            blocker.raycastTarget = true;

            var safeArea = CreateObject("Safe Area", root.transform);
            Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaLayout>();
            var panel = CreateObject("Confirmation Panel", safeArea);
            panel.anchorMin = new Vector2(0.24f, 0.28f);
            panel.anchorMax = new Vector2(0.76f, 0.72f);
            panel.offsetMin = Vector2.zero;
            panel.offsetMax = Vector2.zero;
            panel.gameObject.AddComponent<Image>().color = Surface;
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(48, 48, 40, 40);
            layout.spacing = 24f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;

            var title = CreateText("Title", panel, 38f, FontStyles.Bold, TextPrimary);
            var prompt = CreateText("Prompt", panel, 25f, FontStyles.Normal, TextSecondary);
            prompt.gameObject.GetComponent<LayoutElement>().preferredHeight = 100f;
            var actions = CreateObject("Confirmation Actions", panel);
            actions.gameObject.AddComponent<LayoutElement>().preferredHeight = 68f;
            var actionLayout = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            actionLayout.spacing = 16f;
            actionLayout.childControlWidth = true;
            actionLayout.childForceExpandWidth = true;
            actionLayout.childAlignment = TextAnchor.MiddleRight;
            var cancel = CreateButton("Cancel", actions);
            var confirm = CreateButton("Confirm Strike", actions);

            var modal = new ModalElements(this, viewModel, panel, title, prompt, actions, cancel, confirm);
            cancel.onClick.AddListener(modal.Cancel);
            confirm.onClick.AddListener(modal.Confirm);
            binding.Lifetime.Register(() => cancel.onClick.RemoveListener(modal.Cancel));
            binding.Lifetime.Register(() => confirm.onClick.RemoveListener(modal.Confirm));
            BindCancel(cancel, modal.Cancel, binding);
            BindCancel(confirm, modal.Cancel, binding);
            return modal;
        }

        private TMP_Text CreateText(
            string name,
            Transform parent,
            float fontSize,
            FontStyles fontStyle,
            Color color)
        {
            var rect = CreateObject(name, parent);
            var text = rect.gameObject.AddComponent<RTLTextMeshPro>();
            text.fontSize = fontSize;
            text.fontStyle = fontStyle;
            text.color = color;
            text.raycastTarget = false;
            text.enableWordWrapping = true;
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = fontSize * 1.55f;
            return text;
        }

        private Button CreateButton(string name, Transform parent)
        {
            var rect = CreateObject(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Surface;
            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Surface;
            colors.highlightedColor = new Color32(48, 60, 65, 255);
            colors.selectedColor = Focused;
            colors.pressedColor = Primary;
            colors.disabledColor = new Color32(54, 59, 61, 160);
            colors.fadeDuration = _accessibility.ReduceMotion ? 0f : 0.16f;
            button.colors = colors;
            var labelRect = CreateObject("Label", rect);
            Stretch(labelRect, new Vector2(18f, 8f), new Vector2(-18f, -8f));
            var label = labelRect.gameObject.AddComponent<RTLTextMeshPro>();
            label.fontSize = 23f;
            label.fontStyle = FontStyles.Bold;
            label.color = TextPrimary;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = true;
            label.raycastTarget = false;
            return button;
        }

        private LocalizedText Resolve(string key, string fallback, params LocalizationArgument[] arguments)
        {
            return _localization.Resolve(new LocalizationRequest(
                new LocalizationKey(key),
                arguments,
                fallback));
        }

        private sealed class ModalElements
        {
            private readonly ReferenceCombatStrikeConfirmationUGUIScreenFactory _owner;
            private readonly StrikeConfirmationViewModel _viewModel;
            private readonly RectTransform _panel;
            private readonly TMP_Text _title;
            private readonly TMP_Text _prompt;
            private readonly RectTransform _actions;
            private readonly Button _cancel;
            private readonly Button _confirm;

            public ModalElements(
                ReferenceCombatStrikeConfirmationUGUIScreenFactory owner,
                StrikeConfirmationViewModel viewModel,
                RectTransform panel,
                TMP_Text title,
                TMP_Text prompt,
                RectTransform actions,
                Button cancel,
                Button confirm)
            {
                _owner = owner;
                _viewModel = viewModel;
                _panel = panel;
                _title = title;
                _prompt = prompt;
                _actions = actions;
                _cancel = cancel;
                _confirm = confirm;
            }

            public GameObject DefaultFocus => _cancel.gameObject;

            public void RenderLocalizedContent()
            {
                var title = _owner.Resolve(
                    "reference-combat.confirmation.title",
                    "Confirm strike");
                ApplyText(_title, title);
                ApplyText(
                    _prompt,
                    _owner.Resolve(
                        "reference-combat.confirmation.prompt",
                        "Strike combatant {target}? This action will be issued immediately after confirmation.",
                        new LocalizationArgument("target", _viewModel.Target.Value)));
                SetLabel(_cancel, _owner.Resolve("dialog.cancel", "Cancel"));
                SetLabel(_confirm, _owner.Resolve("dialog.confirm", "Confirm"));
                ApplyDirection(title.Profile);
            }

            public void Cancel()
            {
                _ = _viewModel.CancelCommand.ExecuteAsync();
            }

            public void Confirm()
            {
                _ = _viewModel.ConfirmCommand.ExecuteAsync();
            }

            public void SetCancelInteractable(bool canExecute) => _cancel.interactable = canExecute;

            public void SetConfirmInteractable(bool canExecute) => _confirm.interactable = canExecute;

            private void ApplyDirection(LocaleTextProfile profile)
            {
                var rtl = profile.WritingDirection == WritingDirection.RightToLeft;
                var alignment = rtl ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
                _title.alignment = alignment;
                _prompt.alignment = alignment;
                _panel.GetComponent<VerticalLayoutGroup>().childAlignment =
                    rtl ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                _actions.GetComponent<HorizontalLayoutGroup>().reverseArrangement = rtl;
            }

            private void ApplyText(TMP_Text target, LocalizedText localized)
            {
                target.font = _owner._fontResolver.Resolve(localized.Profile);
                target.enableWordWrapping = localized.Profile.Wrapping != TextWrappingPreference.Character;
                var shapedText = (RTLTextMeshPro)target;
                shapedText.Farsi = false;
                shapedText.ForceFix = localized.Profile.RequiresContextualShaping;
                shapedText.text = localized.Value;
            }

            private void SetLabel(Button button, LocalizedText localized)
            {
                var label = button.GetComponentInChildren<TMP_Text>();
                ApplyText(label, localized);
                label.alignment = localized.Profile.WritingDirection == WritingDirection.RightToLeft
                    ? TextAlignmentOptions.MidlineRight
                    : TextAlignmentOptions.MidlineLeft;
            }
        }

        private static RectTransform CreateObject(string name, Transform parent)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)gameObject.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(
            RectTransform rect,
            Vector2? offsetMin = null,
            Vector2? offsetMax = null)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin ?? Vector2.zero;
            rect.offsetMax = offsetMax ?? Vector2.zero;
        }

        private static void BindCancel(Button button, Action callback, BindingScope binding)
        {
            var input = button.gameObject.AddComponent<ReferenceCombatCancelInputHandler>();
            input.Callback = callback;
            binding.Lifetime.Register(() => input.Callback = null);
        }
    }

    internal sealed class CallbackSubscription : IDisposable
    {
        private Action? _unsubscribe;

        public CallbackSubscription(Action subscribe, Action unsubscribe)
        {
            _unsubscribe = unsubscribe ?? throw new ArgumentNullException(nameof(unsubscribe));
            (subscribe ?? throw new ArgumentNullException(nameof(subscribe)))();
        }

        public void Dispose()
        {
            var unsubscribe = _unsubscribe;
            _unsubscribe = null;
            unsubscribe?.Invoke();
        }
    }
}
