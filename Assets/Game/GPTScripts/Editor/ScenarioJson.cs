using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ecliptic.Backgrounds;
using Ecliptic.Characters;
using Ecliptic.Stats;
using Ecliptic.Story;
using Ecliptic.UI;
using UnityEditor;
using UnityEngine;

namespace Ecliptic.Authoring
{
    [Serializable]
    internal sealed class ScenarioDocument
    {
        public int schemaVersion = 1;
        public string storyId;
        public string storyTitle;
        public string chapterId;
        public string chapterTitle;
        public int chapterNumber = 1;
        public string epigraph;
        public bool useFirstFrameAsEpigraph;
        public string[] mainFrames;
        public ScenarioFrame[] frames;
    }

    [Serializable]
    internal sealed class ScenarioFrame
    {
        public string id;
        public string type;
        public string text;
        public bool changeBackground;
        public string backgroundId;
        public string characterId;
        public string side;
        public string clothes;
        public string emotion;
        public bool hideCharacters;
        public ScenarioAnswer[] answers;
    }

    [Serializable]
    internal sealed class ScenarioAnswer
    {
        public string text;
        public ScenarioStat[] requirements;
        public ScenarioStat[] changes;
        public string[] frames;
    }

    [Serializable]
    internal sealed class ScenarioStat
    {
        public string statId;
        public int amount;
    }

