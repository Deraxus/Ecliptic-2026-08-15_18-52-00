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
        private GameObject pageOpener;
        private SettingsPage page;
        private float listPosition;

        private void Awake()
        {
            opener = GetComponent<Button>();
            if (screen == null)
            {
                opener.interactable = false;
                return;
            }
            opener.onClick.AddListener(OpenSettings);
            screen.ActionRequested += Navigate;
        }

        private void OnDestroy()
        {
            if (screen == null)
                return;
            opener.onClick.RemoveListener(OpenSettings);
            screen.ActionRequested -= Navigate;
        }

        private void OpenSettings()
        {
            if (screen.gameObject.activeSelf)
                return;

            var events = EventSystem.current;
            previousSelection = events != null ? events.currentSelectedGameObject : null;
            screen.Show();
            events?.SetSelectedGameObject(screen.FindControl(SettingsScreen.BackAction));
        }

        private void Navigate(string actionId)
        {
            if (!screen.gameObject.activeInHierarchy)
                return;
            if (actionId == SettingsScreen.BackAction)
            {
                if (page != null)
                    ClosePage();
                else
                    CloseSettings();
                return;
            }

            var action = screen.Actions?.Find(actionId);
            if (page != null || action == null)
                return;
            switch (action.kind)
            {
                case SettingsActionCatalog.ActionKind.ExternalLink:
                    OpenExternalLink(action.url);
                    break;
                case SettingsActionCatalog.ActionKind.Page:
                    OpenPage(action);
                    break;
            }
        }

        private void OpenExternalLink(string url)
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var address) &&
                address.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(address.Host))
                Application.OpenURL(address.AbsoluteUri);
            else
                Debug.LogWarning("A settings link must contain a valid HTTPS address.", screen);
        }

        private void OpenPage(SettingsActionCatalog.Entry action)
        {
            if (action.page == null)
            {
                Debug.LogWarning($"Settings page missing for {action.actionId}.", screen);
                return;
            }

            pageOpener = screen.FindControl(action.actionId);
            listPosition = screen.HideList();
            page = Instantiate(action.page, screen.transform, false);
            page.Show(action.title, action.document);
            EventSystem.current?.SetSelectedGameObject(page.Back);
        }

        private void ClosePage()
        {
            page.gameObject.SetActive(false);
            Destroy(page.gameObject);
            page = null;
            screen.ShowList(listPosition);
            EventSystem.current?.SetSelectedGameObject(pageOpener != null ? pageOpener : screen.FindControl(SettingsScreen.BackAction));
            pageOpener = null;
        }

        private void CloseSettings()
        {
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
