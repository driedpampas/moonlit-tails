using System;
using System.Collections.Generic;
using System.Linq;
using MoonlitTails.Drinks;
using MoonlitTails.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Plays the bar scene and makes drinks by moving the real props around (no headset needed): pours, a wrong and a
    /// right mix, stirring with the spoon, a mixed and a layered glass, ice, garnish, adjustments and serving.
    /// Tools > Moonlit Tails > Automation > Play Smoke Test, or from the command line:
    /// Unity -batchmode -projectPath Unity -executeMethod MoonlitTails.EditorTools.DrinkPlaySmokeTest.RunBatch
    /// (exit code 0 = everything passed). It never saves the scene: the props it moves go back when Play stops.
    /// </summary>
    [InitializeOnLoad]
    public static class DrinkPlaySmokeTest
    {
        const string Key = "MoonlitDrinkSmoke";
        const string BatchKey = "MoonlitDrinkSmokeBatch";

        static DrinkPlaySmokeTest()
        {
            if (SessionState.GetBool(Key, false)) EditorApplication.update += Tick;
        }

        [MenuItem("Tools/Moonlit Tails/Automation/Play Smoke Test")]
        public static void Run() => Start(false);

        public static void RunBatch() => Start(true);

        static void Start(bool batch)
        {
            if (!HeadlessRun.OpenBarScene(batch)) return;
            if (batch) HeadlessRun.SwitchOffSimulator("Smoke test");
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------------ a tiny script of timed steps
        static List<(float wait, string name, Action act)> steps;
        static int index;
        static float nextAt = -1f;
        static readonly List<string> failures = new List<string>();
        static int passes;

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (steps == null)
            {
                if (Time.time < 2f) return;
                if (UnityEngine.Object.FindFirstObjectByType<DrinkGame>() == null)
                {
                    if (Time.time < HeadlessRun.DrinkGameWaitSeconds) return;
                    EditorApplication.update -= Tick;
                    SessionState.SetBool(Key, false);
                    Debug.LogError("[Moonlit] Smoke test: there's no Drink Game object in the scene");
                    HeadlessRun.End(SessionState.GetBool(BatchKey, false), HeadlessRun.NotSetUp);
                    return;
                }
                steps = BuildSteps();
                index = 0;
                nextAt = Time.time;
            }
            if (Time.time < nextAt) return;
            if (index >= steps.Count) { Finish(); return; }
            var s = steps[index++];
            try { s.act(); }
            catch (Exception e) { failures.Add($"{s.name}: threw {e.GetType().Name}: {e.Message}"); Debug.LogException(e); }
            nextAt = Time.time + (index < steps.Count ? steps[index].wait : 0.1f);
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Key, false);
            string result = $"[Moonlit] Smoke test: {passes} passed, {failures.Count} failed" +
                            (failures.Count > 0 ? "\n  " + string.Join("\n  ", failures) : "");
            if (failures.Count > 0) Debug.LogError(result); else Debug.Log(result);
            bool batch = SessionState.GetBool(BatchKey, false);
            steps = null;
            HeadlessRun.End(batch, failures.Count == 0);
        }

        static void Expect(bool ok, string what)
        {
            if (ok) { passes++; Debug.Log("[Moonlit] PASS " + what); }
            else { failures.Add(what); Debug.LogError("[Moonlit] FAIL " + what); }
        }

        // ------------------------------------------------------------------ helpers
        static DrinkContainer Vessel(ContainerKind k) => DrinkContainer.All.First(c => c.kind == k);
        static DrinkContainer GlassOf(string variant) => DrinkContainer.All.First(c => c.IsGlass && c.variant == variant);
        static IngredientSource Source(Ingredient i) => UnityEngine.Object.FindObjectsByType<IngredientSource>(FindObjectsSortMode.None).First(s => s.Ingredient == i);

        static readonly Dictionary<Transform, Quaternion> upright = new Dictionary<Transform, Quaternion>();

        static void Hold(Component c)
        {
            var rb = c.GetComponent<Rigidbody>();
            if (rb) { if (!rb.isKinematic) rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
            if (!upright.ContainsKey(c.transform)) upright[c.transform] = c.transform.rotation;
        }

        static void Place(Component c, Vector3 pos)
        {
            Hold(c);
            c.transform.rotation = upright[c.transform];
            c.transform.position = pos;
            Physics.SyncTransforms();
        }

        /// <summary>Tip a prop so its spout is just above a container's mouth.</summary>
        static void TipOver(Component c, DrinkContainer into)
        {
            Hold(c);
            var spout = c.GetComponent<Pourer>();
            c.transform.rotation = Quaternion.AngleAxis(130f, Vector3.right) * upright[c.transform];
            Vector3 target = into.OpeningWorld + Vector3.up * 0.12f;
            c.transform.position += target - spout.SpoutWorld;
            Physics.SyncTransforms();
        }

        static void TipOverNothing(Component c, Vector3 where)
        {
            Hold(c);
            var spout = c.GetComponent<Pourer>();
            c.transform.rotation = Quaternion.AngleAxis(130f, Vector3.right) * upright[c.transform];
            c.transform.position += where - spout.SpoutWorld;
            Physics.SyncTransforms();
        }

        /// <summary>Presses a stock XRI button the way a fingertip or pinch would: fires its Select Entered event.</summary>
        static bool Press(Transform button)
        {
            var b = button ? button.GetComponent<XRBaseInteractable>() : null;
            if (!b) return false;
            b.selectEntered.Invoke(new SelectEnterEventArgs());
            return true;
        }

        static Transform PanelButton(ServeStation station, string name) =>
            station.Panel ? station.Panel.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name) : null;

        // ------------------------------------------------------------------ the script
        static List<(float, string, Action)> BuildSteps()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<DrinkGame>();
            var station = game.Station;
            var serve = station.ServeSpot.position;
            Vector3 right = Vector3.right * 0.35f, up = Vector3.up * 0.25f;
            Vector3 work = serve + up;   // a work area floating above the counter, out of the way
            var shaker = Vessel(ContainerKind.ShakeMixer);
            var cup = Vessel(ContainerKind.StirCup);
            var highball = GlassOf("Highball");
            var rocks = GlassOf("Rocks");
            var whiskey = Source(Ingredients.Whiskey);
            var cola = Source(Ingredients.Cola);
            var tonic = Source(Ingredients.TonicWater);
            var away = work + Vector3.up * 1.5f;
            int first = -1;   // the customer served first
            var cap = UnityEngine.Object.FindFirstObjectByType<ContainerCap>();
            Vector3 startWhiskey = whiskey.transform.position;
            Vector3 startCup = cup.transform.position;
            Vector3 startRocks = rocks.transform.position;
            Vector3 startHighball = highball.transform.position;

            return new List<(float, string, Action)>
            {
                (0f, "set up", () =>
                {
                    float dw = Vector3.Distance(startWhiskey, whiskey.GetComponent<PropRespawn>().HomePosition);
                    float dc = Vector3.Distance(startCup, cup.GetComponent<PropRespawn>().HomePosition);
                    float dr = Vector3.Distance(startRocks, rocks.GetComponent<PropRespawn>().HomePosition);
                    Expect(dw < 0.05f && dc < 0.05f && dr < 0.05f,
                        $"default slots match starting positions (dw={dw:F3}, dc={dc:F3}, dr={dr:F3})");
                    Place(shaker, work);
                    Place(cup, work + right);
                    Place(highball, work - right);
                    Place(rocks, work - right * 2f);
                    Expect(shaker.IsEmpty && cup.IsEmpty && highball.IsEmpty, "containers start empty");
                    Expect(game.Seats.Count == 5, "five customers");
                    var rig = GameObject.Find("XR Origin Hands (XR Rig)");
                    var lh = rig ? rig.transform.Find("Camera Offset/Left Controller/Left Controller Hand Visual") : null;
                    var rh = rig ? rig.transform.Find("Camera Offset/Right Controller/Right Controller Hand Visual") : null;
                    var lcv = rig ? rig.transform.Find("Camera Offset/Left Controller/Left Controller Visual") : null;
                    Expect(lh && rh && lh.GetComponentInChildren<SkinnedMeshRenderer>()?.enabled == true
                        && rh.GetComponentInChildren<SkinnedMeshRenderer>()?.enabled == true
                        && (lcv == null || !lcv.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled)),
                        "controllers display rigged hand models instead of controller meshes");
                }),
                (0.2f, "pour whiskey", () => TipOver(whiskey, shaker)),
                (0.9f, "check whiskey", () =>
                {
                    Expect(shaker.PartCount == 1 && shaker.Units == 1, "one tip pours 1 unit into the shaker");
                    Place(whiskey, away);
                }),
                (0.2f, "pour whiskey again", () => TipOver(whiskey, shaker)),
                (0.9f, "check self-mix", () =>
                {
                    Expect(shaker.PartCount == 1, "the same ingredient can't go in twice");
                    Place(whiskey, away);
                }),
                (0.2f, "pour cola", () => TipOver(cola, shaker)),
                (0.9f, "wrong mix", () =>
                {
                    Expect(shaker.PartCount == 2, "cola makes two unmixed parts");
                    Place(cola, away + right);
                    shaker.TryMix(MixMethod.Stir);
                    Expect(shaker.PartCount == 2, "stirring a shake-only pair does nothing");
                    shaker.TryMix(MixMethod.Shake);
                    Expect(shaker.PartCount == 2, "shaking without the cap on does nothing");
                    cap.PutOn(shaker);
                    Expect(shaker.Capped && Vector3.Distance(GameVisuals.WorldBounds(cap.transform).center, shaker.OpeningWorld) < 0.1f, "the cap snaps onto the Shake Mixer");
                    shaker.TryMix(MixMethod.Shake);
                    Expect(shaker.PartCount == 1 && shaker.Units == 2, "shaking with the cap on combines them (2 units)");
                }),
                (0.2f, "capped pour", () => TipOver(shaker, highball)),
                (0.9f, "cap off", () =>
                {
                    Expect(highball.IsEmpty && !shaker.IsEmpty, "a capped shaker doesn't pour");
                    cap.TakeOff();
                    Expect(!shaker.Capped, "the cap comes off");
                    Place(cap, away - right * 2f);
                    Place(shaker, work);
                }),
                (0.2f, "shaker into highball", () => TipOver(shaker, highball)),
                (0.9f, "check mixed glass", () =>
                {
                    Expect(!highball.IsEmpty && highball.Method == PrepMethod.Mixed && highball.Units == 2, "the Shake Mixer pours a whole mixed drink");
                    Expect(highball.FinalStats == new Taste(2, 2, 0), "whiskey + cola = (2, 2, 0)");
                    Expect(shaker.IsEmpty, "the shaker is empty after pouring");
                    Place(shaker, work);
                }),
                (0.2f, "fill ice scoop", () =>
                {
                    var scoop = UnityEngine.Object.FindFirstObjectByType<IceScoop>();
                    var well = GameVisuals.WorldBounds(game.IceScoop.IceWell).center;
                    Hold(scoop);
                    scoop.transform.position += well - scoop.GetComponent<Renderer>().bounds.center;
                }),
                (0.3f, "scoop to glass", () =>
                {
                    var scoop = UnityEngine.Object.FindFirstObjectByType<IceScoop>();
                    scoop.transform.position += highball.OpeningWorld + Vector3.up * 0.02f - scoop.GetComponent<Renderer>().bounds.center;
                }),
                (0.3f, "check ice, garnish", () =>
                {
                    Expect(highball.Cold, "the ice scoop makes the drink Cold");
                    var scoop = UnityEngine.Object.FindFirstObjectByType<IceScoop>();
                    Place(scoop, away - right);
                    var lime = UnityEngine.Object.FindObjectsByType<Garnish>(FindObjectsSortMode.None).First(g => g.color == "Lime");
                    highball.AttachGarnish(lime);
                    Expect(highball.Garnish == lime, "a lime garnish sits on the rim");
                }),
                (3f, "customer at the bar", () =>
                {
                    first = game.Current;
                    Expect(first >= 0 && game.Phase == DrinkGame.Visit.AtBar && game.Seats[first].Order != null, "a customer walked in and ordered");
                    Expect(game.Seats.Count(c => c.Body.gameObject.activeSelf) == 1, "only the customer in the bar is switched on");
                    var ord = game.Seats[first].Order;
                    Expect(!string.IsNullOrEmpty(ord.Name) && Recipes.All.Any(r => r.Name == ord.Name), "the customer ordered a named drink from the catalogue");
                    Expect(game.DayNumber == 1 && first == 0, "Day 1 starts with its first customer");
                    Expect(Recipes.All.Any(r => r.Name == ord.Name && r.Day == 1), "on Day 1 they order a Day 1 drink");
                    var cat = UnityEngine.Object.FindFirstObjectByType<DrinkCatalogue>();
                    Expect(cat != null, "the Drink Catalogue board is in the scene");
                    if (cat != null)
                    {
                        Expect(Press(cat.OrderButtonObject), "the catalogue Order button is a poke button");
                        Expect(cat.BodyText.Contains(ord.Name), "pressing Order jumps the catalogue straight to the ordered drink");
                    }
                }),
                (0.35f, "catalogue flip", () =>
                {
                    var cat = UnityEngine.Object.FindFirstObjectByType<DrinkCatalogue>();
                    if (cat != null)
                    {
                        string beforeSec = cat.CurrentSectionName;
                        Expect(Press(cat.SectionButtonObject), "the catalogue Section button is a poke button");
                        Expect(cat.CurrentSectionName != beforeSec, "pressing Section switches catalogue tabs");
                    }
                }),
                (0.2f, "serve", () =>
                {
                    Place(highball, serve + Vector3.up * 0.01f);
                    game.SetOrder(first, new DrinkOrder { Target = new Taste(2, 3, 0), Method = PrepMethod.Mixed, GlassVariant = "Highball", Cold = true, Color = "Lime", Hint = "test" });
                }),
                (0.3f, "adjust by the panel", () =>
                {
                    Expect(Press(PanelButton(station, "Button + Sweet")), "the panel has a + Sweet button");
                    Expect(highball.FinalStats == new Taste(2, 3, 0) && highball.AdjustmentLeft == 0, "pressing + Sweet adds the mixed drink's 1 point");
                }),
                (0.1f, "ring", () =>
                {
                    int before = game.ServedCount, coins = game.Money, tip = game.Seats[first].Order.Tip;
                    Expect(tip >= game.Pay.minTip && tip <= game.Pay.maxTip, "the order comes with a random tip");
                    Expect(Press(station.Bell), "the bell is a button");
                    Expect(game.ServedCount == before + 1, "a correct drink is accepted");
                    Expect(game.Money == coins + tip, "a perfect drink pays the whole tip");
                    Expect(highball.IsEmpty && !highball.Cold && highball.Garnish == null, "the served glass is emptied and sent home");
                    Expect(game.Seats[first].Order == null && game.Seats[first].StoryIndex == 1, "the customer tells the next story line");
                    Expect(game.Phase == DrinkGame.Visit.Served, "the served customer gets ready to leave");
                }),
                (0.2f, "stir cup: whiskey", () => { Place(whiskey, away); TipOver(whiskey, cup); }),
                (0.9f, "stir cup: tonic", () => { Place(whiskey, away); TipOver(tonic, cup); }),
                (0.9f, "spoon", () =>
                {
                    Place(tonic, away + right);
                    Expect(cup.PartCount == 2, "whiskey and tonic in the stir cup");
                    Hold(UnityEngine.Object.FindFirstObjectByType<StirTool>());
                }),
            }
            .Concat(SpoonCircles(cup))
            .Concat(new List<(float, string, Action)>
            {
                (0.1f, "check stir", () =>
                {
                    Expect(cup.PartCount == 1 && cup.Units == 2, "swirling the spoon in the cup stirs it");
                    var spoon = UnityEngine.Object.FindFirstObjectByType<StirTool>();
                    Place(spoon, away + right * 2f);
                }),
                (0.2f, "layer 1", () => TipOver(cup, rocks)),
                (0.9f, "layer 2", () => { Place(cup, work + right); }),
                (0.2f, "layer 2 pour", () => TipOver(cup, rocks)),
                (0.9f, "check layers", () =>
                {
                    Place(cup, work + right);
                    Expect(rocks.Method == PrepMethod.Layered && rocks.Units == 2, "the Stir Cup pours one layer per tip");
                    Expect(rocks.FinalStats == new Taste(2, 0, 0), "two layers of the same (2,0,0) drink count it once");
                    Expect(cup.IsEmpty, "the stir cup empties after its 2 units");
                    Expect(rocks.TryAdjust(new Taste(0, 1, 0), out _) && rocks.TryAdjust(new Taste(0, 0, 1), out _), "a layered drink gets 2 adjustment points");
                    Expect(!rocks.TryAdjust(new Taste(1, 0, 0), out _), "a third point is refused");
                    Expect(rocks.FinalStats == new Taste(2, 1, 1), "adjusted stats");
                }),
                (15f, "next customer", () =>
                {
                    Expect(!game.Seats[first].Body.gameObject.activeSelf, "the served customer walked out");
                    Expect(game.Current >= 0 && game.Current != first && game.Phase == DrinkGame.Visit.AtBar, "the next customer came in and ordered");
                }),
                (0.1f, "wrong serve", () =>
                {
                    Place(rocks, serve + Vector3.up * 0.01f);
                    game.SetOrder(game.Current, new DrinkOrder { Target = new Taste(9, 9, 9), Method = PrepMethod.Mixed, GlassVariant = "Wine", Hint = "test" });
                }),
                (0.3f, "ring wrong", () =>
                {
                    int before = game.ServedCount, coins = game.Money;
                    Expect(!PanelButton(station, "Button Serve"), "the panel has no Serve button: the bell serves");
                    Expect(Press(station.Bell), "the bell serves the wrong drink too");
                    Expect(game.ServedCount == before, "a drink with too many penalties isn't accepted");
                    Expect(game.Money == coins, "a refused drink pays nothing");
                    Expect(game.Seats.Any(c => c.Missed), "the customer's ticket now shows a tip");
                    Expect(!rocks.IsEmpty, "a refused drink stays in the glass");
                    Expect(game.Phase == DrinkGame.Visit.AtBar && game.Seats[game.Current].Order != null, "the customer stays and still wants their drink");
                }),
                (0.1f, "dump", () => TipOverNothing(rocks, serve + Vector3.up * 0.6f + right * 2f)),
                (1.6f, "check dump", () =>
                {
                    Expect(rocks.IsEmpty, "tipping a glass out over nothing empties it");
                    int before = game.ServedCount, coins = game.Money;
                    game.SetOrder(game.Current, new DrinkOrder { Target = new Taste(2, 2, 1), Method = PrepMethod.Layered, GlassVariant = "Rocks", Tip = 12, Hint = "test" });
                    bool accepted = game.TryServe(new ServedDrink { Stats = new Taste(2, 1, 1), Method = PrepMethod.Layered, GlassVariant = "Rocks" }, out _);
                    Expect(accepted && game.ServedCount == before + 1, "a drink with 1 penalty is accepted");
                    Expect(game.Money == coins + 9, "1 penalty pays 75% of the tip");
                }),
                (0.1f, "raw into glass", () => { Place(rocks, work - right * 2f); TipOver(tonic, rocks); }),
                (0.9f, "check raw", () => Expect(rocks.IsEmpty, "raw ingredients can't go straight into a glass")),
                (0.1f, "coaster snap", () =>
                {
                    Hold(rocks);
                    rocks.transform.rotation = Quaternion.AngleAxis(35f, Vector3.forward) * upright[rocks.transform];
                    rocks.transform.position = serve + new Vector3(0.07f, 0.12f, -0.04f);
                    Physics.SyncTransforms();
                    Expect(station.InReach(rocks), "a tilted glass let go just above the coaster is close enough to snap");
                    Expect(station.TrySnap(rocks), "it snaps onto the coaster");
                    Vector3 off = rocks.CenterWorld - serve; float lift = rocks.BottomWorld.y - serve.y; off.y = 0;
                    Expect(Vector3.Angle(rocks.UpWorld, Vector3.up) < 1f, "the snapped glass stands upright");
                    Expect(off.magnitude < 0.005f && Mathf.Abs(lift) < 0.005f, "the snapped glass stands in the middle of the coaster");
                    Expect(!station.TrySnap(highball), "a second glass doesn't snap onto a taken coaster");
                    Place(highball, serve + new Vector3(0.5f, 0.12f, 0f));
                    Expect(!station.InReach(highball), "a glass let go farther away doesn't snap");
                }),
                (0.2f, "reset button", () =>
                {
                    Expect(game.ResetButtonObject != null, "the reset button is on the counter");
                    Place(whiskey, away);
                    Place(cup, away + right);
                    Expect(Press(game.ResetButtonObject), "the reset button is a button");
                    bool AtStart(Component c, Vector3 start) => Vector3.Distance(c.transform.position, start) < 0.05f;
                    Expect(AtStart(whiskey, startWhiskey) && AtStart(cup, startCup) && AtStart(rocks, startRocks) && AtStart(highball, startHighball),
                        $"pressing reset puts empty props back in their actual starting default slots (w={Vector3.Distance(whiskey.transform.position, startWhiskey):F3}, c={Vector3.Distance(cup.transform.position, startCup):F3}, r={Vector3.Distance(rocks.transform.position, startRocks):F3}, h={Vector3.Distance(highball.transform.position, startHighball):F3})");
                }),
                (0.2f, "check reset", () =>
                {
                    Expect(station.CoasterGlass == null, "a glass sent home leaves the coaster");
                    // Drop whiskey onto the pit floor (non-kinematic so FloorCatch trigger fires)
                    var rb = whiskey.GetComponent<Rigidbody>();
                    rb.isKinematic = false;
                    whiskey.transform.position = new Vector3(0f, 0.01f, 0.1f);
                    rb.position = whiskey.transform.position;
                    Physics.SyncTransforms();
                }),
                (0.3f, "floor catch", () =>
                {
                    Expect(Vector3.Distance(whiskey.transform.position, startWhiskey) < 0.02f, "floor catch returns dropped prop to its default slot");
                    // Pour into both shaker and cup to test filled-vessel front-bar exception without collision
                    Place(shaker, work);
                    Place(cup, work + right);
                    TipOver(whiskey, shaker);
                }),
                (0.9f, "fill second vessel", () =>
                {
                    Place(whiskey, away);
                    TipOver(cola, cup);
                }),
                (0.9f, "reset filled vessels", () =>
                {
                    Place(cola, away);
                    Expect(!shaker.IsEmpty && !cup.IsEmpty, "both mixing vessels hold liquid");
                    Expect(Press(game.ResetButtonObject), "reset with filled vessels");
                    Vector3 ps = shaker.transform.position, pc = cup.transform.position;
                    bool OnFrontBar(Vector3 p) => Mathf.Abs(p.x) < 1.0f && p.z < -0.35f && p.z > -0.95f && p.y > 0.98f && p.y < 1.35f;
                    Expect(OnFrontBar(ps) && OnFrontBar(pc), $"filled vessels reset onto the front bar counter (shaker={ps}, cup={pc})");
                    Expect(Vector3.Distance(ps, pc) > 0.12f, $"multiple filled vessels do not collide on the front counter (dist={Vector3.Distance(ps, pc):F3}, shaker={ps}, cup={pc})");
                }),
            }).ToList();
        }

        static IEnumerable<(float, string, Action)> SpoonCircles(DrinkContainer cup)
        {
            for (int i = 0; i < 40; i++)
            {
                int k = i;
                yield return (0.03f, "swirl", () =>
                {
                    var spoon = UnityEngine.Object.FindFirstObjectByType<StirTool>();
                    var t = spoon.transform;
                    // stand the spoon up in the cup, then move it in a circle
                    var b = GameVisuals.LocalBounds(spoon.gameObject);
                    Vector3 e = b.extents;
                    Vector3 axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
                    t.rotation = Quaternion.FromToRotation(t.TransformDirection(axis), Vector3.up) * t.rotation;
                    float a = k * 0.6f;
                    Vector3 c = cup.OpeningWorld + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * cup.OpeningRadiusWorld * 0.5f;
                    Vector3 low = t.TransformPoint(b.center - axis * GameVisuals.Extent(b, axis) * 0.9f);
                    t.position += (c - Vector3.up * 0.03f) - low;
                    Physics.SyncTransforms();
                });
            }
        }
    }
}
