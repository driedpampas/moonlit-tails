using System.Collections.Generic;
using UnityEngine;

namespace VRCharacters
{
    public enum Expression { Neutral, Happy, Sparkle, Confused, Shocked, SideEye, Shy, Wince }

    /// <summary>
    /// Cartoon eye expressions that work on every character. One shared sprite sheet
    /// (Resources/Moonlit/Expressions.png, drawn by Characters/Expressions/Source~/make_expressions.py), one shared
    /// material and a handful of shared quads. While an expression shows, the character's own eye parts (the materials
    /// whose names contain "Eye") are hidden and flat sprites sit over the blank face. Neutral shows the normal eyes,
    /// which keep blinking.
    ///
    /// Per character there is only where the eyes are, baked once in the editor ("Find eyes" in the component menu,
    /// also run when the component is added): it reads the eye parts from the mesh, so nothing has to be placed by hand.
    /// </summary>
    [DefaultExecutionOrder(990)] // before the spring bones (1000), so hair follows the confused head tilt
    public class FaceExpressions : MonoBehaviour
    {
        public SkinnedMeshRenderer target;
        [Tooltip("Text in the names of the eye materials (whites, irises, lashes) to hide.")]
        public string eyeMaterialKey = "Eye";
        [Tooltip("Sprite size compared with the width of the character's own eye.")]
        public float spriteScale = 1.05f;
        [Tooltip("Degrees the head tilts while confused.")]
        public float tiltDegrees = 14f;
        [Tooltip("Seconds an expression shows when Show is called without a time.")]
        public float defaultSeconds = 2.5f;
        [Tooltip("An eye the hair hides: no expression sprite is drawn over it. -1 none, 0 the eye on the viewer's left, 1 the one on the right.")]
        public int coveredEye = -1;

        [Header("Baked by Find eyes")]
        public Transform head;
        public int[] eyeSlots = new int[0];
        [Tooltip("Eye centres in head-bone space: [0] the eye on the viewer's left, [1] the one on the right.")]
        public Vector3[] eyeCentre = new Vector3[2];
        public Quaternion[] eyeRotation = { Quaternion.identity, Quaternion.identity };
        [Tooltip("Width of the character's own eye (m).")]
        public float eyeWidth = 0.04f;
        [Tooltip("Head-bone-space directions: the character's up and its right (towards the viewer's right).")]
        public Vector3 headUp = Vector3.up, headRight = Vector3.right, headForward = Vector3.forward;
        [Tooltip("Iris centres in head-bone space, just in front of the iris, where the sparkle stars go.")]
        public Vector3[] irisCentre = new Vector3[2];
        [Tooltip("Width of the character's own iris (m).")]
        public float irisWidth = 0.03f;

        public Expression Current { get; private set; }

        // Sheet cells, in the order make_expressions.py draws them.
        enum Cell { Happy, EyeStar, Shocked, SideEye, SideEyeB, Shy, Wince, Question, Heart, Star }
        const int Grid = 4;
        const int Pops = 4;

        static Material sharedMaterial, hiddenMaterial;
        static readonly Dictionary<int, Mesh> quads = new Dictionary<int, Mesh>();
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        MeshFilter[] eyeSprites, pops;
        Material[] normalMaterials, hiddenMaterials;
        bool eyesHidden;
        float clock, until;
        Expression next;
        float nextSeconds;
        float tilt;
        Quaternion lastBase, lastApplied;
        bool tilted;

        /// <summary>Shows an expression for a while (default <see cref="defaultSeconds"/>; 0 or less = until the next call).</summary>
        public void Show(Expression e, float seconds = -1f)
        {
            next = Expression.Neutral;
            Current = e;
            clock = 0f;
            until = e == Expression.Neutral ? 0f : seconds < 0f ? defaultSeconds : seconds <= 0f ? float.PositiveInfinity : seconds;
            Apply();
        }

        /// <summary>Shows one expression, then another (e.g. happy for the drink, then the mood of the story line).</summary>
        public void ShowThen(Expression first, float firstSeconds, Expression then, float thenSeconds)
        {
            Show(first, firstSeconds);
            next = then;
            nextSeconds = thenSeconds;
        }

