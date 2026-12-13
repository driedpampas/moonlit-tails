using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MoonlitTails.Drinks;
using MoonlitTails.Gameplay;
using MoonlitTails.Gameplay.Reactions;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Tests the customer reaction lines (<see cref="ReactionService"/>): the shipped lines, live lines from the
    /// reaction gateway (through the tunnel URL), falling back when the server is gone, the event-to-tag mapping, and
    /// the game hooks (a wave gets a model line). Also measures request times and the frame time while fetching.
    /// Tools > Moonlit Tails > Automation > Reaction Test, or from the command line:
    /// Unity -batchmode -projectPath Unity -executeMethod MoonlitTails.EditorTools.ReactionTest.RunBatch [-reactionServer URL -reactionKey KEY]
    /// Without -reactionServer it uses Resources/Reactions/server.json; with neither, the live checks are skipped.
    /// Exit code 0 = passed. Never saves anything.
    /// </summary>
    [InitializeOnLoad]
    public static class ReactionTest
    {
        const string Key = "MoonlitReactionTest", BatchKey = "MoonlitReactionTestBatch", ServerKey = "MoonlitReactionServer", KeyKey = "MoonlitReactionKey";

        static ReactionTest() { if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick; }

        [MenuItem("Tools/Moonlit Tails/Automation/Reaction Test")]
        public static void Run() => Start(false);
        public static void RunBatch() => Start(true);

        static void Start(bool batch)
        {
            if (!HeadlessRun.OpenBarScene(batch)) return;
            if (batch) HeadlessRun.SwitchOffSimulator("Reaction test");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            SessionState.SetString(ServerKey, HeadlessRun.Arg("-reactionServer") ?? "");
            SessionState.SetString(KeyKey, HeadlessRun.Arg("-reactionKey") ?? "");
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        // steps: wait until `until` is true (or time out), then run `act`
        static List<(string name, float timeout, Func<bool> until, Action act)> steps;
        static int index;
        static float stepStarted;
        static readonly List<string> failures = new List<string>();
        static int passes, skipped;
        static ReactionService svc;
        static DrinkGame game;
        static bool live;

        // frame timing
        static readonly List<float> idleFrames = new List<float>(), fetchFrames = new List<float>();
        static List<float> recording;
        static readonly Stopwatch lineClock = new Stopwatch();

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            recording?.Add(Time.unscaledDeltaTime * 1000f);
            if (steps == null)
            {
                if (Time.time < 2f) return;
                game = UnityEngine.Object.FindFirstObjectByType<DrinkGame>();
                if (!game)
                {
                    if (Time.time < HeadlessRun.DrinkGameWaitSeconds) return;
                    Debug.LogError("[Moonlit] Reaction test: no Drink Game in the scene");
                    End(HeadlessRun.NotSetUp);
                    return;
                }
                steps = Build();
                index = 0;
                stepStarted = Time.realtimeSinceStartup;
            }
            if (index >= steps.Count) { Finish(); return; }
            var s = steps[index];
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

        static void Step(string name, float timeout, Func<bool> until, Action act) => steps.Add((name, timeout, until, act));

        static List<(string, float, Func<bool>, Action)> Build()
        {
            steps = new List<(string, float, Func<bool>, Action)>();
            Step("service starts", 10, () => ReactionService.Instance, () =>
            {
                svc = ReactionService.Instance;
                Expect(svc.ShippedCount >= 4 * 137 * 3, $"the shipped lines are loaded ({svc.ShippedCount} lines)");
                string[] chars = { "Cloudy", "Ember", "Sabre", "Vex", "Razor", "Sniper", "Haon", "Hajun", "Apollo", "Valor" };
                Expect(chars.All(c => svc.Knows(c, "perfect") && svc.Knows(c, "wave") && svc.Knows(c, "too_sweet_very")),
                       "every in-game character has shipped lines");
                Expect(ReactionService.ModelName("Haon") == "Hajun" && ReactionService.ModelName("Hajun") == "Haon" && ReactionService.ModelName("Vex") == "Vex",
                       "the twins swap voices for the model (it learned them the other way round)");
                var bank = JsonUtility.FromJson<BankFile>(Resources.Load<TextAsset>("Reactions/reaction_bank").text);
                var hajunVoice = new HashSet<string>(bank.entries.Where(e => e.c == "Hajun" && e.t == "perfect").SelectMany(e => e.l));
                var haonLines = Enumerable.Range(0, 8).Select(_ => svc.Line("Haon", "perfect")).ToList();
                Expect(haonLines.All(hajunVoice.Contains), $"Haon speaks with the poised voice the model calls Hajun (\"{haonLines[0]}\")");
                string url = SessionState.GetString(ServerKey, ""), key = SessionState.GetString(KeyKey, "");
                if (url.Length > 0) svc.UseServers(new ReactionService.ServerConfig { urls = new[] { url }, key = key });
                live = url.Length > 0 || Resources.Load<TextAsset>(ReactionService.ServerResource);
                Debug.Log("[Moonlit] Reaction test: " + (live ? "live server configured" : "no server configured, live checks skipped"));
            });

            Step("tag mapping", 1, null, () =>
            {
                Expect(ReactionTags.ForTaste(1, 0, 0) == "too_bitter_slightly", "1 too bitter = too_bitter_slightly");
                Expect(ReactionTags.ForTaste(0, -2, 0) == "not_sweet_very", "2 short on sweet = not_sweet_very");
                Expect(ReactionTags.ForTaste(1, -1, 0) == "harsh_slightly", "too bitter + not sweet = harsh");
                Expect(ReactionTags.ForTaste(0, 2, -1) == "cloying_very", "too sweet + not sour = cloying");
                Expect(ReactionTags.ForTaste(-1, -1, -1) == "watery_slightly", "everything short = watery");
                var order = new DrinkOrder { Target = new Taste(1, 1, 0), GlassVariant = "Rocks", Cold = true };
                var drink = new ServedDrink { Stats = new Taste(1, 1, 0), GlassVariant = "Rocks", Cold = false };
                Expect(ReactionTags.ForServe(order, drink, Mismatch.Cold, true) == "wanted_ice", "missing ice = wanted_ice");
                Expect(ReactionTags.ForServe(order, drink, Mismatch.None, true) == "perfect", "no mistakes = perfect");
                Expect(ReactionTags.ForServe(order, drink, Mismatch.Taste, false) == "refused", "refused drink = refused");
            });

            Step("server check", 40, () => svc.Checked, () =>
            {
                if (!live) { skipped += 3; return; }
                Expect(svc.Online, $"the game found the server ({svc.Server ?? "none"})");
            });

            Step("live fetch", 1, null, () =>
            {
                if (!live || !svc.Online) return;
                idleFrames.Clear(); fetchFrames.Clear();
                recording = fetchFrames;
                svc.Prefetch("Vex", new[] { "perfect", "wave", "wrong_glass" });
            });
            Step("live lines arrive", 120, () => !live || !svc.Online || svc.LiveFetched >= 4, () =>
            {
                recording = idleFrames;   // next: frames with nothing being fetched (offline too)
                if (!live || !svc.Online) return;
                recording = null;
                Expect(svc.LiveFetched >= 4, $"live lines fetched in the background ({svc.LiveFetched}, last request {svc.LastRequestMs} ms)");
                int before = svc.LiveServed;
                lineClock.Restart();
                string line = svc.Line("Vex", "perfect");
                lineClock.Stop();
                Expect(svc.LiveServed == before + 1 && !string.IsNullOrEmpty(line), $"a live line is served instantly ({lineClock.Elapsed.TotalMilliseconds:0.00} ms): \"{line}\"");
                Debug.Log($"[Moonlit] Reaction timing: background request {svc.LastRequestMs} ms; frames while fetching {Summary(fetchFrames)}");
                recording = idleFrames;
            });
            Step("idle frames", 3, () => idleFrames.Count >= 120, () =>
            {
                recording = null;
                Debug.Log($"[Moonlit] Reaction timing: idle {Summary(idleFrames)}");
                if (live && fetchFrames.Count > 0) Debug.Log($"[Moonlit] Reaction timing: frames idle {Summary(idleFrames)}");
            });

            Step("a customer arrives", 60, () => game.Phase == DrinkGame.Visit.AtBar && game.Party.Count > 0 && game.Seats[game.Party[0]].Order != null, () =>
            {
                int seat = game.Party[0];
                var c = game.Seats[seat];
                game.WaveBack(seat);
                string said = c.Saying ?? "";
                Expect(said.Length > 0 && !new[] { "Hi!", "Oh, hi!", "Hey there!" }.Contains(said),
                       $"{c.DisplayName} answers a wave with a model line: \"{said}\"");
            });

            Step("server goes away", 1, null, () =>
            {
                svc.UseServers(new ReactionService.ServerConfig { urls = new[] { "http://127.0.0.1:9" }, key = "x" });
            });
            Step("offline check", 30, () => svc.Checked, () =>
            {
                Expect(!svc.Online, "with the server gone, the game knows it's offline");
                int before = svc.ShippedServed;
                var seen = new HashSet<string>();
                lineClock.Restart();
                for (int i = 0; i < 20; i++) seen.Add(svc.Line("Cloudy", "too_sweet_slightly"));
                lineClock.Stop();
                Expect(svc.ShippedServed == before + 20 && seen.All(s => !string.IsNullOrEmpty(s)),
                       $"offline, every line comes from the shipped bank ({lineClock.Elapsed.TotalMilliseconds / 20:0.000} ms each)");
                Expect(seen.Count >= 2, $"the shipped lines vary ({seen.Count} different in 20): \"{seen.First()}\"");
                Expect(svc.Line("Bob", "perfect") == null, "an unknown character gets no line (the game keeps its own)");
            });
            return steps;
        }

        static string Summary(List<float> f)
        {
            if (f.Count == 0) return "(none)";
            var s = f.OrderBy(x => x).ToList();
            return $"n={s.Count}, median {s[s.Count / 2]:0.0} ms, p95 {s[(int)(s.Count * 0.95f)]:0.0} ms, max {s[s.Count - 1]:0.0} ms";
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
            string result = $"[Moonlit] Reaction test: {passes} passed, {failures.Count} failed" + (skipped > 0 ? $", {skipped} skipped (no server)" : "") +
                            (failures.Count > 0 ? "\n  " + string.Join("\n  ", failures) : "");
            if (failures.Count > 0) Debug.LogError(result); else Debug.Log(result);
            End(failures.Count == 0 ? 0 : 1);
        }

        static void End(int code)
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Key, false);
            steps = null;
            recording = null;
            HeadlessRun.End(SessionState.GetBool(BatchKey, false), code);
        }
    }
}
