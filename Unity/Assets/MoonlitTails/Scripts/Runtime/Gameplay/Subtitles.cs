using System.Collections.Generic;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Subtitles for what the customers say: a bar low in the player's view that eases after the head (not stuck to it,
    /// which is uncomfortable in VR), drawn over everything. By default it shows a customer's sentence only while their
    /// speech bubble is out of sight, as "Name: sentence" with the name in their colour; two customers talking at once
    /// get a line each. The Drink Game makes it and tells it each sentence (<see cref="Said"/>).
    /// The text changes only when what's shown changes, so it costs almost nothing per frame.
    /// </summary>
    public class Subtitles : MonoBehaviour
    {
        public enum Mode { Off, WhenBubbleHidden, Always }

        public Mode mode = Mode.WhenBubbleHidden;
        [Tooltip("How far in front of the eyes (m).")]
        public float distance = 0.9f;
        [Tooltip("How far below where the player looks (degrees).")]
        public float below = 15f;
        [Tooltip("A bubble further than this from where the player looks (degrees) counts as out of sight.")]
        public float hiddenAngle = 35f;
        [Tooltip("How quickly it follows the head (higher = snappier).")]
        public float follow = 6f;
        public float fontSize = 0.3f;
        [Tooltip("Widest a line may be (m) before it wraps.")]
        public float maxWidth = 0.75f;

        class Line { public FloatingLabel bubble; public string text; public float until; }
        readonly List<Line> lines = new List<Line>();
        readonly List<string> parts = new List<string>();
        Transform anchor;
        FloatingLabel label;
        string shown = "";
        bool placed;

        /// <summary>What the subtitle bar shows now ("" when hidden).</summary>
        public string Showing => shown;
        public bool Visible => shown.Length > 0;
        /// <summary>The camera it follows (defaults to the main camera).</summary>
        public Camera ViewCamera { get; set; }

        public static Subtitles Create(Mode mode)
        {
            var s = new GameObject("Subtitles").AddComponent<Subtitles>();
            s.mode = mode;
            return s;
        }

        void Start()
        {
            anchor = new GameObject("Subtitle Anchor").transform;
            anchor.SetParent(transform, false);
            label = FloatingLabel.Create(anchor, 0f, fontSize);
            label.name = "Subtitle Bar";
            label.ConfigureDialogueBubble(fontSize, maxWidth);
            label.DrawOnTop();
            label.suppress = true;
        }

        /// <summary>A customer says a sentence; <paramref name="name"/> is their name in rich text (in their colour).</summary>
        public void Said(FloatingLabel bubble, string name, string text, float seconds)
        {
            if (mode == Mode.Off || string.IsNullOrEmpty(text)) return;
            string shownText = string.IsNullOrEmpty(name) ? text : name + ": " + text;
            foreach (var l in lines)
                if (l.bubble == bubble) { l.text = shownText; l.until = Time.time + seconds; return; }
            lines.Add(new Line { bubble = bubble, text = shownText, until = Time.time + seconds });
        }

        void Update()
        {
            var cam = ViewCamera ? ViewCamera : Camera.main;
            if (!cam || !label) return;
            Transform head = cam.transform;

            // follow the head, easing
            Vector3 dir = Quaternion.AngleAxis(below, head.right) * head.forward;
            Vector3 want = head.position + dir * distance;
            anchor.position = placed ? Vector3.Lerp(anchor.position, want, 1f - Mathf.Exp(-follow * Time.deltaTime)) : want;
            placed = true;

            // the lines to show: still being said, and (by default) with the bubble out of sight
            float now = Time.time;
            parts.Clear();
            for (int i = lines.Count - 1; i >= 0; i--)
                if (now > lines[i].until || !lines[i].bubble) lines.RemoveAt(i);
            foreach (var l in lines)
                if (mode == Mode.Always || !InView(head, l.bubble.transform.position)) parts.Add(l.text);
            string text = mode == Mode.Off ? "" : string.Join("\n", parts);
            if (text == shown) return;
            shown = text;
            label.suppress = text.Length == 0;
            if (text.Length > 0) label.Flash(text, GameVisuals.Ink, 3600f);
        }

        bool InView(Transform head, Vector3 at)
        {
            Vector3 to = at - head.position;
            return to.sqrMagnitude > 1e-6f && Vector3.Angle(head.forward, to) <= hiddenAngle;
        }
    }
}
