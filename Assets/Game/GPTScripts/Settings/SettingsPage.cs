using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    public sealed class SettingsPage : MonoBehaviour
    {
        [SerializeField] private Button back;
        [SerializeField] private TMP_Text title;
        [SerializeField] private TMP_Text documentBody;
        [SerializeField] private ScrollRect scroll;

        public GameObject Back => back.gameObject;

        public void Show(string pageTitle, TextAsset document)
        {
            title.text = pageTitle;
            if (documentBody != null && document != null && !string.IsNullOrWhiteSpace(document.text))
                documentBody.text = document.text;

            Canvas.ForceUpdateCanvases();
            if (scroll != null)
                scroll.verticalNormalizedPosition = 1;
        }
    }
}
