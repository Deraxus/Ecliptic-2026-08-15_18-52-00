using System.Collections;
using System.Collections.Generic;
using Ecliptic.Backgrounds;
using Ecliptic.Characters;
using Ecliptic.Dialogue;
using Ecliptic.PlayerData;
using Ecliptic.Stats;
using Ecliptic.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.Story
{
    [RequireComponent(typeof(ChapterMotion))]
    public sealed class ChapterPlayer : MonoBehaviour
    {
        public ChapterStory story;
        public DialogueManager dialogue;
        public CharacterManager characters;
        public BackgroundManager backgrounds;
        public StatManager stats;

        public GameObject title;
        public TMP_Text chapterNumberText;
        public TMP_Text chapterNameText;
        public GameObject epigraph;
        public TMP_Text epigraphText;
        public GameObject storyView;
        public Button advance;
        public GameObject results;
        public Button replay;
        public Button backToStory;
        public ResultRow[] resultRows;

        [System.Serializable]
        public struct ResultRow
        {
            public Stat stat;
            public TMP_Text amount;
            public TMP_Text change;
        }

        public GameObject choicePanel;
        public TMP_Text question;
        public Transform answers;
        public Button answerPrefab;

        public GameObject statBadge;
        public Image badgeIcon;
        public TMP_Text badgeName;
        public TMP_Text badgeAmount;
        public Stat[] badgeStats;
        public Sprite[] badgeIcons;

        [SerializeField] private StoryDefinition previewStory;
        [SerializeField] private RectTransform safeUi;
        [SerializeField] private Sprite exitButtonCircle;
        [SerializeField] private Sprite exitPanelArt;
        [SerializeField] private TMP_FontAsset exitFont;

        public StoryFrame CurrentFrame => storyManager?.CurrentStoryFrame;

        private enum State { Title, Epigraph, Reading, Choice, ConfirmingChoice, Results, Replaying }

        private readonly List<Button> choiceButtons = new();
        private readonly Queue<StatChanging> badges = new();
        private Coroutine badgePresentation;
        private AspectRatioFitter backgroundFit;
        private ChapterMotion motion;
        private GameObject questionPanel;
        private State state;
        private ChapterStoryManager storyManager;
        private StoryFrame[] chapterFrames;
        private ReadingSession session;
        private string openingQuote;
        private ChapterCompletion pendingCompletion;
        private bool savingCompletion;
        private TMP_Text returnLabel;
        private ChapterExitDialog exitDialog;
        private bool savingCheckpoint;

        private void Start()
        {
            motion = GetComponent<ChapterMotion>();
            questionPanel = question.transform.parent.gameObject;
            backgroundFit = backgrounds.mainBackgroundImage.GetComponent<AspectRatioFitter>();
            advance.onClick.AddListener(Advance);
            replay.onClick.AddListener(Replay);
            backToStory.onClick.AddListener(ReturnToStory);
            returnLabel = backToStory.GetComponentInChildren<TMP_Text>(true);
            session = ReadingSession.Current ?? ReadingSession.OpenPreview(previewStory);
            var content = story;
            var useFirstFrameAsEpigraph = true;
            if (session != null)
            {
                var chapter = session.Chapter;
                content = chapter.content;
                useFirstFrameAsEpigraph = chapter.useFirstFrameAsEpigraph;
                openingQuote = chapter.epigraph;
                chapterNumberText.text = $"Глава {session.Number}";
                chapterNameText.text = chapter.title;
            }
            if (useFirstFrameAsEpigraph)
                openingQuote = content.LeadQuote;
            chapterFrames = content.ToStoryFrames(useFirstFrameAsEpigraph);
            storyManager = new ChapterStoryManager(stats);
            storyManager.FrameChanged += Show;
            storyManager.StatChanged += ShowStatChange;
            storyManager.Completed += ShowResults;
            if (session != null && safeUi != null)
                exitDialog = new ChapterExitDialog(safeUi, exitButtonCircle, exitPanelArt, exitFont, OpenExit, ConfirmExit);
            ShowOpening();
            RestoreCheckpoint();
        }

        private void OpenExit()
        {
            if (state is State.Title or State.Epigraph or State.Reading or State.Choice)
                exitDialog.Open();
        }

        private async void ConfirmExit()
        {
            if (savingCheckpoint || !exitDialog.IsOpen)
                return;
            savingCheckpoint = true;
            exitDialog.SetMessage("Сохраняем место чтения…", true);
            var frame = state switch
            {
                State.Title => ChapterCheckpoint.Title,
                State.Epigraph => ChapterCheckpoint.Epigraph,
                _ => CurrentFrame.id
            };
            var saved = await session.SaveCheckpoint(frame, storyManager.Position, storyManager.GetSelectedAnswers());
            if (!this)
                return;
            savingCheckpoint = false;
            if (saved && session.ReturnToMenu())
            {
                state = State.Replaying;
                exitDialog.SetMessage("Место чтения сохранено", true);
                return;
            }
            exitDialog.SetMessage(saved ? "Не удалось открыть меню. Повторить?" :
                "Не удалось сохранить место чтения. Повторить?", false);
        }

        private void RestoreCheckpoint()
        {
            var checkpoint = session?.Checkpoint;
            if (checkpoint == null || !System.Guid.TryParseExact(checkpoint.runId, "N", out _))
                return;
            if (checkpoint.frame == ChapterCheckpoint.Title)
            {
                session.Resume(checkpoint);
                return;
            }
            if (checkpoint.frame == ChapterCheckpoint.Epigraph)
            {
                if (!string.IsNullOrWhiteSpace(openingQuote))
                {
                    Advance();
                    session.Resume(checkpoint);
                }
                return;
            }

            var speed = motion.speed;
            motion.speed = 0;
            motion.FinishTransitions();
            motion.Snap(title, false);
            OpenStoryView();
            var restored = storyManager.TryRestore(checkpoint);
            motion.speed = speed;
            if (restored)
                session.Resume(checkpoint);
            else
                StartOver();
        }

        private void ReturnToStory()
        {
            if (state != State.Results || savingCompletion || !motion.AcceptsInput(backToStory.gameObject))
                return;
            if (pendingCompletion != null)
            {
                SaveCompletion();
                return;
            }
            if (session != null && session.ReturnToStory())
                state = State.Replaying;
        }

        private void Replay()
        {
            if (state != State.Results || pendingCompletion != null || !motion.AcceptsInput(replay.gameObject))
                return;
            state = State.Replaying;
            SetResultsContents(false);
            var duration = Mathf.Max(motion.results.disappearance.seconds, motion.resultItem.disappearance.seconds);
            if (motion.speed > 0 && duration > 0)
                StartCoroutine(ReplayAfterResults(duration));
            else
                StartOver();
        }

        private IEnumerator ReplayAfterResults(float duration)
        {
            yield return motion.Wait(duration);
            StartOver();
        }

        private void StartOver()
        {
            session?.StartNewRun();
            foreach (var stat in stats.allStats)
                stats.stats[stat] = 0;
            ShowOpening();
        }

        private void ShowOpening()
        {
            state = State.Title;
            exitDialog?.SetAvailable(true);
            storyManager.Initialize(chapterFrames);
            motion.FinishTransitions();
            ClearBadge();
            characters.HideCharacters();
            SetBackground(backgrounds.startBackground);
            backgrounds.mainBackgroundImage.gameObject.SetActive(false);
            storyView.SetActive(false);
            choicePanel.SetActive(true);
            motion.Snap(title, false);
            motion.Snap(epigraph, false);
            motion.Snap(dialogue.mainCharacterImage.gameObject, false);
            motion.Snap(dialogue.mainDialogueImage.gameObject, false);
            motion.Snap(questionPanel, false);
            foreach (var button in choiceButtons)
                motion.Snap(button.gameObject, false);
            motion.Snap(motion.resultCover, false);
            foreach (var row in resultRows)
                motion.Snap(row.amount.transform.parent.gameObject, false);
            motion.Snap(replay.gameObject, false);
            motion.Snap(backToStory.gameObject, false);
            results.SetActive(false);
            advance.gameObject.SetActive(true);
            motion.BeginIntroZoom();
            motion.SetVisible(title, true, motion.title, new Vector2(0, -12));
        }

        private void Advance()
        {
            if (exitDialog?.IsOpen == true)
                return;
            switch (state)
            {
                case State.Title:
                    motion.SetVisible(title, false, motion.title, new Vector2(0, -12));
                    if (string.IsNullOrWhiteSpace(openingQuote))
                    {
                        StartReading();
                    }
                    else
                    {
                        epigraphText.text = openingQuote;
                        state = State.Epigraph;
                        motion.SetVisible(epigraph, true, motion.epigraph, new Vector2(0, -8));
                    }
                    break;

                case State.Epigraph:
                    motion.SetVisible(epigraph, false, motion.epigraph, new Vector2(0, -8));
                    StartReading();
                    break;

                case State.Reading:
                    storyManager.NextFrame();
                    break;
            }
        }

        private void StartReading()
        {
            OpenStoryView();
            storyManager.NextFrame();
        }

        private void OpenStoryView()
        {
            motion.EndIntroZoom();
            storyView.SetActive(true);
            backgrounds.mainBackgroundImage.gameObject.SetActive(true);
        }

        private void Show(StoryFrame frame)
        {
            state = frame.frameType == FrameType.ChooseOptions ? State.Choice : State.Reading;
            advance.gameObject.SetActive(state == State.Reading);

            if (frame.changeBackground)
                SetBackground(frame.frameBackground);

            var actorLine = frame.frameType == FrameType.CharacterText;
            var narration = frame.frameType == FrameType.MiddleText;
            var choosing = state == State.Choice;
            UpdatePortraits(frame, actorLine || choosing);
            motion.SetVisible(dialogue.mainCharacterImage.gameObject, actorLine, motion.dialogue, new Vector2(0, -8));
            motion.SetVisible(dialogue.mainDialogueImage.gameObject, narration, motion.narration, new Vector2(0, -8));

            if (narration)
                dialogue.ChangeMiddleMainText(frame.dialogueText);

            if (actorLine)
            {
                var panel = dialogue.mainCharacterImage.rectTransform;
                var x = frame.characterSide == Sides.Right ? 0.56f : 0.44f;
                panel.anchorMin = new Vector2(x, panel.anchorMin.y);
                panel.anchorMax = new Vector2(x, panel.anchorMax.y);
                dialogue.ChangeCharacterText(frame.dialogueText);
            }

            if (choosing)
            {
                ClearBadge();
                ShowAnswers(frame);
            }
            else
            {
                motion.SetVisible(questionPanel, false, motion.question, new Vector2(0, -6));
                foreach (var button in choiceButtons)
                    motion.SetVisible(button.gameObject, false, motion.option, scaleOffset: -0.025f);
            }
        }

        private void UpdatePortraits(StoryFrame frame, bool hasSpeaker)
        {
            var left = characters.leftCharacterImage;
            var right = characters.rightCharacterImage;
            var speaker = hasSpeaker ? (frame.characterSide == Sides.Right ? right : left) : null;
            if (frame.hideCharacters || speaker == right)
                motion.LeavePortrait(left, -16);
            if (frame.hideCharacters || speaker == left)
                motion.LeavePortrait(right, 16);

            if (speaker != null)
            {
                var horizontalOffset = speaker == left ? -16 : 16;
                var previous = speaker == left ? characters.currentLeftCharacter : characters.currentRightCharacter;
                var arriving = !speaker.gameObject.activeSelf || previous != frame.character;
                if (arriving)
                    motion.LeavePortrait(speaker, horizontalOffset);
                characters.DisplayCharacter(frame.character, frame.characterSide, frame.clothesType, frame.emotion);
                FitPortrait(speaker);
                if (arriving && !frame.hideCharacters)
                    motion.EnterPortrait(speaker, horizontalOffset);
            }

            if (frame.hideCharacters)
                characters.HideCharacters();
        }

        private void ShowAnswers(StoryFrame frame)
        {
            question.text = frame.dialogueText;
            motion.SetVisible(questionPanel, true, motion.question, new Vector2(0, -6));
            while (choiceButtons.Count < frame.choices.Count)
            {
                var index = choiceButtons.Count;
                var button = Instantiate(answerPrefab, answers);
                button.gameObject.SetActive(false);
                button.onClick.AddListener(() => SelectAnswer(index));
                choiceButtons.Add(button);
            }

            for (var index = 0; index < choiceButtons.Count; index++)
            {
                var button = choiceButtons[index];
                var inFrame = index < frame.choices.Count;
                if (!inFrame)
                {
                    motion.SetVisible(button.gameObject, false, motion.option, scaleOffset: -0.025f);
                    continue;
                }

                var answer = frame.choices[index];
                button.interactable = storyManager.CanChoose(answer);
                button.GetComponentInChildren<TMP_Text>().text = answer.choiceText;
                motion.SetVisible(button.gameObject, true, motion.option, scaleOffset: -0.025f,
                    delay: index * motion.optionStagger);
            }
        }

        private void SelectAnswer(int index)
        {
            if (state != State.Choice || exitDialog?.IsOpen == true || !motion.AcceptsInput(choiceButtons[index].gameObject))
                return;
            var answer = CurrentFrame.choices[index];
            if (!storyManager.CanChoose(answer))
                return;

            state = State.ConfirmingChoice;
            if (motion.speed > 0 && motion.selectionSeconds > 0)
                StartCoroutine(ConfirmAnswer(choiceButtons[index], answer));
            else
                ApplyAnswer(answer);
        }

        private IEnumerator ConfirmAnswer(Button button, StoryChoice answer)
        {
            yield return motion.PlaySelection(button);
            ApplyAnswer(answer);
        }

        private void ApplyAnswer(StoryChoice answer)
        {
            if (!storyManager.LoadChoiceOption(answer))
                state = State.Choice;
        }

        private void ShowStatChange(StatChanging change)
        {
            if (change.amount == 0)
                return;
            badges.Enqueue(change);
            if (badgePresentation == null)
                badgePresentation = StartCoroutine(PlayBadges());
        }

        private void SetBackground(Background artwork)
        {
            backgrounds.ChangeBackground(artwork);
            var sprite = backgrounds.mainBackgroundImage.sprite;
            backgroundFit.aspectRatio = sprite.rect.width / sprite.rect.height;
        }

        private static void FitPortrait(Image portrait)
        {
            var sprite = portrait.sprite;
            portrait.GetComponent<AspectRatioFitter>().aspectRatio = sprite.rect.width / sprite.rect.height;
        }

        private IEnumerator PlayBadges()
        {
            while (badges.TryDequeue(out var change))
            {
                var iconIndex = System.Array.IndexOf(badgeStats, change.stat);
                badgeIcon.sprite = iconIndex >= 0 ? badgeIcons[iconIndex] : null;
                badgeIcon.enabled = badgeIcon.sprite != null;
                badgeName.text = change.stat.statName;
                badgeAmount.text = change.amount.ToString("+0;-0;0");
                motion.SetVisible(statBadge, true, motion.statNotice, new Vector2(0, 9));
                yield return new WaitForSecondsRealtime(motion.statNoticeHold);
                motion.SetVisible(statBadge, false, motion.statNotice, new Vector2(0, 9));
                if (badges.Count > 0 && motion.statNotice.disappearance.seconds > 0)
                    yield return motion.Wait(motion.statNotice.disappearance.seconds);
            }

            badgePresentation = null;
        }

        private void ClearBadge()
        {
            if (badgePresentation != null)
                StopCoroutine(badgePresentation);
            badgePresentation = null;
            badges.Clear();
            motion.Snap(statBadge, false);
        }

        private void ShowResults()
        {
            state = State.Results;
            exitDialog?.SetAvailable(false);
            if (session != null)
            {
                if (session.UsesServer)
                {
                    pendingCompletion = session.CreateCompletion(storyManager.GetSelectedAnswers());
                    SaveCompletion();
                }
                else
                {
                    session.MarkCompletedLocally();
                }
            }
            ClearBadge();
            characters.HideCharacters();
            storyView.SetActive(false);
            backgrounds.mainBackgroundImage.gameObject.SetActive(false);
            advance.gameObject.SetActive(false);
            foreach (var row in resultRows)
            {
                var score = stats.stats[row.stat];
                row.amount.text = score.ToString();
                row.change.text = score == 0 ? "" : $"({score:+0;-0})";
            }
            results.SetActive(true);
            SetResultsContents(true);
        }

        private async void SaveCompletion()
        {
            savingCompletion = true;
            returnLabel.text = "СОХРАНЯЕМ…";
            var saved = await LocalPlayerServer.CompleteAsync(pendingCompletion);
            if (!this)
                return;
            savingCompletion = false;
            if (saved || LocalPlayerServer.CompletionRejected)
                pendingCompletion = null;
            returnLabel.text = saved ? "К ИСТОРИИ" : pendingCompletion == null ? "РЕЗУЛЬТАТ ОТКЛОНЁН" : "ПОВТОРИТЬ СОХРАНЕНИЕ";
        }

        private void SetResultsContents(bool visible)
        {
            motion.SetVisible(motion.resultCover, visible, motion.results);
            for (var index = 0; index < resultRows.Length; index++)
            {
                motion.SetVisible(resultRows[index].amount.transform.parent.gameObject, visible, motion.resultItem,
                    new Vector2(0, -8), delay: visible ? motion.resultStagger * (index + 1) : 0f);
            }
            motion.SetVisible(replay.gameObject, visible, motion.resultItem, new Vector2(0, -8),
                delay: visible ? motion.resultStagger * (resultRows.Length + 1) : 0f);
            if (session != null)
                motion.SetVisible(backToStory.gameObject, visible, motion.resultItem, new Vector2(0, -8),
                    delay: visible ? motion.resultStagger * (resultRows.Length + 2) : 0f);
        }
    }
}
