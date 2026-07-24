#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Weave.Editor.Automation.Contracts;
using Weave.Editor.Automation.Core;

namespace Weave.Unity.Editor.Automation
{
    internal static class UnityUguiTmpTools
    {
        private delegate UnityEngine.Object Mutation(JObject payload, Scene scene);

        public static void Register(EditorToolRegistry registry, int mainThreadId)
        {
            Register(registry, mainThreadId, "ugui.ensure-event-system", BaseSchema(false), EnsureEventSystem);
            Register(registry, mainThreadId, "ugui.create-canvas", BaseSchema(true), CreateCanvas);
            Register(registry, mainThreadId, "ugui.create-panel", BaseSchema(true), (p, s) => CreateDefault(p, s, DefaultControls.CreatePanel));
            Register(registry, mainThreadId, "ugui.create-image", BaseSchema(true), CreateImage);
            Register(registry, mainThreadId, "ugui.create-raw-image", BaseSchema(true), CreateRawImage);
            Register(registry, mainThreadId, "ugui.create-button", BaseSchema(true), CreateButton);
            Register(registry, mainThreadId, "ugui.create-toggle", BaseSchema(true), (p, s) => CreateDefault(p, s, DefaultControls.CreateToggle));
            Register(registry, mainThreadId, "ugui.create-slider", BaseSchema(true), (p, s) => CreateDefault(p, s, DefaultControls.CreateSlider));
            Register(registry, mainThreadId, "ugui.create-scrollbar", BaseSchema(true), (p, s) => CreateDefault(p, s, DefaultControls.CreateScrollbar));
            Register(registry, mainThreadId, "ugui.create-scroll-view", BaseSchema(true), (p, s) => CreateDefault(p, s, DefaultControls.CreateScrollView));
            Register(registry, mainThreadId, "ugui.create-dropdown", BaseSchema(true), CreateDropdown);
            Register(registry, mainThreadId, "ugui.create-input-field", BaseSchema(true), CreateInputField);
            Register(registry, mainThreadId, "ugui.configure-canvas", ConfigureSchema("\"renderMode\":{\"type\":\"string\"},\"sortingOrder\":{\"type\":\"integer\"}", "\"renderMode\",\"sortingOrder\""), ConfigureCanvas);
            Register(registry, mainThreadId, "ugui.configure-canvas-scaler", ConfigureSchema("\"scaleMode\":{\"type\":\"string\"},\"referenceWidth\":{\"type\":\"number\"},\"referenceHeight\":{\"type\":\"number\"}", "\"scaleMode\",\"referenceWidth\",\"referenceHeight\""), ConfigureCanvasScaler);
            Register(registry, mainThreadId, "ugui.configure-selectable", ConfigureSchema("\"interactable\":{\"type\":\"boolean\"},\"transition\":{\"type\":\"string\"}", "\"interactable\",\"transition\""), ConfigureSelectable);
            Register(registry, mainThreadId, "ugui.set-navigation", ConfigureSchema("\"mode\":{\"type\":\"string\"}", "\"mode\""), SetNavigation);
            Register(registry, mainThreadId, "ugui.set-graphic-raycast", ConfigureSchema("\"raycastTarget\":{\"type\":\"boolean\"}", "\"raycastTarget\""), SetGraphicRaycast);
            Register(registry, mainThreadId, "ugui.configure-layout-group", ConfigureSchema("\"kind\":{\"enum\":[\"Horizontal\",\"Vertical\",\"Grid\"]},\"spacing\":{\"type\":\"number\"}", "\"kind\",\"spacing\""), ConfigureLayoutGroup);
            Register(registry, mainThreadId, "ugui.configure-layout-element", ConfigureSchema("\"minWidth\":{\"type\":\"number\"},\"minHeight\":{\"type\":\"number\"},\"preferredWidth\":{\"type\":\"number\"},\"preferredHeight\":{\"type\":\"number\"},\"flexibleWidth\":{\"type\":\"number\"},\"flexibleHeight\":{\"type\":\"number\"}", "\"minWidth\",\"minHeight\",\"preferredWidth\",\"preferredHeight\",\"flexibleWidth\",\"flexibleHeight\""), ConfigureLayoutElement);
            Register(registry, mainThreadId, "ugui.configure-content-size-fitter", ConfigureSchema("\"horizontalFit\":{\"type\":\"string\"},\"verticalFit\":{\"type\":\"string\"}", "\"horizontalFit\",\"verticalFit\""), ConfigureContentSizeFitter);
            Register(registry, mainThreadId, "ugui.configure-aspect-ratio-fitter", ConfigureSchema("\"aspectMode\":{\"type\":\"string\"},\"aspectRatio\":{\"type\":\"number\",\"exclusiveMinimum\":0}", "\"aspectMode\",\"aspectRatio\""), ConfigureAspectRatioFitter);
            Register(registry, mainThreadId, "ugui.configure-mask", ConfigureSchema("\"kind\":{\"enum\":[\"Mask\",\"RectMask2D\"]},\"showMaskGraphic\":{\"type\":\"boolean\"}", "\"kind\",\"showMaskGraphic\""), ConfigureMask);
            Register(registry, mainThreadId, "ugui.configure-scroll-rect", ConfigureSchema("\"horizontal\":{\"type\":\"boolean\"},\"vertical\":{\"type\":\"boolean\"},\"inertia\":{\"type\":\"boolean\"},\"elasticity\":{\"type\":\"number\",\"minimum\":0}", "\"horizontal\",\"vertical\",\"inertia\",\"elasticity\""), ConfigureScrollRect);
            Register(registry, mainThreadId, "tmp.create-text", BaseSchema(true, "text"), CreateText);
            Register(registry, mainThreadId, "tmp.set-content", TargetSchema("text", "{\"type\":\"string\"}"), SetTextContent);
            Register(registry, mainThreadId, "tmp.set-style", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"fontSize\":{\"type\":\"number\",\"exclusiveMinimum\":0},\"alignment\":{\"type\":\"string\"},\"color\":{\"type\":\"object\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"fontSize\",\"alignment\",\"color\"],\"additionalProperties\":false}", SetTextStyle);
            Register(registry, mainThreadId, "tmp.set-layout", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"wordWrapping\":{\"type\":\"boolean\"},\"autoSize\":{\"type\":\"boolean\"},\"fontSizeMin\":{\"type\":\"number\"},\"fontSizeMax\":{\"type\":\"number\"}},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"wordWrapping\",\"autoSize\",\"fontSizeMin\",\"fontSizeMax\"],\"additionalProperties\":false}", SetTextLayout);
            Register(registry, mainThreadId, "tmp.set-overflow", TargetSchema("overflow", "{\"type\":\"string\"}"), SetTextOverflow);
            Register(registry, mainThreadId, "tmp.set-font", TargetSchema("fontAssetGuid", "{\"type\":\"string\"}"), SetTextFont);
            registry.Register(new UnityMainThreadTool(new LayoutValidatorTool(), mainThreadId));
        }

