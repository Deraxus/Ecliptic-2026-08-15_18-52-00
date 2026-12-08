using System;
using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    [ExecuteAlways]
    public sealed class SettingsScreen : MonoBehaviour
    {
        public const string BackAction = "navigation.back";
        private const float DesignWidth = 430;

        [SerializeField] private RectTransform viewport;
        [SerializeField] private RectTransform content;
        [SerializeField] private ScrollRect scroll;

        public event Action<string> ActionRequested;

        public void Show()
        {
            gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1;
        }

        public void Hide() => gameObject.SetActive(false);

        internal void RequestAction(string actionId) => ActionRequested?.Invoke(actionId);

        private void OnEnable() => FitContent();
        private void OnRectTransformDimensionsChange() => FitContent();

        private void FitContent()
        {
            if (viewport == null || content == null)
                return;
            var scale = viewport.rect.width / DesignWidth;
            if (scale > 0 && !Mathf.Approximately(content.localScale.x, scale))
                content.localScale = new Vector3(scale, scale, 1);
        }
    }
}
