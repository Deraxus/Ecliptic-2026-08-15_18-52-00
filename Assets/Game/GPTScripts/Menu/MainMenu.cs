using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Ecliptic.PlayerData;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ecliptic.UI
{
    public sealed class MainMenu : MonoBehaviour
    {
        [Header("Screens")]
        public RectTransform safeArea;
        public GameObject library;
        public GameObject detail;
        public ScrollRect detailScroll;

        [Header("Library")]
        public StoryCatalog catalog;
        public ScrollRect libraryScroll;
        public RectTransform cards;
        public StoryCardView cardPrefab;
        public Button featured;
        public TMP_Text featuredTitle;
        public GameObject featuredGlow;

        [Header("Story detail")]
        public Button backButton;
        public Button readButton;
        public TMP_Text readLabel;
        public Button chapterButton;
        public TMP_Text chapterLabel;
        public Image cover;
        public RectTransform coverViewport;
        public RectTransform detailBody;
        public TMP_Text storyTitle;
        public TMP_Text description;
        public GameObject chapterNumbers;
        public TMP_Text chapterCount;
        public Sprite inactiveReadArt;

        [Header("Chapter selection")]
        public GameObject chapterList;
        public ScrollRect chapterScroll;
        public ChapterRowView chapterPrefab;
        public Button closeChapters;

        private Rect lastSafeArea;
        private Vector2Int lastScreen;
        private bool loading;
        private bool synchronizing;
        private Sprite activeReadArt;
        private float coverHeight;
        private float detailHeight;
        private float detailBodyY;
        private StoryDefinition selectedStory;
        private int recommendedChapter;
        private LoadingScreen loadingScreen;
        private readonly List<StoryCardView> storyCards = new();

        private void Awake()
        {
            loadingScreen = LoadingScreen.GetOrCreate();
            loadingScreen.OpenMenu("Подготовка меню…");
            featured.onClick.AddListener(() => OpenStory(catalog.featured));
            backButton.onClick.AddListener(OpenLibrary);
            readButton.onClick.AddListener(ReadOrSynchronize);
            chapterButton.onClick.AddListener(OpenChapterList);
            closeChapters.onClick.AddListener(CloseChapterList);
            activeReadArt = readButton.image.sprite;
            coverHeight = coverViewport.rect.height;
            detailHeight = detailScroll.content.rect.height;
            detailBodyY = detailBody.anchoredPosition.y;

            OpenLibrary();
            BuildLibrary();
            UpdateSafeArea();
            var returning = catalog.FindStory(ReadingSession.EnterMenu());
            if (returning != null)
                OpenStory(returning);
        }

        private IEnumerator Start()
        {
            yield return null;
            if (LocalPlayerServer.Enabled)
                SynchronizeProfile();
            else
                yield return loadingScreen.FinishMenu();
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

        private void BuildLibrary()
        {
            var hasFeatured = catalog.featured != null;
            featured.gameObject.SetActive(hasFeatured);
            featuredGlow.SetActive(hasFeatured);
            if (hasFeatured)
            {
                featured.image.sprite = catalog.featured.featuredArt != null ?
                    catalog.featured.featuredArt : catalog.featured.thumbnail;
                featuredTitle.text = catalog.featured.title;
            }

            foreach (var story in catalog.stories)
            {
                if (story == null)
                    continue;
                var card = Instantiate(cardPrefab, cards);
                card.Bind(story, OpenStory);
                storyCards.Add(card);
            }
            RefreshCardProgress();

            LayoutRebuilder.ForceRebuildLayoutImmediate(cards);
            libraryScroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                -cards.anchoredPosition.y + cards.rect.height + 24f);
        }

        private void RefreshCardProgress()
        {
            foreach (var card in storyCards)
                card.ShowProgress(ReadingSession.CountStartedChapters(card.Story), card.Story.chapters.Length);
        }

        private void OpenLibrary()
        {
            CloseChapterList();
            selectedStory = null;
            detail.SetActive(false);
            library.SetActive(true);
            ClearSelection();
        }

        private void OpenStory(StoryDefinition story)
        {
            if (story == null)
                return;
            selectedStory = story;
            cover.sprite = story.cover != null ? story.cover : story.thumbnail;
            cover.enabled = cover.sprite != null;
            storyTitle.text = story.title;
            description.text = string.IsNullOrWhiteSpace(story.synopsis) ? story.genre : story.synopsis;
            RefreshReadingActions();

            library.SetActive(false);
            detail.SetActive(true);
            Canvas.ForceUpdateCanvases();
            detailScroll.verticalNormalizedPosition = 1f;
            ClearSelection();
        }

        private void RefreshReadingActions()
        {
            if (selectedStory.InDevelopment)
            {
                recommendedChapter = -1;
                readButton.image.sprite = inactiveReadArt;
                readButton.interactable = false;
                readLabel.text = "В скором будем доступно";
                chapterNumbers.SetActive(false);
                chapterButton.gameObject.SetActive(false);
                return;
            }

            var chapters = selectedStory.chapters;
            var completed = 0;
            var firstUnfinished = -1;
            var resumable = -1;
            var access = ChapterAccess.Unpublished;
            for (var index = 0; index < chapters.Length; index++)
            {
                var current = ReadingSession.GetAccess(selectedStory, index);
                if (resumable < 0 && ChapterAccessRules.CanRead(current) &&
                    ReadingSession.FindCheckpoint(selectedStory, chapters[index], LocalPlayerServer.Enabled) != null)
                    resumable = index;
                if (current == ChapterAccess.Completed)
                    completed++;
                else if (firstUnfinished < 0)
                {
                    firstUnfinished = index;
                    access = current;
                }
            }

            var finished = chapters.Length > 0 && completed == chapters.Length;
            recommendedChapter = resumable >= 0 ? resumable : finished ? 0 : access == ChapterAccess.Available ? firstUnfinished : -1;
            var canRead = recommendedChapter >= 0;
            readButton.image.sprite = canRead ? activeReadArt : inactiveReadArt;
            readButton.interactable = canRead;
            readLabel.text = resumable >= 0 ? "ПРОДОЛЖИТЬ ЧТЕНИЕ" : finished ? "ЧИТАТЬ ЗАНОВО" :
                completed > 0 ? "ПРОДОЛЖИТЬ ЧТЕНИЕ" : "НАЧАТЬ ЧТЕНИЕ";
            chapterNumbers.SetActive(chapters.Length > 0);
            chapterButton.gameObject.SetActive(chapters.Length > 0);
            var displayedChapter = resumable >= 0 ? resumable + 1 : finished ? chapters.Length : firstUnfinished + 1;
            chapterCount.text = $"{displayedChapter} / {chapters.Length}";
            chapterLabel.text = $"Главы · {completed} из {chapters.Length} прочитано";
            if (LocalPlayerServer.Enabled && LocalPlayerServer.Profile == null)
            {
                readButton.image.sprite = synchronizing ? inactiveReadArt : activeReadArt;
                readButton.interactable = !synchronizing;
                readLabel.text = synchronizing ? "ЗАГРУЖАЕМ ПРОГРЕСС" : "ПОВТОРИТЬ СИНХРОНИЗАЦИЮ";
                chapterLabel.text = LocalPlayerServer.Error ?? "Загрузка прогресса";
            }
        }

        private void OpenChapterList()
        {
            if (selectedStory == null || selectedStory.InDevelopment)
                return;

            foreach (Transform row in chapterScroll.content)
            {
                row.gameObject.SetActive(false);
                Destroy(row.gameObject);
            }

            var chapters = selectedStory.chapters;
            for (var index = 0; index < chapters.Length; index++)
            {
                var chapterIndex = index;
                var chapter = chapters[index];
                var text = string.IsNullOrWhiteSpace(chapter?.title) ? $"Глава {index + 1}" : $"{index + 1}. {chapter.title}";
                var access = ReadingSession.GetAccess(selectedStory, index);
                if (LocalPlayerServer.Enabled && access == ChapterAccess.Completed)
                {
                    var result = LocalPlayerServer.FindChapter(selectedStory.Id, chapter.Id);
                    if (result.stats is { Length: > 0 })
                        text += "\n<size=75%>" + string.Join(" · ", result.stats.Select(stat => $"{stat.name} {stat.value}")) + "</size>";
                }
                Instantiate(chapterPrefab, chapterScroll.content).Bind(text, access, () => StartChapter(chapterIndex));
            }
            chapterList.SetActive(true);
            Canvas.ForceUpdateCanvases();
            chapterScroll.verticalNormalizedPosition = 1f;
            ClearSelection();
        }

        private void CloseChapterList()
        {
            chapterList.SetActive(false);
            ClearSelection();
        }

        private void StartChapter(int index)
        {
            if (!loading && selectedStory != null && index >= 0 && index < selectedStory.chapters.Length)
                loading = ReadingSession.Begin(selectedStory, index);
        }

        private void ReadOrSynchronize()
        {
            if (LocalPlayerServer.Enabled && LocalPlayerServer.Profile == null)
                SynchronizeProfile();
            else
                StartChapter(recommendedChapter);
        }

        private void SynchronizeProfile()
        {
            if (synchronizing)
                return;
            synchronizing = true;
            loadingScreen.OpenMenu("Загрузка профиля…");
            if (selectedStory != null)
                RefreshReadingActions();
            StartCoroutine(FetchProfile());
        }

        private IEnumerator FetchProfile()
        {
            yield return null;
            var request = LocalPlayerServer.RefreshAsync();
            while (!request.IsCompleted)
                yield return null;

            synchronizing = false;
            RefreshCardProgress();
            if (selectedStory != null)
            {
                RefreshReadingActions();
                if (chapterList.activeSelf)
                    OpenChapterList();
            }

            if (!request.IsCompletedSuccessfully || !request.Result)
            {
                if (request.IsFaulted)
                    Debug.LogException(request.Exception.GetBaseException());
                loadingScreen.ShowError(LocalPlayerServer.Error ?? "Не удалось загрузить профиль", SynchronizeProfile);
                yield break;
            }
            yield return loadingScreen.FinishMenu();
        }

        private void OnDestroy()
        {
            if (loadingScreen != null)
                loadingScreen.CloseMenu();
        }

        private static void ClearSelection()
        {
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }
}
