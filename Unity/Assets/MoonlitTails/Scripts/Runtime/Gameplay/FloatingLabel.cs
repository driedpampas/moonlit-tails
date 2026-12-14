using System;
using System.Collections.Generic;
using MoonlitTails.Drinks;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// A label that floats above something and always faces the player: a title line, an optional message that fades
    /// out, and optional taste bars. It isn't parented to the prop, so it doesn't tip over when the prop does.
    ///
    /// Its look (text, bars, colours, the see-through dark backdrop) is the prefab
    /// <c>Resources/Moonlit/FloatingLabel.prefab</c>. Each thing that needs one makes a copy with <see cref="Create"/>
    /// and says how high above itself it floats. The backdrop is resized to fit whatever is showing.
    /// </summary>
    public class FloatingLabel : MonoBehaviour
    {
        [Header("Set in the prefab")]
        [SerializeField] Transform content;
        [SerializeField] TextMeshPro title;
        [SerializeField] TextMeshPro message;
        [SerializeField] StatBarsView bars = new StatBarsView();
        [Tooltip("A quad behind the text, resized to fit it.")]
        [SerializeField] Transform backdrop;

        [Header("Set by whoever makes the label")]
        public Transform target;
        public float height = 0.12f;
        [Tooltip("Show only while a hand is within this many metres of the thing it labels (0 = always show). A message shows anyway while it lasts.")]
        public float showNearHand = 0f;
        [Tooltip("Show only on the one labelled thing a hand is over: of all the labels with this on, each hand shows just the nearest, and only while the hand is within Show Near Hand of its collider (not of the label).")]
        public bool nearestOnly;
        [Tooltip("Hide the label even when a hand is near or a message is flashing (e.g. while shaking the shaker).")]
        public bool suppress;
        /// <summary>Is the label showing right now (near a hand, or always)?</summary>
        public bool Showing => content && content.gameObject.activeSelf;
        /// <summary>Seconds until the flashed message goes away (0 when none is showing).</summary>
        public float MessageSecondsLeft => messageUntil > 0 ? Mathf.Max(0f, messageUntil - Time.time) : 0f;

        float messageUntil;
        bool backdropFits;
        Camera cam;

        static readonly List<XRBaseInteractor> hands = new List<XRBaseInteractor>();
        static float handsFoundAt = float.NegativeInfinity;
        static readonly List<FloatingLabel> nearestGroup = new List<FloatingLabel>();
        static readonly HashSet<FloatingLabel> picked = new HashSet<FloatingLabel>();
        static int pickedFrame = -1;
        Collider[] targetColliders;

        /// <summary>The camera this label turns to face. Defaults to <see cref="Camera.main"/>; the demo recorder sets its own.</summary>
        public Camera ViewCamera { get => cam; set => cam = value; }

        /// <summary>A copy of the label prefab that floats <paramref name="height"/> metres above <paramref name="target"/>.</summary>
        public static FloatingLabel Create(Transform target, float height, float titleSize = 0.3f)
        {
            var label = GameVisuals.Spawn<FloatingLabel>("FloatingLabel", null);
            label.name = "Label " + target.name;
            label.target = target;
            label.height = height;
            label.title.fontSize = titleSize;
            label.message.fontSize = titleSize * 0.85f;
            label.message.transform.localPosition = new Vector3(0, -0.035f * titleSize / 0.22f, 0);
            return label;
        }

        /// <summary>Turns this label into a wrapped speech bubble for NPC dialogue.</summary>
        public void ConfigureDialogueBubble(float fontSize = 0.48f, float maxWidth = 1.05f)
        {
            title.text = "";
            message.fontSize = fontSize;
            message.fontStyle = FontStyles.Bold;
            message.textWrappingMode = TextWrappingModes.Normal;
            message.alignment = TextAlignmentOptions.Center;
            message.rectTransform.sizeDelta = new Vector2(maxWidth, 0.4f);
            message.transform.localPosition = Vector3.zero;
            backdropFits = false;
        }

        /// <summary>
        /// Draws this label over everything else (the subtitle bar uses it, so the bar or a customer can't hide it).
        /// Gives the label its own copies of its materials.
        /// </summary>
        public void DrawOnTop()
        {
            const float always = (float)UnityEngine.Rendering.CompareFunction.Always;
            foreach (var t in content.GetComponentsInChildren<TMP_Text>(true))
            {
                var m = t.fontMaterial;   // an instance for this text
                m.SetFloat("unity_GUIZTestMode", always);
                m.renderQueue = 4000;
            }
            if (backdrop && backdrop.TryGetComponent<Renderer>(out var r) && r.sharedMaterial)
            {
                var m = r.material;
                m.SetFloat("_ZTest", always);
                m.SetFloat("_ZTestMode", always);
                m.renderQueue = 3999;
            }
        }

        public void SetTitle(string text)
        {
            if (title.text == text) return;
            title.text = text;
            backdropFits = false;
        }

        /// <summary>A short message under the title, shown for a few seconds.</summary>
        public void Flash(string text, Color color, float seconds = 3f)
        {
            message.text = text;
            message.color = color;
            messageUntil = Time.time + seconds;
            backdropFits = false;
        }

        /// <summary>Shows the taste bars with these values, or hides them with null.</summary>
        public void ShowBars(Taste? taste, string caption = null)
        {
            if (bars.root.activeSelf != (taste != null)) backdropFits = false;
            bars.SetVisible(taste != null);
            if (taste != null) bars.Show(taste.Value, caption);
        }

        void OnEnable() { if (nearestOnly && !nearestGroup.Contains(this)) nearestGroup.Add(this); }
        void OnDisable() => nearestGroup.Remove(this);

        void LateUpdate()
        {
            if (nearestOnly && !nearestGroup.Contains(this)) nearestGroup.Add(this);   // set after OnEnable, by whoever made the label
            if (!target) { Destroy(gameObject); return; }   // the thing it labelled is gone
            if (!cam) cam = Camera.main;
            transform.position = target.position + Vector3.up * height;
            if (cam)
            {
                Vector3 away = transform.position - cam.transform.position;
                if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
            }
            if (messageUntil > 0 && Time.time > messageUntil)
            {
                message.text = "";
                messageUntil = 0;
                backdropFits = false;
            }
            bool near = nearestOnly
                ? Picked(this)
                : HandWithin(target.position + Vector3.up * (height * 0.5f), showNearHand) || HoveredByHand(target);
            bool show = !suppress && target.gameObject.activeInHierarchy && (showNearHand <= 0f || messageUntil > 0 || near);
            if (content.gameObject.activeSelf != show) content.gameObject.SetActive(show);
            if (show && !backdropFits) FitBackdrop();
        }

        /// <summary>Sizes the backdrop to cover every piece of text and bar that is showing (only when something changed).</summary>
        void FitBackdrop()
        {
            backdropFits = true;
            if (!backdrop) return;
            var box = new Bounds();
            bool any = false;
            foreach (var r in content.GetComponentsInChildren<Renderer>())
            {
                if (r.transform == backdrop) continue;
                Bounds local;
                if (r.TryGetComponent<TMP_Text>(out var text))
                {
                    if (string.IsNullOrEmpty(text.text)) { text.ForceMeshUpdate(); continue; }
                    text.ForceMeshUpdate();
                    local = text.textBounds;
                }
                else if (r.TryGetComponent<TMP_SubMesh>(out _)) continue;   // inline sprite submesh is already inside its parent TMP_Text bounds
                else if (r.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh) local = mesh.sharedMesh.bounds;
                else continue;
                if (local.size.x <= 0f) continue;
                Vector3 a = content.InverseTransformPoint(r.transform.TransformPoint(local.min));
                Vector3 b = content.InverseTransformPoint(r.transform.TransformPoint(local.max));
                if (!any) { box = new Bounds(a, Vector3.zero); any = true; }
                box.Encapsulate(a);
                box.Encapsulate(b);
            }
            backdrop.gameObject.SetActive(any);
            if (!any) return;
            float pad = 0.1f * title.fontSize;
            backdrop.localPosition = new Vector3(box.center.x, box.center.y, backdrop.localPosition.z);
            backdrop.localScale = new Vector3(box.size.x + 2f * pad, box.size.y + 2f * pad, 1f);
        }

        /// <summary>Is a hand (the rig's near-far, direct or poke interactor) within this distance of a point?</summary>
        static bool HandWithin(Vector3 point, float distance)
        {
            if (Time.unscaledTime - handsFoundAt > 2f) FindHands();   // looked up again now and then, in case the rig changes
            for (int i = 0; i < hands.Count; i++)
                if (Live(hands[i]) && (hands[i].transform.position - point).sqrMagnitude < distance * distance)
                    return true;
            return false;
        }

        static bool Live(XRBaseInteractor i) => i && i.isActiveAndEnabled;

        /// <summary>Is any active, empty hand or controller hovering <paramref name="t"/> (near or via the far ray)?</summary>
        static bool HoveredByHand(Transform t)
        {
            if (!t) return false;
            if (Time.unscaledTime - handsFoundAt > 2f) FindHands();
            for (int h = 0; h < hands.Count; h++)
            {
                var hand = hands[h];
                if (!Live(hand) || hand.hasSelection) continue;
                var list = hand.interactablesHovered;
                for (int j = 0; j < list.Count; j++)
                    if (list[j] is Component c && c && c.transform == t) return true;
            }
            return false;
        }

        /// <summary>
        /// Is this label the one its hand is over? Worked out once a frame for all the <see cref="nearestOnly"/> labels:
        /// for each hand (all its interactors together), a far- or near-hovered bottle wins, otherwise the label whose
        /// collider is nearest within its Show Near Hand.
        /// </summary>
        static bool Picked(FloatingLabel label)
        {
            if (pickedFrame != Time.frameCount)
            {
                pickedFrame = Time.frameCount;
                picked.Clear();
                if (Time.unscaledTime - handsFoundAt > 2f) FindHands();
                for (int side = 0; side < 3; side++)   // left, right, and anything that isn't either
                {
                    FloatingLabel hovered = null;
                    FloatingLabel best = null;
                    float bestDistance = float.MaxValue;
                    for (int h = 0; h < hands.Count; h++)
                    {
                        var hand = hands[h];
                        if (!Live(hand) || Side(hand) != side) continue;
                        if (!hovered && !hand.hasSelection)
                        {
                            var list = hand.interactablesHovered;
                            for (int j = 0; j < list.Count && !hovered; j++)
                            {
                                if (list[j] is not Component c || !c) continue;
                                for (int i = 0; i < nearestGroup.Count; i++)
                                {
                                    var l = nearestGroup[i];
                                    if (l && l.target == c.transform && l.target.gameObject.activeInHierarchy) { hovered = l; break; }
                                }
                            }
                        }
                        Vector3 p = hand.transform.position;
                        for (int i = 0; i < nearestGroup.Count; i++)
                        {
                            var l = nearestGroup[i];
                            if (!l || !l.target || !l.target.gameObject.activeInHierarchy) continue;
                            float d = l.DistanceTo(p);
                            if (d < l.showNearHand && d < bestDistance) { bestDistance = d; best = l; }
                        }
                    }
                    var chosen = hovered ? hovered : best;
                    if (chosen) picked.Add(chosen);
                }
            }
            return picked.Contains(label);
        }

        static int Side(XRBaseInteractor i) => i.handedness == InteractorHandedness.Left ? 0 : i.handedness == InteractorHandedness.Right ? 1 : 2;

        /// <summary>How far a point is from the outside of the labelled thing (0 inside it), or from its pivot if it has no collider.</summary>
        float DistanceTo(Vector3 p)
        {
            targetColliders ??= target.GetComponentsInChildren<Collider>();
            float best = float.MaxValue;
            for (int i = 0; i < targetColliders.Length; i++)
            {
                var c = targetColliders[i];
                if (!c || !c.enabled || c.isTrigger) continue;
                best = Mathf.Min(best, Vector3.Distance(p, c.ClosestPoint(p)));
            }
            return best < float.MaxValue ? best : Vector3.Distance(p, target.position);
        }

        static void FindHands()
        {
            handsFoundAt = Time.unscaledTime;
            hands.Clear();
            foreach (var i in FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (i is NearFarInteractor || i is XRDirectInteractor || i is XRPokeInteractor) hands.Add(i);
        }
    }

    /// <summary>
    /// The three taste bars from the guide: 0 in the middle, positive fills right, negative fills left.
    /// A plain class, not a component: it has no Update of its own. The serve panel and the floating label each hold
    /// one, set up in their prefabs. Faces -Z, like TextMeshPro.
    /// </summary>
    [Serializable]
    public class StatBarsView
    {
        public const int Range = 12;   // a bar is full at +/- this many points

        public GameObject root;
        public float width = 0.12f;
        public Transform[] fills = new Transform[3];
        public TMP_Text[] values = new TMP_Text[3];
        public TMP_Text caption;

        [NonSerialized] bool shown;
        [NonSerialized] Taste last;
        [NonSerialized] string lastCaption;

        public void SetVisible(bool on) { if (root.activeSelf != on) root.SetActive(on); }

        public void Show(Taste t, string text = null)
        {
            text ??= "";
            if (shown && t == last && text == lastCaption) return;   // nothing changed: no new strings, no text rebuild
            shown = true; last = t; lastCaption = text;
            for (int i = 0; i < 3; i++)
            {
                int v = i == 0 ? t.Bitter : i == 1 ? t.Sweet : t.Sour;
                float f = Mathf.Clamp(v, -Range, Range) / (float)Range;
                float len = Mathf.Abs(f) * width * 0.5f;
                var p = fills[i].localPosition;
                fills[i].localPosition = new Vector3(Mathf.Sign(f) * len * 0.5f, p.y, p.z);
                fills[i].localScale = new Vector3(Mathf.Max(len, 0.0001f), fills[i].localScale.y, 1);
                values[i].text = GameVisuals.Signed(v);
            }
            caption.text = text;
        }
    }
}
