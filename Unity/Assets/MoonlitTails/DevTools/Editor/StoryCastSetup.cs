using System.Linq;
using System.Reflection;
using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Puts the whole story cast in the bar scene: a customer profile for each story character (Data/Customers), their
    /// character model in the scene, an entry in the Drink Game's Customers list, and the middle spot and ticket used when
    /// three come in together. Safe to run again: whatever is already there is kept and only filled in.
    /// Tools > Moonlit Tails > Set Up Story Cast, or -executeMethod MoonlitTails.EditorTools.StoryCastSetup.RunBatch.
    /// </summary>
    public static class StoryCastSetup
    {
        const string ScenePath = "Assets/MoonlitTails/Scenes/MoonlitBar_VR.unity";
        const string ProfileDir = "Assets/MoonlitTails/Data/Customers";
        const string CharacterDir = "Assets/MoonlitTails/Characters";

        sealed class Cast
        {
            public string name, model, greeting, thanks, wrong;
            public VoiceSettings voice;
        }

        static VoiceSettings Voice(float pitch, float formant, float syllable, float range, float jitter, float bounce, float vibrato,
                                   float breath, float bright, float pause, float fall, float volume)
            => new VoiceSettings
            {
                pitch = pitch, formantShift = formant, syllableSeconds = syllable, pitchRange = range, jitter = jitter, bounce = bounce,
                vibrato = vibrato, breathiness = breath, brightness = bright, pauseScale = pause, endFall = fall, volume = volume,
            };

        /// <summary>The characters added for the full story, with the model each one uses.</summary>
        static readonly Cast[] NewCast =
        {
            new Cast { name = "Razor", model = "Character05", greeting = "Yo! Give me something with a real kick to it!",
                       thanks = "Now that's what I'm talking about! Later!", wrong = "Nah, you have to fix this. It tastes totally off!",
                       voice = Voice(150f, 0.92f, 0.066f, 2.6f, 0.9f, 0.6f, 0.1f, 0.25f, 0.75f, 0.8f, 1.2f, 0.52f) },
            new Cast { name = "Sniper", model = "Character04", greeting = "Evening. Something cold, not overly sweet.",
                       thanks = "Quiet, crisp, no nonsense. Thanks.", wrong = "Yeah, no. I'm not drinking this. Try again.",
                       voice = Voice(128f, 0.88f, 0.1f, 1.0f, 0.25f, 0f, 0f, 0.18f, 0.4f, 1.6f, 1.6f, 0.46f) },
            new Cast { name = "Haon", model = "Character08", greeting = "Well, look at this cozy little hideout, darling.",
                       thanks = "Mmm, smooth and unforgettable. Thank you, darling.", wrong = "I'm afraid this isn't ready at all. Be kind and remake it, dear.",
                       voice = Voice(185f, 0.98f, 0.088f, 2.0f, 0.35f, 0.3f, 0.35f, 0.12f, 0.45f, 1.4f, 1.0f, 0.46f) },
            new Cast { name = "Hajun", model = "Character09", greeting = "Hiii there! Something super refreshing, please!",
                       thanks = "Omg, ten out of ten! You're a lifesaver!", wrong = "Sorry, sweetie, I can't drink this before vocal practice! Could we perhaps redo it?",
                       voice = Voice(270f, 1.08f, 0.07f, 4.0f, 0.9f, 1.6f, 0.3f, 0.06f, 0.68f, 0.9f, 0.7f, 0.5f) },
            new Cast { name = "Apollo", model = "Character07", greeting = "Good day. Something chilled and subtly sweet, please. Precision is appreciated.",
                       thanks = "Balanced and accurate. I will likely return.", wrong = "I believe there has been a fundamental miscalculation here. Please remake it.",
                       voice = Voice(160f, 0.95f, 0.082f, 1.2f, 0.15f, 0.1f, 0f, 0.05f, 0.55f, 1.5f, 1.3f, 0.46f) },
            new Cast { name = "Valor", model = "Character06", greeting = "Hello! Wait, is this the library?",
                       thanks = "Hehe, it tingles my nose! Bye!", wrong = "Uh oh, my tongue feels confused! Can we try that one again?",
                       voice = Voice(310f, 1.14f, 0.072f, 4.2f, 1.1f, 1.8f, 0.25f, 0.1f, 0.6f, 0.8f, 0.6f, 0.5f) },
        };

        static FieldInfo F(object o, string name) => o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
        static T Field<T>(object o, string name) => (T)F(o, name).GetValue(o);

        [MenuItem("Tools/Moonlit Tails/Set Up Story Cast")]
        public static void Apply()
        {
            if (!EditorSceneManager.GetActiveScene().path.Equals(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            var game = Object.FindFirstObjectByType<DrinkGame>(FindObjectsInactive.Include);
            if (!game) { Debug.LogError("[Moonlit] Story cast: no Drink Game in " + ScenePath); return; }

            var so = new SerializedObject(game);
            var seats = so.FindProperty("seats");
            var walkPath = so.FindProperty("walkPath");
            Transform sharedTicket = seats.arraySize > 0 ? seats.GetArrayElementAtIndex(0).FindPropertyRelative("ticketSpot").objectReferenceValue as Transform : null;
            Transform door = walkPath.arraySize > 0 ? walkPath.GetArrayElementAtIndex(0).objectReferenceValue as Transform : null;

            // the middle spot and ticket for three at once: the walk path's end and the shared middle ticket
            var middle = so.FindProperty("middleSpot");
            if (!middle.objectReferenceValue && walkPath.arraySize > 0) middle.objectReferenceValue = walkPath.GetArrayElementAtIndex(walkPath.arraySize - 1).objectReferenceValue;
            var middleTicket = so.FindProperty("middleTicket");
            if (!middleTicket.objectReferenceValue) middleTicket.objectReferenceValue = sharedTicket;

            int added = 0;
            for (int n = 0; n < NewCast.Length; n++)
            {
                var cast = NewCast[n];
                var profile = Profile(cast);

                bool listed = false;
                for (int i = 0; i < seats.arraySize; i++)
                    if (seats.GetArrayElementAtIndex(i).FindPropertyRelative("profile").objectReferenceValue == profile) listed = true;
                if (listed) continue;

                var body = Body(cast, door, n);
                if (!body) continue;
                seats.arraySize++;
                var seat = seats.GetArrayElementAtIndex(seats.arraySize - 1);
                seat.FindPropertyRelative("profile").objectReferenceValue = profile;
                seat.FindPropertyRelative("body").objectReferenceValue = body;
                seat.FindPropertyRelative("ticketSpot").objectReferenceValue = sharedTicket;
                added++;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
            EditorSceneManager.SaveScene(game.gameObject.scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Moonlit] Story cast: {added} customers added, {seats.arraySize} in the Customers list; middle spot {(middle.objectReferenceValue ? middle.objectReferenceValue.name : "none")}, middle ticket {(middleTicket.objectReferenceValue ? middleTicket.objectReferenceValue.name : "none")}");
        }

        public static void RunBatch()
        {
            Apply();
            EditorApplication.Exit(0);
        }

        static CustomerProfile Profile(Cast cast)
        {
            string path = $"{ProfileDir}/{cast.name}.asset";
            var p = AssetDatabase.LoadAssetAtPath<CustomerProfile>(path);
            if (p) return p;
            p = ScriptableObject.CreateInstance<CustomerProfile>();
            p.displayName = cast.name;
            p.greetings = new[] { cast.greeting };
            p.thanks = new[] { cast.thanks };
            p.wrong = new[] { cast.wrong };
            p.storyDone = cast.thanks;
            p.voice = cast.voice;
            AssetDatabase.CreateAsset(p, path);
            return p;
        }

        /// <summary>The character's model in the scene: the one already there, or a new one by the door (they stay hidden until they come in).</summary>
        static Transform Body(Cast cast, Transform door, int index)
        {
            string prefabPath = $"{CharacterDir}/{cast.model}/{cast.model}.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!prefab) { Debug.LogError($"[Moonlit] Story cast: no model at {prefabPath} for {cast.name}"); return null; }
            var existing = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(t => PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject)
                                     && AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject)) == prefabPath);
            if (existing) return existing;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, door ? door.gameObject.scene : EditorSceneManager.GetActiveScene());
            Vector3 at = door ? door.position : Vector3.zero;
            go.transform.SetPositionAndRotation(at + new Vector3(0.7f * (index + 1), 0f, -0.6f), Quaternion.identity);
            return go.transform;
        }

        // ------------------------------------------------------------------ a look at what's there (for tools and debugging)
        static string P(Transform t) => t ? $"{t.name} @ {t.position.x:F2},{t.position.y:F2},{t.position.z:F2}" : "null";

        public static void Inspect()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var game = Object.FindFirstObjectByType<DrinkGame>();
            foreach (var s in Field<System.Collections.IList>(game, "seats"))
            {
                var prof = Field<CustomerProfile>(s, "profile");
                Debug.Log($"[Cast] seat {(prof ? prof.displayName : "-")} body {P(Field<Transform>(s, "body"))} ticket {P(Field<Transform>(s, "ticketSpot"))}");
            }
            foreach (var t in Field<Transform[]>(game, "sideBySideSpots")) Debug.Log("[Cast] spot " + P(t));
            Debug.Log("[Cast] middle " + P(Field<Transform>(game, "middleSpot")) + " ticket " + P(Field<Transform>(game, "middleTicket")));
            EditorApplication.Exit(0);
        }
    }
}