    internal static class ScenarioJson
    {
        public static string AssetId(UnityEngine.Object asset) => asset == null ? "" :
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));

        private static string FrameId(int index) => $"frame-{index + 1:D4}";

        public static ScenarioDocument Export(ChapterStory content, StoryDefinition story = null, int chapterIndex = -1)
        {
            if (content == null || content.frames == null || content.mainFrames == null)
                throw new FormatException("The selected Chapter Frames asset has no frame data.");

            var chapter = story != null && chapterIndex >= 0 ? story.chapters[chapterIndex] : null;
            return new ScenarioDocument
            {
                storyId = story != null ? story.Id : "",
                storyTitle = story != null ? story.title : "",
                chapterId = chapter?.Id ?? "",
                chapterTitle = chapter?.title ?? content.name,
                chapterNumber = chapterIndex >= 0 ? chapterIndex + 1 : 1,
                epigraph = chapter?.epigraph ?? "",
                useFirstFrameAsEpigraph = chapter?.useFirstFrameAsEpigraph ?? false,
                mainFrames = content.mainFrames.Select(FrameId).ToArray(),
                frames = content.frames.Select((frame, index) => new ScenarioFrame
                {
                    id = FrameId(index),
                    type = frame.type.ToString(),
                    text = frame.text ?? "",
                    changeBackground = frame.changeBackground,
                    backgroundId = AssetId(frame.background),
                    characterId = AssetId(frame.character),
                    side = frame.side.ToString(),
                    clothes = frame.clothes.ToString(),
                    emotion = frame.emotion.ToString(),
                    hideCharacters = frame.hideCharacters,
                    answers = (frame.answers ?? Array.Empty<ChapterAnswer>()).Select(answer => new ScenarioAnswer
                    {
                        text = answer.text ?? "",
                        requirements = (answer.requirements ?? Array.Empty<StatRequired>())
                            .Select(rule => new ScenarioStat { statId = AssetId(rule.stat), amount = rule.amount }).ToArray(),
                        changes = (answer.changes ?? Array.Empty<StatChanging>())
                            .Select(change => new ScenarioStat { statId = AssetId(change.stat), amount = change.amount }).ToArray(),
                        frames = (answer.frames ?? Array.Empty<int>()).Select(FrameId).ToArray()
                    }).ToArray()
                }).ToArray()
            };
        }

        public static ScenarioDocument Read(string path) => JsonUtility.FromJson<ScenarioDocument>(File.ReadAllText(path));

        public static void Write(string path, ScenarioDocument document) =>
            File.WriteAllText(path, JsonUtility.ToJson(document, true));

        // Validate and build all frame data before touching an asset in the project.
        public static (int[] mainFrames, ChapterFrame[] frames) Convert(ScenarioDocument document, HashSet<Stat> playableStats)
        {
            if (document == null || document.schemaVersion != 1)
                throw new FormatException("Unsupported scenario schema. Expected schemaVersion 1.");
            if (document.frames == null || document.mainFrames == null || document.mainFrames.Length == 0)
                throw new FormatException("A chapter must contain a main frame sequence.");
            if (document.useFirstFrameAsEpigraph && document.mainFrames.Length < 2)
                throw new FormatException("Add a readable frame after the epigraph.");

            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var index = 0; index < document.frames.Length; index++)
            {
                var frame = document.frames[index];
                if (frame == null || string.IsNullOrWhiteSpace(frame.id) || !indices.TryAdd(frame.id, index))
                    throw new FormatException($"Frame {index + 1} has a missing or duplicate ID.");
            }

            var main = ResolveFrames(document.mainFrames, "Main sequence");
            var frames = document.frames.Select(ConvertFrame).ToArray();
            if (document.useFirstFrameAsEpigraph && frames[main[0]].type == FrameType.ChooseOptions)
                throw new FormatException("The first frame used as an epigraph cannot contain a choice.");
            CheckCycles(frames);
            CheckAvailableAnswers(frames, main, document);
            return (main, frames);

            int[] ResolveFrames(string[] ids, string context)
            {
                if (ids == null)
                    throw new FormatException($"{context}: missing frame sequence.");
                return ids.Select(id => !string.IsNullOrEmpty(id) && indices.TryGetValue(id, out var index) ? index :
                    throw new FormatException($"{context}: unknown frame ID '{id}'.")).ToArray();
            }

            ChapterFrame ConvertFrame(ScenarioFrame source)
            {
                var context = $"Frame '{source.id}'";
                var frame = new ChapterFrame
                {
                    type = ParseEnum<FrameType>(source.type, context),
                    text = source.text ?? throw new FormatException($"{context}: missing text."),
                    changeBackground = source.changeBackground,
                    background = Resolve<Background>(source.backgroundId, source.changeBackground, context),
                    character = Resolve<Character>(source.characterId, false, context),
                    side = ParseEnum<Sides>(source.side, context),
                    clothes = ParseEnum<ClothesTypes>(source.clothes, context),
                    emotion = ParseEnum<Emotions>(source.emotion, context),
                    hideCharacters = source.hideCharacters,
                    answers = (source.answers ?? Array.Empty<ScenarioAnswer>()).Select(answer => ConvertAnswer(answer, context)).ToArray()
                };
                if (frame.type is FrameType.CharacterText or FrameType.ChooseOptions)
                {
                    if (frame.character == null)
                        throw new FormatException($"{context}: select a character.");
                    if (frame.side is not (Sides.Left or Sides.Right))
                        throw new FormatException($"{context}: select a left or right portrait.");
                    var clothes = frame.character.clothes.Find(item => item.name == frame.clothes);
                    if (clothes?.emotions.Find(emotion => emotion.emotion == frame.emotion)?.sprite == null)
                        throw new FormatException($"{context}: the selected outfit and emotion have no sprite.");
                }
                if (frame.type == FrameType.ChooseOptions && (frame.answers.Length == 0 ||
                    frame.answers.Any(answer => string.IsNullOrWhiteSpace(answer.text))))
                    throw new FormatException($"{context}: a choice needs at least one answer with text.");
                return frame;
            }

            ChapterAnswer ConvertAnswer(ScenarioAnswer answer, string context)
            {
                if (answer == null)
                    throw new FormatException($"{context}: empty answer.");
                return new ChapterAnswer
                {
                    text = answer.text ?? "",
                    requirements = (answer.requirements ?? Array.Empty<ScenarioStat>())
                        .Select(rule => new StatRequired { stat = ResolveStat(rule, context), amount = rule.amount }).ToArray(),
                    changes = (answer.changes ?? Array.Empty<ScenarioStat>())
                        .Select(change => new StatChanging { stat = ResolveStat(change, context), amount = change.amount }).ToArray(),
                    frames = ResolveFrames(answer.frames, context)
                };
            }

            Stat ResolveStat(ScenarioStat rule, string context)
            {
                if (rule == null)
                    throw new FormatException($"{context}: empty stat rule.");
                var stat = Resolve<Stat>(rule.statId, true, context);
                if (playableStats != null && !playableStats.Contains(stat))
                    throw new FormatException($"{context}: stat '{stat.statName}' is missing from the reading scene.");
                return stat;
            }
        }

        private static T Resolve<T>(string id, bool required, string context) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(id) && !required)
                return null;
            var path = string.IsNullOrEmpty(id) ? "" : AssetDatabase.GUIDToAssetPath(id);
            var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
            return asset != null ? asset : throw new FormatException($"{context}: unknown {typeof(T).Name} ID '{id}'.");
        }

        private static T ParseEnum<T>(string value, string context) where T : struct, Enum =>
            Enum.TryParse<T>(value, false, out var result) && Enum.GetName(typeof(T), result) == value ? result :
                throw new FormatException($"{context}: unsupported {typeof(T).Name} '{value}'.");

        private static void CheckAvailableAnswers(ChapterFrame[] frames, int[] main, ScenarioDocument document)
        {
            var tracked = frames.Where(frame => frame.type == FrameType.ChooseOptions)
                .SelectMany(frame => frame.answers).SelectMany(answer => answer.requirements)
                .Select(rule => rule.stat).Distinct().Select((stat, index) => (stat, index))
                .ToDictionary(item => item.stat, item => item.index);
            if (tracked.Count == 0)
                return;

            var pending = new Stack<(int[] sequence, int[] stats)>();
            pending.Push((document.useFirstFrameAsEpigraph ? main[1..] : main, new int[tracked.Count]));
            var visited = new HashSet<string>(StringComparer.Ordinal);
            // Match the web editor's bounded check of distinct choice states.
            while (visited.Count < 20_000 && pending.TryPop(out var state))
            {
                var index = Array.FindIndex(state.sequence, id => frames[id].type == FrameType.ChooseOptions);
                if (index < 0 || !visited.Add(string.Join(",", state.sequence[index..]) + ":" + string.Join(",", state.stats)))
                    continue;

                var frameId = state.sequence[index];
                var rest = state.sequence[(index + 1)..];
                var answers = frames[frameId].answers;
                var hasAvailableAnswer = false;
                for (var answerIndex = answers.Length - 1; answerIndex >= 0; answerIndex--)
                {
                    var answer = answers[answerIndex];
                    if (!answer.requirements.All(rule => state.stats[tracked[rule.stat]] >= rule.amount))
                        continue;

                    hasAvailableAnswer = true;
                    var next = (int[])state.stats.Clone();
                    foreach (var change in answer.changes)
                        if (tracked.TryGetValue(change.stat, out var statIndex))
                            next[statIndex] = unchecked(next[statIndex] + change.amount);
                    pending.Push((answer.frames.Concat(rest).ToArray(), next));
                }

                if (!hasAvailableAnswer)
                    throw new FormatException($"Frame {frameId + 1} ('{document.frames[frameId].id}'): every answer is locked on a reachable route.");
            }
        }

        private static void CheckCycles(ChapterFrame[] frames)
        {
            // Iterative DFS allows deep sequences without relying on the C# call stack.
            var state = new byte[frames.Length];
            var stack = new Stack<(int frame, bool exiting)>();
            for (var index = 0; index < frames.Length; index++)
            {
                if (state[index] != 0)
                    continue;
                stack.Push((index, false));
                while (stack.TryPop(out var entry))
                {
                    if (entry.exiting)
                    {
                        state[entry.frame] = 2;
                        continue;
                    }
                    if (state[entry.frame] == 1)
                        throw new FormatException($"Frame {entry.frame + 1}: circular choice sequence.");
                    if (state[entry.frame] == 2)
                        continue;
                    state[entry.frame] = 1;
                    stack.Push((entry.frame, true));
                    var frame = frames[entry.frame];
                    if (frame.type == FrameType.ChooseOptions)
                        foreach (var answer in frame.answers)
                            foreach (var child in answer.frames)
                                stack.Push((child, false));
                }
            }
        }
    }
}
