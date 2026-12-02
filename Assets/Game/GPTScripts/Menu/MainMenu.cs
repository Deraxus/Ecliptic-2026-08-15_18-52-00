using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    public sealed class MainMenu : MonoBehaviour
    {
        private const string ChapterScene = "Assets/Scenes/Chapter01.unity";
        private const string ThemePreference = "Ecliptic.Menu.LightTheme";

        [Header("Screens")]
        public RectTransform safeArea;
        public GameObject library;
        public GameObject detail;
        public ScrollRect detailScroll;

        [Header("Library")]
        public Button featured;
        public Button huntCard;
        public Button eclipticCard;
        public Button themeButton;

        [Header("Story detail")]
        public Button backButton;
        public Button readButton;
        public Button chapterButton;
        public Image cover;
        public RectTransform coverViewport;
        public RectTransform detailBody;
        public TMP_Text storyTitle;
        public TMP_Text description;
        public GameObject chapterNumbers;
        public Sprite huntCover;
        public Sprite eclipticCover;
        public Sprite inactiveReadArt;

        [Header("Theme")]
        public Graphic[] backgrounds;
        public Graphic[] surfaces;
        public Graphic[] outlines;
        public Graphic[] primaryText;
        public Graphic[] secondaryText;

        private Rect lastSafeArea;
        private Vector2Int lastScreen;
        private bool lightTheme;
        private bool loading;
        private Sprite activeReadArt;
        private float coverHeight;
        private float detailHeight;
        private float detailBodyY;

        private void Awake()
        {
            featured.onClick.AddListener(OpenHunt);
            huntCard.onClick.AddListener(OpenHunt);
            eclipticCard.onClick.AddListener(OpenEcliptic);
            themeButton.onClick.AddListener(ToggleTheme);
            backButton.onClick.AddListener(OpenLibrary);
            readButton.onClick.AddListener(StartChapter);
            chapterButton.onClick.AddListener(StartChapter);
            activeReadArt = readButton.image.sprite;
            coverHeight = coverViewport.rect.height;
            detailHeight = detailScroll.content.rect.height;
            detailBodyY = detailBody.anchoredPosition.y;

            lightTheme = PlayerPrefs.GetInt(ThemePreference) == 1;
            ApplyTheme();
            OpenLibrary();
            UpdateSafeArea();
        }

        private void Update() => UpdateSafeArea();

        private void UpdateSafeArea()
        {
            var screen = new Vector2Int(Screen.width, Screen.height);
            var area = Screen.safeArea;
            if (screen.x <= 0 || screen.y <= 0 || (lastScreen == screen && lastSafeArea == area))
                return;

            lastScreen = screen;
            lastSafeArea = area;
            safeArea.anchorMin = new Vector2(area.xMin / screen.x, area.yMin / screen.y);
            safeArea.anchorMax = new Vector2(area.xMax / screen.x, area.yMax / screen.y);

            var designHeight = area.height * 412f / screen.x;
            var coverReduction = Mathf.Clamp((917f - designHeight) * .92f, 0, 170f);
            coverViewport.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, coverHeight - coverReduction);
            detailScroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, detailHeight - coverReduction);
            detailBody.anchoredPosition = new Vector2(detailBody.anchoredPosition.x, detailBodyY + coverReduction);
        }

        private void OpenLibrary()
        {
            detail.SetActive(false);
            library.SetActive(true);
            ClearSelection();
        }

        private void OpenHunt() => OpenStory(false);

        private void OpenEcliptic() => OpenStory(true);

        private void OpenStory(bool chapterAvailable)
        {
            cover.sprite = chapterAvailable ? eclipticCover : huntCover;
            storyTitle.text = chapterAvailable ? "Предел временного отчуждения" : "Сезон охоты";
            description.text = chapterAvailable
                ? "Когда-то давно все жили с единственной мыслью: может произойти что угодно, но годы не отнять. Сегодня свободное время — роскошь. Сильви всю жизнь жила с такими установками и борьбой — она или близкие."
                : "Триллер · Драма";
            chapterNumbers.SetActive(chapterAvailable);
            chapterButton.gameObject.SetActive(chapterAvailable);
            readButton.image.sprite = chapterAvailable ? activeReadArt : inactiveReadArt;
            readButton.interactable = chapterAvailable;

            library.SetActive(false);
            detail.SetActive(true);
            Canvas.ForceUpdateCanvases();
            detailScroll.verticalNormalizedPosition = 1f;
            ClearSelection();
        }

        private void StartChapter()
        {
            if (loading || !readButton.interactable)
                return;

            if (Application.CanStreamedLevelBeLoaded(ChapterScene))
            {
                loading = true;
                SceneManager.LoadSceneAsync(ChapterScene);
                return;
            }

#if UNITY_EDITOR
            loading = true;
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ChapterScene, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Debug.LogError("The Chapter01 scene is missing from this build profile.", this);
#endif
        }

        private void ToggleTheme()
        {
            lightTheme = !lightTheme;
            PlayerPrefs.SetInt(ThemePreference, lightTheme ? 1 : 0);
            PlayerPrefs.Save();
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            Paint(backgrounds, lightTheme ? new Color32(243, 234, 224, 255) : new Color32(26, 22, 19, 255));
            Paint(surfaces, lightTheme ? new Color32(252, 243, 233, 255) : new Color32(41, 34, 29, 255));
            Paint(outlines, lightTheme ? new Color32(211, 192, 177, 255) : new Color32(62, 53, 47, 255));
            Paint(primaryText, lightTheme ? new Color32(41, 29, 23, 255) : new Color32(244, 237, 230, 255));
            Paint(secondaryText, lightTheme ? new Color32(98, 75, 62, 255) : new Color32(157, 145, 137, 255));
            themeButton.image.color = lightTheme ? new Color32(72, 52, 40, 255) : Color.white;
        }

        private static void Paint(Graphic[] graphics, Color color)
        {
            foreach (var graphic in graphics)
                graphic.color = color;
        }

        private static void ClearSelection()
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }
}