        /// <summary>
        /// Reads a mood tag at the start of a line, like "[shy] Thanks for asking." Returns the line without the tag;
        /// <paramref name="tag"/> is the expression it names (see <see cref="TryParseTag"/>), or null.
        /// </summary>
        public static string TakeTag(string line, out Expression? tag)
        {
            tag = null;
            if (string.IsNullOrEmpty(line)) return line;
            string t = line.TrimStart();
            if (!t.StartsWith("[")) return line;
            int close = t.IndexOf(']');
            if (close < 0) return line;
            if (!TryParseTag(t.Substring(1, close - 1), out var e)) return line;
            tag = e;
            return t.Substring(close + 1).TrimStart();
        }

        /// <summary>
        /// Takes every mood tag out of a line, wherever it is ("Hello! [shy] May I sit here?"). Each tag found is added
        /// to <paramref name="tags"/> with where it was in the returned text (a character index), so the faces can play
        /// in order while the line shows. Brackets that aren't a mood are left in the text.
        /// </summary>
        public static string TakeTags(string line, List<(int at, Expression mood)> tags)
        {
            if (string.IsNullOrEmpty(line) || line.IndexOf('[') < 0) return line;
            var sb = new System.Text.StringBuilder(line.Length);
            int i = 0;
            while (i < line.Length)
            {
                int open = line.IndexOf('[', i);
                int close = open < 0 ? -1 : line.IndexOf(']', open);
                if (close < 0) { sb.Append(line, i, line.Length - i); break; }
                sb.Append(line, i, open - i);
                if (TryParseTag(line.Substring(open + 1, close - open - 1), out var e))
                {
                    // one space between the words either side of the tag
                    while (sb.Length > 0 && sb[sb.Length - 1] == ' ') sb.Length--;
                    if (sb.Length > 0) sb.Append(' ');
                    tags?.Add((sb.Length, e));
                    i = close + 1;
                    while (i < line.Length && line[i] == ' ') i++;
                }
                else { sb.Append(line, open, close + 1 - open); i = close + 1; }
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// A mood tag's expression: any <see cref="Expression"/> name (case, spaces, - and _ ignored), or one of the
        /// story writers' words: sad (the &gt; &lt; wince), shock, surprise and surprised (shocked).
        /// </summary>
        public static bool TryParseTag(string name, out Expression e)
        {
            e = Expression.Neutral;
            if (string.IsNullOrEmpty(name)) return false;
            name = name.Replace("-", "").Replace("_", "").Replace(" ", "").ToLowerInvariant();
            switch (name)
            {
                case "sad": e = Expression.Wince; return true;
                case "shock": case "surprise": case "surprised": e = Expression.Shocked; return true;
            }
            return System.Enum.TryParse(name, true, out e) && System.Enum.IsDefined(typeof(Expression), e) && !char.IsDigit(name[0]);
        }

        /// <summary>Back to the normal eyes.</summary>
        public void Clear() => Show(Expression.Neutral);

        /// <summary>For previews and tests: show an expression as it looks <paramref name="elapsed"/> seconds in, now.</summary>
        public void Pose(Expression e, float elapsed)
        {
            Show(e, 0f);
            clock = elapsed;
            tilt = e == Expression.Confused ? 1f : 0f;
            Apply();
            ApplyTilt();
        }

        void LateUpdate()
        {
            if (Current != Expression.Neutral)
            {
                clock += Time.deltaTime;
                if (clock >= until)
                {
                    if (next != Expression.Neutral) Show(next, nextSeconds);
                    else Show(Expression.Neutral);
                }
                else Apply();
            }
            float goal = Current == Expression.Confused ? 1f : 0f;
            tilt = Mathf.MoveTowards(tilt, goal, Time.deltaTime / 0.2f);
            ApplyTilt();
        }

        void OnDisable()
        {
            // Leaving (e.g. walking out): back to normal, so the next visit starts with the usual eyes.
            if (Current != Expression.Neutral) Show(Expression.Neutral);
            if (eyesHidden) HideEyes(false);
            tilt = 0f;
            tilted = false;
        }

        // ---- drawing ----

        void Apply()
        {
            if (!head || !target) return;
            if (Current != Expression.Neutral) Build();
            // Sparkle and Confused keep the character's own eyes; the others replace them.
            HideEyes(Current != Expression.Neutral && Current != Expression.Sparkle && Current != Expression.Confused);
            if (eyeSprites == null) return;

            for (int side = 0; side < 2; side++)
            {
                var f = eyeSprites[side];
                Cell? cell = null;
                bool mirror = side == 1;
                float inward = 0f, raise = 0f;   // nudges, as a share of the eye's width
                switch (Current)
                {
                    case Expression.Happy: cell = Cell.Happy; raise = 0.08f; break;
                    case Expression.Sparkle: cell = Cell.EyeStar; break;
                    case Expression.Shocked: cell = Cell.Shocked; inward = 0.08f; break;
                    // Both eyes glance the same way, so the right eye has its own cell instead of a mirror.
                    case Expression.SideEye: cell = side == 0 ? Cell.SideEye : Cell.SideEyeB; mirror = false; inward = 0.04f; raise = 0.07f; break;
                    case Expression.Shy: cell = Cell.Shy; break;
                    case Expression.Wince: cell = Cell.Wince; break;
                }
                if (side == coveredEye) cell = null;   // under the hair: drawn over it, it would float on top
                f.gameObject.SetActive(cell.HasValue);
                if (!cell.HasValue) continue;
                f.sharedMesh = Quad(cell.Value, mirror);
                var t = f.transform;
                t.localRotation = eyeRotation[side];
                if (cell == Cell.EyeStar)
                {
                    // Tall enough to reach the lashes; it pulses gently while it shows.
                    t.localPosition = irisCentre[side];
                    t.localScale = Vector3.one * irisWidth * (1.6f + 0.08f * Mathf.Sin(clock * 9f + side));
                }
                else
                {
                    Vector3 towardNose = side == 0 ? headRight : -headRight;
                    t.localPosition = eyeCentre[side] + (towardNose * inward + headUp * raise) * eyeWidth;
                    t.localScale = Vector3.one * eyeWidth * spriteScale;
                }
            }
            DrawPops();
        }

        void DrawPops()
        {
            float gap = Vector3.Distance(eyeCentre[0], eyeCentre[1]);
            Vector3 mid = (eyeCentre[0] + eyeCentre[1]) * 0.5f;
            Quaternion face = Quaternion.LookRotation(headForward, headUp);
            for (int i = 0; i < Pops; i++)
            {
                Cell? cell = null;
                Vector3 pos = mid;
                float size = 0f;
                float t = clock;
                switch (Current)
                {
                    case Expression.Confused:
                        if (i == 0)
                        {
                            cell = Cell.Question;
                            float pop = Mathf.Clamp01(t / 0.15f);
                            size = gap * 0.75f * (pop < 1f ? Mathf.Lerp(0.4f, 1.1f, pop) : 1f);
                            pos = mid + headUp * gap * 1.55f + headRight * gap * 1.05f + headUp * Mathf.Sin(t * 3f) * gap * 0.04f;
                        }
                        break;
                    case Expression.Happy:
                    case Expression.Sparkle:
                        {
                            // Hearts and sparkles that float up around the head and shrink away, one after another.
                            bool hearts = Current == Expression.Happy;
                            cell = (i % 2 == 0) == hearts ? Cell.Heart : Cell.Star;
                            float start = i * 0.18f, life = 1.3f;
                            float k = (t - start) / life;
                            if (k < 0f || k > 1f) { cell = null; break; }
                            float sideSign = i % 2 == 0 ? -1f : 1f;
                            float spread = 0.95f + 0.25f * (i / 2);
                            pos = mid + headRight * sideSign * gap * spread
                                      + headUp * gap * (0.35f + 0.9f * k + 0.25f * (i / 2))
                                      + headRight * Mathf.Sin(k * 6f + i) * gap * 0.06f;
                            size = gap * (cell == Cell.Heart ? 0.55f : 0.48f) * Mathf.Sin(Mathf.Min(1f, k * 1.25f) * Mathf.PI) * 1.1f;
                            if (size < gap * 0.03f) cell = null;
                            break;
                        }
                }
                var f = pops[i];
                f.gameObject.SetActive(cell.HasValue);
                if (!cell.HasValue) continue;
                f.sharedMesh = Quad(cell.Value, false);
                f.transform.localPosition = pos + headForward * gap * 0.15f;
                f.transform.localRotation = face;
                f.transform.localScale = Vector3.one * size;
            }
        }

        void ApplyTilt()
        {
            if (!head) return;
            if (tilt <= 0f && !tilted) return;
            // The Animator rewrites the head every frame; without one, start again from the pose before our tilt.
            Quaternion now = head.localRotation;
            Quaternion baseRot = tilted && now == lastApplied ? lastBase : now;
            float eased = tilt * tilt * (3f - 2f * tilt);
            lastBase = baseRot;
            lastApplied = baseRot * Quaternion.AngleAxis(-tiltDegrees * eased, headForward);
            head.localRotation = lastApplied;
            tilted = tilt > 0f;
        }

        void HideEyes(bool hide)
        {
            if (hide == eyesHidden || !target) return;
            if (normalMaterials == null)
            {
                normalMaterials = target.sharedMaterials;
                hiddenMaterials = (Material[])normalMaterials.Clone();
                // An empty slot would draw the magenta error shader, so the eye parts get a material that draws nothing.
                if (!hiddenMaterial)
                {
                    if (!sharedMaterial) sharedMaterial = Resources.Load<Material>("Moonlit/Expressions");
                    hiddenMaterial = new Material(sharedMaterial) { name = "ExpressionsHidden", hideFlags = HideFlags.DontSave };
                    hiddenMaterial.SetColor(BaseColor, new Color(1f, 1f, 1f, 0f));
                }
                foreach (int s in eyeSlots) if (s >= 0 && s < hiddenMaterials.Length) hiddenMaterials[s] = hiddenMaterial;
            }
            target.sharedMaterials = hide ? hiddenMaterials : normalMaterials;
            eyesHidden = hide;
        }

        void Build()
        {
            if (eyeSprites != null) return;
            if (!sharedMaterial) sharedMaterial = Resources.Load<Material>("Moonlit/Expressions");
            eyeSprites = new MeshFilter[2];
            pops = new MeshFilter[Pops];
            for (int s = 0; s < 2; s++) eyeSprites[s] = Part("ExprEye" + s);
            for (int i = 0; i < Pops; i++) pops[i] = Part("ExprPop" + i);
        }

        MeshFilter Part(string name)
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.layer = head.gameObject.layer;
            go.transform.SetParent(head, false);
            var f = go.AddComponent<MeshFilter>();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = sharedMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            go.SetActive(false);
            return f;
        }

        /// <summary>One 2-triangle quad per sheet cell (and its mirror), shared by every character.</summary>
        static Mesh Quad(Cell cell, bool mirror)
        {
            int key = (int)cell * 2 + (mirror ? 1 : 0);
            if (quads.TryGetValue(key, out var m) && m) return m;
            int i = (int)cell;
            float u0 = (i % Grid) / (float)Grid, u1 = u0 + 1f / Grid;
            float v1 = 1f - (i / Grid) / (float)Grid, v0 = v1 - 1f / Grid;
            if (mirror) (u0, u1) = (u1, u0);
            // Local +z points out of the face; seen from in front, +x is the viewer's left, where the sheet's left edge goes.
            m = new Mesh { name = "Expr_" + cell + (mirror ? "_M" : ""), hideFlags = HideFlags.DontSave };
            m.vertices = new[] { new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) };
            m.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            m.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            quads[key] = m;
            return m;
        }

#if UNITY_EDITOR
        void Reset()
        {
            target = GetComponentInChildren<SkinnedMeshRenderer>();
            FindEyes();
        }

