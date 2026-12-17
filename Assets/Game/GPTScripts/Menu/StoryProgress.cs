using System;
using System.Collections.Generic;
using System.IO;
using Ecliptic.PlayerData;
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
            public List<ChapterCheckpoint> checkpoints = new();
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

        public ChapterCheckpoint FindCheckpoint(StoryDefinition story, ChapterDefinition chapter) =>
            save.checkpoints.Find(item => item.storyId == story.Id && item.chapterId == chapter.Id);

        public bool SaveCheckpoint(ChapterCheckpoint checkpoint)
        {
            var next = Copy();
            next.checkpoints.RemoveAll(item => item.storyId == checkpoint.storyId && item.chapterId == checkpoint.chapterId);
            next.checkpoints.Add(checkpoint);
            return Write(next);
        }

        public bool MarkCompleted(StoryDefinition story, ChapterDefinition chapter)
        {
            var key = Key(story, chapter);
            if (save.completedChapters.Contains(key) && FindCheckpoint(story, chapter) == null)
                return true;
            var next = Copy();
            if (!next.completedChapters.Contains(key))
                next.completedChapters.Add(key);
            next.checkpoints.RemoveAll(item => item.storyId == story.Id && item.chapterId == chapter.Id);
            return Write(next);
        }

        private Save Copy() => new()
        {
            completedChapters = new List<string>(save.completedChapters),
            checkpoints = new List<ChapterCheckpoint>(save.checkpoints)
        };

        private bool Write(Save next)
        {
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
                if (loaded != null)
                {
                    loaded.checkpoints ??= new List<ChapterCheckpoint>();
                    loaded.checkpoints.RemoveAll(item => item == null);
                }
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
