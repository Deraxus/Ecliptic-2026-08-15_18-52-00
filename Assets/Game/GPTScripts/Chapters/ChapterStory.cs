using System;
using System.Linq;
using Ecliptic.Backgrounds;
using Ecliptic.Characters;
using Ecliptic.Stats;
using UnityEngine;

namespace Ecliptic.Story
{
    [CreateAssetMenu(menuName = "Ecliptic/Chapter Frames", fileName = "Chapter Frames")]
    public sealed class ChapterStory : ScriptableObject
    {
        public int[] mainFrames;
        public ChapterFrame[] frames;

        public bool HasFrames => frames != null && frames.Length > 0 && mainFrames != null && mainFrames.Length > 0;
        public string LeadQuote => HasFrames ? frames[mainFrames[0]].text : string.Empty;

        public StoryFrame[] ToStoryFrames(bool skipLeadQuote)
        {
            var converted = frames.Select((frame, index) => new StoryFrame {
                id = index,
                frameType = frame.type,
                dialogueText = frame.text,
                frameBackground = frame.background,
                changeBackground = frame.changeBackground,
                character = frame.character,
                characterSide = frame.side,
                clothesType = frame.clothes,
                emotion = frame.emotion,
                hideCharacters = frame.hideCharacters
            }).ToArray();

            for (var index = 0; index < converted.Length; index++)
            {
                converted[index].choices = (frames[index].answers ?? Array.Empty<ChapterAnswer>()).Select(answer => new StoryChoice {
                    choiceText = answer.text,
                    statRequired = (answer.requirements ?? Array.Empty<StatRequired>()).ToList(),
                    statChanging = (answer.changes ?? Array.Empty<StatChanging>()).ToList(),
                    storyFrames = (answer.frames ?? Array.Empty<int>()).Select(id => converted[id]).ToArray()
                }).ToList();
            }
            return mainFrames.Skip(skipLeadQuote ? 1 : 0).Select(id => converted[id]).ToArray();
        }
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
