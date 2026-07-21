#nullable enable

using System;
using System.Collections.Generic;
using RTLTMPro;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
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
    public sealed class ReferenceCombatOverviewUGUIScreenFactory : IUGUIScreenFactory, IDisposable
    {
        public static UIScreenKey OverviewScreen { get; } = new UIScreenKey("reference-combat.overview");

        private static readonly Color PageBackground = new Color32(20, 24, 27, 255);
        private static readonly Color Surface = new Color32(35, 42, 46, 255);
        private static readonly Color Primary = new Color32(25, 156, 125, 255);
        private static readonly Color Focused = new Color32(255, 201, 71, 255);
        private static readonly Color TextPrimary = new Color32(245, 247, 248, 255);
        private static readonly Color TextSecondary = new Color32(194, 204, 209, 255);

        private readonly ReferenceCombatOverviewPageViewModel _viewModel;
        private readonly LocalizationSession _localization;
        private readonly AccessibilityPolicy _accessibility;
        private readonly TMPFontResolver _fontResolver = new TMPFontResolver();

        public ReferenceCombatOverviewUGUIScreenFactory(
            ReferenceCombatOverviewPageViewModel viewModel,
            LocalizationSession localization,
            AccessibilityPolicy accessibility)
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            _localization = localization ?? throw new ArgumentNullException(nameof(localization));
            _accessibility = accessibility ?? throw new ArgumentNullException(nameof(accessibility));
        }

        public UIScreenKey Screen => OverviewScreen;

        public Result<IUIScreenLease> Open(UIScreenRequest request, UIScreenScope scope)
        {
            if (!(request.BindingContext is ReferenceCombatOverviewPageViewModel viewModel)
                || !ReferenceEquals(viewModel, _viewModel))
            {
                return Result<IUIScreenLease>.Failure(UIRouterErrors.OpenFailed(
                    request.Screen,
                    "Reference combat overview requires its registered view model."));
            }

            var root = new GameObject("Reference Combat UGUI Page", typeof(RectTransform));
            try
            {
                var binding = scope.Own(new BindingScope());
                var page = BuildPage(root, binding);
                scope.Own(viewModel.Combatants.Observe(page.ApplyCombatantChange, publishCurrent: true));
                scope.Own(viewModel.Selection.Observe(page.ApplySelection));
                scope.Own(viewModel.OpenDetailsCommand.ObserveCanExecute(
                    canExecute =>
                    {
                        if (!viewModel.OpenDetailsCommand.IsExecuting || canExecute)
                        {
                            page.SetOpenDetailsInteractable(canExecute);
                        }
                    }));
                scope.Own(new CallbackSubscription(
                    subscribe: () => _localization.Changed += page.RenderLocalizedContent,
                    unsubscribe: () => _localization.Changed -= page.RenderLocalizedContent));
                page.RenderLocalizedContent();
                return Result<IUIScreenLease>.Success(new UGUIScreenLease(
                    request.Screen,
                    root,
                    page.DefaultFocus));
            }
            catch
            {
                UnityEngine.Object.Destroy(root);
                throw;
            }
        }

        public void Dispose()
        {
            _fontResolver.Dispose();
        }

        private PageElements BuildPage(GameObject root, BindingScope binding)
        {
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            root.AddComponent<CanvasGroup>();

            var rootRect = (RectTransform)root.transform;
            Stretch(rootRect);
            var background = root.AddComponent<Image>();
            background.color = PageBackground;

            var safeArea = CreateObject("Safe Area", root.transform);
            Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaLayout>();

            var content = CreateObject("Overview Content", safeArea);
            SetContentBounds(content, rightToLeft: false);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 20f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandHeight = false;

            var title = CreateText("Title", content, 44f, FontStyles.Bold, TextPrimary);
            var subtitle = CreateText("Summary", content, 25f, FontStyles.Normal, TextSecondary);
            subtitle.enableWordWrapping = true;
            subtitle.overflowMode = TextOverflowModes.Overflow;
            subtitle.GetComponent<LayoutElement>().preferredHeight = -1f;
            var subtitleFitter = subtitle.gameObject.AddComponent<ContentSizeFitter>();
            subtitleFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var localeBar = CreateObject("Locale Choices", content);
            localeBar.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f;
            var localeLayout = localeBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            localeLayout.spacing = 12f;
            localeLayout.childControlWidth = true;
            localeLayout.childForceExpandWidth = false;
            localeLayout.childAlignment = TextAnchor.MiddleLeft;
            var english = CreateButton("English Locale", localeBar, 220f);
            var arabic = CreateButton("Arabic Locale", localeBar, 220f);

            var combatants = CreateObject("Combatants", content);
            var combatantsLayout = combatants.gameObject.AddComponent<VerticalLayoutGroup>();
            combatantsLayout.spacing = 12f;
            combatantsLayout.childControlWidth = true;
            combatantsLayout.childForceExpandWidth = true;
            combatantsLayout.childControlHeight = false;
            combatantsLayout.childForceExpandHeight = false;
            combatants.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var strike = CreateButton("Open Combatant Details", content, 420f);
            strike.GetComponent<LayoutElement>().preferredHeight = 72f;
            var motionNotice = CreateText("Motion Policy", content, 20f, FontStyles.Normal, TextSecondary);

            var page = new PageElements(
                this,
                content,
                title,
                subtitle,
                english,
                arabic,
                combatants,
                strike,
                motionNotice);
            english.onClick.AddListener(page.SelectEnglish);
            arabic.onClick.AddListener(page.SelectArabic);
            strike.onClick.AddListener(page.ExecuteOpenDetails);
            binding.Lifetime.Register(() => english.onClick.RemoveListener(page.SelectEnglish));
            binding.Lifetime.Register(() => arabic.onClick.RemoveListener(page.SelectArabic));
            binding.Lifetime.Register(() => strike.onClick.RemoveListener(page.ExecuteOpenDetails));
            return page;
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
            text.margin = new Vector4(4f, 2f, 4f, 2f);
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = fontSize * 1.45f;
            return text;
        }

        private Button CreateButton(string name, Transform parent, float width)
        {
            var rect = CreateObject(name, parent);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Surface;
            var button = rect.gameObject.AddComponent<Button>();
            var colors = button.colors;
            colors.normalColor = Surface;
            colors.highlightedColor = new Color32(48, 60, 65, 255);
            colors.selectedColor = Focused;
            colors.pressedColor = Primary;
            colors.disabledColor = new Color32(54, 59, 61, 160);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = _accessibility.ReduceMotion ? 0f : 0.16f;
            button.colors = colors;
            button.transition = Selectable.Transition.ColorTint;
            var element = rect.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = 56f;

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

        private LocalizedText Resolve(string key, string fallback, params LocalizationArgument[] arguments)
        {
            return _localization.Resolve(new LocalizationRequest(
                new LocalizationKey(key),
                arguments,
                fallback));
        }

        private sealed class PageElements
        {
            private readonly ReferenceCombatOverviewUGUIScreenFactory _owner;
            private readonly RectTransform _content;
            private readonly TMP_Text _title;
            private readonly TMP_Text _subtitle;
            private readonly Button _english;
            private readonly Button _arabic;
            private readonly RectTransform _combatants;
            private readonly Button _strike;
            private readonly TMP_Text _motionNotice;
            private readonly List<CombatantOverview> _combatantItems = new List<CombatantOverview>();
            private readonly List<Button> _combatantRows = new List<Button>();

            public PageElements(
                ReferenceCombatOverviewUGUIScreenFactory owner,
                RectTransform content,
                TMP_Text title,
                TMP_Text subtitle,
                Button english,
                Button arabic,
                RectTransform combatants,
                Button strike,
                TMP_Text motionNotice)
            {
                _owner = owner;
                _content = content;
                _title = title;
                _subtitle = subtitle;
                _english = english;
                _arabic = arabic;
                _combatants = combatants;
                _strike = strike;
                _motionNotice = motionNotice;
            }

            public GameObject DefaultFocus => _english.gameObject;

            public void RenderLocalizedContent()
            {
                var title = _owner.Resolve("reference-combat.overview.title", "Reference Combat");
                var subtitle = _owner.Resolve(
                    "reference-combat.overview.summary",
                    "Choose a target, review current health, and issue a strike. This deliberately expansive summary validates readable wrapping on compact displays and within protected screen areas.");
                ApplyText(_title, title);
                ApplyText(_subtitle, subtitle);
                SetLabel(_english, _owner.Resolve("locale.english", "English"));
                SetLabel(_arabic, _owner.Resolve("locale.arabic", "Arabic"));
                SetLabel(
                    _strike,
                    _owner.Resolve("reference-combat.overview.details", "View selected combatant"));
                ApplyText(
                    _motionNotice,
                    _owner.Resolve(
                        _owner._accessibility.ReduceMotion
                            ? "accessibility.motion.reduced"
                            : "accessibility.motion.standard",
                        _owner._accessibility.ReduceMotion ? "Reduced motion" : "Standard motion"));
                ApplyDirection(title.Profile);
                RefreshCombatantRows();
            }

            public void ApplyCombatantChange(BindableListChange<CombatantOverview> change)
            {
                switch (change.Kind)
                {
                    case BindableListChangeKind.Add:
                        _combatantItems.Insert(change.Index, change.NewValue);
                        _combatantRows.Insert(change.Index, CreateCombatantRow(change.NewValue));
                        break;
                    case BindableListChangeKind.Remove:
                        _combatantItems.RemoveAt(change.Index);
                        var removed = _combatantRows[change.Index];
                        _combatantRows.RemoveAt(change.Index);
                        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == removed.gameObject)
                        {
                            EventSystem.current.SetSelectedGameObject(DefaultFocus);
                        }
                        UnityEngine.Object.Destroy(removed.gameObject);
                        break;
                    case BindableListChangeKind.Move:
                        var item = _combatantItems[change.OldIndex];
                        var row = _combatantRows[change.OldIndex];
                        _combatantItems.RemoveAt(change.OldIndex);
                        _combatantRows.RemoveAt(change.OldIndex);
                        _combatantItems.Insert(change.Index, item);
                        _combatantRows.Insert(change.Index, row);
                        row.transform.SetSiblingIndex(change.Index);
                        break;
                    case BindableListChangeKind.Replace:
                        _combatantItems[change.Index] = change.NewValue;
                        RenderCombatantRow(_combatantRows[change.Index], change.NewValue);
                        break;
                    case BindableListChangeKind.Reset:
                        ResetCombatantRows(change.Snapshot ?? Array.Empty<CombatantOverview>());
                        break;
                }
            }

            public void ApplySelection(CombatantSelection selection)
            {
                for (var index = 0; index < _combatantItems.Count; index++)
                {
                    var combatant = _combatantItems[index];
                    var selected = selection.Target.HasValue && combatant.CombatantId.Equals(selection.Target.Value);
                    if (combatant.IsSelected != selected)
                    {
                        combatant = new CombatantOverview(combatant.CombatantId, combatant.Health, combatant.IsAttacker, selected);
                        _combatantItems[index] = combatant;
                        RenderCombatantRow(_combatantRows[index], combatant);
                    }
                }
            }

            public void SetOpenDetailsInteractable(bool canExecute) => _strike.interactable = canExecute;

            public void ExecuteOpenDetails() => _ = _owner._viewModel.OpenDetailsCommand.ExecuteAsync();

            public void SelectEnglish()
            {
                SetLocale("en-US");
            }

            public void SelectArabic()
            {
                SetLocale("ar");
            }

            private void ResetCombatantRows(IReadOnlyList<CombatantOverview> combatants)
            {
                foreach (var row in _combatantRows)
                {
                    UnityEngine.Object.Destroy(row.gameObject);
                }

                _combatantRows.Clear();
                _combatantItems.Clear();
                foreach (var combatant in combatants)
                {
                    _combatantItems.Add(combatant);
                    _combatantRows.Add(CreateCombatantRow(combatant));
                }
            }

            private Button CreateCombatantRow(CombatantOverview combatant)
            {
                var row = _owner.CreateButton("Combatant", _combatants, 720f);
                var target = combatant.CombatantId;
                row.onClick.AddListener(() => _owner._viewModel.SelectTarget(target));
                RenderCombatantRow(row, combatant);
                return row;
            }

            private void RefreshCombatantRows()
            {
                foreach (var pair in EnumerateRows())
                {
                    RenderCombatantRow(pair.Row, pair.Combatant);
                }

                ApplyCombatantRowDirection();
            }

            private IEnumerable<(Button Row, CombatantOverview Combatant)> EnumerateRows()
            {
                for (var index = 0; index < _combatantRows.Count; index++)
                {
                    yield return (_combatantRows[index], _combatantItems[index]);
                }
            }

            private void RenderCombatantRow(Button row, CombatantOverview combatant)
            {
                var localized = _owner.Resolve(
                    "reference-combat.combatant",
                    "Combatant {combatant}: {health} health",
                    new LocalizationArgument("combatant", combatant.CombatantId.Value),
                    new LocalizationArgument("health", combatant.Health));
                SetLabel(row, localized);
                var colors = row.colors;
                colors.normalColor = combatant.IsSelected
                    ? Primary
                    : combatant.IsAttacker ? new Color32(52, 68, 75, 255) : Surface;
                row.colors = colors;
                row.interactable = !combatant.IsAttacker;
            }

            private void SetLocale(string locale)
            {
                var requested = new LocaleId(locale);
                if (_owner._localization.Adapter.TryGetProfile(requested, out _))
                {
                    _owner._localization.SetLocale(requested);
                }
            }

            private void ApplyDirection(LocaleTextProfile profile)
            {
                var rtl = profile.WritingDirection == WritingDirection.RightToLeft;
                SetContentBounds(_content, rtl);
                var alignment = rtl ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
                _title.alignment = alignment;
                _subtitle.alignment = alignment;
                _motionNotice.alignment = alignment;
                _content.GetComponent<VerticalLayoutGroup>().childAlignment =
                    rtl ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                _english.transform.parent.GetComponent<HorizontalLayoutGroup>().reverseArrangement = rtl;
                ApplyCombatantRowDirection();
            }

            private void ApplyCombatantRowDirection()
            {
                var rtl = _owner._localization.Adapter.TryGetProfile(
                    _owner._localization.Locale,
                    out var profile)
                    && profile.WritingDirection == WritingDirection.RightToLeft;
                for (var index = 0; index < _combatantRows.Count; index++)
                {
                    var siblingIndex = rtl ? _combatantRows.Count - index - 1 : index;
                    _combatantRows[index].transform.SetSiblingIndex(siblingIndex);
                }
            }

            private void ApplyText(TMP_Text target, LocalizedText localized)
            {
                target.font = _owner._fontResolver.Resolve(localized.Profile);
                target.enableWordWrapping = localized.Profile.Wrapping != TextWrappingPreference.Character;
                if (target is RTLTextMeshPro shapedText)
                {
                    shapedText.Farsi = false;
                    shapedText.ForceFix = localized.Profile.RequiresContextualShaping;
                    shapedText.text = localized.Value;
                }
                else
                {
                    target.text = localized.Value;
                    target.isRightToLeftText = localized.Profile.WritingDirection == WritingDirection.RightToLeft;
                }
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

        private static void SetContentBounds(RectTransform content, bool rightToLeft)
        {
            content.anchorMin = rightToLeft
                ? new Vector2(0.32f, 0.05f)
                : new Vector2(0.06f, 0.05f);
            content.anchorMax = rightToLeft
                ? new Vector2(0.94f, 0.95f)
                : new Vector2(0.68f, 0.95f);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
        }

        private sealed class CallbackSubscription : IDisposable
        {
            private Action? _unsubscribe;

            public CallbackSubscription(Action subscribe, Action unsubscribe)
            {
                _unsubscribe = unsubscribe ?? throw new ArgumentNullException(nameof(unsubscribe));
                (subscribe ?? throw new ArgumentNullException(nameof(subscribe)))();
            }

            public void Dispose()
            {
                System.Threading.Interlocked.Exchange(ref _unsubscribe, null)?.Invoke();
            }
        }
    }
}
