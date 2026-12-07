using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Makes the customers' walk cycle, <c>Animations/Customer_Walk.anim</c>, from nothing: a humanoid clip of muscle
    /// curves, so it fits every character's own proportions through their avatar. It starts from the first frame of
    /// Kintsu's idle (so arms, spine and head rest the way the characters were made) and adds the walk: legs swinging
    /// front and back, the swinging knee bending, feet rolling, arms swinging against the legs, a little twist and lean.
    /// Tools > Moonlit Tails > Make Walk Cycle. Change the numbers below and run it again.
    /// </summary>
    public static class WalkCycleMaker
    {
        public const string ClipPath = "Assets/MoonlitTails/Animations/Customer_Walk.anim";
        const string IdleSource = "Assets/MoonlitTails/Characters/Kintsu/Kintsu.fbx";

        // one cycle = two steps
        const float Seconds = 0.8f;
        const int Keys = 16;
        const float LegSwing = 0.5f, KneeBend = 0.75f, FootRoll = 0.25f, ArmSwing = 0.4f, ElbowBend = 0.15f, Lean = 0.06f, Twist = 0.06f;

        [MenuItem("Tools/Moonlit Tails/Make Walk Cycle")]
        public static void Make()
        {
            var idle = AssetDatabase.LoadAllAssetsAtPath(IdleSource).OfType<AnimationClip>().FirstOrDefault(c => c.name.Contains("Idle_Breathe"))
                       ?? AssetDatabase.LoadAllAssetsAtPath(IdleSource).OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
            var muscles = new HashSet<string>(HumanTrait.MuscleName);
            var baseValue = new Dictionary<string, float>();
            var clip = new AnimationClip { name = "Customer_Walk", frameRate = 30 };
            foreach (var b in AnimationUtility.GetCurveBindings(idle))
            {
                if (b.type != typeof(Animator)) continue;
                var curve = AnimationUtility.GetEditorCurve(idle, b);
                float v = curve.Evaluate(0f);
                baseValue[b.propertyName] = v;
                if (!Walked(b.propertyName))   // everything the walk doesn't move stays as in the idle's first frame
                    clip.SetCurve("", typeof(Animator), b.propertyName, AnimationCurve.Constant(0f, Seconds, v));
            }
            float Base(string m) => baseValue.TryGetValue(m, out var v) ? v : 0f;

            void Curve(string muscle, System.Func<float, float> delta)
            {
                if (!muscles.Contains(muscle)) { Debug.LogError("[Moonlit] Walk cycle: no muscle called " + muscle); return; }
                var keys = new Keyframe[Keys + 1];
                for (int i = 0; i <= Keys; i++)
                {
                    float t = i / (float)Keys;
                    keys[i] = new Keyframe(t * Seconds, Base(muscle) + delta(t * 2f * Mathf.PI));
                }
                var c = new AnimationCurve(keys);
                for (int i = 0; i < keys.Length; i++) c.SmoothTangents(i, 0f);
                clip.SetCurve("", typeof(Animator), muscle, c);
            }

            foreach (var side in new[] { "Left", "Right" })
            {
                float s = side == "Left" ? 1f : -1f;
                Curve($"{side} Upper Leg Front-Back", p => s * LegSwing * Mathf.Sin(p));
                // the leg swinging forward bends its knee; the one on the ground stays nearly straight
                Curve($"{side} Lower Leg Stretch", p => -KneeBend * Mathf.Max(0f, s * Mathf.Cos(p)) - 0.08f);
                Curve($"{side} Foot Up-Down", p => FootRoll * s * Mathf.Sin(p + 0.6f));
                Curve($"{side} Arm Front-Back", p => -s * ArmSwing * Mathf.Sin(p));
                Curve($"{side} Forearm Stretch", p => -ElbowBend - 0.08f * (1f + s * Mathf.Sin(p)));
            }
            Curve("Spine Front-Back", p => Lean);
            Curve("Spine Twist Left-Right", p => Twist * Mathf.Sin(p));
            Curve("Chest Twist Left-Right", p => -Twist * Mathf.Sin(p));
            Curve("Head Nod Down-Up", p => 0.03f * Mathf.Cos(2f * p));

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AssetDatabase.DeleteAsset(ClipPath);
            AssetDatabase.CreateAsset(clip, ClipPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Moonlit] Walk cycle made: {ClipPath} (humanoid {clip.humanMotion}, {AnimationUtility.GetCurveBindings(clip).Length} curves)");
        }

        static bool Walked(string p) =>
            p.Contains("Upper Leg Front-Back") || p.Contains("Lower Leg Stretch") || p.Contains("Foot Up-Down") || p.Contains("Arm Front-Back")
            || p.Contains("Forearm Stretch") || p == "Spine Front-Back" || p == "Spine Twist Left-Right" || p == "Chest Twist Left-Right" || p == "Head Nod Down-Up";
    }
}