        /// <summary>Reads the eye parts from the mesh and stores where the sprites go. Editor only.</summary>
        [ContextMenu("Find eyes")]
        public void FindEyes()
        {
            if (!target) target = GetComponentInChildren<SkinnedMeshRenderer>();
            var mesh = target ? target.sharedMesh : null;
            if (!mesh) { Debug.LogWarning("FaceExpressions: no skinned mesh", this); return; }
            int h = System.Array.FindIndex(target.bones, b => b && b.name == "Head");
            if (h < 0) { Debug.LogWarning("FaceExpressions: no Head bone", this); return; }
            head = target.bones[h];
            Matrix4x4 toHead = mesh.bindposes[h];

            var mats = target.sharedMaterials;
            var slots = new List<int>();
            int irises = -1;
            for (int s = 0; s < mats.Length && s < mesh.subMeshCount; s++)
            {
                if (!mats[s] || !mats[s].name.Contains(eyeMaterialKey)) continue;
                slots.Add(s);
                if (mats[s].name.Contains("Iris")) irises = s;
            }
            if (slots.Count == 0) { Debug.LogWarning("FaceExpressions: no eye materials", this); return; }
            eyeSlots = slots.ToArray();

            // The character's axes in head-bone space (the mesh is at rest relative to the root in the prefab).
            Vector3 Dir(Vector3 world) => toHead.MultiplyVector(target.transform.InverseTransformDirection(world)).normalized;
            headUp = Dir(transform.up);
            headForward = Dir(transform.forward);
            headRight = Vector3.Cross(headForward, headUp).normalized; // the character's left = the viewer's right

            var verts = mesh.vertices;
            var normals = mesh.normals;
            var pts = new List<Vector3>();
            var nrm = new List<Vector3>();
            foreach (int s in slots)
                foreach (int v in mesh.GetTriangles(s))
                {
                    pts.Add(toHead.MultiplyPoint3x4(verts[v]));
                    nrm.Add(toHead.MultiplyVector(normals[v]));
                }
            Vector3 all = Vector3.zero;
            foreach (var p in pts) all += p;
            all /= pts.Count;

            float width = 0f;
            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? -1f : 1f;
                Vector3 c = Vector3.zero, n = Vector3.zero;
                int count = 0;
                float lo = float.MaxValue, hi = float.MinValue, up = float.MinValue, down = float.MaxValue;
                for (int i = 0; i < pts.Count; i++)
                {
                    if (Vector3.Dot(pts[i] - all, headRight) * sign <= 0f) continue;
                    c += pts[i]; n += nrm[i]; count++;
                    float x = Vector3.Dot(pts[i], headRight), y = Vector3.Dot(pts[i], headUp);
                    lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); down = Mathf.Min(down, y); up = Mathf.Max(up, y);
                }
                if (count == 0) continue;
                c /= count;
                // Centre of the eye's outline rather than its vertex average.
                c += headRight * ((lo + hi) * 0.5f - Vector3.Dot(c, headRight)) + headUp * ((down + up) * 0.5f - Vector3.Dot(c, headUp));
                Vector3 outward = Vector3.Slerp(headForward, n.normalized, 0.5f).normalized;
                // Sit just in front of every eye vertex on this side.
                float front = 0f;
                for (int i = 0; i < pts.Count; i++)
                    if (Vector3.Dot(pts[i] - all, headRight) * sign > 0f) front = Mathf.Max(front, Vector3.Dot(pts[i] - c, outward));
                eyeCentre[side] = c + outward * (front + 0.0015f);
                eyeRotation[side] = Quaternion.LookRotation(outward, headUp);
                width = Mathf.Max(width, hi - lo);
            }
            eyeWidth = width;
            if (irises >= 0) FindIrises(mesh, irises, toHead, all);
            UnityEditor.EditorUtility.SetDirty(this);
        }

        void FindIrises(Mesh mesh, int slot, Matrix4x4 toHead, Vector3 all)
        {
            var verts = mesh.vertices;
            var tris = mesh.GetTriangles(slot);
            float width = 0f;
            for (int side = 0; side < 2; side++)
            {
                float sign = side == 0 ? -1f : 1f;
                Vector3 outward = eyeRotation[side] * Vector3.forward;
                float lo = float.MaxValue, hi = float.MinValue, down = float.MaxValue, up = float.MinValue, front = float.MinValue;
                foreach (int v in tris)
                {
                    var p = toHead.MultiplyPoint3x4(verts[v]);
                    if (Vector3.Dot(p - all, headRight) * sign <= 0f) continue;
                    float x = Vector3.Dot(p, headRight), y = Vector3.Dot(p, headUp);
                    lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); down = Mathf.Min(down, y); up = Mathf.Max(up, y);
                    front = Mathf.Max(front, Vector3.Dot(p, outward));
                }
                if (lo > hi) continue;
                // Middle of the iris in the face plane, lifted to just in front of its most forward point.
                Vector3 c = headRight * ((lo + hi) * 0.5f) + headUp * ((down + up) * 0.5f);
                Vector3 fwd = Vector3.Cross(headRight, headUp).normalized;
                c += fwd * Vector3.Dot(eyeCentre[side], fwd);
                c += outward * (front - Vector3.Dot(c, outward) + 0.002f);
                irisCentre[side] = c;
                width = Mathf.Max(width, hi - lo);
            }
            irisWidth = width;
        }
#endif
    }
}
