using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonlitTails.Drinks;
using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Builds the ingredient bottles from <c>Environment/Bar/Props/Bottles/Source~/bottles.json</c>: one mesh per
    /// ingredient (a lathe, round or with flat sides, with a cap and a curved paper label), two shared materials,
    /// and the bottle prefabs (<c>Prefabs/Props/Bottles/PROP_Bottle_&lt;Ingredient&gt;</c>) pointing at them.
    /// The labels and colours come from <c>BottleAtlas.png</c>, made by <c>Source~/make_labels.js</c>: run that first
    /// when you change a label or a colour. The bottles on the stands are turned so their labels face the player, and
    /// moved a little to the side on their step so no bottle hides the label of the one behind it.
    /// Tools > Moonlit Tails > Art > Rebuild Bottles.
    /// </summary>
    public static class BottleMaker
    {
        const string Dir = HeadlessRun.Root + "/Environment/Bar/Props/Bottles";
        const string SpecPath = Dir + "/Source~/bottles.json";
        const string AtlasPath = Dir + "/BottleAtlas.png";
        const string MeshDir = Dir + "/Meshes";
        const string GlassMatPath = Dir + "/M_Bottle_Glass.mat";
        const string LabelMatPath = Dir + "/M_Bottle_Label.mat";
        const string PrefabDir = HeadlessRun.Root + "/Environment/Bar/Prefabs/Props/Bottles";
        const string OldCartonDir = HeadlessRun.Root + "/Environment/Bar/Prefabs/Props/Fridge";
        const string BarPath = HeadlessRun.Root + "/Environment/Bar/MoonlitBar.prefab";

        // Atlas layout, in pixels from the top left. Must match make_labels.js.
        const float Size = 2048f, CellW = 512f, CellH = 384f, Pad = 6f, SwatchW = 128f;
        const int Cols = 4;
        const float StripTop = 1536f, StripBottom = 1856f, StripMargin = 8f, CapY = 1904f, AccentY = 2000f;
        const float LabelLift = 0.7f;   // mm the label stands off the glass

        /// <summary>Where the labels on the stands face: the player's spot behind the bar.</summary>
        static readonly Vector3 FaceTowards = new Vector3(0f, 0f, -0.1f);
        /// <summary>The player's eyes, standing at that spot: the labels should be in plain view from here.</summary>
        static readonly Vector3 Eye = FaceTowards + Vector3.up * 1.6f;
        const float StepMargin = 0.004f;   // m kept between a bottle and the side of its step

        [Serializable] class Spec { public BottleSpec[] bottles; }
        [Serializable] class BottleSpec
        {
            public int id; public string name, family, old, style; public int[] taste; public float height;
            public PartSpec[] parts; public LabelSpec label; public float fill;
            public string liquid, glass, cap, accent; public float capGloss, accentGloss;
        }
        [Serializable] class PartSpec { public int sides; public float[] profile; }
        [Serializable] class LabelSpec { public int part; public float y, w, h; }

        [MenuItem("Tools/Moonlit Tails/Art/Rebuild Bottles")]
        public static void Rebuild() => Run();

        /// <summary>Command line: Unity.exe -batchmode -projectPath ... -executeMethod MoonlitTails.EditorTools.BottleMaker.RebuildAndExit</summary>
        public static void RebuildAndExit()
        {
            bool ok = false;
            try { ok = Run(); }
            catch (Exception e) { Debug.LogException(e); }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool Run()
        {
            var spec = JsonUtility.FromJson<Spec>(File.ReadAllText(SpecPath));
            var atlas = ImportAtlas();
            var glass = Material(GlassMatPath, atlas, false);
            var label = Material(LabelMatPath, atlas, true);
            if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder(Dir, "Meshes");

            var prefabs = new Dictionary<IngredientId, string>();
            for (int i = 0; i < spec.bottles.Length; i++)
            {
                var b = spec.bottles[i];
                var (render, collider) = BuildMeshes(b, i);
                (render, collider) = SaveMeshes($"{MeshDir}/Bottle_{Clean(b.name)}.asset", render, collider);

                string prefabPath = MovePrefab(b);
                if (prefabPath == null) return false;
                var root = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    root.name = Path.GetFileNameWithoutExtension(prefabPath);
                    root.GetComponent<MeshFilter>().sharedMesh = render;
                    root.GetComponent<MeshRenderer>().sharedMaterials = new[] { glass, label };
                    var mc = root.GetComponent<MeshCollider>();
                    mc.sharedMesh = collider;
                    mc.convex = true;
                    var source = root.GetComponent<IngredientSource>();
                    if (!source || (int)source.Id != b.id) { Debug.LogError($"[Moonlit] {prefabPath}: expected ingredient {b.id}"); return false; }
                    root.GetComponent<Rigidbody>().mass = 0.4f + b.height * 0.002f;
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
                prefabs[(IngredientId)b.id] = Path.GetFileNameWithoutExtension(prefabPath);
            }
            if (AssetDatabase.IsValidFolder(OldCartonDir) && AssetDatabase.FindAssets("", new[] { OldCartonDir }).Length == 0)
                AssetDatabase.DeleteAsset(OldCartonDir);

            PlaceInBar(prefabs, spec);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Moonlit] BottleMaker: built {spec.bottles.Length} bottles");
            return true;
        }

        static string Clean(string name) => name.Replace(" ", "");

        /// <summary>Writes the meshes into one asset. A rebuild overwrites them in place, so the prefabs' references (and the GUID) stay.</summary>
        static (Mesh, Mesh) SaveMeshes(string path, Mesh render, Mesh collider)
        {
            var oldRender = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            Mesh oldCollider = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is Mesh m && m != oldRender) oldCollider = m;
            if (!oldRender || !oldCollider)
            {
                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(render, path);
                AssetDatabase.AddObjectToAsset(collider, path);
                return (render, collider);
            }
            EditorUtility.CopySerialized(render, oldRender);
            EditorUtility.CopySerialized(collider, oldCollider);
            EditorUtility.SetDirty(oldRender);
            EditorUtility.SetDirty(oldCollider);
            return (oldRender, oldCollider);
        }

        /// <summary>Renames the old prop prefab (the cocktail bottle or carton it used to be) after its ingredient. Keeps its GUID.</summary>
        static string MovePrefab(BottleSpec b)
        {
            string target = $"{PrefabDir}/PROP_Bottle_{Clean(b.name)}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(target)) return target;
            string from = null;
            foreach (var dir in new[] { PrefabDir, OldCartonDir })
            {
                string p = $"{dir}/{b.old}.prefab";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(p)) { from = p; break; }
            }
            if (from == null) { Debug.LogError($"[Moonlit] BottleMaker: no prefab for {b.name} (looked for {b.old})"); return null; }
            string err = AssetDatabase.MoveAsset(from, target);
            if (!string.IsNullOrEmpty(err)) { Debug.LogError($"[Moonlit] BottleMaker: {err}"); return null; }
            return target;
        }

        /// <summary>
        /// Names the bottles in the bar after their ingredient, sets them to their real size, moves the ones on the stands
        /// so none hides another's label (<see cref="Stagger"/>) and turns their labels to the player.
        /// </summary>
        static void PlaceInBar(Dictionary<IngredientId, string> prefabs, Spec spec)
        {
            var bar = PrefabUtility.LoadPrefabContents(BarPath);
            try
            {
                var seen = new Dictionary<IngredientId, int>();
                var sources = bar.GetComponentsInChildren<IngredientSource>(true);
                foreach (var s in sources) seen[s.Id] = seen.TryGetValue(s.Id, out int n) ? n + 1 : 1;
                var numbered = new Dictionary<IngredientId, int>();
                var onStands = new List<(Transform, BottleSpec)>();
                // the copy on a stand first, then the spares in the fridge
                Array.Sort(sources, (a, c) => a.transform.position.y.CompareTo(c.transform.position.y) * -1);
                foreach (var s in sources)
                {
                    if (!prefabs.TryGetValue(s.Id, out string baseName)) continue;
                    int k = numbered.TryGetValue(s.Id, out int n) ? n + 1 : 1;
                    numbered[s.Id] = k;
                    var t = s.transform;
                    t.name = seen[s.Id] > 1 ? (k == 1 ? baseName : $"{baseName}_Spare") : baseName;
                    t.localScale = Vector3.one;
                    var b = spec.bottles.FirstOrDefault(x => x.id == (int)s.Id);
                    if (t.position.y > 0.9f && b != null) onStands.Add((t, b));
                    else t.rotation = Quaternion.Euler(0f, 180f, 0f);
                }
                Stagger(bar, onStands);
                foreach (var (t, _) in onStands)
                {
                    Vector3 to = FaceTowards - t.position; to.y = 0f;
                    if (to.sqrMagnitude > 1e-4f) t.rotation = Quaternion.LookRotation(to);
                }
                PrefabUtility.SaveAsPrefabAsset(bar, BarPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(bar); }
        }

        // ------------------------------------------------------------------ the stands
        class Placed
        {
            public Transform t;
            public BottleSpec b;
            public Vector3 line;     // where it stands in the middle of its step
            public Vector3 across;   // the step's long side
            public float slack;      // how far it can move either way and stay on the step
            public float offset;
            public Vector3 Pos => line + across * offset;
        }

        /// <summary>
        /// On a stand the bottles stand one behind another, each a step higher. Seen from the player's eyes, a bottle can
        /// still hide the label of the one behind it (on the base stand all three are the same height, in a line with the
        /// eyes). So each bottle may move left or right on its step: every mix of left, middle and right is tried, stand
        /// by stand, and the one that leaves the fewest label points hidden from the eyes wins (then the one that moves
        /// the fewest bottles). The steps are the <c>Step*</c> box colliders under the bar's <c>Stand_*</c> objects.
        /// </summary>
        static void Stagger(GameObject bar, List<(Transform t, BottleSpec b)> onStands)
        {
            var steps = bar.GetComponentsInChildren<BoxCollider>(true)
                .Where(c => c.name.StartsWith("Step") && c.transform.parent && c.transform.parent.name.StartsWith("Stand_")).ToList();
            var all = new List<Placed>();
            var stands = new Dictionary<Transform, List<Placed>>();
            foreach (var (t, b) in onStands)
            {
                foreach (var c in steps)
                {
                    Vector3 centre = c.transform.TransformPoint(c.center);
                    Vector3 size = Vector3.Scale(c.size, c.transform.lossyScale);
                    size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
                    if (Mathf.Abs(t.position.x - centre.x) > size.x / 2f || Mathf.Abs(t.position.z - centre.z) > size.z / 2f) continue;
                    Vector3 across = size.z >= size.x ? Vector3.forward : Vector3.right;
                    var p = new Placed
                    {
                        t = t, b = b, across = across,
                        line = t.position - across * Vector3.Dot(t.position - centre, across),
                        slack = Mathf.Max(0f, Vector3.Dot(size, across) / 2f - MaxRadius(b) - StepMargin),
                    };
                    all.Add(p);
                    var stand = c.transform.parent;
                    if (!stands.TryGetValue(stand, out var list)) stands[stand] = list = new List<Placed>();
                    list.Add(p);
                    break;
                }
            }
            int before = Hidden(all);
            foreach (var list in stands.Values)
            {
                int n = list.Count, combos = 1;
                for (int i = 0; i < n; i++) combos *= 3;
                float[] best = new float[n];
                int bestHidden = int.MaxValue, bestMoved = int.MaxValue;
                for (int c = 0; c < combos; c++)
                {
                    int moved = 0;
                    for (int i = 0, k = c; i < n; i++, k /= 3)
                    {
                        int way = k % 3 - 1;
                        list[i].offset = way * list[i].slack;
                        if (way != 0) moved++;
                    }
                    int hidden = Hidden(all);
                    if (hidden < bestHidden || (hidden == bestHidden && moved < bestMoved))
                    {
                        bestHidden = hidden;
                        bestMoved = moved;
                        for (int i = 0; i < n; i++) best[i] = list[i].offset;
                    }
                }
                for (int i = 0; i < n; i++) list[i].offset = best[i];
            }
            foreach (var p in all) p.t.position = p.Pos;
            Debug.Log($"[Moonlit] BottleMaker: label points hidden from the player's eyes: {before} with the bottles in a line, {Hidden(all)} staggered");
        }

        /// <summary>
        /// How much of the labels the player can't see: 9 points on each label (3 rows, middle and either side of the
        /// part facing the eyes), the middle column counting double.
        /// </summary>
        static int Hidden(List<Placed> all)
        {
            int hidden = 0;
            foreach (var p in all)
            {
                Vector3 pos = p.Pos;
                Vector3 toEye = Eye - pos; toEye.y = 0f; toEye.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, toEye);
                var part = p.b.parts[Mathf.Clamp(p.b.label.part, 0, p.b.parts.Length - 1)];
                for (int row = 0; row < 3; row++)
                    for (int col = -1; col <= 1; col++)
                    {
                        float ymm = p.b.label.y + p.b.label.h * 0.25f * (row - 1);   // label.y is its middle
                        float r = RadiusAt(part, ymm) / 1000f;
                        float u = col * Mathf.Min(0.3f * p.b.label.w / 1000f, 0.7f * r);
                        Vector3 point = pos + Vector3.up * (ymm / 1000f) + toEye * Mathf.Sqrt(Mathf.Max(0f, r * r - u * u)) + side * u;
                        foreach (var q in all)
                            if (q != p && Blocks(q, point)) { hidden += col == 0 ? 2 : 1; break; }
                    }
            }
            return hidden;
        }

        /// <summary>Is this bottle between the player's eyes and the point?</summary>
        static bool Blocks(Placed q, Vector3 point)
        {
            Vector3 qp = q.Pos;
            var e = new Vector2(Eye.x, Eye.z);
            var d = new Vector2(point.x - Eye.x, point.z - Eye.z);
            float len2 = d.sqrMagnitude;
            if (len2 < 1e-8f) return false;
            // only the bit of the sight line that passes the bottle can touch it
            float s0 = Vector2.Dot(new Vector2(qp.x, qp.z) - e, d) / len2;
            float span = MaxRadius(q.b) / Mathf.Sqrt(len2);
            for (int i = 0; i <= 16; i++)
            {
                float s = s0 - span + 2f * span * i / 16f;
                if (s <= 0f || s >= 0.999f) continue;
                Vector3 x = Vector3.Lerp(Eye, point, s);
                float h = (x.y - qp.y) * 1000f;
                if (h < 0f || h > q.b.height) continue;
                float r = Radius(q.b, h) / 1000f;
                float dx = x.x - qp.x, dz = x.z - qp.z;
                if (dx * dx + dz * dz < r * r) return true;
            }
            return false;
        }

        /// <summary>The bottle's radius (mm) at a height (mm): its widest part there.</summary>
        static float Radius(BottleSpec b, float ymm)
        {
            float r = 0f;
            foreach (var part in b.parts) r = Mathf.Max(r, RadiusAt(part, ymm));
            return r;
        }

        /// <summary>The bottle's widest radius, in metres.</summary>
        static float MaxRadius(BottleSpec b)
        {
            float r = 0f;
            foreach (var part in b.parts)
                for (int i = 1; i < part.profile.Length; i += 3) r = Mathf.Max(r, part.profile[i]);
            return r / 1000f;
        }

        // ------------------------------------------------------------------ texture and materials
        static Texture2D ImportAtlas()
        {
            AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.mipMapsPreserveCoverage = true;
            ti.alphaTestReferenceValue = 0.5f;
            ti.anisoLevel = 4;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
        }

        /// <summary>Simple Lit, like the other props. Glass: glossy, how glossy is the atlas alpha. Label: matte, cut out by the atlas alpha.</summary>
        static Material Material(string path, Texture2D atlas, bool label)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetTexture("_BaseMap", atlas);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_SpecularHighlights", 1f);
            m.EnableKeyword("_SPECULAR_COLOR");
            m.enableInstancing = true;
            if (label)
            {
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.5f);
                m.EnableKeyword("_ALPHATEST_ON");
                m.SetFloat("_SmoothnessSource", 0f);
                m.DisableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
                m.SetFloat("_Smoothness", 0.25f);
                m.SetColor("_SpecColor", new Color(0.12f, 0.12f, 0.12f, 0.25f));
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            else
            {
                m.SetFloat("_AlphaClip", 0f);
                m.DisableKeyword("_ALPHATEST_ON");
                m.SetFloat("_SmoothnessSource", 1f);
                m.EnableKeyword("_GLOSSINESS_FROM_BASE_ALPHA");
                m.SetFloat("_Smoothness", 0.9f);
                m.SetColor("_SpecColor", new Color(0.55f, 0.55f, 0.55f, 0.9f));
                m.SetOverrideTag("RenderType", "Opaque");
                m.renderQueue = -1;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ meshes
        class MeshData
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> body = new List<int>();
            public readonly List<int> label = new List<int>();

            public int Add(Vector3 p, Vector3 normal, Vector2 t) { v.Add(p * 0.001f); n.Add(normal.normalized); uv.Add(t); return v.Count - 1; }
        }

        static (Mesh render, Mesh collider) BuildMeshes(BottleSpec b, int index)
        {
            var d = new MeshData();
            foreach (var part in b.parts) Lathe(d, b, index, part, part.sides);
            Label(d, b, index);

            var render = new Mesh { name = "Bottle_" + Clean(b.name) };
            render.SetVertices(d.v);
            render.SetNormals(d.n);
            render.SetUVs(0, d.uv);
            render.subMeshCount = 2;
            render.SetTriangles(d.body, 0);
            render.SetTriangles(d.label, 1);
            render.RecalculateBounds();
            render.RecalculateTangents();
            render.UploadMeshData(false);

            var c = new MeshData();
            foreach (var part in b.parts) Lathe(c, b, index, part, Mathf.Min(part.sides, 12));
            var collider = new Mesh { name = "Bottle_" + Clean(b.name) + "_Collider" };
            collider.SetVertices(c.v);
            collider.SetTriangles(c.body, 0);
            collider.RecalculateNormals();
            collider.RecalculateBounds();
            return (render, collider);
        }

        static Vector2 Px(float x, float y) => new Vector2(x / Size, 1f - y / Size);

        static Vector2 ZoneUV(BottleSpec b, int index, int zone, float y)
        {
            float x = index * SwatchW + SwatchW * 0.5f;
            if (zone == 1) return Px(x, CapY);
            if (zone == 2) return Px(x, AccentY);
            float span = StripBottom - StripTop - 2f * StripMargin;
            return Px(x, StripBottom - StripMargin - Mathf.Clamp01(y / b.height) * span);
        }

        static bool Round(int sides) => sides > 8;

        /// <summary>Angle (from +Z towards +X) of corner k. Face 0 is centred on +Z, so the label faces forward.</summary>
        static float Corner(int k, int sides) => (k + 0.5f) * 2f * Mathf.PI / sides;

        static Vector3 Around(float a) => new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));

        static void Lathe(MeshData d, BottleSpec b, int index, PartSpec part, int sides)
        {
            var p = part.profile;
            int count = p.Length / 3;
            bool round = Round(sides);
            float slope = round ? 1f : Mathf.Cos(Mathf.PI / sides);   // how fast the flat faces move in, relative to the corners
            Vector2 Pt(int i) => new Vector2(p[i * 3 + 1], p[i * 3]);   // (r, y)
            int Zone(int i) => (int)p[i * 3 + 2];
            Vector2 SegNormal(int s)
            {
                Vector2 dir = Pt(s + 1) - Pt(s);
                return new Vector2(dir.y, -dir.x * slope).normalized;
            }
            bool Valid(int s) => s >= 0 && s < count - 1 && (Pt(s + 1) - Pt(s)).sqrMagnitude > 1e-6f && !(Pt(s).x <= 0f && Pt(s + 1).x <= 0f);
            int SegZone(int s) => Mathf.Max(Zone(s), Zone(s + 1));
            Vector2 EndNormal(int s, int other)
            {
                var own = SegNormal(s);
                if (!Valid(other) || SegZone(other) != SegZone(s)) return own;
                var them = SegNormal(other);
                return Vector2.Angle(own, them) < 40f ? (own + them).normalized : own;
            }

            for (int s = 0; s < count - 1; s++)
            {
                if (!Valid(s)) continue;
                Vector2 a = Pt(s), c = Pt(s + 1);
                Vector2 na = EndNormal(s, s - 1), nc = EndNormal(s, s + 1);
                int zone = SegZone(s);
                for (int k = 0; k < sides; k++)
                {
                    float t0 = Corner(k - 1, sides), t1 = Corner(k, sides), mid = (t0 + t1) * 0.5f;
                    Vector3 N(Vector2 n2, float ang) => Around(round ? ang : mid) * n2.x + Vector3.up * n2.y;
                    Vector3 P(Vector2 rp, float ang) => Around(ang) * rp.x + Vector3.up * rp.y;
                    int v00 = d.Add(P(a, t0), N(na, t0), ZoneUV(b, index, zone, a.y));
                    int v01 = d.Add(P(a, t1), N(na, t1), ZoneUV(b, index, zone, a.y));
                    int v10 = d.Add(P(c, t0), N(nc, t0), ZoneUV(b, index, zone, c.y));
                    int v11 = d.Add(P(c, t1), N(nc, t1), ZoneUV(b, index, zone, c.y));
                    d.body.AddRange(new[] { v01, v11, v10, v01, v10, v00 });
                }
            }
        }

        /// <summary>The radius of a part's profile at height y (its outer wall), in mm.</summary>
        static float RadiusAt(PartSpec part, float y)
        {
            var p = part.profile;
            float best = 0f;
            for (int i = 0; i < p.Length / 3 - 1; i++)
            {
                float y0 = p[i * 3], y1 = p[i * 3 + 3];
                if (y < Mathf.Min(y0, y1) || y > Mathf.Max(y0, y1) || Mathf.Approximately(y0, y1)) continue;
                float r = Mathf.Lerp(p[i * 3 + 1], p[i * 3 + 4], (y - y0) / (y1 - y0));
                best = Mathf.Max(best, r);
            }
            return best;
        }

        /// <summary>Where the label's pixels are in the atlas: its cell, keeping the label's width:height. Same maths as make_labels.js.</summary>
        static Rect LabelRect(int index, float w, float h)
        {
            float x0 = index % Cols * CellW + Pad, y0 = index / Cols * CellH + Pad;
            float bw = CellW - 2f * Pad, bh = CellH - 2f * Pad, a = w / h, fw, fh;
            if (a >= bw / bh) { fw = bw; fh = bw / a; } else { fh = bh; fw = bh * a; }
            return new Rect(x0 + (bw - fw) / 2f, y0 + (bh - fh) / 2f, fw, fh);
        }

        /// <summary>
        /// The paper label: a strip that follows the outside of the bottle (around flat faces and their corners too),
        /// centred on +Z, standing just off the glass.
        /// </summary>
        static void Label(MeshData d, BottleSpec b, int index)
        {
            var L = b.label;
            var part = b.parts[L.part];
            int sides = part.sides;
            bool round = Round(sides);
            float rMid = RadiusAt(part, L.y);
            float face = 2f * rMid * Mathf.Sin(Mathf.PI / sides);   // one flat face's width at the label's middle

            // columns: the label's two ends and every corner in between, as distances around from the front
            var cols = new List<float> { -L.w / 2f, L.w / 2f };
            for (int k = 0; k < sides; k++)
            {
                float s = face / 2f + k * face;
                if (s < L.w / 2f) { cols.Add(s); cols.Add(-s); }
            }
            cols.Sort();
            // angle of each column: walk around the polygon from the front
            float AngleAt(float s)
            {
                float sign = Mathf.Sign(s), along = Mathf.Abs(s);
                int f = 0;
                float into = along;
                if (along > face / 2f) { f = 1 + Mathf.FloorToInt((along - face / 2f) / face); into = along - face / 2f - (f - 1) * face - face / 2f; }
                float centre = f * 2f * Mathf.PI / sides;
                float apothem = rMid * Mathf.Cos(Mathf.PI / sides);
                return sign * (centre + Mathf.Atan2(into, apothem));
            }

            const int rows = 6;
            var rect = LabelRect(index, L.w, L.h);
            for (int j = 0; j < cols.Count - 1; j++)
            {
                float s0 = cols[j], s1 = cols[j + 1];
                if (s1 - s0 < 0.01f) continue;
                float a0 = AngleAt(s0), a1 = AngleAt(s1);
                float faceAngle = Mathf.Round((a0 + a1) * 0.5f / (2f * Mathf.PI / sides)) * 2f * Mathf.PI / sides;
                for (int r = 0; r < rows; r++)
                {
                    float y0 = L.y - L.h / 2f + L.h * r / rows, y1 = L.y - L.h / 2f + L.h * (r + 1) / rows;
                    Vector3 P(float ang, float y)
                    {
                        float rad = RadiusAt(part, y);
                        float onFace = round ? rad : rad * Mathf.Cos(Mathf.PI / sides) / Mathf.Cos(ang - faceAngle);
                        Vector3 nrm = Around(round ? ang : faceAngle);
                        return Around(ang) * onFace + Vector3.up * y + nrm * LabelLift;
                    }
                    Vector3 Nrm(float ang) => Around(round ? ang : faceAngle);
                    // u runs to the viewer's right, which is towards -angle
                    Vector2 T(float s, float y) => Px(rect.x + (L.w / 2f - s) / L.w * rect.width, rect.y + (1f - (y - (L.y - L.h / 2f)) / L.h) * rect.height);
                    int v00 = d.Add(P(a0, y0), Nrm(a0), T(s0, y0));
                    int v01 = d.Add(P(a1, y0), Nrm(a1), T(s1, y0));
                    int v10 = d.Add(P(a0, y1), Nrm(a0), T(s0, y1));
                    int v11 = d.Add(P(a1, y1), Nrm(a1), T(s1, y1));
                    d.label.AddRange(new[] { v01, v11, v10, v01, v10, v00 });
                }
            }
        }
    }
}
