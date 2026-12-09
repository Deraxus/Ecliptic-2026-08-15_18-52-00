using System;
using System.Collections.Generic;
using Ecliptic.Story;
using UnityEngine;

namespace Ecliptic.UI
{
    [CreateAssetMenu(menuName = "Ecliptic/Story", fileName = "New Story")]
    public sealed class StoryDefinition : ScriptableObject
    {
        [SerializeField, HideInInspector] private string id;
        [SerializeField] private bool inDevelopment;
        public string title;
        public string genre;
        [TextArea] public string synopsis;
        public Sprite thumbnail;
        public Sprite cover;
        public Sprite featuredArt;
        public Texture2D loadingArtwork;
        public ChapterDefinition[] chapters = Array.Empty<ChapterDefinition>();

        public string Id => id;
        public bool InDevelopment => inDevelopment;

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(id))
                id = Guid.NewGuid().ToString("N");

            var chapterIds = new HashSet<string>();
            foreach (var chapter in chapters)
            {
                if (chapter == null)
                    continue;
                chapter.EnsureId();
                if (!chapterIds.Add(chapter.Id))
                {
                    chapter.AssignNewId();
                    chapterIds.Add(chapter.Id);
                }
            }
        }
    }

    [Serializable]
    public sealed class ChapterDefinition
    {
        [SerializeField, HideInInspector] private string id;
        public string title;
        public ChapterStory content;
        [TextArea] public string epigraph;
        public bool useFirstFrameAsEpigraph;
        [Min(0), Tooltip("0 is free. Paid chapters are locked until a purchase system is connected.")]
        public int coinPrice;

        public string Id => id;

        internal void EnsureId()
        {
            if (string.IsNullOrEmpty(id))
                AssignNewId();
        }

        internal void AssignNewId() => id = Guid.NewGuid().ToString("N");
    }
}
