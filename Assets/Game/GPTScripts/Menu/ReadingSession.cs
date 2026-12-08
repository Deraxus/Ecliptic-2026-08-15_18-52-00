using System;
using System.IO;
using Ecliptic.PlayerData;
using UnityEngine;
using UnityEngine.SceneManagement;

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

        private ReadingSession(StoryDefinition story, int index)
        {
            Story = story;
            Chapter = story.chapters[index];
            Number = index + 1;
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

            Current = new ReadingSession(story, index);
            if (TryLoad(ChapterScene))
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

        public void MarkCompletedLocally() => Progress.MarkCompleted(Story, Chapter);

        public ChapterCompletion CreateCompletion(SelectedAnswer[] answers) => new()
        {
            runId = Guid.NewGuid().ToString("N"),
            storyId = Story.Id,
            chapterId = Chapter.Id,
            revision = LocalPlayerServer.Revision(Chapter),
            answers = answers
        };

        public bool ReturnToStory()
        {
            returnStoryId = Story.Id;
            if (TryLoad(MenuScene))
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

        private static bool TryLoad(string path)
        {
            if (Application.CanStreamedLevelBeLoaded(path))
                return SceneManager.LoadSceneAsync(path) != null;

#if UNITY_EDITOR
            return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                path, new LoadSceneParameters(LoadSceneMode.Single)) != null;
#else
            Debug.LogError($"The scene {path} is missing from this build profile.");
            return false;
#endif
        }
    }
}
