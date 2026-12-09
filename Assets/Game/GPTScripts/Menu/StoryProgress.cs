using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Ecliptic.UI
{
    public sealed class StoryProgress
    {
        [Serializable]
        private sealed class Save
        {
            public int version = 1;
            public List<string> completedChapters = new();
        }

        private readonly string path;
        private Save save;

        public StoryProgress(string path)
        {
            this.path = path;
            save = Read(path) ?? Read(path + ".bak") ?? new Save();
        }

        public bool IsCompleted(StoryDefinition story, ChapterDefinition chapter) =>
            save.completedChapters.Contains(Key(story, chapter));

        public bool MarkCompleted(StoryDefinition story, ChapterDefinition chapter)
        {
            var key = Key(story, chapter);
            if (save.completedChapters.Contains(key))
                return true;

            var next = new Save { completedChapters = new List<string>(save.completedChapters) { key } };
            var temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temporary, JsonUtility.ToJson(next));
                if (File.Exists(path))
                    File.Replace(temporary, path, path + ".bak");
                else
                    File.Move(temporary, path);
                save = next;
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not save reading progress. {exception.Message}");
                return false;
            }
        }

        private static Save Read(string file)
        {
            try
            {
                if (!File.Exists(file))
                    return null;
                var loaded = JsonUtility.FromJson<Save>(File.ReadAllText(file));
                return loaded?.version == 1 && loaded.completedChapters != null ? loaded : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning($"Could not read reading progress. {exception.Message}");
                return null;
            }
        }

        private static string Key(StoryDefinition story, ChapterDefinition chapter) => story.Id + "/" + chapter.Id;
    }

    public enum ChapterAccess
    {
        Unpublished,
        PreviousChapterRequired,
        RequiresPurchase,
        Available,
        Completed,
        ProfileUnavailable
    }

    public static class ChapterAccessRules
    {
        public static ChapterAccess GetAccess(StoryDefinition story, int index, StoryProgress progress)
            => GetAccess(story, index, chapter => progress.IsCompleted(story, chapter), _ => false);

        internal static ChapterAccess GetAccess(StoryDefinition story, int index,
            Func<ChapterDefinition, bool> isCompleted, Func<ChapterDefinition, bool> isPurchased)
        {
            if (story.InDevelopment)
                return ChapterAccess.Unpublished;

            var chapter = story.chapters[index];
            if (chapter == null || chapter.content == null || !chapter.content.HasFrames ||
                string.IsNullOrEmpty(story.Id) || string.IsNullOrEmpty(chapter.Id))
                return ChapterAccess.Unpublished;
            if (isCompleted(chapter))
                return ChapterAccess.Completed;

            for (var previous = 0; previous < index; previous++)
            {
                var prerequisite = story.chapters[previous];
                if (prerequisite == null || !isCompleted(prerequisite))
                    return ChapterAccess.PreviousChapterRequired;
            }

            return chapter.coinPrice > 0 && !isPurchased(chapter) ? ChapterAccess.RequiresPurchase : ChapterAccess.Available;
        }

        public static bool CanRead(ChapterAccess access) =>
            access is ChapterAccess.Available or ChapterAccess.Completed;
    }
}
