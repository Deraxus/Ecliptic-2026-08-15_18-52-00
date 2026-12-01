using System;
using Ecliptic.Backgrounds;
using Ecliptic.Characters;
using Ecliptic.Stats;
using UnityEngine;

namespace Ecliptic.Story
{
    public sealed class ChapterStory : ScriptableObject
    {
        public int[] mainFrames;
        public ChapterFrame[] frames;
    }

    [Serializable]
    public sealed class ChapterFrame
    {
        public FrameType type;
        [TextArea] public string text;
        public bool changeBackground;
        public Background background;
        public Character character;
        public Sides side;
        public ClothesTypes clothes;
        public Emotions emotion;
        public bool hideCharacters;
        public ChapterAnswer[] answers;
    }

    [Serializable]
    public sealed class ChapterAnswer
    {
        public string text;
        public StatRequired[] requirements;
        public StatChanging[] changes;
        public int[] frames;
    }
}
