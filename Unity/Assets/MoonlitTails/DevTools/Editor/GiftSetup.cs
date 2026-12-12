using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Builds the gift models and the gift shelf. Every model is a handful of flat-shaded boxes, prisms and pyramids
    /// (20–90 triangles), coloured by UVs into one 8x2 palette texture, so all of them share one material (the bar's
    /// toon shader) and batch together. Writes:
    /// <list type="bullet">
    /// <item>Environment/Gifts/GiftPalette.png, M_Gifts.mat and Meshes/*.asset</item>
    /// <item>Resources/Gifts/&lt;key&gt;.prefab, one per key in <see cref="GiftModels.Keys"/> (mesh and material only)</item>
    /// <item>the Gift Shelf in the bar scene, under the recipe board, wired to the Drink Game</item>
    /// </list>
    /// Tools > Moonlit Tails > Build Gift Models, or in batch: -executeMethod MoonlitTails.EditorTools.GiftSetup.RunBatch
    /// </summary>
    public static class GiftSetup
    {
        const string ArtDir = "Assets/MoonlitTails/Environment/Gifts";
        const string PrefabDir = "Assets/MoonlitTails/Resources/Gifts";
        const string ScenePath = "Assets/MoonlitTails/Scenes/MoonlitBar_VR.unity";
        const string ToonShader = "Assets/MoonlitTails/Shaders/MoonlitToon.shader";

        // the palette: 8 columns x 2 rows, one colour per cell
        enum C { White, PinkLight, Pink, Red, Yellow, Gold, Brass, Wood, Dark, Purple, Silver, Cyan, Glass, Skin, Black, PurpleDark }
        static readonly Color32[] Palette =
        {
            new Color32(0xF5, 0xF0, 0xE8, 255), new Color32(0xF7, 0xC6, 0xD6, 255), new Color32(0xE8, 0x6A, 0x92, 255), new Color32(0xD9, 0x44, 0x3B, 255),
            new Color32(0xF2, 0xC9, 0x4C, 255), new Color32(0xE0, 0xAC, 0x2E, 255), new Color32(0xB8, 0x86, 0x3B, 255), new Color32(0x8A, 0x5A, 0x3C, 255),
            new Color32(0x3A, 0x34, 0x44, 255), new Color32(0x8E, 0x5C, 0xC4, 255), new Color32(0xC8, 0xCC, 0xD6, 255), new Color32(0x46, 0xC2, 0xCF, 255),
            new Color32(0xA8, 0xD8, 0xEA, 255), new Color32(0xF3, 0xD3, 0xB5, 255), new Color32(0x1E, 0x1E, 0x26, 255), new Color32(0x5E, 0x3A, 0x8A, 255),
        };

        [MenuItem("Tools/Moonlit Tails/Build Gift Models")]
        public static void BuildFromMenu() => Build(true);

        public static void RunBatch()
        {
            try { Build(true); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static void Build(bool withShelf)
        {
            Directory.CreateDirectory(ArtDir + "/Meshes");
            Directory.CreateDirectory(PrefabDir);
            var mat = MakeMaterial(MakePalette());
            int total = 0;
            foreach (var (key, build) in Models())
            {
                var kit = new Kit();
                build(kit);
                var mesh = kit.Save($"{ArtDir}/Meshes/Gift_{key}.asset", "Gift_" + key);
                total += mesh.triangles.Length / 3;
                SavePrefab(key, mesh, mat);
                Debug.Log($"[Moonlit] Gift model {key}: {mesh.triangles.Length / 3} triangles, {mesh.vertexCount} vertices, size {mesh.bounds.size.x:F3} x {mesh.bounds.size.y:F3} x {mesh.bounds.size.z:F3} m");
            }
            Debug.Log($"[Moonlit] Gift models: {Models().Count()} built, {total} triangles in all, one material");
            AssetDatabase.SaveAssets();
            if (withShelf) BuildShelf(mat);
        }

        // ------------------------------------------------------------------ the models (front = +z, feet at y 0, metres)
        static IEnumerable<(string key, Action<Kit> build)> Models()
        {
            yield return ("marshmallows", k =>
            {
                k.Box(new Vector3(0, 0.04f, 0), new Vector3(0.07f, 0.08f, 0.035f), C.PinkLight);
                k.Box(new Vector3(0, 0.086f, 0), new Vector3(0.074f, 0.012f, 0.012f), C.White);
                k.Box(new Vector3(0, 0.038f, 0.0185f), new Vector3(0.046f, 0.036f, 0.002f), C.White);
                k.Box(new Vector3(-0.009f, 0.034f, 0.0198f), new Vector3(0.013f, 0.013f, 0.002f), C.Pink);
                k.Box(new Vector3(0.009f, 0.043f, 0.0198f), new Vector3(0.013f, 0.013f, 0.002f), C.Pink);
            });
            yield return ("talisman", k =>
            {
                k.Box(new Vector3(0, 0.005f, 0), new Vector3(0.05f, 0.01f, 0.03f), C.Wood);
                k.Box(new Vector3(0, 0.055f, 0), new Vector3(0.038f, 0.09f, 0.004f), C.Yellow);
                k.Box(new Vector3(0, 0.055f, 0.0025f), new Vector3(0.012f, 0.07f, 0.001f), C.Red);
            });
            yield return ("bell", k =>
            {
                k.Prism(Vector3.zero, 0.034f, 0.034f, 0.006f, 6, C.Brass);
                k.Prism(new Vector3(0, 0.006f, 0), 0.03f, 0.015f, 0.036f, 6, C.Gold, bottom: false, top: false);
                k.Prism(new Vector3(0, 0.042f, 0), 0.015f, 0.006f, 0.01f, 6, C.Gold, bottom: false);
                k.Box(new Vector3(0, 0.056f, 0), new Vector3(0.006f, 0.01f, 0.006f), C.Brass);
            });
            yield return ("hairclip", k =>
            {
                k.Box(new Vector3(0, 0.003f, 0), new Vector3(0.065f, 0.006f, 0.012f), C.Silver);
                k.Star(new Vector3(0, 0.006f, 0), 0.024f, 0.011f, 0.006f, C.Yellow);
            });
            yield return ("scarf", k =>
            {
                float r = 0.02f, flat = r * Mathf.Cos(Mathf.PI / 6f);
                k.Push(new Vector3(-0.035f, flat, 0), Quaternion.Euler(0, 0, -90));   // a roll lying along x, a flat side down
                k.Prism(Vector3.zero, r, r, 0.07f, 6, C.Purple, C.PurpleDark, startDeg: 30f);
                k.Pop();
                k.Box(new Vector3(0.016f, 0.017f, 0.0195f), new Vector3(0.022f, 0.03f, 0.004f), C.Purple);
                k.Box(new Vector3(0.016f, 0.0025f, 0.0195f), new Vector3(0.022f, 0.005f, 0.005f), C.White);
            });
            yield return ("guitarpin", k =>
            {
                k.Box(new Vector3(0, 0.004f, 0), new Vector3(0.05f, 0.008f, 0.025f), C.Dark);
                k.Box(new Vector3(0, 0.04f, 0), new Vector3(0.045f, 0.065f, 0.004f), C.White);
                k.Push(new Vector3(0, 0, 0.002f), Quaternion.Euler(90, 0, 0));   // prisms facing out of the card
                k.Prism(new Vector3(0, 0, -0.025f), 0.011f, 0.011f, 0.003f, 6, C.Red, bottom: false, startDeg: 30f);
                k.Prism(new Vector3(0, 0, -0.038f), 0.0085f, 0.0085f, 0.003f, 6, C.Red, bottom: false, startDeg: 30f);
                k.Pop();
                k.Box(new Vector3(0, 0.052f, 0.0035f), new Vector3(0.004f, 0.02f, 0.003f), C.Wood);
                k.Box(new Vector3(0, 0.064f, 0.0035f), new Vector3(0.007f, 0.007f, 0.003f), C.Dark);
            });
            yield return ("compass", k =>
            {
                k.Prism(Vector3.zero, 0.03f, 0.03f, 0.012f, 8, C.Brass, capTop: C.White, startDeg: 22.5f);
                k.Box(new Vector3(0, 0.0127f, 0.006f), new Vector3(0.004f, 0.0012f, 0.013f), C.Red);
                k.Box(new Vector3(0, 0.0127f, -0.006f), new Vector3(0.004f, 0.0012f, 0.013f), C.Dark);
                k.Box(new Vector3(0, 0.006f, -0.033f), new Vector3(0.012f, 0.008f, 0.006f), C.Brass);
            });
            yield return ("figurine", k =>
            {
                k.Prism(Vector3.zero, 0.022f, 0.022f, 0.006f, 6, C.Dark);
                k.Box(new Vector3(0, 0.021f, 0), new Vector3(0.022f, 0.03f, 0.016f), C.Yellow);
                k.Box(new Vector3(0, 0.048f, 0), new Vector3(0.028f, 0.024f, 0.022f), C.Skin);
                k.Box(new Vector3(0, 0.057f, -0.002f), new Vector3(0.031f, 0.012f, 0.026f), C.Black);
                k.Pyramid(new Vector3(-0.009f, 0.063f, -0.002f), 0.01f, 0.008f, 0.012f, C.Black);
                k.Pyramid(new Vector3(0.009f, 0.063f, -0.002f), 0.01f, 0.008f, 0.012f, C.Black);
            });
            yield return ("bass", k =>
            {
                k.Box(new Vector3(0, 0.004f, 0), new Vector3(0.09f, 0.008f, 0.05f), C.Dark);
                k.Push(new Vector3(0, 0, -0.008f), Quaternion.Euler(90, 0, 0));   // the body: two flat hexagons facing front
                k.Prism(new Vector3(0, 0, -0.046f), 0.045f, 0.045f, 0.016f, 6, C.Cyan);
                k.Prism(new Vector3(0, 0, -0.105f), 0.036f, 0.036f, 0.016f, 6, C.Cyan);
                k.Pop();
                k.Box(new Vector3(0, 0.07f, 0.0085f), new Vector3(0.03f, 0.04f, 0.001f), C.White);
                k.Box(new Vector3(0, 0.2f, 0), new Vector3(0.012f, 0.16f, 0.008f), C.Wood);
                k.Box(new Vector3(0, 0.295f, 0), new Vector3(0.022f, 0.035f, 0.008f), C.Dark);
            });
            yield return ("tipjar", k =>
            {
                k.Prism(Vector3.zero, 0.03f, 0.028f, 0.065f, 8, C.Glass, top: false, startDeg: 22.5f);
                k.Prism(new Vector3(0, 0.065f, 0), 0.031f, 0.031f, 0.006f, 8, C.Brass, startDeg: 22.5f);
                k.Push(new Vector3(0, 0.071f, 0), Quaternion.Euler(90, 0, 0));   // a coin in the slot
                k.Prism(new Vector3(0, -0.0015f, -0.008f), 0.014f, 0.014f, 0.003f, 6, C.Gold);
                k.Pop();
            });
            yield return ("giftbox", k =>
            {
                k.Box(new Vector3(0, 0.03f, 0), new Vector3(0.06f, 0.06f, 0.06f), C.Pink);
                k.Box(new Vector3(0, 0.03f, 0), new Vector3(0.062f, 0.062f, 0.012f), C.Yellow);
                k.Box(new Vector3(0, 0.03f, 0), new Vector3(0.012f, 0.062f, 0.062f), C.Yellow);
                k.Push(new Vector3(0, 0.066f, 0), Quaternion.Euler(0, 0, 30));
                k.Box(new Vector3(-0.009f, 0, 0), new Vector3(0.02f, 0.008f, 0.01f), C.Yellow);
                k.Pop();
                k.Push(new Vector3(0, 0.066f, 0), Quaternion.Euler(0, 0, -30));
                k.Box(new Vector3(0.009f, 0, 0), new Vector3(0.02f, 0.008f, 0.01f), C.Yellow);
                k.Pop();
            });
        }

        // ------------------------------------------------------------------ the shelf
        static void BuildShelf(Material mat)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var game = UnityEngine.Object.FindFirstObjectByType<DrinkGame>();
            var board = UnityEngine.Object.FindFirstObjectByType<DrinkCatalogue>();
            if (!game || !board) { Debug.LogError("[Moonlit] Gift shelf: no Drink Game or recipe board in the scene"); return; }
            var bar = GameObject.Find("MoonlitBar") ? GameObject.Find("MoonlitBar").transform : game.transform.parent;

            // under the board, against the front of the counter it stands on, at hip height
            Vector3 b = board.transform.position;
            const float y = 0.74f, depth = 0.18f, width = 0.9f, thick = 0.025f;
            float faceZ = b.z - 0.11f;
            var oldShelf = GameObject.Find("Gift Shelf");
            if (oldShelf) UnityEngine.Object.DestroyImmediate(oldShelf);
            Physics.SyncTransforms();
            if (Physics.Raycast(new Vector3(b.x, y - 0.03f, b.z - 0.5f), Vector3.forward, out var hit, 0.8f) && hit.point.z > b.z - 0.35f) faceZ = hit.point.z;
            Debug.Log($"[Moonlit] Gift shelf: counter front {(hit.collider ? hit.collider.name : "not found")} at z {faceZ:F3}");
            Vector3 centre = new Vector3(b.x, y, faceZ - depth * 0.5f);

            var kit = new Kit();
            kit.Box(new Vector3(0, -thick * 0.5f, 0), new Vector3(width, thick, depth), C.Wood);
            kit.Box(new Vector3(0, 0.006f, -depth * 0.5f + 0.004f), new Vector3(width, 0.012f, 0.008f), C.Wood);       // a lip at the front
            kit.Box(new Vector3(-width * 0.42f, -thick - 0.03f, depth * 0.1f), new Vector3(0.02f, 0.06f, depth * 0.8f), C.Wood);   // brackets
            kit.Box(new Vector3(width * 0.42f, -thick - 0.03f, depth * 0.1f), new Vector3(0.02f, 0.06f, depth * 0.8f), C.Wood);
            var mesh = kit.Save($"{ArtDir}/Meshes/GiftShelf.asset", "GiftShelf");

            var shelf = new GameObject("Gift Shelf");
            shelf.transform.SetParent(bar, false);
            shelf.transform.SetPositionAndRotation(centre, Quaternion.identity);
            shelf.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = shelf.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var col = shelf.AddComponent<BoxCollider>();
            col.center = new Vector3(0, -thick * 0.5f, 0);
            col.size = new Vector3(width, thick, depth);
            GameObjectUtility.SetStaticEditorFlags(shelf, StaticEditorFlags.BatchingStatic);

            var spots = new List<Transform>();
            for (int i = 0; i < 5; i++)
            {
                var s = new GameObject($"Spot {i + 1}").transform;
                s.SetParent(shelf.transform, false);
                s.localPosition = new Vector3((i - 2) * 0.17f, 0.001f, -0.025f);   // in front of the counter top above it
                s.localRotation = Quaternion.Euler(0, 180, 0);   // the gifts' fronts to the player
                spots.Add(s);
            }
            var comp = shelf.AddComponent<GiftShelf>();
            var so = new SerializedObject(comp);
            var arr = so.FindProperty("spots");
            arr.arraySize = spots.Count;
            for (int i = 0; i < spots.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = spots[i];
            so.FindProperty("space").objectReferenceValue = bar;
            so.ApplyModifiedPropertiesWithoutUndo();

            var gso = new SerializedObject(game);
            gso.FindProperty("giftShelf").objectReferenceValue = comp;
            gso.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[Moonlit] Gift shelf at {centre} (counter front at z {faceZ:F3}), 5 spots, wired to the Drink Game");
        }

        // ------------------------------------------------------------------ assets
        static Texture2D MakePalette()
        {
            string path = ArtDir + "/GiftPalette.png";
            var tex = new Texture2D(8, 2, TextureFormat.RGBA32, false);
            for (int i = 0; i < Palette.Length; i++) tex.SetPixel(i % 8, 1 - i / 8, Palette[i]);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.mipmapEnabled = false;
            imp.filterMode = FilterMode.Point;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.sRGBTexture = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material MakeMaterial(Texture2D palette)
        {
            string path = ArtDir + "/M_Gifts.mat";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ToonShader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            m.SetTexture("_BaseMap", palette);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_OutlineWidth", 0.0012f);
            m.SetFloat("_RimStrength", 0.25f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SavePrefab(string key, Mesh mesh, Material mat)
        {
            var go = new GameObject(key);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabDir}/{key}.prefab");
            UnityEngine.Object.DestroyImmediate(go);
        }

        // ------------------------------------------------------------------ the mesh kit
        /// <summary>Flat-shaded shapes: each face has its own vertices and normal, and its colour is a palette cell (by UV).</summary>
        sealed class Kit
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<int> t = new List<int>();
            readonly Stack<Matrix4x4> stack = new Stack<Matrix4x4>();
            Matrix4x4 m = Matrix4x4.identity;

            public void Push(Vector3 pos, Quaternion rot) { stack.Push(m); m = m * Matrix4x4.TRS(pos, rot, Vector3.one); }
            public void Pop() => m = stack.Pop();

            static Vector2 Cell(C c) { int i = (int)c; return new Vector2((i % 8 + 0.5f) / 8f, (1 - i / 8 + 0.5f) / 2f); }

            /// <summary>A flat convex face; turned so its normal points along <paramref name="outward"/>.</summary>
            void Face(Vector3[] p, Vector3 outward, C c)
            {
                for (int i = 0; i < p.Length; i++) p[i] = m.MultiplyPoint3x4(p[i]);
                outward = m.MultiplyVector(outward);
                var nn = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                if (Vector3.Dot(nn, outward) < 0f) { Array.Reverse(p); nn = -nn; }
                nn.Normalize();
                int b = v.Count;
                foreach (var q in p) { v.Add(q); n.Add(nn); uv.Add(Cell(c)); }
                for (int k = 1; k < p.Length - 1; k++) { t.Add(b); t.Add(b + k); t.Add(b + k + 1); }
            }

            public void Box(Vector3 c, Vector3 s, C col)
            {
                Vector3 h = s * 0.5f;
                Vector3 P(float x, float y, float z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
                Face(new[] { P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1) }, Vector3.right, col);
                Face(new[] { P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1) }, Vector3.left, col);
                Face(new[] { P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1) }, Vector3.up, col);
                Face(new[] { P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1) }, Vector3.down, col);
                Face(new[] { P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1) }, Vector3.forward, col);
                Face(new[] { P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1) }, Vector3.back, col);
            }

            /// <summary>A prism (or a cut cone) standing on <paramref name="b"/>, its axis up.</summary>
            public void Prism(Vector3 b, float r0, float r1, float h, int sides, C col, C? capTop = null, bool bottom = true, bool top = true, float startDeg = 0f)
            {
                var lo = new Vector3[sides];
                var hi = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = (startDeg + i * 360f / sides) * Mathf.Deg2Rad;
                    var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    lo[i] = b + d * r0;
                    hi[i] = b + d * r1 + Vector3.up * h;
                }
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    var mid = (lo[i] + lo[j] + hi[i] + hi[j]) * 0.25f;
                    Face(new[] { lo[i], lo[j], hi[j], hi[i] }, mid - new Vector3(b.x, mid.y, b.z), col);
                }
                if (bottom) Face((Vector3[])lo.Clone(), Vector3.down, col);
                if (top) Face((Vector3[])hi.Clone(), Vector3.up, capTop ?? col);
            }

            /// <summary>A five-pointed star lying flat on <paramref name="b"/>, <paramref name="thick"/> high.</summary>
            public void Star(Vector3 b, float rOut, float rIn, float thick, C col)
            {
                var lo = new Vector3[10];
                var hi = new Vector3[10];
                for (int i = 0; i < 10; i++)
                {
                    float a = (90f + i * 36f) * Mathf.Deg2Rad;
                    float r = i % 2 == 0 ? rOut : rIn;
                    var d = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                    lo[i] = b + d;
                    hi[i] = b + d + Vector3.up * thick;
                }
                Vector3 cLo = b, cHi = b + Vector3.up * thick;
                for (int i = 0; i < 10; i++)
                {
                    int j = (i + 1) % 10;
                    Face(new[] { cHi, hi[i], hi[j] }, Vector3.up, col);
                    Face(new[] { cLo, lo[i], lo[j] }, Vector3.down, col);
                    var mid = (lo[i] + lo[j]) * 0.5f;
                    Face(new[] { lo[i], lo[j], hi[j], hi[i] }, mid - b, col);
                }
            }

            /// <summary>A four-sided pyramid standing on <paramref name="b"/>.</summary>
            public void Pyramid(Vector3 b, float w, float d, float h, C col)
            {
                Vector3 a0 = b + new Vector3(-w / 2, 0, -d / 2), a1 = b + new Vector3(w / 2, 0, -d / 2),
                        a2 = b + new Vector3(w / 2, 0, d / 2), a3 = b + new Vector3(-w / 2, 0, d / 2), tip = b + Vector3.up * h;
                Face(new[] { a0, a1, a2, a3 }, Vector3.down, col);
                foreach (var (p, q) in new[] { (a0, a1), (a1, a2), (a2, a3), (a3, a0) })
                    Face(new[] { p, q, tip }, (p + q) * 0.5f - b, col);
            }

            public Mesh Save(string path, string name)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                bool fresh = !mesh;
                if (fresh) mesh = new Mesh();
                mesh.Clear();
                mesh.name = name;
                mesh.SetVertices(v);
                mesh.SetNormals(n);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(t, 0);
                mesh.RecalculateBounds();
                mesh.Optimize();
                if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
                return mesh;
            }
        }
    }
}
