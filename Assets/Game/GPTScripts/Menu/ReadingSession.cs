using System;
using System.IO;
using System.Threading.Tasks;
using Ecliptic.PlayerData;
using UnityEngine;

namespace Ecliptic.UI
{
    public sealed class ReadingSession
    {
        private const string ChapterScene = "Assets/Scenes/Chapter01.unity";
        private const string MenuScene = "Assets/Scenes/MainMenu.unity";

        private static StoryProgress progress;
        private static string returnStoryId;

        public static ReadingSession Current { get; private set; }
        internal static StoryProgress Progress => progress ??=
            new StoryProgress(Path.Combine(Application.persistentDataPath, "story-progress.json"));

        public StoryDefinition Story { get; }
        public ChapterDefinition Chapter { get; }
        public int Number { get; }
        public bool UsesServer { get; }
        private string runId;

        private ReadingSession(StoryDefinition story, int index, bool usesServer)
        {
            Story = story;
            Chapter = story.chapters[index];
            Number = index + 1;
            UsesServer = usesServer;
            StartNewRun();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            progress = null;
            Current = null;
            returnStoryId = null;
        }

        internal static bool Begin(StoryDefinition story, int index)
        {
            if (!ChapterAccessRules.CanRead(GetAccess(story, index)))
                return false;

            Current = new ReadingSession(story, index, LocalPlayerServer.Enabled);
            if (LoadingScreen.GetOrCreate().TryLoadScene(ChapterScene, story.loadingArtwork))
                return true;

            Current = null;
            return false;
        }

        internal static ChapterAccess GetAccess(StoryDefinition story, int index)
        {
            if (!LocalPlayerServer.Enabled)
                return ChapterAccessRules.GetAccess(story, index, Progress);
            if (LocalPlayerServer.Profile == null)
                return ChapterAccess.ProfileUnavailable;
            return ChapterAccessRules.GetAccess(story, index,
                chapter => LocalPlayerServer.FindChapter(story.Id, chapter.Id)?.completed == true,
                chapter => LocalPlayerServer.FindChapter(story.Id, chapter.Id)?.purchased == true);
        }

        internal static int CountStartedChapters(StoryDefinition story)
        {
            if (story.InDevelopment)
                return 0;

            var usesServer = LocalPlayerServer.Enabled;
            var started = 0;
            foreach (var chapter in story.chapters)
            {
                if (chapter == null)
                    continue;
                if (usesServer)
                {
                    var saved = LocalPlayerServer.FindChapter(story.Id, chapter.Id);
                    if (saved?.completed == true || saved?.checkpoint != null)
                        started++;
                }
                else if (Progress.IsCompleted(story, chapter) || Progress.FindCheckpoint(story, chapter) != null)
                {
                    started++;
                }
            }
            return started;
        }

        public void MarkCompletedLocally() => Progress.MarkCompleted(Story, Chapter);

        internal static ReadingSession OpenPreview(StoryDefinition story) =>
            story?.chapters is { Length: > 0 } ? new ReadingSession(story, 0, false) : null;

        internal static ChapterCheckpoint FindCheckpoint(StoryDefinition story, ChapterDefinition chapter, bool usesServer)
        {
            if (!usesServer)
                return Progress.FindCheckpoint(story, chapter);
            var checkpoint = LocalPlayerServer.FindChapter(story.Id, chapter.Id)?.checkpoint;
            return checkpoint != null && checkpoint.revision == LocalPlayerServer.Revision(chapter) ? checkpoint : null;
        }

        public ChapterCheckpoint Checkpoint => FindCheckpoint(Story, Chapter, UsesServer);

        public void StartNewRun() => runId = Guid.NewGuid().ToString("N");

        public void Resume(ChapterCheckpoint checkpoint) => runId = checkpoint.runId;

        public Task<bool> SaveCheckpoint(int frame, int position, SelectedAnswer[] answers)
        {
            var checkpoint = new ChapterCheckpoint
            {
                runId = runId,
                storyId = Story.Id,
                chapterId = Chapter.Id,
                revision = LocalPlayerServer.Revision(Chapter),
                frame = frame,
                position = position,
                answers = answers
            };
            return UsesServer ? LocalPlayerServer.SaveCheckpointAsync(checkpoint) : Task.FromResult(Progress.SaveCheckpoint(checkpoint));
        }

        public ChapterCompletion CreateCompletion(SelectedAnswer[] answers) => new()
        {
            runId = runId,
            storyId = Story.Id,
            chapterId = Chapter.Id,
            revision = LocalPlayerServer.Revision(Chapter),
            answers = answers
        };

        public bool ReturnToMenu() => LoadingScreen.GetOrCreate().TryLoadScene(MenuScene);

        public bool ReturnToStory()
        {
            returnStoryId = Story.Id;
            if (LoadingScreen.GetOrCreate().TryLoadScene(MenuScene))
                return true;

            returnStoryId = null;
            return false;
        }

        internal static string EnterMenu()
        {
            var id = returnStoryId;
            returnStoryId = null;
            Current = null;
            return id;
        }

    }
}
