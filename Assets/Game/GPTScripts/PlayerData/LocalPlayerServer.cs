using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Ecliptic.UI;
using UnityEngine;

namespace Ecliptic.PlayerData
{
    public static class LocalPlayerServer
    {
        private static readonly HttpClient http = new(new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false
        })
        {
            BaseAddress = new Uri("http://127.0.0.1:5087/"),
            Timeout = TimeSpan.FromSeconds(5)
        };
        private static readonly SemaphoreSlim operation = new(1);

        public static string EditorPreference => "Ecliptic.PlayerData.LocalServer." + Application.dataPath;
        public static string WorkingFolder => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Ecliptic-Server");
        public static PlayerProfile Profile { get; private set; }
        public static string Error { get; private set; }
        public static bool CompletionRejected { get; private set; }

        public static bool Enabled
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorPrefs.GetBool(EditorPreference);
#else
                return false;
#endif
            }
        }

        public static string Revision(ChapterDefinition chapter)
        {
#if UNITY_EDITOR
            var path = UnityEditor.AssetDatabase.GetAssetPath(chapter.content);
            return UnityEditor.AssetDatabase.GetAssetDependencyHash(path) + (chapter.useFirstFrameAsEpigraph ? "-quote" : "-all");
#else
            return string.Empty;
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Profile = null;
            Error = null;
            CompletionRejected = false;
        }

        public static PlayerChapter FindChapter(string storyId, string chapterId) =>
            Array.Find(Profile?.chapters ?? Array.Empty<PlayerChapter>(),
                entry => entry.storyId == storyId && entry.chapterId == chapterId);

        public static Task<bool> RefreshAsync() => Perform(async () =>
        {
            await FlushPendingAsync();
            Profile = await SendAsync(HttpMethod.Get, "v1/me");
            return true;
        });

        public static Task<bool> SaveCheckpointAsync(ChapterCheckpoint checkpoint) => Perform(async () =>
        {
            Profile = await SendAsync(HttpMethod.Put, "v1/chapters/checkpoint", JsonUtility.ToJson(checkpoint));
            return true;
        });

        public static Task<bool> CompleteAsync(ChapterCompletion result) => Perform(async () =>
        {
            var path = PendingPath;
            if (File.Exists(path))
            {
                var existing = JsonUtility.FromJson<ChapterCompletion>(File.ReadAllText(path));
                if (existing.runId == result.runId)
                    return await FlushPendingAsync();
                await FlushPendingAsync();
            }

            Directory.CreateDirectory(WorkingFolder);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(result));
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
            return await FlushPendingAsync();
        });

        private static string PendingPath => Path.Combine(WorkingFolder, "pending-completion.json");

        private static async Task<bool> FlushPendingAsync()
        {
            var path = PendingPath;
            if (!File.Exists(path))
                return true;

            try
            {
                Profile = await SendAsync(HttpMethod.Post, "v1/chapters/complete", File.ReadAllText(path));
                File.Delete(path);
                return true;
            }
            catch (RejectedRequest exception) when (exception.Status is 400 or 404 or 409 or 422)
            {
                var rejected = Path.Combine(WorkingFolder, $"rejected-completion-{Guid.NewGuid():N}.json");
                File.Move(path, rejected);
                Debug.LogWarning($"Ecliptic server rejected a completion with HTTP {exception.Status}. Saved locally at {rejected}.");
                Error = "Сервер отклонил результат";
                CompletionRejected = true;
                return false;
            }
        }

        private static async Task<bool> Perform(Func<Task<bool>> action)
        {
            await operation.WaitAsync();
            try
            {
                Error = null;
                CompletionRejected = false;
                return await action();
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or IOException or
                                               UnauthorizedAccessException or ArgumentException or RejectedRequest)
            {
                Error = exception is RejectedRequest rejected && rejected.Status == 401
                    ? "Проверьте ключ локального сервера" : "Локальный сервер недоступен";
                Debug.LogWarning($"Ecliptic local player data: {Error} ({exception.GetType().Name}).");
                return false;
            }
            finally
            {
                operation.Release();
            }
        }

        private static async Task<PlayerProfile> SendAsync(HttpMethod method, string route, string body = null)
        {
            var token = File.ReadAllText(Path.Combine(WorkingFolder, "client-token.txt")).Trim();
            using var request = new HttpRequestMessage(method, route);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null)
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");

            using var response = await http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                throw new RejectedRequest((int)response.StatusCode);

            var profile = JsonUtility.FromJson<PlayerProfile>(await response.Content.ReadAsStringAsync());
            if (profile?.chapters == null)
                throw new IOException("The local server did not return a valid player profile.");
            // JsonUtility can materialize a null nested object as an instance with empty fields.
            foreach (var chapter in profile.chapters)
                if (chapter?.checkpoint != null && string.IsNullOrEmpty(chapter.checkpoint.runId))
                    chapter.checkpoint = null;
            return profile;
        }

        private sealed class RejectedRequest : Exception
        {
            public int Status { get; }
            public RejectedRequest(int status) => Status = status;
        }
    }
}
