using System;
using System.Collections.Generic;
using System.Linq;
using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Plays the bar scene and checks its sounds (no headset needed): every clip is set and comes from the Sound folder,
    /// the two bar songs take turns, customers come in with the door sound and footsteps (each step a little different,
    /// none while they stand), ice, garnish, coaster and floor sounds, a distance grab (and none for a grab in the hand),
    /// a bottle clinking back into its place, and the music swapping to the shop's at the end of the day and back.
    /// Tools > Moonlit Tails > Automation > Audio Play Test, or from the command line:
    /// Unity -batchmode -projectPath Unity -executeMethod MoonlitTails.EditorTools.BarAudioPlayTest.RunBatch
    /// (exit code 0 = everything passed). It never saves the scene: the props it moves go back when Play stops.
    /// </summary>
    [InitializeOnLoad]
    public static class BarAudioPlayTest
    {
        const string Key = "MoonlitAudioTest";
        const string BatchKey = "MoonlitAudioTestBatch";
        const string SoundFolder = HeadlessRun.Root + "/Sound/";

        static BarAudioPlayTest()
        {
            if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick;
        }

        [MenuItem("Tools/Moonlit Tails/Automation/Audio Play Test")]
        public static void Run() => Start(false);

        public static void RunBatch() => Start(true);

        static void Start(bool batch)
        {
            if (!HeadlessRun.OpenBarScene(batch)) return;
            if (batch) HeadlessRun.SwitchOffSimulator("Audio test");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------ steps: wait, or wait until something is true
        sealed class Step
        {
            public string name;
            public float wait;              // seconds after the step before
            public Func<bool> until;        // or: as soon as this is true (null = just the wait)
            public float timeout = 30f;     // giving up on until
            public Action act;
        }

        static List<Step> steps;
        static int index;
        static float stepStart;
        static readonly List<string> failures = new List<string>();
        static int passes;
        static readonly List<(float time, BarAudio.Sound sound)> heard = new List<(float, BarAudio.Sound)>();

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (steps == null)
            {
                // listen from the first frame: the first customer may come in before the steps start
                BarAudio.Played -= Heard;
                BarAudio.Played += Heard;
                if (Time.time < 2f) return;
                if (!UnityEngine.Object.FindFirstObjectByType<DrinkGame>() || !BarAudio.Instance)
                {
                    if (Time.time < HeadlessRun.DrinkGameWaitSeconds) return;
                    Debug.LogError("[Moonlit] Audio test: there's no Drink Game with a Bar Audio in the scene");
                    Stop(HeadlessRun.NotSetUp);
                    return;
                }
                steps = BuildSteps();
                index = 0;
                stepStart = Time.time;
            }
            if (index >= steps.Count) { Finish(); return; }
            var s = steps[index];
            float waited = Time.time - stepStart;
            if (s.until != null)
            {
                bool ready;
                try { ready = s.until(); }
                catch (Exception e) { ready = true; failures.Add($"{s.name}: waiting threw {e.GetType().Name}: {e.Message}"); }
                if (!ready && waited < s.timeout) return;
                if (!ready) { failures.Add($"{s.name}: gave up waiting after {s.timeout:F0} s"); Debug.LogError($"[Moonlit] FAIL {s.name}: gave up waiting"); }
            }
            else if (waited < s.wait) return;
            index++;
            stepStart = Time.time;
            try { s.act?.Invoke(); }
            catch (Exception e) { failures.Add($"{s.name}: threw {e.GetType().Name}: {e.Message}"); Debug.LogException(e); }
        }

        static void Heard(BarAudio.Sound s) => heard.Add((Time.time, s));

        static void Finish()
        {
            string result = $"[Moonlit] Audio test: {passes} passed, {failures.Count} failed" +
                            (failures.Count > 0 ? "\n  " + string.Join("\n  ", failures) : "");
            if (failures.Count > 0) Debug.LogError(result); else Debug.Log(result);
            Stop(failures.Count == 0 ? 0 : 1);
        }

        static void Stop(int exitCode)
        {
            EditorApplication.update -= Tick;
            BarAudio.Played -= Heard;
            SessionState.SetBool(Key, false);
            steps = null;
            heard.Clear();
            HeadlessRun.End(SessionState.GetBool(BatchKey, false), exitCode);
        }

        static void Expect(bool ok, string what)
        {
            if (ok) { passes++; Debug.Log("[Moonlit] PASS " + what); }
            else { failures.Add(what); Debug.LogError("[Moonlit] FAIL " + what); }
        }

        // ------------------------------------------------------------------ helpers
        /// <summary>The sounds of this clip (by file name) heard since <paramref name="since"/>.</summary>
        static List<BarAudio.Sound> Heard(string clip, float since) =>
            heard.Where(h => h.time >= since && h.sound.Clip && h.sound.Clip.name == clip).Select(h => h.sound).ToList();

        static void Hold(Component c)
        {
            var rb = c.GetComponent<Rigidbody>();
            if (rb) { if (!rb.isKinematic) rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
        }

        static void Drop(Component c, Vector3 at)
        {
            var rb = c.GetComponent<Rigidbody>();
            rb.isKinematic = false;
            c.transform.position = at;
            rb.position = at;
            Physics.SyncTransforms();
        }

        static Step Do(float wait, string name, Action act) => new Step { name = name, wait = wait, act = act };
        static Step When(string name, Func<bool> until, Action act, float timeout = 30f) => new Step { name = name, until = until, act = act, timeout = timeout };

        static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.02f;

        // ------------------------------------------------------------------ the script
        static List<Step> BuildSteps()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<DrinkGame>();
            var audio = BarAudio.Instance;
            var list = new List<Step>();
            float mark = 0f;

            // ---- the clips and the music at the start
            list.Add(Do(0f, "clips", () =>
            {
                var so = new SerializedObject(audio);
                var clips = new List<(string field, AudioClip clip)>();
                for (var p = so.GetIterator(); p.NextVisible(true);)
                    if (p.propertyType == SerializedPropertyType.ObjectReference && p.name.EndsWith("Clip"))
                        clips.Add((p.name, p.objectReferenceValue as AudioClip));
                Expect(clips.Count == 22, $"Bar Audio has 22 clip fields ({clips.Count})");
                var unset = clips.Where(c => !c.clip).Select(c => c.field).ToList();
                Expect(unset.Count == 0, "every clip is set" + (unset.Count > 0 ? ": missing " + string.Join(", ", unset) : ""));
                var elsewhere = clips.Where(c => c.clip && !AssetDatabase.GetAssetPath(c.clip).StartsWith(SoundFolder)).Select(c => c.field).ToList();
                Expect(elsewhere.Count == 0, "every clip comes from the Sound folder" + (elsewhere.Count > 0 ? ": not " + string.Join(", ", elsewhere) : ""));

                Expect(audio.BarOpen && audio.Song && audio.Song.name == "Gameplay by Chillpeach", $"the bar opens with Gameplay by Chillpeach ({(audio.Song ? audio.Song.name : "nothing")})");
                Expect(audio.SongPlaying && Near(audio.MusicLevel, 1f), $"the bar song is playing at full volume ({audio.MusicLevel:F2})");
                Expect(!audio.ShopMusicPlaying, "the shop music is quiet during bar hours");
                Expect(audio.AmbiencePlaying, "the night ambience is playing");
            }));
            list.Add(Do(0f, "song order", () =>
            {
                var order = new List<string>();
                for (int i = 0; i < 4; i++)
                {
                    audio.EndSongNow();
                    order.Add($"{audio.Song.name} ({audio.SongPlaysLeft} left)");
                }
                string got = string.Join(", ", order);
                Expect(got == "Gameplay by Chillpeach (1 left), second_song (2 left), second_song (1 left), Gameplay by Chillpeach (2 left)",
                    $"each bar song plays twice, then the other: {got}");
            }));

            // ---- customers walking in
            float arrivedAt = 0f;
            bool AllIn() => game.Seats.Any(s => s.Arrived) && game.Seats.All(s => s.Arrived || !s.Body.gameObject.activeSelf);
            list.Add(When("customers come in", AllIn, () =>
            {
                arrivedAt = Time.time;
                var door = Heard("customer_enter", 0f);
                Expect(door.Count == 1 && door[0].Spatial, $"the door sound plays once, in 3D, as they come in ({door.Count})");
                var walk = Heard("footstep", 0f);
                float v = audio.FootstepPitchVariation;
                Expect(walk.Count >= 3, $"footsteps while they walk in ({walk.Count})");
                Expect(walk.All(s => s.Spatial && s.Pitch >= 1f - v - 1e-4f && s.Pitch <= 1f + v + 1e-4f), $"every step is 3D with its pitch within 1 ± {v}");
                Expect(walk.Select(s => s.Pitch).Distinct().Count() > 1, "the steps' pitches differ");
                float floor = game.Seats.First(s => s.Arrived).Body.position.y;
                Expect(walk.Count > 0 && walk.All(s => Mathf.Abs(s.At.y - floor) < 0.1f), "the steps are at the customers' feet");
            }));
            list.Add(Do(1.5f, "standing still", () =>
            {
                if (game.Phase == DrinkGame.Visit.AtBar)
                    Expect(Heard("footstep", arrivedAt + 0.05f).Count == 0, "no footsteps while they stand at the bar");
            }));

            // ---- ice and garnish
            IceScoop scoop = null;
            DrinkContainer iced = null;
            list.Add(Do(0f, "scoop in the ice well", () =>
            {
                mark = Time.time;
                scoop = UnityEngine.Object.FindFirstObjectByType<IceScoop>();
                iced = DrinkContainer.All.First(c => c.IsGlass && !c.Cold);
                Hold(scoop);
                scoop.transform.position += GameVisuals.WorldBounds(scoop.IceWell).center - scoop.GetComponent<Renderer>().bounds.center;
            }));
            list.Add(Do(0.3f, "scoop to a glass", () =>
            {
                Expect(Heard("ice_tray", mark).Count == 1, "taking ice from the well plays the ice tray sound");
                mark = Time.time;
                scoop.transform.position += iced.OpeningWorld + Vector3.up * 0.02f - scoop.GetComponent<Renderer>().bounds.center;
            }));
            list.Add(Do(0.3f, "garnish", () =>
            {
                var pour = Heard("ice_pour", mark);
                Expect(iced.Cold && pour.Count == 1 && pour[0].Spatial && Vector3.Distance(pour[0].At, iced.OpeningWorld) < 0.1f,
                    "ice going into the glass plays the ice pour sound there");
                scoop.GetComponent<PropRespawn>().SendHome();
                mark = Time.time;
                var garnish = UnityEngine.Object.FindObjectsByType<Garnish>(FindObjectsSortMode.None).First();
                iced.AttachGarnish(garnish);
                Expect(Heard("pop", mark).Count == 1, "a garnish sticking to the glass pops");
            }));

            // ---- the shaker cap: on, then off at a lower pitch
            list.Add(Do(0.1f, "shaker cap", () =>
            {
                var cap = UnityEngine.Object.FindFirstObjectByType<ContainerCap>();
                var shaker = DrinkContainer.All.FirstOrDefault(c => c.NeedsCap);
                if (!cap || !shaker) { Expect(false, "found the shaker and its cap"); return; }
                float t0 = Time.time;
                cap.PutOn(shaker);
                var on = Heard("shaker-cap-on", t0);
                cap.TakeOff();
                var all = Heard("shaker-cap-on", t0);
                Expect(on.Count == 1 && Mathf.Approximately(on[0].Pitch, 1f), "putting the cap on plays the cap sound");
                Expect(all.Count == 2 && all[1].Pitch < 0.95f && all[1].Pitch > 0.6f, $"taking the cap off plays it a little lower ({(all.Count == 2 ? all[1].Pitch : 0f):F2})");
                cap.GetComponent<PropRespawn>()?.SendHome();
            }));

            // ---- the coaster
            list.Add(Do(0.1f, "coaster", () =>
            {
                mark = Time.time;
                var glass = DrinkContainer.All.First(c => c.IsGlass && c != iced);
                Expect(game.Station.TrySnap(glass, 0), "a glass snaps onto the coaster");
                var snap = Heard("glass_snap", mark);
                Expect(snap.Count == 1 && snap[0].Spatial && Vector3.Distance(snap[0].At, glass.transform.position) < 0.3f, "it clinks onto the coaster");
                glass.GetComponent<PropRespawn>().SendHome();
            }));

            // ---- the floor
            IngredientSource bottle = null;
            list.Add(Do(0.2f, "drop a bottle and the scoop", () =>
            {
                mark = Time.time;
                bottle = UnityEngine.Object.FindObjectsByType<IngredientSource>(FindObjectsSortMode.None).First(b => b.GetComponent<PropRespawn>());
                Drop(bottle, new Vector3(0f, 0.01f, 0.1f));
                Drop(scoop, new Vector3(0.3f, 0.01f, 0.1f));
            }));
            list.Add(Do(0.3f, "on the floor", () =>
            {
                var home = bottle.GetComponent<PropRespawn>().HomePosition;
                var shatter = Heard("glass_shatter", mark);
                Expect(Vector3.Distance(bottle.transform.position, home) < 0.02f, "the dropped bottle went back to its place");
                Expect(shatter.Count == 1 && Vector3.Distance(shatter[0].At, new Vector3(0f, 0.01f, 0.1f)) < 0.6f,
                    $"the bottle shatters once, where it fell, and the scoop doesn't ({shatter.Count})");
            }));

            // ---- grabbing: from a distance, and in the hand; a bottle let go near its place snaps back
            XRInteractionManager mgr = null;
            NearFarInteractor hand = null;
            XRGrabInteractable grab = null;
            GameObject turnedOn = null;
            bool trackBefore = true;
            list.Add(Do(0.1f, "grab the bottle from afar", () =>
            {
                mgr = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
                hand = UnityEngine.Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(i => i.transform.parent && i.transform.parent.name == "Right Controller");
                grab = bottle.GetComponent<XRGrabInteractable>();
                if (!mgr || !hand || !grab) { Expect(false, "found the interaction manager, the right controller and the bottle's grab"); return; }
                if (!hand.transform.parent.gameObject.activeInHierarchy) { turnedOn = hand.transform.parent.gameObject; turnedOn.SetActive(true); }
                Vector3 h = hand.transform.position;
                float away = grab.colliders.Where(c => c && c.enabled).Select(c => Vector3.Distance(c.bounds.ClosestPoint(h), h)).DefaultIfEmpty(0f).Min();
                Expect(away > audio.DistanceGrabMinimum, $"the bottle is out of the hand's reach ({away:F2} m)");
                trackBefore = grab.trackPosition;
                grab.trackPosition = false;   // it stays where it is instead of flying to the hand
                hand.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                hand.selectInput.QueueManualState(true, 1f);
                mark = Time.time;
                mgr.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
            }));
            list.Add(Do(0.1f, "let go near its place", () =>
            {
                if (!grab) return;
                var far = Heard("distance_grab", mark);
                Expect(grab.isSelected && far.Count == 1 && Vector3.Distance(far[0].At, hand.transform.position) < 0.05f, "a distance grab plays its sound at the hand");
                var home = bottle.GetComponent<PropRespawn>().HomePosition;
                bottle.transform.position = home + new Vector3(0.04f, 0.02f, 0f);
                Physics.SyncTransforms();
                mark = Time.time;
                hand.selectInput.QueueManualState(false, 0f);
                mgr.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
            }));
            DrinkContainer inHand = null;
            list.Add(Do(0.3f, "grab a glass in the hand", () =>
            {
                if (!grab) return;
                var home = bottle.GetComponent<PropRespawn>().HomePosition;
                var snap = Heard("glass_snap", mark);
                Expect(Vector3.Distance(bottle.transform.position, home) < 0.02f && snap.Count == 1, "a bottle let go near its place snaps back with a clink");
                grab.trackPosition = trackBefore;

                inHand = DrinkContainer.All.First(c => c.IsGlass && c != iced);
                Hold(inHand);
                inHand.transform.position = hand.transform.position;
                Physics.SyncTransforms();
                grab = inHand.GetComponent<XRGrabInteractable>();
                trackBefore = grab.trackPosition;
                grab.trackPosition = false;
                hand.selectInput.QueueManualState(true, 1f);
                mark = Time.time;
                mgr.SelectEnter((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
            }));
            list.Add(Do(0.1f, "let go of the glass", () =>
            {
                if (!grab) return;
                Expect(grab.isSelected && Heard("distance_grab", mark).Count == 0, "grabbing something in the hand makes no distance-grab sound");
                hand.selectInput.QueueManualState(false, 0f);
                mgr.SelectExit((IXRSelectInteractor)hand, (IXRSelectInteractable)grab);
                hand.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.InputActionReference;
                grab.trackPosition = trackBefore;
                if (turnedOn) turnedOn.SetActive(false);
                inHand.GetComponent<PropRespawn>().SendHome();
            }));

            // ---- the end of the day, the shop, the next day
            var db = game.DayBreakScreen;
            float fade = (db ? db.fadeSeconds : 0f) * 2f + audio.FadeSeconds + 0.6f;
            list.Add(Do(0.2f, "end the day", () =>
            {
                mark = Time.time;
                game.EndDayNow();
                var end = Heard("end_of_day", mark);
                Expect(end.Count == 1 && !end[0].Spatial, "the end-of-day sound plays as the day ends");
            }));
            list.Add(Do(fade, "the shop", () =>
            {
                Expect(!audio.BarOpen && audio.MusicPaused && audio.MusicLevel < 0.01f, $"the bar song has faded out and paused ({audio.MusicLevel:F2})");
                Expect(audio.ShopMusicPlaying && Near(audio.ShopLevel, 1f), $"the shop music has faded in ({audio.ShopLevel:F2})");
                Expect(audio.AmbiencePlaying, "the night ambience carries on");
            }));
            if (db)
            {
                list.Add(When("buy something", () => db.Current == DayBreak.Page.Summary && !db.Busy, () =>
                {
                    db.OpenStore();
                    // the purse: its setter is private, and the store needs coins
                    typeof(DrinkGame).GetProperty(nameof(DrinkGame.Money)).GetSetMethod(true).Invoke(game, new object[] { 500 });
                    mark = Time.time;
                    Expect(db.Shown.Count > 0 && db.Buy(db.Shown[0]), "something in the store can be bought");
                    Expect(Heard("shop_purchase", mark).Count == 1, "buying plays the purchase sound");
                    db.NextDay();
                }, 10f));
            }
            else list.Add(Do(0f, "next day", () => game.BeginNextDay()));
            list.Add(Do(fade, "the next day", () =>
            {
                Expect(audio.BarOpen && !audio.MusicPaused && audio.SongPlaying && Near(audio.MusicLevel, 1f), $"the bar song has faded back in ({audio.MusicLevel:F2})");
                Expect(!audio.ShopMusicPlaying, "the shop music has faded out and stopped");
            }));
            return list;
        }
    }
}
