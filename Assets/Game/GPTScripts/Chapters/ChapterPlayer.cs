using System.Collections;
using System.Collections.Generic;
using Ecliptic.Backgrounds;
using Ecliptic.Characters;
using Ecliptic.Dialogue;
using Ecliptic.Stats;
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
        public GameObject epigraph;
        public TMP_Text epigraphText;
        public GameObject storyView;
        public Button advance;
        public GameObject results;
        public Button replay;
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

        public ChapterFrame CurrentFrame { get; private set; }

        private enum State { Title, Epigraph, Reading, Choice, ConfirmingChoice, Results, Replaying }

        private readonly Stack<(int[] frames, int next)> continuations = new();
        private readonly List<Button> choiceButtons = new();
        private readonly Queue<StatChanging> badges = new();
        private Coroutine badgePresentation;
        private AspectRatioFitter backgroundFit;
        private ChapterMotion motion;
        private GameObject questionPanel;
        private State state;
        private int[] sequence;
        private int next;

        private void Start()
        {
            motion = GetComponent<ChapterMotion>();
            questionPanel = question.transform.parent.gameObject;
            backgroundFit = backgrounds.mainBackgroundImage.GetComponent<AspectRatioFitter>();
            advance.onClick.AddListener(Advance);
            replay.onClick.AddListener(Replay);
            ShowOpening();
        }

        private void Replay()
        {
            if (state != State.Results || !motion.AcceptsInput(replay.gameObject))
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
            foreach (var stat in stats.allStats)
                stats.stats[stat] = 0;
            ShowOpening();
        }

        private void ShowOpening()
        {
            state = State.Title;
            CurrentFrame = null;
            sequence = story.mainFrames;
            next = 0;
            continuations.Clear();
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
            results.SetActive(false);
            advance.gameObject.SetActive(true);
            motion.BeginIntroZoom();
            motion.SetVisible(title, true, motion.title, new Vector2(0, -12));
        }

        private void Advance()
        {
            switch (state)
            {
                case State.Title:
                    CurrentFrame = story.frames[sequence[next++]];
                    epigraphText.text = CurrentFrame.text;
                    state = State.Epigraph;
                    motion.SetVisible(title, false, motion.title, new Vector2(0, -12));
                    motion.SetVisible(epigraph, true, motion.epigraph, new Vector2(0, -8));
                    break;

                case State.Epigraph:
                    motion.SetVisible(epigraph, false, motion.epigraph, new Vector2(0, -8));
                    motion.EndIntroZoom();
                    storyView.SetActive(true);
                    backgrounds.mainBackgroundImage.gameObject.SetActive(true);
                    ReadNext();
                    break;

                case State.Reading:
                    ReadNext();
                    break;
            }
        }

        private void ReadNext()
        {
            ResumeContinuation();
            if (next >= sequence.Length)
            {
                ShowResults();
                return;
            }

            var frame = story.frames[sequence[next++]];
            ResumeContinuation();
            Show(frame);
        }

        private void ResumeContinuation()
        {
            while (next >= sequence.Length && continuations.Count > 0)
                (sequence, next) = continuations.Pop();
        }

        private void Show(ChapterFrame frame)
        {
            CurrentFrame = frame;
            state = frame.type == FrameType.ChooseOptions ? State.Choice : State.Reading;
            advance.gameObject.SetActive(state == State.Reading);

            if (frame.changeBackground)
                SetBackground(frame.background);

            var actorLine = frame.type == FrameType.CharacterText;
            var narration = frame.type == FrameType.MiddleText;
            var choosing = state == State.Choice;
            UpdatePortraits(frame, actorLine || choosing);
            motion.SetVisible(dialogue.mainCharacterImage.gameObject, actorLine, motion.dialogue, new Vector2(0, -8));
            motion.SetVisible(dialogue.mainDialogueImage.gameObject, narration, motion.narration, new Vector2(0, -8));

            if (narration)
                dialogue.ChangeMiddleMainText(frame.text);

            if (actorLine)
            {
                var panel = dialogue.mainCharacterImage.rectTransform;
                var x = frame.side == Sides.Right ? 0.56f : 0.44f;
                panel.anchorMin = new Vector2(x, panel.anchorMin.y);
                panel.anchorMax = new Vector2(x, panel.anchorMax.y);
                dialogue.ChangeCharacterText(frame.text);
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

        private void UpdatePortraits(ChapterFrame frame, bool hasSpeaker)
        {
            var left = characters.leftCharacterImage;
            var right = characters.rightCharacterImage;
            var speaker = hasSpeaker ? (frame.side == Sides.Right ? right : left) : null;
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
                characters.DisplayCharacter(frame.character, frame.side, frame.clothes, frame.emotion);
                FitPortrait(speaker);
                if (arriving && !frame.hideCharacters)
                    motion.EnterPortrait(speaker, horizontalOffset);
            }

            if (frame.hideCharacters)
                characters.HideCharacters();
        }

        private void ShowAnswers(ChapterFrame frame)
        {
            question.text = frame.text;
            motion.SetVisible(questionPanel, true, motion.question, new Vector2(0, -6));
            while (choiceButtons.Count < frame.answers.Length)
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
                var inFrame = index < frame.answers.Length;
                if (!inFrame)
                {
                    motion.SetVisible(button.gameObject, false, motion.option, scaleOffset: -0.025f);
                    continue;
                }

                var answer = frame.answers[index];
                button.interactable = CanSelect(answer);
                button.GetComponentInChildren<TMP_Text>().text = answer.text;
                motion.SetVisible(button.gameObject, true, motion.option, scaleOffset: -0.025f,
                    delay: index * motion.optionStagger);
            }
        }

        private bool CanSelect(ChapterAnswer answer)
        {
            foreach (var required in answer.requirements)
                if (!stats.HasEnoughStat(required.stat, required.amount))
                    return false;

            return true;
        }

        private void SelectAnswer(int index)
        {
            if (state != State.Choice || !motion.AcceptsInput(choiceButtons[index].gameObject))
                return;
            var answer = CurrentFrame.answers[index];
            if (!CanSelect(answer))
                return;

            state = State.ConfirmingChoice;
            if (motion.speed > 0 && motion.selectionSeconds > 0)
                StartCoroutine(ConfirmAnswer(choiceButtons[index], answer));
            else
                ApplyAnswer(answer);
        }

        private IEnumerator ConfirmAnswer(Button button, ChapterAnswer answer)
        {
            yield return motion.PlaySelection(button);
            ApplyAnswer(answer);
        }

        private void ApplyAnswer(ChapterAnswer answer)
        {
            continuations.Push((sequence, next));
            sequence = answer.frames;
            next = 0;
            foreach (var change in answer.changes)
            {
                stats.AddStat(change.stat, change.amount);
                if (change.amount != 0)
                    badges.Enqueue(change);
            }
            if (badgePresentation == null && badges.Count > 0)
                badgePresentation = StartCoroutine(PlayBadges());

            ReadNext();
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
            CurrentFrame = null;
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
        }
    }
}
