using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    public sealed class StoryCardView : MonoBehaviour
    {
        public Button button;
        public Image artwork;
        public TMP_Text title;
        public TMP_Text genre;
        [SerializeField] private TMP_Text progressText;
        [SerializeField] private RectTransform progressBadge;

        public StoryDefinition Story { get; private set; }

        public void Bind(StoryDefinition story, Action<StoryDefinition> open)
        {
            Story = story;
            gameObject.name = story.title;
            artwork.sprite = story.thumbnail;
            title.text = story.title;
            genre.text = story.genre;
            button.onClick.AddListener(() => open(story));
        }

        public void ShowProgress(int started, int total)
        {
            progressBadge.gameObject.SetActive(started > 0);
            if (started <= 0)
                return;

            progressText.text = $"{started} / {total}";
            progressBadge.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,
                Mathf.Max(44, Mathf.Ceil(progressText.preferredWidth) + 16));
        }
    }
}
