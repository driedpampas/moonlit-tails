using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    public static class BarAudioSetup
    {
        const string ScenePath = "Assets/MoonlitTails/Scenes/MoonlitBar_VR.unity";
        const string SoundRoot = "Assets/MoonlitTails/Sound";

        [MenuItem("Tools/Moonlit Tails/Setup Bar Audio")]
        public static void Run() => Setup(false);

        public static void RunBatch() => Setup(true);

        static void Setup(bool batch)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var game = Object.FindFirstObjectByType<DrinkGame>();
            if (!game)
            {
                Debug.LogError("[Moonlit] BarAudioSetup: DrinkGame not found in scene");
                if (batch) EditorApplication.Exit(1);
                return;
            }

            var audio = game.GetComponent<BarAudio>();
            if (!audio) audio = Undo.AddComponent<BarAudio>(game.gameObject);

            var so = new SerializedObject(audio);
            bool ok = true;
            ok &= AssignClip(so, "musicClip", $"{SoundRoot}/Music/Gameplay by Chillpeach.mp3");
            so.FindProperty("musicVolume").floatValue = 0.2f;
            ok &= AssignClip(so, "clickClip", $"{SoundRoot}/SFX/click.wav");
            ok &= AssignClip(so, "errorClip", $"{SoundRoot}/SFX/error.wav");
            ok &= AssignClip(so, "pourClip", $"{SoundRoot}/SFX/pour.wav");
            ok &= AssignClip(so, "shakeClip", $"{SoundRoot}/SFX/shake.wav");
            ok &= AssignClip(so, "shakerCapOnClip", $"{SoundRoot}/SFX/shaker-cap-on.wav");
            ok &= AssignClip(so, "stirClip", $"{SoundRoot}/SFX/stir.wav");
            ok &= AssignClip(so, "bellClip", $"{SoundRoot}/SFX/bell.wav");
            ok &= AssignClip(so, "successClip", $"{SoundRoot}/SFX/success.wav");
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(audio);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log(ok ? "[Moonlit] BarAudioSetup: wired all audio clips and saved scene." : "[Moonlit] BarAudioSetup: completed with missing clips.");
            if (batch) EditorApplication.Exit(ok ? 0 : 1);
        }

        static bool AssignClip(SerializedObject so, string propName, string assetPath)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
            if (!clip)
            {
                Debug.LogError($"[Moonlit] BarAudioSetup: missing AudioClip at {assetPath}");
                return false;
            }
            so.FindProperty(propName).objectReferenceValue = clip;
            return true;
        }
    }
}
