using System;
using System.Collections.Generic;
using Ecliptic.PlayerData;
using Ecliptic.Stats;

namespace Ecliptic.Story
{
    // Adapted from the project's StoryManager. The reading scene supplies the frames and presentation.
    public sealed class ChapterStoryManager
    {
        private readonly StatManager stats;
        private readonly Stack<StoryReturnPoint> storyReturnPoints = new();
        private readonly List<SelectedAnswer> selectedAnswers = new();
        private StoryFrame[] currentStoryFrames = Array.Empty<StoryFrame>();
        private int currentFrameIndex;
        private bool finished;

        public StoryFrame CurrentStoryFrame { get; private set; }
        public SelectedAnswer[] GetSelectedAnswers() => selectedAnswers.ToArray();
        public event Action<StoryFrame> FrameChanged;
        public event Action<StatChanging> StatChanged;
        public event Action Completed;

        public ChapterStoryManager(StatManager stats)
        {
            this.stats = stats;
        }

        public void Initialize(StoryFrame[] storyFrames)
        {
            currentStoryFrames = storyFrames;
            storyReturnPoints.Clear();
            selectedAnswers.Clear();
            currentFrameIndex = 0;
            CurrentStoryFrame = null;
            finished = false;
        }

        public void NextFrame()
        {
            if (finished || CurrentStoryFrame?.frameType == FrameType.ChooseOptions)
                return;

            while (currentFrameIndex >= currentStoryFrames.Length)
            {
                if (storyReturnPoints.Count == 0)
                {
                    finished = true;
                    CurrentStoryFrame = null;
                    Completed?.Invoke();
                    return;
                }

                var returnPoint = storyReturnPoints.Pop();
                currentStoryFrames = returnPoint.storyFrames;
                currentFrameIndex = returnPoint.returnedIndex;
            }

            CurrentStoryFrame = currentStoryFrames[currentFrameIndex++];
            FrameChanged?.Invoke(CurrentStoryFrame);
        }

        public bool CanChoose(StoryChoice choice)
        {
            return CurrentStoryFrame?.frameType == FrameType.ChooseOptions &&
                   CurrentStoryFrame.choices.Contains(choice) &&
                   choice.statRequired.TrueForAll(rule => stats.HasEnoughStat(rule.stat, rule.amount));
        }

        public bool LoadChoiceOption(StoryChoice choice)
        {
            if (!CanChoose(choice))
                return false;

            selectedAnswers.Add(new SelectedAnswer
            {
                frame = CurrentStoryFrame.id,
                answer = CurrentStoryFrame.choices.IndexOf(choice)
            });
            storyReturnPoints.Push(new StoryReturnPoint {
                returnedIndex = currentFrameIndex,
                storyFrames = currentStoryFrames
            });
            currentStoryFrames = choice.storyFrames;
            currentFrameIndex = 0;
            CurrentStoryFrame = null;

            foreach (var change in choice.statChanging)
            {
                stats.AddStat(change.stat, change.amount);
                StatChanged?.Invoke(change);
            }
            NextFrame();
            return true;
        }
    }
}
