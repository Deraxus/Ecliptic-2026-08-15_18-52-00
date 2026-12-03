using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ecliptic.UI
{
    [CreateAssetMenu(menuName = "Ecliptic/Story Catalog", fileName = "Story Catalog")]
    public sealed class StoryCatalog : ScriptableObject
    {
        public StoryDefinition featured;
        public StoryDefinition[] stories = Array.Empty<StoryDefinition>();

        public StoryDefinition FindStory(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            foreach (var story in stories)
                if (story != null && story.Id == id)
                    return story;
            return null;
        }

        private void OnValidate()
        {
            var storyIds = new HashSet<string>();
            foreach (var story in stories)
            {
                if (story == null)
                    continue;
                if (string.IsNullOrEmpty(story.Id) || !storyIds.Add(story.Id))
                    Debug.LogWarning($"Duplicated or missing story ID: {story.name}.", story);

                var chapterIds = new HashSet<string>();
                foreach (var chapter in story.chapters)
                    if (chapter != null && (string.IsNullOrEmpty(chapter.Id) || !chapterIds.Add(chapter.Id)))
                        Debug.LogWarning($"Duplicated or missing chapter ID: {chapter.title} in {story.name}.", story);
            }
        }
    }
}
