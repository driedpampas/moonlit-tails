using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace VRCharacters.EditorTools
{
    /// <summary>
    /// Turns a character FBX from the character pipeline (shared rig: Humanoid + Tail_01.., Ear_L/R_01.., Hair_*_01..)
    /// into a ready prefab next to it: import settings (Humanoid, blend shapes, looping and additive clips, ASTC on Android),
    /// URP materials on the shared atlas, spring bones and colliders, blink, cartoon face expressions, and an Animator
    /// (idle base layer, additive tail and ear layers).
    ///
    /// Select the FBX, then Tools > VR Character > Set Up Character. From the command line:
    /// Unity -batchmode -quit -projectPath Unity -executeMethod VRCharacters.EditorTools.VRCharacterSetup.RunBatch -characters Character06,Character07
    /// (names of folders in Assets/MoonlitTails/Characters, each holding Name.fbx and Name_Atlas.png).
    /// </summary>
    public static class VRCharacterSetup
    {
        const string CharactersRoot = "Assets/MoonlitTails/Characters";

        [MenuItem("Tools/VR Character/Set Up Character")]
        static void SetUpSelected()
        {
            string path = Selection.activeObject ? AssetDatabase.GetAssetPath(Selection.activeObject) : null;
            if (string.IsNullOrEmpty(path) || !path.ToLower().EndsWith(".fbx"))
            {
                EditorUtility.DisplayDialog("VR Character", "Select the character .fbx in the Project window first.", "OK");
                return;
            }
            SetUp(path);
        }

        public static void RunBatch()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-characters");
            if (i < 0 || i + 1 >= args.Length) { Debug.LogError("VR Character: pass -characters Name1,Name2"); EditorApplication.Exit(2); return; }
            bool ok = true;
            foreach (var name in args[i + 1].Split(','))
            {
                string fbx = $"{CharactersRoot}/{name.Trim()}/{name.Trim()}.fbx";
                if (AssetDatabase.LoadAssetAtPath<GameObject>(fbx) == null) { Debug.LogError("VR Character: no " + fbx); ok = false; continue; }
                SetUp(fbx);
            }
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Import settings + prefab for one character FBX.</summary>
        public static GameObject SetUp(string fbxPath)
        {
            ConfigureImport(fbxPath);
            return BuildPrefab(fbxPath);
        }

        public static void ConfigureImport(string path)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.importBlendShapes = true;
            mi.importVisibility = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.optimizeGameObjects = false;            // spring bones need the tail / ear / hair transforms
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.SaveAndReimport();

            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                c.name = n;
                bool additive = n.EndsWith("_Additive");
                c.loopTime = n.StartsWith("Idle_") || additive;
                c.loopPose = c.loopTime && !additive;
                c.hasAdditiveReferencePose = additive;
                c.additiveReferencePoseFrame = 0;
                c.lockRootRotation = c.lockRootHeightY = c.lockRootPositionXZ = true;
                c.keepOriginalOrientation = c.keepOriginalPositionY = c.keepOriginalPositionXZ = true;
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();

            foreach (var texPath in AssetDatabase.FindAssets("t:Texture2D", new[] { Path.GetDirectoryName(path).Replace('\\', '/') })
                         .Select(AssetDatabase.GUIDToAssetPath))
            {
                var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
                if (ti == null) continue;
                ti.sRGBTexture = true;
                ti.mipmapEnabled = true;
                ti.maxTextureSize = 2048;
                ti.SetPlatformTextureSettings(new TextureImporterPlatformSettings
                {
                    name = "Android", overridden = true, maxTextureSize = 2048, format = TextureImporterFormat.ASTC_6x6
                });
                ti.SaveAndReimport();
            }
            Debug.Log("VR Character: import configured for " + path + " (" + clips.Length + " clips)");
        }

        /// <summary>
        /// One material per slot, all on the character's atlas, with the bar's cel shader (Shaders/MoonlitToon, the same as
        /// every other customer): eyes full brightness without outline or rim, everything else the shader's defaults.
        /// </summary>
        static Material MakeMaterial(string name, Texture2D atlas, string folder)
        {
            string matPath = folder + "/" + name + ".mat";
            var shader = Shader.Find("MoonlitBar/Toon") ?? AssetDatabase.LoadAssetAtPath<Shader>("Assets/MoonlitTails/Shaders/MoonlitToon.shader")
                         ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, matPath); }
            if (m.shader != shader) { m.shader = shader; m.shaderKeywords = new string[0]; }
            m.name = name;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", atlas);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", atlas);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            bool eye = name.ToLower().Contains("eye");
            if (m.HasProperty("_MinBrightness")) m.SetFloat("_MinBrightness", eye ? 1f : 0.55f);
            if (m.HasProperty("_OutlineWidth")) m.SetFloat("_OutlineWidth", eye ? 0f : 0.0025f);
            if (m.HasProperty("_RimStrength")) m.SetFloat("_RimStrength", eye ? 0f : 0.35f);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Re-makes the materials of characters already built (prefabs untouched): -executeMethod ...RefreshMaterials -characters A,B</summary>
        public static void RefreshMaterials()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-characters");
            foreach (var name in args[i + 1].Split(',').Select(n => n.Trim()))
            {
                string folder = $"{CharactersRoot}/{name}";
                var atlas = AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetFileNameWithoutExtension(p).EndsWith("_Atlas")).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).FirstOrDefault();
                foreach (var mat in AssetDatabase.FindAssets("t:Material", new[] { folder + "/Materials" }).Select(AssetDatabase.GUIDToAssetPath))
                    MakeMaterial(Path.GetFileNameWithoutExtension(mat), atlas, folder + "/Materials");
                Debug.Log("VR Character: materials refreshed for " + name);
            }
            AssetDatabase.SaveAssets();
            EditorApplication.Exit(0);
        }

        static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        static SpringBoneCollider AddCollider(Transform bone, SpringBoneCollider.Shape shape, float radius, Vector3 offset, float height = 0f)
        {
            if (bone == null) return null;
            var go = new GameObject("Collider_" + bone.name);
            go.transform.SetParent(bone, false);
            var c = go.AddComponent<SpringBoneCollider>();
            c.shape = shape; c.radius = radius;
            // a capsule runs along the bone's Y axis, centred on offset
            c.offset = shape == SpringBoneCollider.Shape.Capsule ? offset - Vector3.up * (height * 0.5f) : offset;
            c.endOffset = offset + Vector3.up * (height * 0.5f);
            return c;
        }

        public static GameObject BuildPrefab(string path)
        {
            string folder = Path.GetDirectoryName(path).Replace('\\', '/');
            string charName = Path.GetFileNameWithoutExtension(path);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var atlas = AssetDatabase.FindAssets("t:Texture2D", new[] { folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileNameWithoutExtension(p).EndsWith("_Atlas")).Select(AssetDatabase.LoadAssetAtPath<Texture2D>).FirstOrDefault();
            if (atlas == null) Debug.LogWarning("VR Character: no *_Atlas texture next to " + path);
            string matFolder = folder + "/Materials";
            if (!AssetDatabase.IsValidFolder(matFolder)) AssetDatabase.CreateFolder(folder, "Materials");

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            inst.name = charName;
            var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
            smr.sharedMaterials = smr.sharedMaterials
                .Select(m => MakeMaterial(m != null ? m.name.Replace(" (Instance)", "") : "M_Fur", atlas, matFolder)).ToArray();
            smr.updateWhenOffscreen = false;
            smr.quality = SkinQuality.Bone4;

            // spring bones: tail and ears follow their animation with follow-through, hair is fully simulated
            var root = inst.transform;
            var springs = inst.AddComponent<SpringBoneSystem>();
            void Chain(string first, float stiff, float drag, float grav, float weight, float radius)
            {
                var t = Find(root, first);
                if (t == null) return;
                springs.chains.Add(new SpringBoneSystem.Chain
                {
                    label = first, root = t, stiffness = stiff, drag = drag, gravity = new Vector3(0f, -grav, 0f),
                    physicsWeight = weight, radius = radius
                });
            }
            Chain("Tail_01", 0.30f, 0.25f, 0.0f, 0.65f, 0.045f);
            Chain("Tail_L_01", 0.30f, 0.25f, 0.0f, 0.65f, 0.035f);   // twin tails
            Chain("Tail_R_01", 0.30f, 0.25f, 0.0f, 0.65f, 0.035f);
            Chain("Ear_L_01", 0.55f, 0.35f, 0.0f, 0.35f, 0.01f);
            Chain("Ear_R_01", 0.55f, 0.35f, 0.0f, 0.35f, 0.01f);
            foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Hair_") && t.name.EndsWith("_01")))
                Chain(t.name, t.name.Contains("Ahoge") ? 0.5f : 0.22f, 0.3f, t.name.Contains("Ahoge") ? 0f : 0.4f, 1f, 0.03f);

            var hips = Find(root, "Hips"); var chest = Find(root, "UpperChest") ?? Find(root, "Chest"); var head = Find(root, "Head");
            var cols = new List<SpringBoneCollider>
            {
                AddCollider(hips, SpringBoneCollider.Shape.Sphere, 0.085f, new Vector3(0f, 0.02f, 0f)),
                AddCollider(chest, SpringBoneCollider.Shape.Capsule, 0.075f, new Vector3(0f, -0.03f, 0f), 0.08f),
                AddCollider(head, SpringBoneCollider.Shape.Sphere, 0.12f, new Vector3(0f, 0.09f, 0f)),
            };
            foreach (var side in new[] { "Left", "Right" })
            {
                var ul = Find(root, side + "UpperLeg"); var ll = Find(root, side + "LowerLeg");
                if (ul != null && ll != null)
                    cols.Add(AddCollider(ul, SpringBoneCollider.Shape.Capsule, 0.045f, new Vector3(0f, ll.localPosition.magnitude * 0.5f, 0f), ll.localPosition.magnitude));
            }
            springs.colliders = cols.Where(c => c != null).ToList();

            var blink = inst.AddComponent<BlinkController>();
            blink.target = smr;

            // Animator: idle base layer, additive tail and ear layers
            string ctrlPath = folder + "/" + charName + "_Animator.controller";
            AssetDatabase.DeleteAsset(ctrlPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToList();
            AnimationClip Clip(string n) => clips.FirstOrDefault(c => c.name == n || c.name.EndsWith("|" + n));
            var sm = ctrl.layers[0].stateMachine;
            var look = Clip("Idle_LookAround"); var breathe = Clip("Idle_Breathe");
            if (look != null) { var s = sm.AddState("Idle_LookAround"); s.motion = look; sm.defaultState = s; }
            if (breathe != null) { var s = sm.AddState("Idle_Breathe"); s.motion = breathe; if (look == null) sm.defaultState = s; }
            foreach (var (layerName, clipName) in new[] { ("Tail", "Tail_Sway_Additive"), ("Ears", "Ears_Twitch_Additive") })
            {
                var clip = Clip(clipName);
                if (clip == null) continue;
                ctrl.AddLayer(layerName);
                var layers = ctrl.layers;
                var l = layers[layers.Length - 1];
                l.blendingMode = AnimatorLayerBlendingMode.Additive;
                l.defaultWeight = 1f;
                var st = l.stateMachine.AddState(clipName); st.motion = clip; l.stateMachine.defaultState = st;
                ctrl.layers = layers;
            }
            var animator = inst.GetComponent<Animator>() ?? inst.AddComponent<Animator>();
            animator.runtimeAnimatorController = ctrl;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

            // cartoon eye expressions (mood tags in the story lines): finds the eyes from the mesh
            var face = inst.GetComponent<FaceExpressions>() ?? inst.AddComponent<FaceExpressions>();
            face.FindEyes();

            string prefabPath = folder + "/" + charName + ".prefab";
            int matCount = smr.sharedMaterials.Length, chainCount = springs.chains.Count;
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
            Object.DestroyImmediate(inst);
            AssetDatabase.SaveAssets();
            Debug.Log($"VR Character: built {prefabPath} ({matCount} materials, {chainCount} spring chains, {clips.Count} clips)");
            return prefab;
        }
    }
}
