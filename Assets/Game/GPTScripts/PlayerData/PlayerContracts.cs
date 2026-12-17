using System;

namespace Ecliptic.PlayerData
{
    [Serializable]
    public sealed class ChapterCatalogDocument
    {
        public PublishedChapter[] chapters = Array.Empty<PublishedChapter>();
    }

    [Serializable]
    public sealed class PublishedChapter
    {
        public string storyId;
        public string chapterId;
        public string revision;
        public int price;
        public string[] prerequisites;
        public int[] mainFrames;
        public PublishedFrame[] frames;
        public PlayerStat[] stats;
    }

    [Serializable]
    public sealed class PublishedFrame
    {
        public bool choice;
        public PublishedAnswer[] answers;
    }

    [Serializable]
    public sealed class PublishedAnswer
    {
        public int[] frames;
        public PlayerStat[] requirements;
        public PlayerStat[] effects;
    }

    [Serializable]
    public sealed class PlayerStat
    {
        public string id;
        public string name;
        public int value;
    }

    [Serializable]
    public sealed class PlayerProfile
    {
        public int diamonds;
        public PlayerChapter[] chapters = Array.Empty<PlayerChapter>();
    }

    [Serializable]
    public sealed class PlayerChapter
    {
        public string storyId;
        public string chapterId;
        public bool purchased;
        public bool completed;
        public PlayerStat[] stats;
        public ChapterCheckpoint checkpoint;
    }

    [Serializable]
    public sealed class ChapterPurchase
    {
        public string storyId;
        public string chapterId;
        public int expectedPrice;
    }

    [Serializable]
    public sealed class ChapterCompletion
    {
        public string runId;
        public string storyId;
        public string chapterId;
        public string revision;
        public SelectedAnswer[] answers;
    }

    [Serializable]
    public sealed class ChapterCheckpoint
    {
        public const int Title = -1;
        public const int Epigraph = -2;

        public string runId;
        public string storyId;
        public string chapterId;
        public string revision;
        public int frame;
        public int position;
        public SelectedAnswer[] answers;
    }

    [Serializable]
    public sealed class SelectedAnswer
    {
        public int frame;
        public int answer;
    }
}
