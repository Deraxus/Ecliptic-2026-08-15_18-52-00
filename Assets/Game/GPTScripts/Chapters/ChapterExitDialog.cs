using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ecliptic.Story
{
    internal sealed class ChapterExitDialog
    {
        private readonly Button back;
        private readonly Image overlay;
        private readonly TMP_Text message;
        private readonly Button yes;
        private readonly Button no;
        private const string Question = "Вы действительно хотите выйти в меню? При дальнейшем чтении вы продолжите с этого места";

        public bool IsOpen => overlay.gameObject.activeSelf;

        public ChapterExitDialog(RectTransform parent, Sprite circle, Sprite rounded, TMP_FontAsset font,
            Action open, Action confirm)
        {
            back = MakeButton("Exit chapter", parent, circle, Color.white);
            Place(back.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(35, -35), new Vector2(38, 38));
            for (var side = -1; side <= 1; side += 2)
            {
                var stroke = MakeImage("Chevron", back.transform, null, Color.white, false);
                Place(stroke.rectTransform, new Vector2(.5f, .5f), new Vector2(0, side * 3), new Vector2(10, 2));
                stroke.rectTransform.localRotation = Quaternion.Euler(0, 0, side * 45);
            }
            back.onClick.AddListener(() => open());

            overlay = MakeImage("Exit confirmation", parent, null, new Color(0, 0, 0, .68f));
            overlay.rectTransform.anchorMin = Vector2.zero;
            overlay.rectTransform.anchorMax = Vector2.one;
            overlay.rectTransform.offsetMin = Vector2.zero;
            overlay.rectTransform.offsetMax = Vector2.zero;

            var panel = MakeImage("Panel", overlay.transform, rounded, new Color32(38, 32, 29, 255), false);
            panel.type = Image.Type.Sliced;
            panel.rectTransform.anchorMin = new Vector2(.08f, .5f);
            panel.rectTransform.anchorMax = new Vector2(.92f, .5f);
            panel.rectTransform.sizeDelta = new Vector2(0, 176);

            message = MakeLabel("Message", panel.transform, font, 18, Question);
            message.rectTransform.anchorMin = new Vector2(0, .4f);
            message.rectTransform.anchorMax = Vector2.one;
            message.rectTransform.offsetMin = new Vector2(18, 3);
            message.rectTransform.offsetMax = new Vector2(-18, -14);
            message.enableAutoSizing = true;
            message.fontSizeMin = 14;
            message.fontSizeMax = 18;

            yes = MakeButton("Да", panel.transform, rounded, new Color32(155, 74, 37, 255));
            no = MakeButton("Нет", panel.transform, rounded, new Color32(77, 65, 58, 255));
            Place(yes.GetComponent<RectTransform>(), new Vector2(.27f, 0), new Vector2(0, 39), new Vector2(100, 42));
            Place(no.GetComponent<RectTransform>(), new Vector2(.73f, 0), new Vector2(0, 39), new Vector2(100, 42));
            foreach (var button in new[] { yes, no })
            {
                button.image.type = Image.Type.Sliced;
                var text = MakeLabel("Label", button.transform, font, 18, button.name);
                text.rectTransform.anchorMax = Vector2.one;
                text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
            }

            yes.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = no };
            no.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = yes };
            yes.onClick.AddListener(() => confirm());
            no.onClick.AddListener(Close);
            overlay.gameObject.SetActive(false);
        }

        public void SetAvailable(bool available) => back.gameObject.SetActive(available);

        public void Open()
        {
            overlay.gameObject.SetActive(true);
            SetMessage(Question, false);
        }

        public void Close()
        {
            overlay.gameObject.SetActive(false);
            EventSystem.current?.SetSelectedGameObject(back.gameObject);
        }

        public void SetMessage(string text, bool saving)
        {
            message.text = text;
            yes.interactable = no.interactable = !saving;
            EventSystem.current?.SetSelectedGameObject(saving ? null : no.gameObject);
        }

        private static Button MakeButton(string name, Transform parent, Sprite sprite, Color color)
        {
            var image = MakeImage(name, parent, sprite, color);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            return button;
        }

        private static Image MakeImage(string name, Transform parent, Sprite sprite, Color color, bool raycast = true)
        {
            var view = new GameObject(name, typeof(RectTransform), typeof(Image));
            view.layer = parent.gameObject.layer;
            view.transform.SetParent(parent, false);
            var image = view.GetComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private static TMP_Text MakeLabel(string name, Transform parent, TMP_FontAsset font, float size, string text)
        {
            var view = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            view.layer = parent.gameObject.layer;
            view.transform.SetParent(parent, false);
            var label = view.GetComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = text;
            label.color = new Color32(248, 242, 235, 255);
            label.fontSize = size;
            label.alignment = TextAlignmentOptions.Center;
            label.raycastTarget = false;
            label.rectTransform.anchorMin = Vector2.zero;
            return label;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }
    }
}
