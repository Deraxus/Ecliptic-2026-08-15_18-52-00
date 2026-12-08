using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class SettingsNavigation : MonoBehaviour
    {
        [SerializeField] private SettingsScreen screen;
        private Button opener;
        private GameObject previousSelection;

        private void Awake()
        {
            opener = GetComponent<Button>();
            if (screen == null)
            {
                opener.interactable = false;
                return;
            }
            opener.onClick.AddListener(OpenSettings);
            screen.ActionRequested += CloseOnBack;
        }

        private void OnDestroy()
        {
            if (screen == null)
                return;
            opener.onClick.RemoveListener(OpenSettings);
            screen.ActionRequested -= CloseOnBack;
        }

        private void OpenSettings()
        {
            if (screen.gameObject.activeSelf)
                return;

            var events = EventSystem.current;
            previousSelection = events != null ? events.currentSelectedGameObject : null;
            screen.Show();
            if (events != null)
            {
                var back = Array.Find(screen.GetComponentsInChildren<SettingsControl>(),
                    control => control.ActionId == SettingsScreen.BackAction);
                events.SetSelectedGameObject(back != null ? back.gameObject : null);
            }
        }

        private void CloseOnBack(string actionId)
        {
            if (actionId != SettingsScreen.BackAction)
                return;

            screen.Hide();
            var events = EventSystem.current;
            if (events != null)
            {
                var selected = previousSelection != null && previousSelection.activeInHierarchy
                    ? previousSelection
                    : opener.gameObject;
                events.SetSelectedGameObject(selected);
            }
            previousSelection = null;
        }
    }
}
