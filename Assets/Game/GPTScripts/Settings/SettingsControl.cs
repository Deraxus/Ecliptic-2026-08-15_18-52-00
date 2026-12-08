using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class SettingsControl : MonoBehaviour, ICancelHandler
    {
        [SerializeField] private string actionId;
        public string ActionId => actionId;

        private Button button;

        private void Awake()
        {
            button = GetComponent<Button>();
            button.onClick.AddListener(ForwardClick);
        }

        private void OnDestroy()
        {
            if (button != null)
                button.onClick.RemoveListener(ForwardClick);
        }

        private void ForwardClick()
        {
            if (!string.IsNullOrEmpty(actionId))
                GetComponentInParent<SettingsScreen>()?.RequestAction(actionId);
        }

        public void OnCancel(BaseEventData eventData)
        {
            var screen = GetComponentInParent<SettingsScreen>();
            if (screen != null)
            {
                screen.RequestAction(SettingsScreen.BackAction);
                eventData.Use();
            }
        }
    }
}
