using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    public static class HoverOutlineSetup
    {
        const string ScenePath = "Assets/MoonlitTails/Scenes/MoonlitBar_VR.unity";
        const string ResourcesDir = "Assets/MoonlitTails/Resources/Moonlit";
        const string MaskMatPath = ResourcesDir + "/HoverOutlineMask.mat";
        const string OutlineMatPath = ResourcesDir + "/HoverOutline.mat";

        [MenuItem("Tools/Moonlit Tails/Setup Hover Outline")]
        public static void Run() => Setup(false);

        public static void RunBatch() => Setup(true);

        static void Setup(bool batch)
        {
            var maskShader = Shader.Find("MoonlitBar/HoverOutlineMask");
            var outlineShader = Shader.Find("MoonlitBar/HoverOutline");
            if (!maskShader || !outlineShader)
            {
                Debug.LogError($"[Moonlit] HoverOutlineSetup: missing shaders (mask={maskShader != null}, outline={outlineShader != null})");
                if (batch) EditorApplication.Exit(1);
                return;
            }

            var maskMat = EnsureMaterial(MaskMatPath, maskShader);
            var outlineMat = EnsureMaterial(OutlineMatPath, outlineShader);
            outlineMat.SetColor("_OutlineColor", new Color(1f, 0.902f, 0.6f, 1f));
            outlineMat.SetFloat("_OutlineWidth", 0.003f);
            outlineMat.SetFloat("_MinWidth", 0.0018f);
            outlineMat.SetFloat("_MaxWidth", 0.006f);
            EditorUtility.SetDirty(outlineMat);
            AssetDatabase.SaveAssets();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<DrinkGame>();
            if (!game)
            {
                Debug.LogError("[Moonlit] HoverOutlineSetup: DrinkGame not found in scene");
                if (batch) EditorApplication.Exit(1);
                return;
            }

            var hover = game.GetComponent<HoverOutline>();
            if (!hover) hover = Undo.AddComponent<HoverOutline>(game.gameObject);

            var so = new SerializedObject(hover);
            so.FindProperty("maskMaterial").objectReferenceValue = maskMat;
            so.FindProperty("outlineMaterial").objectReferenceValue = outlineMat;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(hover);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[Moonlit] HoverOutlineSetup: created materials and wired HoverOutline on Drink Game.");
            if (batch) EditorApplication.Exit(0);
        }

        static Material EnsureMaterial(string path, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
