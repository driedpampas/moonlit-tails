using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Draws a crisp stencil-masked hover outline around whatever grabbable prop or UI poke button the player's
    /// hands or controllers are currently hovering (near or via the far ray). Lives on the Drink Game object.
    ///
    /// Zero draw calls when nothing is hovered, no post-processing or depth-texture pass, and no prefab edits:
    /// it reads live XRI hover state each frame and draws cached smooth-normal meshes via Graphics.DrawMesh.
    /// </summary>
    public class HoverOutline : MonoBehaviour
    {
        public static HoverOutline Instance { get; private set; }

        [Header("Look")]
        [SerializeField] Color outlineColor = new Color(1f, 0.902f, 0.6f, 1f);
        [Tooltip("Outline thickness (m) for props at 1 m distance, scaled gently with camera distance.")]
        [SerializeField] float propWidth = 0.003f;
        [SerializeField] float propMinWidth = 0.0018f;
        [SerializeField] float propMaxWidth = 0.006f;

        [Header("UI Buttons")]
        [Tooltip("Also outline pokeable UI buttons (Serve Panel, Drink Catalogue, Day Break, Reset, Bell).")]
        public bool outlineButtons = true;
        [SerializeField] Color buttonOutlineColor = new Color(1f, 0.902f, 0.6f, 1f);
        [SerializeField] float buttonWidth = 0.0018f;
        [SerializeField] float buttonMinWidth = 0.0014f;
        [SerializeField] float buttonMaxWidth = 0.003f;

        [Header("Materials (Resources/Moonlit)")]
        [SerializeField] Material maskMaterial;
        [SerializeField] Material outlineMaterial;

        static readonly int ColorId = Shader.PropertyToID("_OutlineColor");
        static readonly int WidthId = Shader.PropertyToID("_OutlineWidth");
        static readonly int MinWidthId = Shader.PropertyToID("_MinWidth");
        static readonly int MaxWidthId = Shader.PropertyToID("_MaxWidth");

        readonly struct MeshKey : IEquatable<MeshKey>
        {
            public readonly Mesh Mesh;
            public readonly bool FirstSubmeshOnly;

            public MeshKey(Mesh mesh, bool firstSubmeshOnly) { Mesh = mesh; FirstSubmeshOnly = firstSubmeshOnly; }
            public bool Equals(MeshKey other) => Mesh == other.Mesh && FirstSubmeshOnly == other.FirstSubmeshOnly;
            public override bool Equals(object obj) => obj is MeshKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(Mesh ? Mesh.GetInstanceID() : 0, FirstSubmeshOnly);
        }

        static readonly Dictionary<MeshKey, Mesh> smoothCache = new Dictionary<MeshKey, Mesh>();
        static bool clearsOnUnload;

        readonly List<XRBaseInteractor> interactors = new List<XRBaseInteractor>();
        readonly HashSet<XRBaseInteractable> hovered = new HashSet<XRBaseInteractable>();
        readonly HashSet<Transform> outlined = new HashSet<Transform>();
        readonly List<MeshRenderer> rendererBuffer = new List<MeshRenderer>();
        float interactorsFoundAt = float.NegativeInfinity;

        Material maskInst;
        Material propMat;
        Material buttonMat;

        public int OutlinedCount => outlined.Count;

        public bool IsOutlined(Transform target) => target && outlined.Contains(target);

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Debug.LogWarning($"[Moonlit] {name}: duplicate HoverOutline ignored", this);
                return;
            }
            Instance = this;
            EnsureMaterials();
            if (!clearsOnUnload)
            {
                clearsOnUnload = true;
                SceneManager.sceneUnloaded += _ => ClearCache();
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (maskInst) Destroy(maskInst);
            if (propMat) Destroy(propMat);
            if (buttonMat) Destroy(buttonMat);
        }

        public void Rescan()
        {
            interactorsFoundAt = Time.unscaledTime;
            interactors.Clear();
            foreach (var i in FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (i is NearFarInteractor || i is XRDirectInteractor || i is XRPokeInteractor)
                    interactors.Add(i);
        }

        void EnsureMaterials()
        {
            if (!maskMaterial) maskMaterial = Resources.Load<Material>("Moonlit/HoverOutlineMask");
            if (!outlineMaterial) outlineMaterial = Resources.Load<Material>("Moonlit/HoverOutline");
            if (!maskInst && maskMaterial) maskInst = new Material(maskMaterial) { name = "HoverOutlineMask (Runtime)" };
            if (!propMat && outlineMaterial) propMat = new Material(outlineMaterial) { name = "HoverOutline Prop (Runtime)" };
            if (!buttonMat && outlineMaterial) buttonMat = new Material(outlineMaterial) { name = "HoverOutline Button (Runtime)" };
        }

        void SyncMaterials()
        {
            if (propMat)
            {
                propMat.SetColor(ColorId, outlineColor);
                propMat.SetFloat(WidthId, propWidth);
                propMat.SetFloat(MinWidthId, propMinWidth);
                propMat.SetFloat(MaxWidthId, propMaxWidth);
            }
            if (buttonMat)
            {
                buttonMat.SetColor(ColorId, buttonOutlineColor);
                buttonMat.SetFloat(WidthId, buttonWidth);
                buttonMat.SetFloat(MinWidthId, buttonMinWidth);
                buttonMat.SetFloat(MaxWidthId, buttonMaxWidth);
            }
        }

        void LateUpdate()
        {
            outlined.Clear();
            hovered.Clear();

            if (!maskInst || !propMat || !buttonMat) EnsureMaterials();
            if (!maskInst || !propMat || !buttonMat) return;

            if (Time.unscaledTime - interactorsFoundAt > 2f) Rescan();

            for (int i = 0; i < interactors.Count; i++)
            {
                var interactor = interactors[i];
                if (!interactor || !interactor.isActiveAndEnabled || interactor.hasSelection) continue;
                var list = interactor.interactablesHovered;
                for (int j = 0; j < list.Count; j++)
                {
                    if (list[j] is not XRBaseInteractable target || !target || !target.isActiveAndEnabled) continue;
                    if (target.isSelected) continue;
                    bool isButton = !(target is XRGrabInteractable);
                    if (isButton && !outlineButtons) continue;
                    hovered.Add(target);
                }
            }

            if (hovered.Count == 0) return;

            SyncMaterials();

            foreach (var target in hovered)
            {
                bool isButton = !(target is XRGrabInteractable);
                bool bottleBodyOnly = target.GetComponent<IngredientSource>() != null;
                bool hasDrinkContainer = target.GetComponent<DrinkContainer>() != null;
                Material mat = isButton ? buttonMat : propMat;

                rendererBuffer.Clear();
                target.GetComponentsInChildren(false, rendererBuffer);
                bool drewAny = false;

                for (int r = 0; r < rendererBuffer.Count; r++)
                {
                    var mr = rendererBuffer[r];
                    if (!mr || !mr.enabled) continue;
                    if (mr.GetComponent<TMP_Text>() || mr.GetComponent<TMP_SubMesh>()) continue;
                    if (hasDrinkContainer && IsUnderLiquid(mr.transform, target.transform)) continue;
                    if (!mr.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh) continue;

                    Mesh srcMesh = mf.sharedMesh;
                    Mesh outlineMesh = GetSmoothMesh(srcMesh, bottleBodyOnly);
                    Matrix4x4 matrix = mr.localToWorldMatrix;
                    int layer = mr.gameObject.layer;

                    // Mask every submesh (including lifted bottle paper labels) so the outline never bleeds across labels.
                    for (int s = 0; s < srcMesh.subMeshCount; s++)
                        Graphics.DrawMesh(srcMesh, matrix, maskInst, layer, null, s);

                    int outlineSubmeshes = bottleBodyOnly ? 1 : outlineMesh.subMeshCount;
                    for (int s = 0; s < outlineSubmeshes; s++)
                        Graphics.DrawMesh(outlineMesh, matrix, mat, layer, null, s);
                    drewAny = true;
                }

                if (drewAny) outlined.Add(target.transform);
            }
        }

        static bool IsUnderLiquid(Transform t, Transform root)
        {
            while (t && t != root)
            {
                if (t.name == "Liquid") return true;
                t = t.parent;
            }
            return false;
        }

        /// <summary>
        /// Returns a cached copy of <paramref name="src"/> with normals averaged across coincident vertex positions
        /// so hard-edged bottles and Cube UI buttons extrude without splitting at corners. Non-readable FBX meshes
        /// are returned as-is.
        /// </summary>
        static Mesh GetSmoothMesh(Mesh src, bool firstSubmeshOnly)
        {
            if (!src.isReadable) return src;
            var key = new MeshKey(src, firstSubmeshOnly);
            if (smoothCache.TryGetValue(key, out var cached) && cached) return cached;

            var verts = src.vertices;
            var origNormals = src.normals;
            if (verts == null || verts.Length == 0 || origNormals == null || origNormals.Length != verts.Length)
                return src;

            var sums = new Dictionary<Vector3Int, Vector3>(verts.Length);
            for (int i = 0; i < verts.Length; i++)
            {
                var p = Quantize(verts[i]);
                sums[p] = sums.TryGetValue(p, out var acc) ? acc + origNormals[i] : origNormals[i];
            }

            var smooth = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var acc = sums[Quantize(verts[i])];
                smooth[i] = acc.sqrMagnitude > 1e-6f ? acc.normalized : origNormals[i];
            }

            var copy = new Mesh { name = src.name + " (Outline)" };
            if (verts.Length > 65535) copy.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            copy.vertices = verts;
            copy.normals = smooth;
            int count = firstSubmeshOnly ? 1 : src.subMeshCount;
            copy.subMeshCount = count;
            for (int s = 0; s < count; s++)
                copy.SetTriangles(src.GetTriangles(s), s, false);
            copy.bounds = src.bounds;
            copy.UploadMeshData(true);

            smoothCache[key] = copy;
            return copy;
        }

        static Vector3Int Quantize(Vector3 v) =>
            new Vector3Int(Mathf.RoundToInt(v.x * 10000f), Mathf.RoundToInt(v.y * 10000f), Mathf.RoundToInt(v.z * 10000f));

        static void ClearCache()
        {
            foreach (var m in smoothCache.Values) if (m) Destroy(m);
            smoothCache.Clear();
        }
    }
}
