using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class SettingsPreview : MonoBehaviour
    {
        [SerializeField] private SettingsScreen screen;
        private Button open;

        private void Awake()
        {
            open = GetComponent<Button>();
            open.onClick.AddListener(screen.Show);
            screen.ActionRequested += CloseOnBack;
        }

        private void OnDestroy()
        {
            if (screen == null)
                return;
            open.onClick.RemoveListener(screen.Show);
            screen.ActionRequested -= CloseOnBack;
        }

        private void CloseOnBack(string actionId)
        {
            if (actionId == SettingsScreen.BackAction)
                screen.Hide();
        }
    }
}
