using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    public sealed class LoadingScreen : MonoBehaviour
    {
        private const string PrefabPath = "Ecliptic/Loading Screen";
        private static LoadingScreen instance;

        [Header("Minimum display time")]
        [SerializeField, Min(0f), Tooltip("Minimum time in seconds for the main menu loading screen. Set to 0 to disable the delay.")]
        private float menuMinimumSeconds = 3f;
        [SerializeField, Min(0f), Tooltip("Minimum time in seconds when opening a chapter or returning to the menu. Set to 0 to disable the delay.")]
        private float sceneMinimumSeconds = 3f;

        [Header("View")]
        [SerializeField] private GameObject overlay;
        [SerializeField] private RectTransform viewport;
        [SerializeField] private RawImage artwork;
        [SerializeField] private Texture startupArtwork;
        [SerializeField] private RectTransform indicator;
        [SerializeField] private TMP_Text status;
        [SerializeField] private GameObject errorActions;
        [SerializeField] private Button retryButton;
        [SerializeField] private Button menuButton;

        private bool menuLoading;
        private bool sceneLoading;
        private bool storyArtwork;
        private double visibleSince;
        private Action retry;

        private double VisibleSeconds => Time.unscaledTimeAsDouble - visibleSince;

        public static LoadingScreen GetOrCreate()
        {
            if (instance == null)
            {
                instance = Instantiate(Resources.Load<LoadingScreen>(PrefabPath));
                DontDestroyOnLoad(instance.gameObject);
            }
            return instance;
        }

        private void Awake()
        {
            retryButton.onClick.AddListener(() => retry?.Invoke());
            menuButton.onClick.AddListener(CloseMenu);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => instance = null;

        public void OpenMenu(string message)
        {
            menuLoading = true;
            Show(null, message);
        }

        public void SetStatus(string message) => status.text = message;

        public IEnumerator FinishMenu()
        {
            while (VisibleSeconds < Mathf.Max(0f, menuMinimumSeconds))
                yield return null;
            CloseMenu();
        }

        public void ShowError(string message, Action retryAction)
        {
            retry = retryAction;
            SetStatus(message);
            indicator.gameObject.SetActive(false);
            errorActions.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(retryButton.gameObject);
        }

        public void CloseMenu()
        {
            menuLoading = false;
            if (!sceneLoading)
                Hide();
        }

        public bool TryLoadScene(string path, Texture storyCover = null)
        {
            if (sceneLoading || menuLoading)
                return false;
            AsyncOperation operation;
            try
            {
                if (Application.CanStreamedLevelBeLoaded(path))
                    operation = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
                else
                {
#if UNITY_EDITOR
                    operation = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                        path, new LoadSceneParameters(LoadSceneMode.Single));
#else
                    Debug.LogError($"The scene {path} is missing from this build profile.");
                    return false;
#endif
                }
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                Debug.LogError($"Unable to load {path}. {exception.Message}");
                return false;
            }
            if (operation == null)
                return false;

            sceneLoading = true;
            operation.allowSceneActivation = false;
            Show(storyCover, "0%");
            StartCoroutine(WaitForScene(operation));
            return true;
        }

        private IEnumerator WaitForScene(AsyncOperation operation)
        {
            var minimumSeconds = Mathf.Max(0f, sceneMinimumSeconds);
            var lastPercent = 0;
            while (operation.progress < .9f || VisibleSeconds < minimumSeconds)
            {
                var sceneProgress = operation.progress / .9f;
                var displayProgress = minimumSeconds > 0f ? (float)(VisibleSeconds / minimumSeconds) : 1f;
                var percent = Mathf.Min(99, Mathf.FloorToInt(Mathf.Min(sceneProgress, displayProgress) * 100f));
                if (percent != lastPercent)
                {
                    SetStatus($"{percent}%");
                    lastPercent = percent;
                }
                yield return null;
            }
            SetStatus("100%");
            operation.allowSceneActivation = true;
            yield return operation;
            yield return null;
            sceneLoading = false;
            if (!menuLoading)
                Hide();
        }

        private void Show(Texture cover, string message)
        {
            if (!overlay.activeSelf || errorActions.activeSelf)
                visibleSince = Time.unscaledTimeAsDouble;
            retry = null;
            storyArtwork = cover != null;
            artwork.texture = cover != null ? cover : startupArtwork;
            errorActions.SetActive(false);
            indicator.gameObject.SetActive(true);
            indicator.localRotation = Quaternion.identity;
            SetStatus(message);
            EventSystem.current?.SetSelectedGameObject(null);
            overlay.SetActive(true);
            FitArtwork();
        }

        private void Hide()
        {
            if (overlay.activeSelf)
                EventSystem.current?.SetSelectedGameObject(null);
            overlay.SetActive(false);
            retry = null;
        }

        private void Update()
        {
            if (overlay.activeSelf)
                indicator.Rotate(0, 0, -70 * Time.unscaledDeltaTime);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (overlay != null && overlay.activeSelf)
                FitArtwork();
        }

        private void FitArtwork()
        {
            var scale = Mathf.Max(viewport.rect.width / 412f, viewport.rect.height / 917f);
            var size = storyArtwork ? new Vector2(573, 1026) : new Vector2(518.51f, 929);
            artwork.rectTransform.sizeDelta = size * scale;
            artwork.rectTransform.anchoredPosition = (storyArtwork ? new Vector2(-12.5f, -12.5f) : new Vector2(0, -6)) * scale;
        }
    }
}
