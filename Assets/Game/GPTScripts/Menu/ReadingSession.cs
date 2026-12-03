using System.IO;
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
            if (!ChapterAccessRules.CanRead(ChapterAccessRules.GetAccess(story, index, Progress)))
                return false;

            Current = new ReadingSession(story, index);
            if (TryLoad(ChapterScene))
                return true;

            Current = null;
            return false;
        }

        public void MarkCompleted() => Progress.MarkCompleted(Story, Chapter);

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
