using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ecliptic.PlayerData;
using Ecliptic.Stats;
using Ecliptic.Story;
using Ecliptic.UI;
using UnityEditor;
using UnityEngine;

internal static class PlayerDataTools
{
    private const string Menu = "Tools/Ecliptic/Player data/";
    private const string CatalogPath = "Assets/Game/Chapters/Catalog/Story Catalog.asset";

    [MenuItem(Menu + "Local server in Play Mode")]
    private static void ToggleMode() =>
        EditorPrefs.SetBool(LocalPlayerServer.EditorPreference, !LocalPlayerServer.Enabled);

    [MenuItem(Menu + "Local server in Play Mode", true)]
    private static bool UpdateMode()
    {
        MenuItemChecked();
        return !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    private static void MenuItemChecked() =>
        UnityEditor.Menu.SetChecked(Menu + "Local server in Play Mode", LocalPlayerServer.Enabled);

    [MenuItem(Menu + "Export chapter rules")]
    public static void ExportRules()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<StoryCatalog>(CatalogPath);
        if (catalog == null)
            throw new InvalidOperationException("The Ecliptic story catalog was not found.");

        var chapters = new List<PublishedChapter>();
        var stories = new HashSet<string>();
        foreach (var story in catalog.stories.Where(item => item != null && !item.InDevelopment))
        {
            if (!Guid.TryParseExact(story.Id, "N", out _) || !stories.Add(story.Id))
                throw new InvalidOperationException($"Missing or duplicate story ID in {story.name}.");

            var prerequisites = new List<string>();
            foreach (var chapter in story.chapters)
            {
                if (chapter?.content != null && chapter.content.HasFrames)
                    chapters.Add(ExportChapter(story, chapter, prerequisites));
                if (chapter == null || !Guid.TryParseExact(chapter.Id, "N", out _) || prerequisites.Contains(chapter.Id))
                    throw new InvalidOperationException($"Missing or duplicate chapter ID in {story.name}.");
                prerequisites.Add(chapter.Id);
            }
        }

        Directory.CreateDirectory(LocalPlayerServer.WorkingFolder);
        var path = Path.Combine(LocalPlayerServer.WorkingFolder, "catalog.json");
        File.WriteAllText(path, JsonUtility.ToJson(new ChapterCatalogDocument { chapters = chapters.ToArray() }, true));
        Debug.Log($"Ecliptic exported {chapters.Count} chapters to {path}");
    }

    private static PublishedChapter ExportChapter(StoryDefinition story, ChapterDefinition chapter, List<string> prerequisites)
    {
        var stats = new Dictionary<string, PlayerStat>();
        var content = chapter.content;
        var mainFrames = content.mainFrames.Skip(chapter.useFirstFrameAsEpigraph ? 1 : 0).ToArray();
        if (mainFrames.Length == 0)
            throw new InvalidOperationException($"Chapter {chapter.title} has no readable frames.");
        ValidateFrames(mainFrames);
        var frames = content.frames.Select(frame =>
        {
            var choice = frame.type == FrameType.ChooseOptions;
            var options = frame.answers ?? Array.Empty<ChapterAnswer>();
            if (choice && options.Length == 0)
                throw new InvalidOperationException($"Chapter {chapter.title} has a choice without answers.");
            return new PublishedFrame
            {
                choice = choice,
                answers = !choice ? Array.Empty<PublishedAnswer>() : options.Select(answer =>
                {
                    var branch = answer.frames ?? Array.Empty<int>();
                    ValidateFrames(branch);
                    return new PublishedAnswer
                    {
                        frames = branch,
                        requirements = (answer.requirements ?? Array.Empty<StatRequired>())
                            .Select(rule => StatValue(rule.stat, rule.amount)).ToArray(),
                        effects = (answer.changes ?? Array.Empty<StatChanging>())
                            .Select(change => StatValue(change.stat, change.amount)).ToArray()
                    };
                }).ToArray()
            };
        }).ToArray();

        return new PublishedChapter
        {
            storyId = story.Id,
            chapterId = chapter.Id,
            revision = LocalPlayerServer.Revision(chapter),
            price = chapter.coinPrice,
            prerequisites = prerequisites.ToArray(),
            mainFrames = mainFrames,
            frames = frames,
            stats = stats.Values.OrderBy(stat => stat.id, StringComparer.Ordinal).ToArray()
        };

        void ValidateFrames(int[] ids)
        {
            if (ids.Any(id => (uint)id >= content.frames.Length))
                throw new InvalidOperationException($"Chapter {chapter.title} references an invalid frame.");
        }

        PlayerStat StatValue(Stat stat, int amount)
        {
            var id = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(stat));
            if (string.IsNullOrEmpty(id))
                throw new InvalidOperationException($"Chapter {chapter.title} references a stat without a project asset.");
            if (!stats.ContainsKey(id))
                stats.Add(id, new PlayerStat { id = id, name = stat.statName });
            return new PlayerStat { id = id, value = amount };
        }
    }
}
