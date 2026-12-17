using Ecliptic.PlayerData;

namespace Ecliptic.PlayerServer;

internal sealed class ChapterRules(ChapterCatalogDocument document)
{
    private readonly Dictionary<(string story, string chapter), PublishedChapter> chapters =
        document.chapters.ToDictionary(chapter => (chapter.storyId, chapter.chapterId));

    public PublishedChapter Find(string story, string chapter) => chapters.GetValueOrDefault((story, chapter));

    public static bool CanResume(PublishedChapter chapter, ChapterCheckpoint checkpoint)
    {
        return checkpoint.frame is ChapterCheckpoint.Title or ChapterCheckpoint.Epigraph
            ? checkpoint.position == 0 && checkpoint.answers.Length == 0
            : Evaluate(chapter, checkpoint.answers, checkpoint) != null;
    }

    public static PlayerStat[] Evaluate(PublishedChapter chapter, SelectedAnswer[] answers, ChapterCheckpoint checkpoint = null)
    {
        if (answers == null || answers.Length > 512)
            return null;

        var stats = chapter.stats.ToDictionary(stat => stat.id, _ => 0);
        var remaining = new Stack<(int[] frames, int position)>();
        remaining.Push((chapter.mainFrames, 0));
        var answerIndex = 0;
        var frameCount = 0;
        while (remaining.TryPop(out var segment))
        {
            if (segment.position == segment.frames.Length)
                continue;
            if (++frameCount > 100_000)
                return null;

            var frameId = segment.frames[segment.position];
            if (checkpoint != null && frameCount == checkpoint.position)
                return checkpoint.frame == frameId && answerIndex == answers.Length ? Array.Empty<PlayerStat>() : null;
            var frame = chapter.frames[frameId];
            remaining.Push((segment.frames, segment.position + 1));
            if (!frame.choice)
                continue;

            if (answerIndex == answers.Length)
                return null;
            var selected = answers[answerIndex++];
            if (selected == null || selected.frame != frameId || (uint)selected.answer >= frame.answers.Length)
                return null;

            var answer = frame.answers[selected.answer];
            if (answer.requirements.Any(rule => stats[rule.id] < rule.value))
                return null;
            foreach (var effect in answer.effects)
                stats[effect.id] = checked(stats[effect.id] + effect.value);
            remaining.Push((answer.frames, 0));
        }

        if (checkpoint != null || answerIndex != answers.Length)
            return null;
        return chapter.stats.Select(stat => new PlayerStat { id = stat.id, name = stat.name, value = stats[stat.id] }).ToArray();
    }
}
