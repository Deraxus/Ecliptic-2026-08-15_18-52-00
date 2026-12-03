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

        public void Bind(StoryDefinition story, Action<StoryDefinition> open)
        {
            gameObject.name = story.title;
            artwork.sprite = story.thumbnail;
            title.text = story.title;
            genre.text = story.genre;
            button.onClick.AddListener(() => open(story));
        }
    }
}
