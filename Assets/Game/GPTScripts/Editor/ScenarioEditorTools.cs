using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ecliptic.Backgrounds;
using Ecliptic.Stats;
using Ecliptic.Story;
using Ecliptic.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ecliptic.Authoring
{
    [Serializable]
    internal sealed class WriterCatalog
    {
        public int schemaVersion = 1;
        public string initialBackgroundId;
        public WriterCharacter[] characters;
        public WriterBackground[] backgrounds;
        public WriterStat[] stats;
    }

    [Serializable]
    internal sealed class WriterCharacter
    {
        public string id;
        public string name;
        public WriterPose[] poses;
    }

    [Serializable]
    internal sealed class WriterPose
    {
        public string clothes;
        public string emotion;
        public string image;
    }

    [Serializable]
    internal sealed class WriterBackground
    {
        public string id;
        public string name;
        public string image;
    }

    [Serializable]
    internal sealed class WriterStat
    {
        public string id;
        public string name;
    }

    internal static class ScenarioEditorTools
    {
        private const string Menu = "Tools/Ecliptic/Scenario editor/";
        private const string StoryCatalogPath = "Assets/Game/Chapters/Catalog/Story Catalog.asset";
        private const string ReadingScenePath = "Assets/Scenes/Chapter01.unity";
        private const string WebsitePath = "Game/GPTScripts/ScenarioEditor~";

        private static string WebsiteFolder => Path.Combine(Application.dataPath, WebsitePath);

        [MenuItem(Menu + "Export selected Chapter Frames to JSON", false, 10)]
        private static void ExportSelected() => Guard(() =>
        {
            if (Selection.activeObject is not ChapterStory asset)
                throw new InvalidOperationException("Select a Chapter Frames asset in the Project window.");
            var path = EditorUtility.SaveFilePanel("Export chapter for writers", "", asset.name, "json");
            if (!string.IsNullOrEmpty(path))
                ScenarioJson.Write(path, ExportDocument(asset));
        });

        [MenuItem(Menu + "Export selected Chapter Frames to JSON", true)]
        [MenuItem(Menu + "Update selected Chapter Frames from JSON", true)]
        private static bool CanUseSelected() =>
            !EditorApplication.isPlayingOrWillChangePlaymode && Selection.activeObject is ChapterStory;

        [MenuItem(Menu + "Import JSON as new Chapter Frames", false, 11)]
        private static void ImportNew() => Guard(() =>
        {
            var document = PickDocument();
            if (document == null)
                return;
            var data = ScenarioJson.Convert(document, ReadingResources().stats);
            var title = string.IsNullOrWhiteSpace(document.chapterTitle) ? "Imported Chapter" : document.chapterTitle;
            foreach (var character in Path.GetInvalidFileNameChars())
                title = title.Replace(character, '_');
            var path = EditorUtility.SaveFilePanelInProject("Create Chapter Frames", title, "asset",
                "Choose a location for the new Chapter Frames asset.", "Assets/Game/Chapters");
            if (string.IsNullOrEmpty(path))
                return;
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            var asset = CreateChapterAsset(path, data);
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
            Debug.Log($"Imported {asset.frames.Length} frames into {path}. Assign this asset to a chapter in Story Definition.", asset);
        });

        internal static ChapterStory CreateChapterAsset(string path, (int[] mainFrames, ChapterFrame[] frames) data)
        {
            var asset = ScriptableObject.CreateInstance<ChapterStory>();
            asset.mainFrames = data.mainFrames;
            asset.frames = data.frames;
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.SaveAssetIfDirty(asset);
            return asset;
        }

        [MenuItem(Menu + "Update selected Chapter Frames from JSON", false, 12)]
        private static void UpdateSelected() => Guard(() =>
        {
            if (Selection.activeObject is not ChapterStory asset)
                throw new InvalidOperationException("Select the Chapter Frames asset to update.");
            var document = PickDocument();
            if (document == null)
                return;
            var data = ScenarioJson.Convert(document, ReadingResources().stats);
            if (!EditorUtility.DisplayDialog("Update chapter frames?",
                $"Replace the frame data in '{asset.name}' with {data.frames.Length} imported frames? References to the asset will be preserved.",
                "Update", "Cancel"))
                return;
            Undo.RecordObject(asset, "Import chapter frames");
            asset.mainFrames = data.mainFrames;
            asset.frames = data.frames;
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            Debug.Log($"Updated {asset.name} from writer JSON. Re-export player-data chapter rules if the local API is in use.", asset);
        });

        [MenuItem(Menu + "Export writer resource catalog", false, 20)]
        private static void ExportCatalog() => Guard(() =>
        {
            var path = EditorUtility.SaveFilePanel("Export resource catalog", WebsiteFolder, "catalog", "json");
            if (!string.IsNullOrEmpty(path))
                File.WriteAllText(path, JsonUtility.ToJson(CreateCatalog(), true));
        });

        [MenuItem(Menu + "Refresh website catalog and example", false, 21)]
        private static void RefreshWebsite() => Guard(() =>
        {
            ExportWebsiteData();
            Debug.Log($"Writer catalog and example updated in {WebsiteFolder}");
        });

        [MenuItem(Menu + "Import JSON as new Chapter Frames", true)]
        [MenuItem(Menu + "Export writer resource catalog", true)]
        [MenuItem(Menu + "Refresh website catalog and example", true)]
        private static bool CanEdit() => !EditorApplication.isPlayingOrWillChangePlaymode;

        private static ScenarioDocument PickDocument()
        {
            var path = EditorUtility.OpenFilePanel("Import writer chapter", "", "json");
            return string.IsNullOrEmpty(path) ? null : ScenarioJson.Read(path) ??
                throw new FormatException("The selected file does not contain a scenario document.");
        }

        internal static ScenarioDocument ExportDocument(ChapterStory asset)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<StoryCatalog>(StoryCatalogPath);
            if (catalog != null)
                foreach (var story in catalog.stories.Where(story => story != null))
                    for (var index = 0; index < story.chapters.Length; index++)
                        if (story.chapters[index]?.content == asset)
                            return ScenarioJson.Export(asset, story, index);
            return ScenarioJson.Export(asset);
        }

        internal static void ExportWebsiteData()
        {
            Directory.CreateDirectory(WebsiteFolder);
            File.WriteAllText(Path.Combine(WebsiteFolder, "catalog.json"), JsonUtility.ToJson(CreateCatalog(), true));
            var catalog = AssetDatabase.LoadAssetAtPath<StoryCatalog>(StoryCatalogPath);
            if (catalog == null)
                throw new InvalidOperationException("The story catalog could not be found.");
            foreach (var story in catalog.stories.Where(story => story != null && !story.InDevelopment))
                for (var index = 0; index < story.chapters.Length; index++)
                    if (story.chapters[index]?.content is { HasFrames: true } chapter)
                    {
                        ScenarioJson.Write(Path.Combine(WebsiteFolder, "example.json"),
                            ScenarioJson.Export(chapter, story, index));
                        return;
                    }
            throw new InvalidOperationException("The catalog has no published example chapter.");
        }

        internal static (HashSet<Stat> stats, Background initialBackground) ReadingResources()
        {
            var scene = SceneManager.GetSceneByPath(ReadingScenePath);
            var openedPreview = !scene.isLoaded;
            if (openedPreview)
                scene = EditorSceneManager.OpenPreviewScene(ReadingScenePath);
            try
            {
                var player = scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<ChapterPlayer>(true))
                    .FirstOrDefault(component => component != null);
                if (player == null || player.stats == null || player.backgrounds == null)
                    throw new InvalidOperationException("The chapter scene is missing its player, stats or backgrounds manager.");
                return (player.stats.allStats.Where(stat => stat != null).ToHashSet(), player.backgrounds.startBackground);
            }
            finally
            {
                if (openedPreview)
                    EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        private static WriterCatalog CreateCatalog()
        {
            var resources = ReadingResources();
            return new WriterCatalog
            {
                initialBackgroundId = ScenarioJson.AssetId(resources.initialBackground),
                stats = resources.stats.Select(stat => new WriterStat
                {
                    id = ScenarioJson.AssetId(stat),
                    name = stat.statName
                }).OrderBy(stat => stat.name, StringComparer.Ordinal).ToArray(),
                backgrounds = FindAssets<Background>().Select(background => new WriterBackground
                {
                    id = ScenarioJson.AssetId(background),
                    name = string.IsNullOrWhiteSpace(background.backgroundName) ? background.name : background.backgroundName,
                    image = Preview(background.backgroundSprite, false)
                }).OrderBy(background => background.name, StringComparer.Ordinal).ToArray(),
                characters = FindAssets<Character>().Select(character => new WriterCharacter
                {
                    id = ScenarioJson.AssetId(character),
                    name = string.IsNullOrWhiteSpace(character.characterName) ? character.name : character.characterName,
                    poses = character.clothes.SelectMany(clothes => clothes.emotions.Where(emotion => emotion.sprite != null)
                        .Select(emotion => new WriterPose
                        {
                            clothes = clothes.name.ToString(),
                            emotion = emotion.emotion.ToString(),
                            image = Preview(emotion.sprite, true)
                        })).ToArray()
                }).OrderBy(character => character.name, StringComparer.Ordinal).ToArray()
            };
        }

        private static IEnumerable<T> FindAssets<T>() where T : UnityEngine.Object =>
            AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/Game" })
                .Select(guid => AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid)))
                .Where(asset => asset != null);

        private static string Preview(Sprite sprite, bool transparent)
        {
            if (sprite == null)
                return "";
            var texture = sprite.texture;
            var rect = sprite.rect;
            var scale = Mathf.Min(1, 680f / Mathf.Max(rect.width, rect.height));
            var width = Mathf.Max(1, Mathf.RoundToInt(rect.width * scale));
            var height = Mathf.Max(1, Mathf.RoundToInt(rect.height * scale));
            var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Texture2D readable = null;
            try
            {
                Graphics.Blit(texture, target, new Vector2(rect.width / texture.width, rect.height / texture.height),
                    new Vector2(rect.x / texture.width, rect.y / texture.height));
                RenderTexture.active = target;
                readable = new Texture2D(width, height, TextureFormat.RGBA32, false);
                readable.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                readable.Apply();
                return (transparent ? "data:image/png;base64," : "data:image/jpeg;base64,") +
                    System.Convert.ToBase64String(transparent ? readable.EncodeToPNG() : readable.EncodeToJPG(82));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (readable != null)
                    UnityEngine.Object.DestroyImmediate(readable);
            }
        }

        private static void Guard(Action action)
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                Debug.LogError($"Scenario editor: {exception.Message}");
                EditorUtility.DisplayDialog("Scenario editor", exception.Message, "OK");
            }
        }
    }
}
