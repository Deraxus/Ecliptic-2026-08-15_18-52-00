using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Ecliptic.Story
{
    [DisallowMultipleComponent]
    public sealed class ChapterMotion : MonoBehaviour
    {
        [Serializable]
        public struct Phase
        {
            [Min(0), Tooltip("Duration in seconds at Speed 1. Set to 0 for an instant change.")]
            public float seconds;
            [Tooltip("Blend the opacity in this phase. When off, only the movement plays.")]
            public bool fade;
        }

        [Serializable]
        public struct Transition
        {
            public Phase appearance;
            public Phase disappearance;

            public Transition(float enter, bool fadeIn = false)
            {
                appearance = new Phase { seconds = enter, fade = fadeIn };
                disappearance = default;
            }
        }

        [Header("Playback")]
        [Range(0, 3), Tooltip("1 is the authored speed. 0 makes all transitions instant.")]
        public float speed = 1f;
        [SerializeField] private AnimationCurve easing = AnimationCurve.EaseInOut(0, 0, 1, 1);

        [Header("Opening")]
        public RectTransform openingBackdrop;
        [Min(0)] public float introZoomSeconds = 2.8f;
        [Range(0, 0.06f)] public float introZoomAmount = 0.018f;
        public Transition title = new(0.18f);
        public Transition epigraph;

        [Header("Story")]
        public Transition narration;
        public Transition dialogue;
        public Transition portrait = new(0.15f);

        [Header("Choices")]
        public Transition question = new(0.12f);
        public Transition option = new(0.11f);
        [Min(0)] public float optionStagger = 0.045f;
        [Min(0)] public float selectionSeconds = 0.13f;

        [Header("Stat notice")]
        public Transition statNotice = new(0.15f);
        [Min(0), Tooltip("Reading time in real seconds, independent of Speed.")]
        public float statNoticeHold = 2.4f;

        [Header("Results")]
        public GameObject resultCover;
        public Transition results = new(0.20f, true);
        public Transition resultItem = new(0.14f);
        [Min(0)] public float resultStagger = 0.06f;

        private readonly Dictionary<GameObject, Track> tracks = new();
        private readonly List<Track> playing = new();
        private readonly Dictionary<Image, Image> outgoingPortraits = new();
        private Vector3 backdropScale;
        private bool zooming;
        private float zoomTime;

        private readonly struct Pose
        {
            public static readonly Pose Rest = new(Vector2.zero, 1f, 1f);
            public readonly Vector2 offset;
            public readonly float scale;
            public readonly float opacity;

            public Pose(Vector2 offset, float scale, float opacity)
            {
                this.offset = offset;
                this.scale = scale;
                this.opacity = opacity;
            }

            public static Pose Lerp(Pose from, Pose to, float t)
            {
                return new Pose(Vector2.Lerp(from.offset, to.offset, t),
                    Mathf.Lerp(from.scale, to.scale, t), Mathf.Lerp(from.opacity, to.opacity, t));
            }
        }

        private sealed class Track
        {
            public readonly GameObject view;
            public readonly RectTransform rect;
            public readonly CanvasGroup group;
            public readonly float originalAlpha;
            public readonly bool originalRaycasts;
            public Pose pose = Pose.Rest;
            public Pose from;
            public Pose to;
            public float elapsed;
            public float delay;
            public float duration;
            public bool visible;
            public bool discard;

            public Track(GameObject view)
            {
                this.view = view;
                rect = (RectTransform)view.transform;
                if (!view.TryGetComponent<CanvasGroup>(out var canvasGroup))
                    canvasGroup = view.AddComponent<CanvasGroup>();
                group = canvasGroup;
                originalAlpha = group.alpha;
                originalRaycasts = group.blocksRaycasts;
                visible = view.activeSelf;
            }
        }

        private void Awake()
        {
            backdropScale = openingBackdrop.localScale;
        }

        private void Update()
        {
            var step = Time.unscaledDeltaTime * speed;
            for (var index = playing.Count - 1; index >= 0; index--)
            {
                var track = playing[index];
                track.elapsed += step;
                if (speed <= 0 || track.elapsed >= track.delay + track.duration)
                {
                    playing.RemoveAt(index);
                    Finish(track);
                    continue;
                }

                if (track.elapsed >= track.delay)
                {
                    var progress = Ease((track.elapsed - track.delay) / track.duration);
                    ApplyPose(track, Pose.Lerp(track.from, track.to, progress));
                }
            }

            if (!zooming)
                return;
            if (speed <= 0)
            {
                EndIntroZoom();
                return;
            }
            zoomTime += step;
            openingBackdrop.localScale = backdropScale * (1f + introZoomAmount * Ease(zoomTime / introZoomSeconds));
            zooming = zoomTime < introZoomSeconds;
        }

        public void SetVisible(GameObject view, bool visible, Transition settings, Vector2 edgeOffset = default,
            float scaleOffset = 0f, float delay = 0f)
        {
            TransitionTo(view, visible, settings, edgeOffset, scaleOffset, delay);
        }

        public bool AcceptsInput(GameObject view)
        {
            return view.activeInHierarchy && (!tracks.TryGetValue(view, out var track) ||
                track.visible && !playing.Contains(track));
        }

        public void Snap(GameObject view, bool visible)
        {
            if (tracks.TryGetValue(view, out var track))
            {
                playing.Remove(track);
                track.visible = visible;
                Finish(track);
            }
            else
            {
                view.SetActive(visible);
            }
        }

        public void FinishTransitions()
        {
            while (playing.Count > 0)
            {
                var index = playing.Count - 1;
                var track = playing[index];
                playing.RemoveAt(index);
                Finish(track);
            }
        }

        public void BeginIntroZoom()
        {
            EndIntroZoom();
            zoomTime = 0;
            zooming = speed > 0 && introZoomSeconds > 0 && introZoomAmount > 0;
        }

        public void EndIntroZoom()
        {
            zooming = false;
            openingBackdrop.localScale = backdropScale;
        }

        public void EnterPortrait(Image image, float horizontalOffset)
        {
            if (outgoingPortraits.TryGetValue(image, out var previous) && previous != null && previous.sprite == image.sprite)
                Snap(previous.gameObject, false);
            TransitionTo(image.gameObject, true, portrait, new Vector2(horizontalOffset, 0), 0f, 0f, restart: true);
        }

        public void LeavePortrait(Image image, float horizontalOffset)
        {
            if (!image.gameObject.activeSelf || image.sprite == null)
                return;
            if (speed > 0 && portrait.disappearance.seconds > 0)
            {
                // CharacterManager clears the live portrait immediately. The copy only renders its exit.
                if (outgoingPortraits.TryGetValue(image, out var previous) && previous != null)
                    Snap(previous.gameObject, false);
                var outgoing = Instantiate(image, image.transform.parent, false);
                outgoing.name = image.name + " (outgoing)";
                outgoing.raycastTarget = false;
                outgoing.transform.SetSiblingIndex(image.transform.GetSiblingIndex());
                outgoingPortraits[image] = outgoing;
                TransitionTo(outgoing.gameObject, false, portrait, new Vector2(horizontalOffset, 0), 0f, 0f, discard: true);
            }
            Snap(image.gameObject, false);
        }

        public IEnumerator PlaySelection(Button button)
        {
            var rect = (RectTransform)button.transform;
            var graphic = button.targetGraphic;
            var scale = rect.localScale;
            var color = graphic.color;
            var tint = new Color(0.66f, 0.88f, 0.98f, color.a);
            var duration = selectionSeconds;
            for (var elapsed = 0f; elapsed < duration && speed > 0; elapsed += Time.unscaledDeltaTime * speed)
            {
                var pulse = Mathf.Sin(Mathf.PI * elapsed / duration);
                rect.localScale = scale * (1f - 0.035f * pulse);
                graphic.color = Color.Lerp(color, tint, 0.45f * pulse);
                yield return null;
            }
            rect.localScale = scale;
            graphic.color = color;
        }

        public IEnumerator Wait(float seconds)
        {
            for (var elapsed = 0f; elapsed < seconds && speed > 0; elapsed += Time.unscaledDeltaTime * speed)
                yield return null;
        }

        private void TransitionTo(GameObject view, bool visible, Transition settings, Vector2 edgeOffset,
            float scaleOffset, float delay, bool restart = false, bool discard = false)
        {
            var phase = visible ? settings.appearance : settings.disappearance;
            tracks.TryGetValue(view, out var track);
            if (!restart && (track?.visible ?? view.activeSelf) == visible)
                return;
            var waitingToAppear = track != null && playing.Contains(track) && track.elapsed < track.delay;
            if (speed <= 0 || (phase.seconds <= 0 && delay <= 0) || (!visible && waitingToAppear))
            {
                Snap(view, visible);
                return;
            }

            if (track == null)
            {
                track = new Track(view);
                tracks.Add(view, track);
            }
            playing.Remove(track);
            track.visible = visible;
            track.discard = discard;
            track.elapsed = 0;
            track.duration = Mathf.Max(0, phase.seconds);
            track.delay = Mathf.Max(0, delay);
            var edge = new Pose(edgeOffset, 1f + scaleOffset, phase.fade ? 0f : 1f);
            if (visible && (!view.activeSelf || restart))
                ApplyPose(track, edge);
            track.from = track.pose;
            track.to = visible ? Pose.Rest : edge;
            SetInput(track, false);
            if (visible)
            {
                view.SetActive(true);
                if (track.delay > 0)
                    track.group.alpha = 0;
            }
            playing.Add(track);
        }

        private void Finish(Track track)
        {
            if (!track.visible)
                track.view.SetActive(false);
            ApplyPose(track, Pose.Rest);
            SetInput(track, track.visible);
            if (track.visible)
                track.view.SetActive(true);
            if (track.discard)
            {
                tracks.Remove(track.view);
                Destroy(track.view);
            }
        }

        private static void ApplyPose(Track track, Pose pose)
        {
            if (track.pose.offset != pose.offset)
                track.rect.anchoredPosition += pose.offset - track.pose.offset;
            if (!Mathf.Approximately(track.pose.scale, pose.scale))
                track.rect.localScale *= pose.scale / track.pose.scale;
            track.group.alpha = track.originalAlpha * pose.opacity;
            track.pose = pose;
        }

        private static void SetInput(Track track, bool shown)
        {
            track.group.blocksRaycasts = shown && track.originalRaycasts;
        }

        private float Ease(float time) => Mathf.Clamp01(easing.Evaluate(Mathf.Clamp01(time)));
    }
}
