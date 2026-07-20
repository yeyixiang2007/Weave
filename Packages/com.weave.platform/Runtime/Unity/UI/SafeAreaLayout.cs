#nullable enable

using UnityEngine;

namespace Weave.Unity.UI
{
    [DisallowMultipleComponent]
    public sealed class SafeAreaLayout : MonoBehaviour
    {
        private RectTransform? _rectTransform;
        private Rect _appliedArea;
        private Vector2Int _appliedScreen;

        private void Awake()
        {
            _rectTransform = transform as RectTransform;
            Apply();
        }

        private void Update()
        {
            if (_appliedArea != Screen.safeArea
                || _appliedScreen.x != Screen.width
                || _appliedScreen.y != Screen.height)
            {
                Apply();
            }
        }

        private void Apply()
        {
            if (_rectTransform == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return;
            }

            _appliedArea = Screen.safeArea;
            _appliedScreen = new Vector2Int(Screen.width, Screen.height);
            _rectTransform.anchorMin = new Vector2(
                _appliedArea.xMin / Screen.width,
                _appliedArea.yMin / Screen.height);
            _rectTransform.anchorMax = new Vector2(
                _appliedArea.xMax / Screen.width,
                _appliedArea.yMax / Screen.height);
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
