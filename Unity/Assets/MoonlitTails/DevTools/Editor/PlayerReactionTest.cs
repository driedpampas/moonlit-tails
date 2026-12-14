using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MoonlitTails.Gameplay;
using MoonlitTails.Gameplay.Reactions;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRCharacters;
using Debug = UnityEngine.Debug;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Tests what customers react to that the player does with their hands and the bar: waving (also after the hands
    /// switch between controllers and tracked hands, and waving again), head pats, boops, the bell (interrupting, too
    /// many rings, welcoming), spills and drops every time, the tip jar (bought, grabbed, shaken), and the subtitles
    /// (shown when the speech bubble is out of sight). Lines come from the shipped bank (the server is switched off for
    /// the test), so each remark is checked against the lines for the event it should be.
    /// Tools > Moonlit Tails > Automation > Player Reaction Test, or from the command line:
    /// Unity -batchmode -nographics -projectPath Unity -executeMethod MoonlitTails.EditorTools.PlayerReactionTest.RunBatch
    /// Exit code 0 = passed. Never saves anything.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayerReactionTest
    {
        const string Key = "MoonlitPlayerReactionTest", BatchKey = "MoonlitPlayerReactionTestBatch";

        static PlayerReactionTest() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        [MenuItem("Tools/Moonlit Tails/Automation/Player Reaction Test")]
        public static void Run() => Start(false);
        public static void RunBatch() => Start(true);

        static void Start(bool batch)
        {
            if (!HeadlessRun.OpenBarScene(batch)) return;
            if (batch) HeadlessRun.SwitchOffSimulator("Player reaction test");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        // a step: each frame `during` runs, until `until` is true (or it times out); then `act` runs once
        sealed class Step { public string name; public float timeout; public Func<bool> until; public Action during, act; }
        static List<Step> steps;
        static int index;
        static float stepStarted;
        static readonly List<string> failures = new List<string>();
        static int passes;

        static DrinkGame game;
        static ReactionService svc;
        static int seat;
        static DrinkGame.SeatState c;
        static Dictionary<(string, string), HashSet<string>> bank;
        static readonly List<(Behaviour b, bool was)> switchedOff = new List<(Behaviour, bool)>();
        static GameObject handA, handB;
        static float t0, remarkBefore;
        static Vector3 centre, right;

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (steps == null)
            {
                if (Time.time < 2f) return;
                game = UnityEngine.Object.FindFirstObjectByType<DrinkGame>();
                if (!game)
                {
                    if (Time.time < HeadlessRun.DrinkGameWaitSeconds) return;
                    Debug.LogError("[Moonlit] Player reaction test: no Drink Game in the scene");
                    End(HeadlessRun.NotSetUp);
                    return;
                }
                steps = Build();
                index = 0;
                stepStarted = Time.realtimeSinceStartup;
            }
            if (index >= steps.Count) { Finish(); return; }
            var s = steps[index];
            try { s.during?.Invoke(); } catch (Exception e) { Debug.LogException(e); }
            bool ready;
            try { ready = s.until == null || s.until(); } catch (Exception e) { ready = true; Debug.LogException(e); }
            bool late = Time.realtimeSinceStartup - stepStarted > s.timeout;
            if (!ready && !late) return;
            if (!ready) Expect(false, $"{s.name} (timed out after {s.timeout:0}s)");
            else
            {
                try { s.act?.Invoke(); }
                catch (Exception e) { Expect(false, $"{s.name}: {e.GetType().Name} {e.Message}"); }
            }
            index++;
            stepStarted = Time.realtimeSinceStartup;
        }

        static void Add(string name, float timeout, Func<bool> until, Action act, Action during = null)
            => steps.Add(new Step { name = name, timeout = timeout, until = until, act = act, during = during });
        static void Wait(string name, float seconds, Action act = null, Action during = null)
        {
            float? started = null;
            Add(name, seconds + 5f, () => { started ??= Time.time; return Time.time - started.Value >= seconds; }, act, during);
        }

        /// <summary>The customer who reacted last (a remark may go to whoever is nearest or spoke up least recently).</summary>
        static DrinkGame.SeatState Latest => game.Party.Select(i => game.Seats[i]).OrderByDescending(s => s.LastRemarkAt).First();
        static float LastAnyRemark => game.Party.Max(i => game.Seats[i].LastRemarkAt);
        static bool Says(string tag) { var who = Latest; return who.Saying != null && Lines(who.DisplayName, tag).Contains(who.Saying); }
        static string Said => $"{Latest.DisplayName}: \"{Latest.Saying}\"";
        static HashSet<string> Lines(string who, string tag)
            => bank.TryGetValue((ReactionService.ModelName(who), tag), out var l) ? l : new HashSet<string>();
        static void Set(string field, object value)
        {
            var f = typeof(DrinkGame).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new MissingFieldException("DrinkGame." + field);
            f.SetValue(game, value);
        }
        static GameObject FakeHand(string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            var trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 0.01f;
            go.AddComponent<XRDirectInteractor>().handedness = InteractorHandedness.Right;
            go.transform.position = at;
            go.SetActive(true);
            return go;
        }

        static List<Step> Build()
        {
            steps = new List<Step>();
            Add("setup", 10, () => ReactionService.Instance, () =>
            {
                svc = ReactionService.Instance;
                svc.UseServers(new ReactionService.ServerConfig { urls = new string[0], key = "" });   // shipped lines only
                var file = JsonUtility.FromJson<BankFile>(Resources.Load<TextAsset>("Reactions/reaction_bank").text);
                bank = file.entries.ToDictionary(e => (e.c, e.t), e => new HashSet<string>(e.l));
                foreach (var tag in new[] { "headpat", "boop", "wave_again", "bell_spam", "bell_interrupt", "bell_welcome", "tip_begging", "dropped_glass" })
                    Expect(new[] { "Cloudy", "Vex", "Valor" }.All(n => Lines(n, tag).Count > 0), $"shipped lines exist for {tag}");
                // only the test's hands: switch the rig's own interactors off for the test
                foreach (var i in UnityEngine.Object.FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                { switchedOff.Add((i, i.enabled)); i.enabled = false; }
            });
            Add("a customer at the bar", 60, () => game.Phase == DrinkGame.Visit.AtBar && game.Party.Count > 0 && game.Seats[game.Party[0]].Arrived, () =>
            {
                seat = game.Party[0];
                c = game.Seats[seat];
                var cam = Camera.main.transform;
                Vector3 fwd = cam.forward; fwd.y = 0; fwd.Normalize();
                right = new Vector3(fwd.z, 0f, -fwd.x);
                centre = cam.position + fwd * 0.35f + Vector3.down * 0.3f;   // shoulder height, in front
                handA = FakeHand("Test Hand A", centre);
            });

            // ---- waving: the hand the detector knew switches off, another one comes on (no rescan by hand)
            Wait("hand A is found", 2.5f, () =>
            {
                Expect(game.Hands.Right.Tracked && game.Hands.Right.Source && game.Hands.Right.Source.gameObject == handA, "the hand tracker found the first hand");
                handA.SetActive(false);
                handB = FakeHand("Test Hand B", centre);
            });
            Wait("hand B shoulder-height wave", 4f, () =>
            {
                Expect(c.WavedThisVisit && Says("wave"), $"a shoulder-height wave after the hands switched gets a wave line: {Said}");
            }, () =>
            {
                if (!handB) return;
                int k = Mathf.FloorToInt(Time.time / 0.15f);
                handB.transform.position = centre + right * (k % 2 == 0 ? 0.12f : -0.12f);
            });
            Add("waving again", 1, null, () =>
            {
                Set("waveAgainSeconds", 0f);
                game.WaveBack(seat);
                game.WaveBack(seat);
                Expect(c.WavesThisVisit == 3 && Says("wave_again"), $"the third wave in a visit gets a 'hi again' line: {Said}");
                Set("waveAgainSeconds", 20f);
                game.WaveBack(seat);
                Expect(c.WavesThisVisit == 3, "right after waving back, another wave is ignored for a while");
            });

            // ---- head pat: the hand over the head, moving about
            Add("head pat", 5, () => Says("headpat"), () =>
            {
                Expect(true, $"patting the head gets a head-pat line: {Said}");
                Expect(c.Face && c.Face.Current == Expression.Happy, "...and a happy face");
            }, () =>
            {
                var top = game.Touch.HeadTop(c.Body, c.Face);
                if (!top.HasValue || !handB) return;
                float a = Time.time * 12f;
                handB.transform.position = top.Value + new Vector3(Mathf.Cos(a), 0.6f, Mathf.Sin(a)) * 0.05f;
            });
            Add("move hand away", 1, null, () => handB.transform.position = centre);

            // ---- boop: the fingertip pushed onto the nose
            Add("boop", 5, () => Says("boop"), () =>
            {
                Expect(true, $"booping the nose gets a boop line: {Said}");
                Expect(c.Face && c.Face.Current == Expression.Shocked, "...and a surprised face first");
            }, () =>
            {
                var nose = game.Touch.Nose(c.Face);
                if (!nose.HasValue || !handB) return;
                if (t0 <= 0f || Time.time - t0 > 0.6f) t0 = Time.time;   // start again from a little in front of the face
                Vector3 faceFwd = c.Face.head.TransformDirection(c.Face.headForward).normalized;
                float d = Mathf.Lerp(0.15f, -0.01f, (Time.time - t0) / 0.4f);
                handB.transform.rotation = Quaternion.LookRotation(-faceFwd);
                handB.transform.position = nose.Value + faceFwd * d - handB.transform.forward * game.Hands.controllerTipReach;
            });
            Add("hand down", 1, null, () => { handB.transform.position = centre + Vector3.down * 0.5f; t0 = 0f; });

            // ---- the bell
            Add("bell while talking", 1, null, () =>
            {
                Set("bellRemarkGap", 0f);
                Expect(c.Talking, "the customer is still talking (about the boop)");
                game.Station.Serve();
                Expect(Says("bell_interrupt"), $"ringing the bell while they talk gets an interrupted line: {Said}");
            });
            Wait("bell spam 1", 0.6f, () => game.Station.Serve());
            Wait("bell spam 2", 0.6f, () =>
            {
                game.Station.Serve();
                Expect(Says("bell_spam"), $"a third ring within 4 seconds gets a too-much-ringing line: {Said}");
                Set("bellRemarkGap", 15f);
            });
            Wait("bell gap", 0.6f, () =>
            {
                float at = LastAnyRemark;
                game.Station.Serve();
                Expect(LastAnyRemark == at, "the next ring soon after gets no remark (one every 15 seconds)");
            });
            Wait("bell welcome", 0.6f, () =>
            {
                Set("bellRemarkGap", 0f);
                typeof(DrinkGame.SeatState).GetProperty("ArrivedAt").SetValue(c, Time.time);
                ((List<float>)typeof(DrinkGame).GetField("bellRings", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game)).Clear();
                game.Station.Serve();
                Expect(Says("bell_welcome"), $"a ring as a customer reaches the bar gets a welcome line: {Said}");
                Set("bellRemarkGap", 15f);
            });

            // ---- spills and drops: a remark every time (after the gap)
            int remarks = 0;
            Add("mishaps", 1, null, () => Set("mishapRemarkGap", 0f));
            for (int i = 0; i < 3; i++)
                Wait("drop " + (i + 1), 0.2f, () =>
                {
                    float at = LastAnyRemark;
                    Mishaps.Report(c.Body.position, "dropped_glass");
                    if (LastAnyRemark != at && Says("dropped_glass")) remarks++;
                });
            Add("mishap gap", 1, null, () =>
            {
                Expect(remarks == 3, $"three drops in a row get three remarks ({remarks}): {Said}");
                Set("mishapRemarkGap", 8f);
                float last = LastAnyRemark;
                Mishaps.Report(c.Body.position, "spill");
                Expect(LastAnyRemark == last, "with the normal 8-second gap, an immediate second mishap gets no remark");
            });

            // ---- the tip jar
            XRGrabInteractable jarGrab = null;
            Add("tip jar", 3, null, () =>
            {
                Expect(game.TipJarProp == null, "no tip jar before it's bought");
                game.AddTipBonus(2);
                var jar = game.TipJarProp;
                Expect(jar && jar.Grab && jar.Home && jar.GetComponent<Rigidbody>(), "buying it puts a grabbable tip jar on the counter");
                if (!jar) return;
                Vector3 coaster = game.Station.ServeSpot.position;
                Expect(Mathf.Abs(jar.transform.position.y - coaster.y) < 0.1f && Vector3.Distance(jar.transform.position, coaster) < 1.2f,
                       $"it stands on the counter near the coasters ({jar.transform.position:F2})");
                jarGrab = jar.Grab;
                jarGrab.trackPosition = false;   // the test moves it
                var mgr = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
                handB.transform.position = jar.transform.position;
                mgr.SelectEnter((IXRSelectInteractor)handB.GetComponent<XRDirectInteractor>(), (IXRSelectInteractable)jarGrab);
                t0 = Time.time;
            });
            Add("shake the jar", 4, () => Says("tip_begging"), () =>
            {
                Expect(game.TipJarProp.Shakes > 0, "shaking the jar is noticed");
                Expect(true, $"the customer has something to say about it: {Said}");
            }, () =>
            {
                var jar = game.TipJarProp;
                if (!jar) return;
                Vector3 near = Vector3.Lerp(c.Body.position, Camera.main.transform.position, 0.5f);
                near.y = c.Body.position.y + 1.1f;
                jar.transform.position = near + right * (Mathf.FloorToInt(Time.time / 0.08f) % 2 == 0 ? 0.1f : -0.1f);
            });
            Add("let go of the jar", 1, null, () =>
            {
                var mgr = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
                if (jarGrab && jarGrab.isSelected) mgr.SelectExit((IXRSelectInteractor)handB.GetComponent<XRDirectInteractor>(), (IXRSelectInteractable)jarGrab);
                if (jarGrab) { jarGrab.trackPosition = true; game.TipJarProp.Home.ResetToHome(); }
            });

            // ---- subtitles
            Quaternion look = Quaternion.identity;
            Add("subtitles: looking away", 3, () => game.SubtitleBar && game.SubtitleBar.Visible, () =>
            {
                Expect(game.SubtitleBar.Showing.Contains(c.DisplayName) && game.SubtitleBar.Showing.Contains(c.Saying ?? "\u0001"),
                       $"looking away, the subtitles show who says what: \"{game.SubtitleBar.Showing}\"");
            }, () =>
            {
                if (!c.Talking) { Set("waveAgainSeconds", 0f); game.WaveBack(seat); Set("waveAgainSeconds", 20f); }
                var cam = Camera.main.transform;
                Vector3 toBubble = c.Bubble.transform.position - cam.position;
                cam.rotation = Quaternion.LookRotation(-toBubble);   // facing the other way
            });
            Add("subtitles: looking at them", 3, () => game.SubtitleBar && !game.SubtitleBar.Showing.Contains(c.DisplayName), () =>
            {
                Expect(c.Talking, "...they're still talking");
                Expect(true, "looking at their speech bubble, their subtitle hides");
            }, () =>
            {
                if (!c.Talking) { Set("waveAgainSeconds", 0f); game.WaveBack(seat); Set("waveAgainSeconds", 20f); }
                var cam = Camera.main.transform;
                cam.rotation = Quaternion.LookRotation(c.Bubble.transform.position - cam.position);
            });
            return steps;
        }

        [Serializable] class BankEntry { public string c; public string t; public string[] l; }
        [Serializable] class BankFile { public BankEntry[] entries; }

        static void Expect(bool ok, string what)
        {
            if (ok) { passes++; Debug.Log("[Moonlit] PASS " + what); }
            else { failures.Add(what); Debug.LogError("[Moonlit] FAIL " + what); }
        }

        static void Finish()
        {
            foreach (var (b, was) in switchedOff) if (b) b.enabled = was;
            if (handA) UnityEngine.Object.Destroy(handA);
            if (handB) UnityEngine.Object.Destroy(handB);
            string result = $"[Moonlit] Player reaction test: {passes} passed, {failures.Count} failed" +
                            (failures.Count > 0 ? "\n  " + string.Join("\n  ", failures) : "");
            if (failures.Count > 0) Debug.LogError(result); else Debug.Log(result);
            End(failures.Count == 0 ? 0 : 1);
        }

        static void End(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Key, false);
            steps = null;
            HeadlessRun.End(SessionState.GetBool(BatchKey, false), code);
        }
    }
}