        private static void Register(EditorToolRegistry registry, int mainThreadId, string id, string schema, Mutation mutation) => registry.Register(new UnityMainThreadTool(new Tool(id, schema, mutation), mainThreadId));
        private static string BaseSchema(bool parent, string? extra = null)
        {
            var parentProperty = parent ? ",\"parentGlobalObjectId\":{\"type\":[\"string\",\"null\"]}" : string.Empty;
            var extraProperty = extra == null ? string.Empty : ",\"" + extra + "\":{\"type\":\"string\"}";
            var extraRequired = extra == null ? string.Empty : ",\"" + extra + "\"";
            return "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"name\":{\"type\":\"string\"}" + parentProperty + extraProperty + "},\"required\":[\"sceneGuid\",\"expectedRevision\",\"name\"" + extraRequired + "],\"additionalProperties\":false}";
        }
        private static string TargetSchema(string field, string fieldSchema) => "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"},\"" + field + "\":" + fieldSchema + "},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\",\"" + field + "\"],\"additionalProperties\":false}";
        private static string ConfigureSchema(string properties, string required) => "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"},\"expectedRevision\":{\"type\":\"string\"},\"globalObjectId\":{\"type\":\"string\"}," + properties + "},\"required\":[\"sceneGuid\",\"expectedRevision\",\"globalObjectId\"," + required + "],\"additionalProperties\":false}";

        private static UnityEngine.Object EnsureEventSystem(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "name");
            var existing = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<EventSystem>(true)).FirstOrDefault();
            if (existing != null) return existing.gameObject;
            var gameObject = new GameObject(RequiredString(payload, "name"), typeof(EventSystem), typeof(InputSystemUIInputModule));
            SceneManager.MoveGameObjectToScene(gameObject, scene);
            Undo.RegisterCreatedObjectUndo(gameObject, "Weave ensure EventSystem");
            return gameObject;
        }

        private static UnityEngine.Object CreateCanvas(JObject payload, Scene scene)
        {
            var gameObject = CreateObject(payload, scene, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            gameObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            return gameObject;
        }

        private static UnityEngine.Object CreateImage(JObject payload, Scene scene) => CreateObject(payload, scene, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        private static UnityEngine.Object CreateRawImage(JObject payload, Scene scene) => CreateObject(payload, scene, typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));

        private static UnityEngine.Object CreateButton(JObject payload, Scene scene)
        {
            var button = CreateObject(payload, scene, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            var label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            Undo.RegisterCreatedObjectUndo(label, "Weave create Button label");
            label.transform.SetParent(button.transform, false);
            var rect = label.GetComponent<RectTransform>(); rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            var text = label.GetComponent<TextMeshProUGUI>(); text.text = OptionalString(payload, "text") ?? button.name; text.alignment = TextAlignmentOptions.Center;
            return button;
        }

        private static UnityEngine.Object CreateText(JObject payload, Scene scene)
        {
            var gameObject = CreateObject(payload, scene, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            var text = gameObject.GetComponent<TextMeshProUGUI>(); text.text = RequiredString(payload, "text"); text.alignment = TextAlignmentOptions.Center;
            return gameObject;
        }

        private static UnityEngine.Object CreateInputField(JObject payload, Scene scene)
        {
            var root = CreateObject(payload, scene, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_InputField));
            var textArea = CreateChild(root.transform, "Text Area", typeof(RectTransform), typeof(RectMask2D)); Stretch(textArea.GetComponent<RectTransform>(), 10, 6, 10, 7);
            var placeholder = CreateChild(textArea.transform, "Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)); Stretch(placeholder.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var text = CreateChild(textArea.transform, "Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)); Stretch(text.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var placeholderText = placeholder.GetComponent<TextMeshProUGUI>(); placeholderText.text = "Enter text..."; placeholderText.fontStyle = FontStyles.Italic; placeholderText.color = new Color(0.2f, 0.2f, 0.2f, 0.5f);
            var textComponent = text.GetComponent<TextMeshProUGUI>(); textComponent.text = string.Empty;
            var input = root.GetComponent<TMP_InputField>(); input.textViewport = textArea.GetComponent<RectTransform>(); input.textComponent = textComponent; input.placeholder = placeholderText;
            return root;
        }

        private static UnityEngine.Object CreateDropdown(JObject payload, Scene scene)
        {
            var root = CreateObject(payload, scene, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(TMP_Dropdown));
            var label = CreateChild(root.transform, "Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)); Stretch(label.GetComponent<RectTransform>(), 10, 6, 25, 6); label.GetComponent<TextMeshProUGUI>().text = "Option";
            var arrow = CreateChild(root.transform, "Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); var arrowRect = arrow.GetComponent<RectTransform>(); arrowRect.anchorMin = arrowRect.anchorMax = new Vector2(1, .5f); arrowRect.sizeDelta = new Vector2(20, 20); arrowRect.anchoredPosition = new Vector2(-15, 0);
            var template = CreateChild(root.transform, "Template", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect)); var templateRect = template.GetComponent<RectTransform>(); templateRect.anchorMin = new Vector2(0, 0); templateRect.anchorMax = new Vector2(1, 0); templateRect.pivot = new Vector2(.5f, 1); templateRect.anchoredPosition = new Vector2(0, 2); templateRect.sizeDelta = new Vector2(0, 150);
            var viewport = CreateChild(template.transform, "Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask)); Stretch(viewport.GetComponent<RectTransform>(), 0, 0, 18, 0); viewport.GetComponent<Mask>().showMaskGraphic = false;
            var content = CreateChild(viewport.transform, "Content", typeof(RectTransform)); var contentRect = content.GetComponent<RectTransform>(); contentRect.anchorMin = new Vector2(0, 1); contentRect.anchorMax = Vector2.one; contentRect.pivot = new Vector2(.5f, 1); contentRect.sizeDelta = new Vector2(0, 28);
            var item = CreateChild(content.transform, "Item", typeof(RectTransform), typeof(Toggle)); var itemRect = item.GetComponent<RectTransform>(); itemRect.anchorMin = new Vector2(0, .5f); itemRect.anchorMax = new Vector2(1, .5f); itemRect.sizeDelta = new Vector2(0, 20);
            var itemBackground = CreateChild(item.transform, "Item Background", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); Stretch(itemBackground.GetComponent<RectTransform>(), 0, 0, 0, 0);
            var itemCheckmark = CreateChild(item.transform, "Item Checkmark", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); var checkRect = itemCheckmark.GetComponent<RectTransform>(); checkRect.anchorMin = checkRect.anchorMax = new Vector2(0, .5f); checkRect.sizeDelta = new Vector2(20, 20); checkRect.anchoredPosition = new Vector2(10, 0);
            var itemLabel = CreateChild(item.transform, "Item Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)); Stretch(itemLabel.GetComponent<RectTransform>(), 20, 1, 10, 2); itemLabel.GetComponent<TextMeshProUGUI>().text = "Option";
            var toggle = item.GetComponent<Toggle>(); toggle.targetGraphic = itemBackground.GetComponent<Image>(); toggle.graphic = itemCheckmark.GetComponent<Image>();
            var scroll = template.GetComponent<ScrollRect>(); scroll.content = contentRect; scroll.viewport = viewport.GetComponent<RectTransform>(); scroll.horizontal = false;
            var dropdown = root.GetComponent<TMP_Dropdown>(); dropdown.template = templateRect; dropdown.captionText = label.GetComponent<TextMeshProUGUI>(); dropdown.itemText = itemLabel.GetComponent<TextMeshProUGUI>(); dropdown.options.Add(new TMP_Dropdown.OptionData("Option"));
            template.SetActive(false);
            return root;
        }

        private static GameObject CreateChild(Transform parent, string name, params Type[] components)
        {
            var child = new GameObject(name, components); Undo.RegisterCreatedObjectUndo(child, "Weave create UI hierarchy"); child.transform.SetParent(parent, false); return child;
        }
        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(-right, -top); }

        private static UnityEngine.Object ConfigureCanvas(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "renderMode", "sortingOrder"); var canvas = ResolveInScene<Canvas>(payload, scene);
            if (!Enum.TryParse(RequiredString(payload, "renderMode"), out RenderMode mode)) throw new ArgumentException("renderMode is invalid.", "renderMode"); Undo.RecordObject(canvas, "Weave configure Canvas"); canvas.renderMode = mode; canvas.sortingOrder = RequiredInteger(payload, "sortingOrder"); return canvas;
        }

        private static UnityEngine.Object ConfigureCanvasScaler(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "scaleMode", "referenceWidth", "referenceHeight"); var scaler = ResolveInScene<CanvasScaler>(payload, scene);
            if (!Enum.TryParse(RequiredString(payload, "scaleMode"), out CanvasScaler.ScaleMode mode)) throw new ArgumentException("scaleMode is invalid.", "scaleMode"); var width = RequiredFloat(payload, "referenceWidth"); var height = RequiredFloat(payload, "referenceHeight"); if (width <= 0 || height <= 0) throw new ArgumentException("Reference dimensions must be positive."); Undo.RecordObject(scaler, "Weave configure CanvasScaler"); scaler.uiScaleMode = mode; scaler.referenceResolution = new Vector2(width, height); return scaler;
        }

        private static UnityEngine.Object ConfigureSelectable(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "interactable", "transition"); var selectable = ResolveInScene<Selectable>(payload, scene);
            if (!Enum.TryParse(RequiredString(payload, "transition"), out Selectable.Transition transition)) throw new ArgumentException("transition is invalid.", "transition"); Undo.RecordObject(selectable, "Weave configure Selectable"); selectable.interactable = RequiredBoolean(payload, "interactable"); selectable.transition = transition; return selectable;
        }

        private static UnityEngine.Object SetNavigation(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "mode"); var selectable = ResolveInScene<Selectable>(payload, scene);
            if (!Enum.TryParse(RequiredString(payload, "mode"), out Navigation.Mode mode)) throw new ArgumentException("mode is invalid.", "mode"); Undo.RecordObject(selectable, "Weave set navigation"); var navigation = selectable.navigation; navigation.mode = mode; selectable.navigation = navigation; return selectable;
        }

        private static UnityEngine.Object SetGraphicRaycast(JObject payload, Scene scene) { RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "raycastTarget"); var graphic = ResolveInScene<Graphic>(payload, scene); Undo.RecordObject(graphic, "Weave set Graphic raycast"); graphic.raycastTarget = RequiredBoolean(payload, "raycastTarget"); return graphic; }

        private static UnityEngine.Object ConfigureLayoutGroup(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "kind", "spacing"); var gameObject = ResolveInScene<GameObject>(payload, scene); var kind = RequiredString(payload, "kind"); LayoutGroup group;
            if (kind == "Horizontal") group = gameObject.GetComponent<HorizontalLayoutGroup>() ?? Undo.AddComponent<HorizontalLayoutGroup>(gameObject); else if (kind == "Vertical") group = gameObject.GetComponent<VerticalLayoutGroup>() ?? Undo.AddComponent<VerticalLayoutGroup>(gameObject); else if (kind == "Grid") group = gameObject.GetComponent<GridLayoutGroup>() ?? Undo.AddComponent<GridLayoutGroup>(gameObject); else throw new ArgumentException("kind is invalid.", "kind");
            Undo.RecordObject(group, "Weave configure LayoutGroup"); var spacing = RequiredFloat(payload, "spacing"); if (group is HorizontalOrVerticalLayoutGroup linear) linear.spacing = spacing; if (group is GridLayoutGroup grid) grid.spacing = new Vector2(spacing, spacing); return group;
        }

        private static UnityEngine.Object ConfigureLayoutElement(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "minWidth", "minHeight", "preferredWidth", "preferredHeight", "flexibleWidth", "flexibleHeight"); var gameObject = ResolveInScene<GameObject>(payload, scene); var element = gameObject.GetComponent<LayoutElement>() ?? Undo.AddComponent<LayoutElement>(gameObject); Undo.RecordObject(element, "Weave configure LayoutElement"); element.minWidth = RequiredFloat(payload, "minWidth"); element.minHeight = RequiredFloat(payload, "minHeight"); element.preferredWidth = RequiredFloat(payload, "preferredWidth"); element.preferredHeight = RequiredFloat(payload, "preferredHeight"); element.flexibleWidth = RequiredFloat(payload, "flexibleWidth"); element.flexibleHeight = RequiredFloat(payload, "flexibleHeight"); return element;
        }

        private static UnityEngine.Object ConfigureContentSizeFitter(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "horizontalFit", "verticalFit"); var gameObject = ResolveInScene<GameObject>(payload, scene); var fitter = gameObject.GetComponent<ContentSizeFitter>() ?? Undo.AddComponent<ContentSizeFitter>(gameObject); if (!Enum.TryParse(RequiredString(payload, "horizontalFit"), out ContentSizeFitter.FitMode horizontal) || !Enum.TryParse(RequiredString(payload, "verticalFit"), out ContentSizeFitter.FitMode vertical)) throw new ArgumentException("Fit mode is invalid."); Undo.RecordObject(fitter, "Weave configure ContentSizeFitter"); fitter.horizontalFit = horizontal; fitter.verticalFit = vertical; return fitter;
        }

        private static UnityEngine.Object ConfigureAspectRatioFitter(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "aspectMode", "aspectRatio"); var gameObject = ResolveInScene<GameObject>(payload, scene); var fitter = gameObject.GetComponent<AspectRatioFitter>() ?? Undo.AddComponent<AspectRatioFitter>(gameObject); if (!Enum.TryParse(RequiredString(payload, "aspectMode"), out AspectRatioFitter.AspectMode mode)) throw new ArgumentException("aspectMode is invalid.", "aspectMode"); var ratio = RequiredFloat(payload, "aspectRatio"); if (ratio <= 0) throw new ArgumentException("aspectRatio must be positive.", "aspectRatio"); Undo.RecordObject(fitter, "Weave configure AspectRatioFitter"); fitter.aspectMode = mode; fitter.aspectRatio = ratio; return fitter;
        }

        private static UnityEngine.Object ConfigureMask(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "kind", "showMaskGraphic"); var gameObject = ResolveInScene<GameObject>(payload, scene); var kind = RequiredString(payload, "kind"); if (kind == "RectMask2D") return gameObject.GetComponent<RectMask2D>() ?? Undo.AddComponent<RectMask2D>(gameObject); if (kind != "Mask") throw new ArgumentException("kind is invalid.", "kind"); var mask = gameObject.GetComponent<Mask>() ?? Undo.AddComponent<Mask>(gameObject); Undo.RecordObject(mask, "Weave configure Mask"); mask.showMaskGraphic = RequiredBoolean(payload, "showMaskGraphic"); return mask;
        }

        private static UnityEngine.Object ConfigureScrollRect(JObject payload, Scene scene)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "globalObjectId", "horizontal", "vertical", "inertia", "elasticity"); var scroll = ResolveInScene<ScrollRect>(payload, scene); var elasticity = RequiredFloat(payload, "elasticity"); if (elasticity < 0) throw new ArgumentException("elasticity cannot be negative.", "elasticity"); Undo.RecordObject(scroll, "Weave configure ScrollRect"); scroll.horizontal = RequiredBoolean(payload, "horizontal"); scroll.vertical = RequiredBoolean(payload, "vertical"); scroll.inertia = RequiredBoolean(payload, "inertia"); scroll.elasticity = elasticity; return scroll;
        }

        private static UnityEngine.Object CreateDefault(JObject payload, Scene scene, Func<DefaultControls.Resources, GameObject> factory)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "name", "parentGlobalObjectId");
            var gameObject = factory(new DefaultControls.Resources());
            gameObject.name = RequiredString(payload, "name");
            Attach(gameObject, payload, scene);
            Undo.RegisterCreatedObjectUndo(gameObject, "Weave create UGUI control");
            return gameObject;
        }

        private static GameObject CreateObject(JObject payload, Scene scene, params Type[] components)
        {
            RequireOnly(payload, "sceneGuid", "expectedRevision", "name", "parentGlobalObjectId", "text");
            var gameObject = new GameObject(RequiredString(payload, "name"), components);
            Attach(gameObject, payload, scene);
            Undo.RegisterCreatedObjectUndo(gameObject, "Weave create UI object");
            return gameObject;
        }

        private static void Attach(GameObject gameObject, JObject payload, Scene scene)
        {
            var parentId = OptionalString(payload, "parentGlobalObjectId");
            if (parentId == null) SceneManager.MoveGameObjectToScene(gameObject, scene);
            else
            {
                var parent = Resolve<GameObject>(parentId);
                if (parent.scene != scene) throw new ArgumentException("The parent does not belong to the requested Scene.", "parentGlobalObjectId");
                gameObject.transform.SetParent(parent.transform, false);
            }
        }

        private static UnityEngine.Object SetTextContent(JObject payload, Scene scene) { var text = ResolveText(payload, scene); Undo.RecordObject(text, "Weave set TMP content"); text.text = RequiredString(payload, "text"); return text; }
        private static UnityEngine.Object SetTextStyle(JObject payload, Scene scene)
        {
            var text = ResolveText(payload, scene); Undo.RecordObject(text, "Weave set TMP style");
            var fontSize = payload.Value<float?>("fontSize") ?? throw new ArgumentException("fontSize is required.", "fontSize");
            if (fontSize <= 0 || float.IsNaN(fontSize) || float.IsInfinity(fontSize)) throw new ArgumentException("fontSize must be finite and positive.", "fontSize");
            if (!Enum.TryParse(RequiredString(payload, "alignment"), out TextAlignmentOptions alignment)) throw new ArgumentException("alignment is invalid.", "alignment");
            text.fontSize = fontSize; text.alignment = alignment; text.color = RequiredColor(payload, "color"); return text;
        }
        private static UnityEngine.Object SetTextLayout(JObject payload, Scene scene)
        {
            var text = ResolveText(payload, scene); Undo.RecordObject(text, "Weave set TMP layout");
            text.enableWordWrapping = RequiredBoolean(payload, "wordWrapping"); text.enableAutoSizing = RequiredBoolean(payload, "autoSize");
            text.fontSizeMin = RequiredFloat(payload, "fontSizeMin"); text.fontSizeMax = RequiredFloat(payload, "fontSizeMax");
            if (text.fontSizeMin <= 0 || text.fontSizeMax < text.fontSizeMin) throw new ArgumentException("Font size bounds are invalid.", "fontSizeMin"); return text;
        }
        private static UnityEngine.Object SetTextOverflow(JObject payload, Scene scene) { var text = ResolveText(payload, scene); if (!Enum.TryParse(RequiredString(payload, "overflow"), out TextOverflowModes mode)) throw new ArgumentException("overflow is invalid.", "overflow"); Undo.RecordObject(text, "Weave set TMP overflow"); text.overflowMode = mode; return text; }
        private static UnityEngine.Object SetTextFont(JObject payload, Scene scene)
        {
            var text = ResolveText(payload, scene); var path = AssetDatabase.GUIDToAssetPath(RequiredString(payload, "fontAssetGuid")); var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) ?? throw new ArgumentException("fontAssetGuid does not resolve to a TMP_FontAsset.", "fontAssetGuid"); Undo.RecordObject(text, "Weave set TMP font"); text.font = font; return text;
        }
        private static TextMeshProUGUI ResolveText(JObject payload, Scene scene) { var text = Resolve<TextMeshProUGUI>(RequiredString(payload, "globalObjectId")); if (text.gameObject.scene != scene) throw new ArgumentException("The TMP object does not belong to the requested Scene."); return text; }

        private static T Resolve<T>(string id) where T : UnityEngine.Object { if (!GlobalObjectId.TryParse(id, out var parsed) || !(GlobalObjectId.GlobalObjectIdentifierToObjectSlow(parsed) is T value)) throw new ArgumentException("The GlobalObjectId is invalid or has the wrong type.", "globalObjectId"); return value; }
        private static T ResolveInScene<T>(JObject payload, Scene scene) where T : UnityEngine.Object { var value = Resolve<T>(RequiredString(payload, "globalObjectId")); var gameObject = value as GameObject ?? (value as Component)?.gameObject; if (gameObject == null || gameObject.scene != scene) throw new ArgumentException("The target does not belong to the requested Scene."); return value; }
        private static string RequiredString(JObject payload, string name) => OptionalString(payload, name) ?? throw new ArgumentException("A nonempty string is required.", name);
        private static string? OptionalString(JObject payload, string name) => payload[name] == null || payload[name]!.Type == JTokenType.Null ? null : payload[name]!.Type == JTokenType.String && !string.IsNullOrWhiteSpace(payload.Value<string>(name)) ? payload.Value<string>(name)!.Trim() : throw new ArgumentException("A string is required.", name);
        private static bool RequiredBoolean(JObject payload, string name) => payload[name]?.Type == JTokenType.Boolean ? payload.Value<bool>(name) : throw new ArgumentException("A boolean is required.", name);
        private static float RequiredFloat(JObject payload, string name) { var value = payload.Value<float?>(name); return value.HasValue && !float.IsNaN(value.Value) && !float.IsInfinity(value.Value) ? value.Value : throw new ArgumentException("A finite number is required.", name); }
        private static int RequiredInteger(JObject payload, string name) { var value = payload[name]; return value != null && value.Type == JTokenType.Integer ? value.Value<int>() : throw new ArgumentException("An integer is required.", name); }
        private static Color RequiredColor(JObject payload, string name) { var value = payload[name] as JObject ?? throw new ArgumentException("A color object is required.", name); return new Color(RequiredFloat(value, "r"), RequiredFloat(value, "g"), RequiredFloat(value, "b"), RequiredFloat(value, "a")); }
        private static void RequireOnly(JObject payload, params string[] allowed) { foreach (var property in payload.Properties()) if (!allowed.Contains(property.Name, StringComparer.Ordinal)) throw new ArgumentException("The payload contains an unsupported field.", property.Name); }

        private sealed class Tool : IEditorTool
        {
            private readonly Mutation _mutation;
            public Tool(string id, string schema, Mutation mutation) { Descriptor = new EditorToolDescriptor(id, "1.0.0", schema, "{\"type\":\"object\"}", AutomationAccess.SceneWrite, AutomationRisk.Routine, AutomationMaturity.Experimental, "EditMode, loaded Scene, UGUI/TMP", id + "@1.0.0", AutomationEffects.None, AutomationIdempotency.Update, AutomationConfirmation.Direct); _mutation = mutation; }
            public EditorToolDescriptor Descriptor { get; }
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.EditorStateConflict, "The Editor is not in stable EditMode.", invocation.CorrelationId));
                    var payload = JObject.Parse(invocation.Payload); var sceneGuid = RequiredString(payload, "sceneGuid"); var path = AssetDatabase.GUIDToAssetPath(sceneGuid); var scene = SceneManager.GetSceneByPath(path);
                    if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The requested Scene is not loaded.", invocation.CorrelationId));
                    var revision = AssetDatabase.GetAssetDependencyHash(path).ToString(); if (!string.Equals(RequiredString(payload, "expectedRevision"), revision, StringComparison.Ordinal)) return Task.FromResult(EditorToolResult.Rejected("stale_revision", "The Scene changed after inspection.", invocation.CorrelationId));
                    Undo.IncrementCurrentGroup(); var group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName(Descriptor.ToolId); var target = _mutation(payload, scene); EditorUtility.SetDirty(target); EditorSceneManager.MarkSceneDirty(scene); Undo.CollapseUndoOperations(group); var token = UnitySceneMutationTools.RecordUndoToken(group);
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "UI operation completed.", JsonConvert.SerializeObject(new { sceneGuid, globalObjectId = GlobalObjectId.GetGlobalObjectIdSlow(target).ToString(), dirty = true, saveRequired = true, undoToken = token }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }

        private sealed class LayoutValidatorTool : IEditorTool
        {
            public EditorToolDescriptor Descriptor { get; } = new EditorToolDescriptor("ugui.validate-layout", "1.0.0", "{\"type\":\"object\",\"properties\":{\"sceneGuid\":{\"type\":\"string\"}},\"required\":[\"sceneGuid\"],\"additionalProperties\":false}", "{\"type\":\"object\"}", AutomationAccess.ReadOnly, AutomationRisk.Routine, AutomationMaturity.Experimental, "Loaded Scene and UGUI/TMP", "ugui.validate-layout@1.0.0");
            public Task<EditorToolResult> InvokeAsync(EditorToolInvocation invocation, CancellationToken cancellationToken)
            {
                try
                {
                    var payload = JObject.Parse(invocation.Payload); RequireOnly(payload, "sceneGuid"); var guid = RequiredString(payload, "sceneGuid"); var path = AssetDatabase.GUIDToAssetPath(guid); var scene = SceneManager.GetSceneByPath(path);
                    if (string.IsNullOrEmpty(path) || !scene.IsValid() || !scene.isLoaded) return Task.FromResult(EditorToolResult.Rejected("target_not_found", "The requested Scene is not loaded.", invocation.CorrelationId));
                    var roots = scene.GetRootGameObjects(); var canvases = roots.SelectMany(root => root.GetComponentsInChildren<Canvas>(true)).ToArray(); var eventSystems = roots.SelectMany(root => root.GetComponentsInChildren<EventSystem>(true)).ToArray();
                    var missingNavigation = roots.SelectMany(root => root.GetComponentsInChildren<Selectable>(true)).Where(selectable => selectable.navigation.mode == Navigation.Mode.None).Select(selectable => GlobalObjectId.GetGlobalObjectIdSlow(selectable).ToString()).ToArray();
                    var clippedText = roots.SelectMany(root => root.GetComponentsInChildren<TextMeshProUGUI>(true)).Where(text => { var rect = text.rectTransform.rect; var preferred = text.GetPreferredValues(); return !text.enableAutoSizing && (preferred.x > rect.width + .5f || preferred.y > rect.height + .5f); }).Select(text => GlobalObjectId.GetGlobalObjectIdSlow(text).ToString()).ToArray();
                    var valid = canvases.Length > 0 && eventSystems.Length == 1 && missingNavigation.Length == 0 && clippedText.Length == 0;
                    return Task.FromResult(new EditorToolResult(AutomationOutcome.Succeeded, null, "UGUI layout validation completed.", JsonConvert.SerializeObject(new { sceneGuid = guid, valid, canvasCount = canvases.Length, eventSystemCount = eventSystems.Length, missingNavigation, clippedText }), invocation.CorrelationId));
                }
                catch (JsonReaderException) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, "The payload must be a JSON object.", invocation.CorrelationId)); }
                catch (ArgumentException exception) { return Task.FromResult(EditorToolResult.Rejected(AutomationErrorCodes.InvalidPayload, exception.Message, invocation.CorrelationId)); }
            }
        }
    }
}
