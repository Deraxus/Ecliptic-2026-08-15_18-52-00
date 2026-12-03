using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    public sealed class ChapterRowView : MonoBehaviour
    {
        public Button button;
        public TMP_Text label;
        public TMP_Text indicator;

        public void Bind(string title, ChapterAccess access, Action open)
        {
            var canRead = ChapterAccessRules.CanRead(access);
            label.text = title;
            label.color = canRead ? new Color32(244, 237, 230, 255) : new Color32(157, 151, 145, 255);
            indicator.text = access == ChapterAccess.Completed ? "Прочитано" : canRead ? "›" : string.Empty;
            button.image.color = canRead ? new Color32(41, 34, 29, 255) : new Color32(65, 62, 59, 255);
            button.interactable = canRead;
            if (canRead)
                button.onClick.AddListener(() => open());
        }
    }
}
