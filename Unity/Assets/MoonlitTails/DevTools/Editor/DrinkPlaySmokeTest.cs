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
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using VRCharacters;

namespace MoonlitTails.EditorTools
{
    /// <summary>
    /// Plays the bar scene and makes drinks by moving the real props around (no headset needed): pours, a wrong and a
    /// right mix, stirring with the spoon, a mixed and a layered glass, ice, garnish, adjustments and serving, the bottle
    /// tags (only the bottle under a hand shows one), and the pause between days with its store and gifts.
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
                    Expect(game.Seats.Count == 10, $"ten customers ({game.Seats.Count})");
                    StoryChecks(game);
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
                    var ord = first >= 0 ? game.Seats[first].Order : null;
                    Expect(first >= 0 && game.Phase == DrinkGame.Visit.AtBar && game.Seats[first].Order != null, "a customer walked in and ordered");
                    Expect(game.Seats.Count(c => c.Body.gameObject.activeSelf) == 1, "only the customer in the bar is switched on");
                    Expect(game.Seats[first].DisplayName == "Ember" && ord.Name == "Caramel Cola" && game.Seats[first].Visit?.Number == 1,
                        $"Day 1 opens with Ember's first visit, ordering a Caramel Cola (got {game.Seats[first].DisplayName}, {ord.Name})");
                    Expect(!string.IsNullOrEmpty(ord.Name) && Recipes.All.Any(r => r.Name == ord.Name), "the customer ordered a named drink from the catalogue");
                    Expect(game.DayNumber == 1, "Day 1 starts with its first customer");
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
                    Expect(game.Seats[first].Order == null && game.Seats[first].Bubble.Showing, "the customer says their after-drink line");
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
                WaitFor(0.5f, "next customer", () => game.Current >= 0 && game.Current != first && game.Phase == DrinkGame.Visit.AtBar, 45f,
                    "the next customer came in and ordered"),
                (0.1f, "check next customer", () =>
                {
                    Expect(!game.Seats[first].Body.gameObject.activeSelf, "the served customer walked out");
                    Expect(game.Seats[game.Current].DisplayName == "Sabre" && game.CurrentOrder?.Name == "Cola Lantern", "Sabre comes in second and asks for a Cola Lantern");
                    var band = game.Party.Select(i => game.Seats[i]).ToList();
                    Expect(band.Count == 3 && band.Count(c => c.Companion) == 2 && band.Where(c => c.Companion).All(c => c.Order == null),
                        $"Razor and Sniper come in with her and stand at the bar without ordering ({string.Join(", ", band.Select(c => c.DisplayName + (c.Companion ? " (with her)" : "")))})");
                    Expect(game.Seats[game.Current].Slot == 2 && band.Where(c => c.Companion).Select(c => c.Slot).OrderBy(x => x).SequenceEqual(new[] { 0, 1 }),
                        "Sabre, who orders, stands in the middle with her bandmates either side");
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
                    Expect(game.Seats.All(c => c.Face != null), "every customer has eye expressions");
                    var face = game.Seats[game.Current].Face;
                    Expect(face && face.Current == Expression.Confused, "a refused drink gets a puzzled look, not a frown");
                    Expect(FaceExpressions.TakeTag("[Side-eye] Who's that?", out var tag) == "Who's that?" && tag == Expression.SideEye,
                        "a story line can start with a mood tag");
                    Expect(FaceExpressions.TakeTag("[note] hi", out tag) == "[note] hi" && tag == null, "an unknown tag is left in the line");
                }),
                (0.1f, "dump", () => TipOverNothing(rocks, serve + Vector3.up * 0.6f + right * 2f)),
                (1.6f, "check dump", () =>
                {
                    Expect(rocks.IsEmpty, "tipping a glass out over nothing empties it");
                    var face = game.Seats[game.Current].Face;
                    Expect(face && face.Current == Expression.Shocked, "pouring a drink out makes the customer look shocked");
                    int before = game.ServedCount, coins = game.Money;
                    game.SetOrder(game.Current, new DrinkOrder { Target = new Taste(2, 2, 1), Method = PrepMethod.Layered, GlassVariant = "Rocks", Tip = 12, Hint = "test" });
                    bool accepted = game.TryServe(new ServedDrink { Stats = new Taste(2, 1, 1), Method = PrepMethod.Layered, GlassVariant = "Rocks" }, out _);
                    Expect(accepted && game.ServedCount == before + 1, "a drink with 1 penalty is accepted");
                    Expect(game.Money == coins + 9, "1 penalty pays 75% of the tip");
                    Expect(face.Current != Expression.Happy, "a \"close enough\" drink gets no happy face");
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
                    Place(highball, serve + new Vector3(0.25f, 0.12f, 0.2f));   // clear of the middle and the side coasters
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
            })
            .Concat(TagSteps(whiskey, cola, tonic))
            .Concat(FarGrabSteps(station))
            .Concat(ShakeLabelSteps(shaker))
            .Concat(WaveSteps(game))
            .Concat(DayBreakSteps(game))
            .ToList();
        }

        /// <summary>
        /// A step that waits (checking every <paramref name="poll"/> seconds) until <paramref name="done"/> is true,
        /// for at most <paramref name="timeout"/> seconds.
        /// </summary>
        static (float, string, Action) WaitFor(float poll, string name, Func<bool> done, float timeout, string what)
        {
            float since = -1f;
            return (poll, name, () =>
            {
                if (since < 0f) since = Time.time;
                bool ok = done();
                if (!ok && Time.time - since < timeout) { index--; return; }   // run this step again after another poll
                Expect(ok, ok ? what : $"{what} (waited {timeout:F0} s)");
                since = -1f;
            });
        }

        /// <summary>The bottle tags: a hand shows the tag of the one bottle it's over, not of every bottle near it.</summary>
        static IEnumerable<(float, string, Action)> TagSteps(params IngredientSource[] poured)
        {
            // the bottles poured earlier may still be showing a message on their tag: leave them out
            var bottles = UnityEngine.Object.FindObjectsByType<IngredientSource>(FindObjectsSortMode.None).Where(s => !poured.Contains(s)).ToList();
            var bourbon = Source(Ingredients.Bourbon);
            Collider Body(IngredientSource s) => s.GetComponentInChildren<Collider>();
            var next = bottles.Where(s => s != bourbon)
                .OrderBy(s => Vector3.Distance(Body(s).bounds.center, Body(bourbon).bounds.center)).First();
            List<IngredientSource> Showing() => bottles.Where(s => s.Tag && s.Tag.Showing).ToList();
            string Names(List<IngredientSource> l) => l.Count == 0 ? "none" : string.Join(", ", l.Select(s => s.Ingredient.DisplayName));
            GameObject hand = null;

            yield return (0.2f, "tag: hand on a bottle", () =>
            {
                Expect(bottles.All(s => s.Tag && s.Tag.nearestOnly && s.Tag.showNearHand <= 0.1f), "every bottle's tag shows only on the bottle under a hand (radius 10 cm or less)");
                // after a minute of play the bottles nobody touched still stand where they started, upright
                var fallen = bottles.Where(s =>
                {
                    var home = s.GetComponent<PropRespawn>();
                    return Vector3.Angle(s.transform.up, home.HomeRotation * Vector3.up) > 5f || Vector3.Distance(s.transform.position, home.HomePosition) > 0.02f;
                }).Select(s => s.name).ToList();
                Expect(fallen.Count == 0, $"the bottles stand still on their stands ({(fallen.Count == 0 ? "all " + bottles.Count : "moved: " + string.Join(", ", fallen))})");
                // a stand-in for a hand: the same kind of interactor the rig's hands have
                hand = new GameObject("Smoke Test Hand");
                hand.SetActive(false);
                var trigger = hand.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                trigger.radius = 0.01f;
                hand.AddComponent<XRDirectInteractor>().handedness = InteractorHandedness.Left;
                hand.transform.position = Body(bourbon).bounds.center;
                hand.SetActive(true);
            });
            // the labels look for hands every 2 seconds
            yield return (2.3f, "tag: check one", () =>
            {
                var on = Showing();
                Expect(on.Count == 1 && on[0] == bourbon, $"a hand on the Bourbon shows only the Bourbon's tag (showing: {Names(on)})");
                // between two bottles, nearer the other one
                hand.transform.position = Body(next).ClosestPoint(Body(bourbon).bounds.center);
            });
            yield return (0.2f, "tag: check nearest", () =>
            {
                var on = Showing();
                float gap = Vector3.Distance(hand.transform.position, Body(bourbon).ClosestPoint(hand.transform.position));
                Expect(on.Count == 1 && on[0] == next, $"between two bottles only the nearer one's tag shows ({next.Ingredient.DisplayName}, {gap * 100f:F0} cm from the Bourbon; showing: {Names(on)})");
                hand.transform.position += Vector3.up * 0.5f;
            });
            yield return (0.2f, "tag: check none", () =>
            {
                var on = Showing();
                Expect(on.Count == 0, $"a hand away from the bottles shows no tag (showing: {Names(on)})");
                UnityEngine.Object.Destroy(hand);
            });
        }

        /// <summary>Waving: a raised empty hand swinging side to side gets a smile and a hello, once a visit; a low swing doesn't.</summary>
        /// <summary>
        /// Distance grab (the XRI default): aim a hand or controller at something across the bar, pinch or press, and it
        /// comes straight into the hand. Done with the real right controller and its own ray, the press made by hand.
        /// The bell is the one thing the ray must not reach: it serves, so only a hand next to it rings it.
        /// </summary>
        static IEnumerable<(float, string, Action)> FarGrabSteps(ServeStation station)
        {
            NearFarInteractor nf = null;
            Transform ctrl = null;
            GameObject turnedOn = null;
            DrinkContainer coupe = null;
            IngredientSource bourbon = null;
            Vector3 ctrlPos = default;
            Quaternion ctrlRot = default;
            var targets = new List<UnityEngine.XR.Interaction.Toolkit.Interactables.IXRInteractable>();
            XRBaseInteractable uiBtn = null;
            GameObject testPokeGo = null;

            void Aim(Vector3 at, Vector3 fromOffset)
            {
                var origin = nf.farInteractionCaster.effectiveCastOrigin;
                var rel = Quaternion.Inverse(ctrl.rotation) * origin.rotation;   // the ray's start, seen from the controller
                Vector3 from = at + fromOffset;
                ctrl.rotation = Quaternion.LookRotation(at - from) * Quaternion.Inverse(rel);
                ctrl.position += from - origin.position;
                Physics.SyncTransforms();
            }

            yield return (0.1f, "far grab: settings", () =>
            {
                var all = UnityEngine.Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                Expect(all.Length == 4 && all.All(i => i.enableFarCasting), "every hand and controller has the far ray switched on");
                Expect(all.All(i => i.farAttachMode == UnityEngine.XR.Interaction.Toolkit.Attachment.InteractorFarAttachMode.Near),
                    "a far grab brings the thing into the hand (Far Attach Mode: Near)");
                nf = all.FirstOrDefault(i => i.transform.parent && i.transform.parent.name == "Right Controller");
                if (!nf) return;
                ctrl = nf.transform.parent;
                if (!ctrl.gameObject.activeInHierarchy) { turnedOn = ctrl.gameObject; turnedOn.SetActive(true); }
                ctrlPos = ctrl.position; ctrlRot = ctrl.rotation;
                coupe = GlassOf("Coupe");
                bourbon = Source(Ingredients.Bourbon);
                Place(coupe, station.ServeSpot.position + new Vector3(0.6f, 0.35f, 0.3f));   // floating over the bar, nothing in the way
                HoverOutline.Instance?.Rescan();
            });
            // aim a frame after switching the controller on, once its ray's start point has been set up
            yield return (0.1f, "far grab: aim", () => { if (nf) Aim(coupe.transform.position + Vector3.up * 0.04f, new Vector3(0f, 0.3f, -1.5f)); });
            yield return (0.3f, "far grab: aimed at a glass", () =>
            {
                if (!nf) { Expect(false, "found the right controller's Near-Far Interactor"); return; }
                nf.GetValidTargets(targets);
                Expect(targets.Count > 0 && (targets[0] as Component)?.transform == coupe.transform,
                    $"the ray from 1.5 m away picks the glass ({(targets.Count > 0 ? (targets[0] as Component)?.name : "nothing")})");
                Expect(HoverOutline.Instance && HoverOutline.Instance.IsOutlined(coupe.transform), "aiming the far ray at a glass outlines it");
                Expect(coupe.Label && coupe.Label.Showing, "aiming the far ray at a glass shows its label");
                Place(bourbon, station.ServeSpot.position + new Vector3(0.35f, 0.35f, 0.3f));
                Aim(bourbon.transform.position + Vector3.up * 0.08f, new Vector3(0f, 0.3f, -1.5f));
            });
            yield return (0.3f, "far grab: aimed at a bottle", () =>
            {
                if (!nf) return;
                Expect(HoverOutline.Instance && HoverOutline.Instance.IsOutlined(bourbon.transform), "aiming the far ray at a bottle outlines it");
                Expect(bourbon.Tag && bourbon.Tag.Showing, "aiming the far ray at a bottle shows its floating tag");
                Place(bourbon, bourbon.GetComponent<PropRespawn>().HomePosition);
                Aim(station.Bell.position, new Vector3(0f, 0.3f, -1.5f));
            });
            yield return (0.3f, "far grab: aimed at the bell", () =>
            {
                if (!nf) return;
                nf.GetValidTargets(targets);
                Expect(!targets.Any(t => (t as Component)?.transform == station.Bell), "the ray can't pick the bell from afar");
                Expect(station.WithinBellReach(station.Bell.position + Vector3.up * 0.1f) && !station.WithinBellReach(station.Bell.position + Vector3.back * 1.5f),
                    "a hand next to the bell can still ring it");
                coupe.GetComponent<Rigidbody>().isKinematic = false;
                Aim(coupe.transform.position + Vector3.up * 0.04f, new Vector3(0f, 0.3f, -1.5f));
                nf.selectInput.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
                nf.selectInput.QueueManualState(true, 1f);
            });
            yield return (1.5f, "far grab: pulled in", () =>
            {
                if (!nf) return;
                var grab = coupe.GetComponent<XRGrabInteractable>();
                float d = Vector3.Distance(grab.GetAttachTransform(nf).position, nf.GetAttachTransform(grab).position);
                Expect(grab.isSelected && grab.firstInteractorSelecting == (IXRSelectInteractor)nf, "pinching while aiming grabs the far glass");
                Expect(d < 0.15f, $"...and it comes straight into the hand ({d:F2} m from it)");
                Expect(HoverOutline.Instance && !HoverOutline.Instance.IsOutlined(coupe.transform), "grabbing the glass clears its hover outline");
                nf.selectInput.QueueManualState(false, 0f);
            });
            yield return (0.3f, "far grab: let go and poke button outline", () =>
            {
                if (!nf) return;
                var grab = coupe.GetComponent<XRGrabInteractable>();
                Expect(!grab.isSelected, "letting go drops it");
                nf.selectInput.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.InputActionReference;
                ctrl.SetPositionAndRotation(ctrlPos, ctrlRot);
                if (turnedOn) turnedOn.SetActive(false);
                Place(coupe, coupe.GetComponent<PropRespawn>().HomePosition);

                var btnT = PanelButton(station, "Button + Sweet");
                uiBtn = btnT ? btnT.GetComponent<XRBaseInteractable>() : null;
                if (uiBtn)
                {
                    testPokeGo = new GameObject("SmokeTestPoke");
                    testPokeGo.transform.position = uiBtn.transform.position - uiBtn.transform.forward * 0.005f;
                    testPokeGo.AddComponent<XRPokeInteractor>();
                    HoverOutline.Instance?.Rescan();
                }
            });
            yield return (0.2f, "poke button: outline shown", () =>
            {
                Expect(uiBtn && HoverOutline.Instance && HoverOutline.Instance.IsOutlined(uiBtn.transform), "hovering a UI poke button outlines it");
                if (HoverOutline.Instance) HoverOutline.Instance.outlineButtons = false;
            });
            yield return (0.1f, "poke button: outline toggle", () =>
            {
                Expect(uiBtn && HoverOutline.Instance && !HoverOutline.Instance.IsOutlined(uiBtn.transform), "outlineButtons=false disables UI button outlines");
                if (HoverOutline.Instance) HoverOutline.Instance.outlineButtons = true;
                if (testPokeGo) UnityEngine.Object.Destroy(testPokeGo);
            });
        }

        /// <summary>Shaking a held shaker hides its floating label so it doesn't bounce in front of the player, then brings it back.</summary>
        static IEnumerable<(float, string, Action)> ShakeLabelSteps(DrinkContainer shaker)
        {
            XRInteractionManager mgr = null;
            XRGrabInteractable grab = null;
            NearFarInteractor nf = null;
            GameObject turnedOn = null;
            Vector3 start = default;
            bool prevTrackPos = true, prevTrackRot = true;

            yield return (0.1f, "shake label: hold shaker", () =>
            {
                mgr = UnityEngine.Object.FindFirstObjectByType<XRInteractionManager>();
                grab = shaker.GetComponent<XRGrabInteractable>();
                nf = UnityEngine.Object.FindObjectsByType<NearFarInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .FirstOrDefault(i => i.transform.parent && i.transform.parent.name == "Right Controller");
                if (!mgr || !grab || !nf) return;
                if (!nf.transform.parent.gameObject.activeInHierarchy)
                {
                    turnedOn = nf.transform.parent.gameObject;
                    turnedOn.SetActive(true);
                }
                Hold(shaker);
                start = shaker.transform.position;
                prevTrackPos = grab.trackPosition;
                prevTrackRot = grab.trackRotation;
                grab.trackPosition = false;
                grab.trackRotation = false;
                shaker.Label.Flash("Cap on: shake it!", GameVisuals.Good, 5f);
                nf.selectInput.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.ManualValue;
                nf.selectInput.QueueManualState(true, 1f);
                mgr.SelectEnter((IXRSelectInteractor)nf, (IXRSelectInteractable)grab);
            });
            yield return (0.05f, "shake label: swing up", () => { if (grab && grab.isSelected) shaker.transform.position = start + Vector3.up * 0.18f; });
            yield return (0.05f, "shake label: swing down", () => { if (grab && grab.isSelected) shaker.transform.position = start - Vector3.up * 0.18f; });
            yield return (0.05f, "shake label: hidden while shaking", () =>
            {
                Expect(grab && grab.isSelected, "held the shaker to test shaking label");
                Expect(!shaker.Label.Showing, "shaking the shaker hides its floating label");
            });
            yield return (0.55f, "shake label: restored when still", () =>
            {
                Expect(shaker.Label.Showing, "the shaker's floating label returns once shaking stops");
                if (nf)
                {
                    nf.selectInput.QueueManualState(false, 0f);
                    if (mgr && grab && grab.isSelected) mgr.SelectExit((IXRSelectInteractor)nf, (IXRSelectInteractable)grab);
                    nf.selectInput.inputSourceMode = UnityEngine.XR.Interaction.Toolkit.Inputs.Readers.XRInputButtonReader.InputSourceMode.InputActionReference;
                }
                if (grab) { grab.trackPosition = prevTrackPos; grab.trackRotation = prevTrackRot; }
                if (turnedOn) turnedOn.SetActive(false);
                Place(shaker, shaker.GetComponent<PropRespawn>().HomePosition);
            });
        }

        static IEnumerable<(float, string, Action)> WaveSteps(DrinkGame game)
        {
            GameObject hand = null;
            Vector3 centre = default, right = default;
            int seat = -1;
            yield return WaitFor(0.5f, "wave: a customer at the bar", () => game.Phase == DrinkGame.Visit.AtBar && !game.Seats[game.Current].WavedThisVisit, 40f,
                "a customer is waiting at the bar");
            yield return (0.1f, "wave: low hand", () =>
            {
                seat = game.Current;
                var cam = Camera.main.transform;
                Vector3 fwd = cam.forward; fwd.y = 0; fwd.Normalize();
                right = new Vector3(fwd.z, 0f, -fwd.x);
                centre = cam.position + fwd * 0.35f;
                hand = new GameObject("Smoke Test Waving Hand");
                hand.SetActive(false);
                var trigger = hand.AddComponent<SphereCollider>();
                trigger.isTrigger = true;
                trigger.radius = 0.01f;
                hand.AddComponent<XRDirectInteractor>().handedness = InteractorHandedness.Right;
                hand.transform.position = centre + Vector3.down * 0.6f;   // down at the counter
                hand.SetActive(true);
                game.Wave.Rescan();
            });
            for (int i = 0; i < 6; i++)
            {
                int k = i;
                yield return (0.15f, "wave: low swing", () => hand.transform.position = centre + Vector3.down * 0.6f + right * (k % 2 == 0 ? 0.12f : -0.12f));
            }
            yield return (0.15f, "wave: check low", () =>
            {
                Expect(!game.Seats[seat].WavedThisVisit, "swinging a hand down at the counter isn't a wave");
                hand.transform.position = centre;   // raised, in front of the face
            });
            for (int i = 0; i < 6; i++)
            {
                int k = i;
                yield return (0.15f, "wave: raised swing", () => hand.transform.position = centre + right * (k % 2 == 0 ? 0.12f : -0.12f));
            }
            yield return (0.15f, "wave: check", () =>
            {
                var c = game.Seats[seat];
                Expect(c.WavedThisVisit, "waving a raised empty hand gets the customer's attention");
                Expect(c.Face && c.Face.Current == Expression.Happy, "...and a happy face");
                Expect(c.Bubble && c.Bubble.Showing, "...and a hello in their bubble");
                UnityEngine.Object.Destroy(hand);
                game.Wave.Rescan();
            });
        }

        /// <summary>
        /// The pause between days: the bar goes black, the summary, the store (the scripts' gifts, the tip jar), Next day.
        /// Then Day 2's choice visit, and Day 4's pair at the bar with their gifts and usual drinks.
        /// </summary>
        static IEnumerable<(float, string, Action)> DayBreakSteps(DrinkGame game)
        {
            var db = game.DayBreakScreen;
            var station = game.Station;
            var cam = Camera.main;
            var look = Source(Ingredients.Bourbon).GetComponentInChildren<Renderer>();
            var setMoney = typeof(DrinkGame).GetProperty(nameof(DrinkGame.Money)).GetSetMethod(true);
            CameraClearFlags clearBefore = default;
            Color backgroundBefore = default;
            int spent = 0, bonus = 0;
            // Fade in + fade out, and a little more for frames
            float fade = (db ? db.fadeSeconds : 0.6f) * 2f + 0.5f;
            bool Pressed(XRBaseInteractable b) => b && Press(b.transform);

            yield return (0.2f, "end the day", () =>
            {
                Expect(db != null, "the Drink Game has a Day Break screen");
                clearBefore = cam.clearFlags;
                backgroundBefore = cam.backgroundColor;
                game.EndDayNow();
                Expect(game.Phase == DrinkGame.Visit.DayOver && game.Current < 0, "ending the day sends the customer home");
            });
            yield return (fade, "day break: summary", () =>
            {
                Expect(db.Current == DayBreak.Page.Summary && !db.Busy, "after the fade to black the day's summary shows");
                Expect(db.HiddenCount > 0 && !look.enabled, "the bar is hidden while the summary shows");
                Expect(cam.clearFlags == CameraClearFlags.SolidColor && cam.backgroundColor == Color.black, "the background is black");
                var panel = db.transform.Find("Panel");
                Vector3 toPanel = panel.position - cam.transform.position;
                Expect(panel.gameObject.activeInHierarchy && toPanel.magnitude < 1f && Vector3.Dot(toPanel.normalized, cam.transform.forward) > 0.5f,
                    $"the panel floats in front of the player ({toPanel.magnitude:F2} m away)");
                Expect(Pressed(db.StoreButton) && db.Current == DayBreak.Page.Store, "Go to the store opens the store");
            });
            yield return (0.2f, "store: Day 1", () =>
            {
                setMoney.Invoke(game, new object[] { 5 });
                var tonight = db.Shown.Select(i => db.Items[i]).ToList();
                Expect(tonight.Count == 1 && tonight[0].effect == DayBreak.Effect.TipJar,
                    $"after Day 1 no gift is on sale yet: gifts show the evening before their visit ({string.Join(", ", tonight.Select(t => t.name))})");
                int jar = db.Shown[0];
                Expect(!Pressed(db.BuyButton(jar)) || game.Money == 5, "nothing is bought without enough coins");
                setMoney.Invoke(game, new object[] { 500 });
                Expect(Pressed(db.BuyButton(jar)), "the tip jar has a Buy button");
                spent += db.Items[jar].price;
                bonus += db.Items[jar].tipBonus;
                Expect(game.Money == 500 - spent, $"buying takes the price from the purse ({500 - spent} left, have {game.Money})");
                Expect(game.TipBonus == bonus && bonus > 0, $"the tip jar adds {bonus} coins a drink");
                Pressed(db.BuyButton(jar));
                Expect(game.Money == 500 - spent, "the tip jar can't be bought twice");
                Expect(Pressed(db.BackButton) && db.Current == DayBreak.Page.Summary, "Back goes back to the summary");
            });
            yield return (0.5f, "next day", () =>
            {
                Expect(game.Phase == DrinkGame.Visit.DayOver && game.Current < 0, "nothing happens in the bar during the pause");
                Expect(Pressed(db.NextDayButton), "Next day is a button");
            });
            yield return (fade, "day 2", () =>
            {
                Expect(db.Current == DayBreak.Page.Closed && !db.Busy && db.HiddenCount == 0, "Next day closes the panel");
                Expect(look.enabled && cam.clearFlags == clearBefore && cam.backgroundColor == backgroundBefore, "the bar comes back as it was");
                Expect(game.DayNumber == 2 && game.Phase != DrinkGame.Visit.DayOver, "Day 2 starts");
            });
            yield return WaitFor(0.5f, "day 2: first customer", () => game.Phase == DrinkGame.Visit.AtBar && game.CurrentOrder != null, 30f,
                "Day 2's first customer walks in and orders");
            yield return (0.1f, "apollo", () =>
            {
                if (game.CurrentOrder == null) return;
                var seat = game.Seats[game.Current];
                Expect(seat.DisplayName == "Apollo" && game.CurrentOrder.Name == "Apple Sky" && game.Party.Count == 1 && seat.Slot == -1,
                    $"Day 2 opens with Apollo alone in the middle, asking for an Apple Sky (got {seat.DisplayName}: {game.CurrentOrder.Name})");
                int tip = game.CurrentOrder.Tip, coins = game.Money;
                Expect(game.TryServe(Make("Apple Sky"), out _) && game.Money == coins + tip + bonus, $"the tip jar adds its coins to every drink ({game.Money - coins} for a {tip} tip)");
                Expect(seat.Face.Current == Expression.Happy && seat.Bubble.Showing, "a perfect drink gets the happy face and his line");
            });
            yield return (0.2f, "end day 2", () => game.EndDayNow());
            yield return (fade, "day break 2", () => Pressed(db.NextDayButton));
            yield return (fade, "day 3", () => Expect(game.DayNumber == 3, "Day 3 starts"));
            yield return WaitFor(0.5f, "day 3: razor", () => game.Phase == DrinkGame.Visit.AtBar && game.CurrentOrder != null, 30f,
                "Day 3's first customer walks in and orders");
            yield return (0.1f, "choice visit", () =>
            {
                if (game.CurrentOrder == null) return;
                var seat = game.Seats[game.Current];
                var names = seat.Orders.Select(o => o.Name).ToList();
                Expect(seat.DisplayName == "Razor" && seat.Visit?.IsChoice == true && names.SequenceEqual(new[] { "Black Tea Circuit", "Caramel Grove" }),
                    $"Day 3 opens with Razor's choice: Black Tea Circuit or Caramel Grove (got {seat.DisplayName}: {string.Join(", ", names)})");
                Expect(game.TryServe(Make("Caramel Grove"), out _), "he takes the Caramel Grove");
                Expect(game.StoryAnswer("Razor") == "Sweet/Smooth", $"serving the Caramel Grove answers Sweet/Smooth (got {game.StoryAnswer("Razor")})");
            });
            yield return (0.2f, "end day 3", () => game.EndDayNow());
            yield return (fade, "day break 3", () => Expect(Pressed(db.StoreButton) && db.Current == DayBreak.Page.Store, "the store opens"));
            yield return (0.2f, "store: Day 3", () =>
            {
                var gifts = db.Shown.Select(i => db.Items[i]).Where(i => i.effect == DayBreak.Effect.Gift).ToList();
                var giftNames = gifts.Select(i => $"{i.name} {i.price} for {game.Seats[i.forCustomer].DisplayName}").ToList();
                Expect(db.Shown.Count <= 6 && giftNames.Count == 5 && giftNames.Contains("Pack of marshmallows 20 for Cloudy") && giftNames.Contains("Golden bell 40 for Vex")
                       && giftNames.Contains("Spirit paper talisman 35 for Ember") && giftNames.Contains("Silk velvet scarf 55 for Haon") && giftNames.Contains("Shiny star hairclip 40 for Hajun"),
                       $"the evening before Day 4 the store sells the five Day 4 gifts ({string.Join(", ", giftNames)})");
                foreach (int i in db.Shown.ToList())
                    if (db.Items[i].effect == DayBreak.Effect.Gift) { Expect(Pressed(db.BuyButton(i)), $"{db.Items[i].name} has a Buy button"); spent += db.Items[i].price; }
                Expect(gifts.All(i => game.GiftWaiting(i.forCustomer)), "each gift is wrapped for its customer");
                Expect(Pressed(db.StoreNextDayButton), "Next day from the store");
            });
            yield return (fade, "day 4", () =>
            {
                Expect(game.DayNumber == 4, "Day 4 starts");
                var shelf = game.Shelf;
                Expect(shelf && shelf.OnShelf.Count == 5, $"the five gifts bought wait on the shelf under the recipe board ({(shelf ? shelf.OnShelf.Count : -1)})");
                if (!shelf) return;
                Expect(shelf.OnShelf.All(kv => kv.Value && kv.Value.ForSeat == kv.Key && kv.Value.Grab && kv.Value.Body && kv.Value.Home), "each is a grabbable prop that knows who it's for and where it lives");
                Expect(shelf.OnShelf.Values.All(g => shelf.Spots.Any(sp => Vector3.Distance(sp.position, g.BottomWorld) < 0.03f)), "each stands on a spot on the shelf");
                Expect(shelf.OnShelf.Values.Select(g => g.Key).OrderBy(k => k).SequenceEqual(new[] { "bell", "hairclip", "marshmallows", "scarf", "talisman" }),
                    $"with its own model ({string.Join(", ", shelf.OnShelf.Values.Select(g => g.Key))})");
                var mesh = shelf.OnShelf.Values.Select(g => g.GetComponent<MeshFilter>().sharedMesh).ToList();
                Expect(mesh.All(m => m && m.triangles.Length / 3 <= 100), $"the models are tiny ({string.Join(", ", mesh.Select(m => m.triangles.Length / 3))} triangles)");
                Expect(shelf.OnShelf.Values.Select(g => g.GetComponent<Renderer>().sharedMaterial).Distinct().Count() == 1, "and share one material");
            });
            yield return WaitFor(0.5f, "day 4: the pair", () => game.Party.Count == 2 && game.Party.All(i => game.Seats[i].Order != null), 40f,
                "on Day 4 Cloudy and Vex walk in together and both order");
            yield return (0.1f, "side by side", () =>
            {
                if (game.Party.Count != 2) return;
                var a = game.Seats[game.Party[0]];
                var b = game.Seats[game.Party[1]];
                Expect(a.DisplayName == "Cloudy" && b.DisplayName == "Vex" && a.Slot == 0 && b.Slot == 1, "Cloudy (served first) sits on the left, Vex on the right");
                Expect(a.Ticket && b.Ticket && a.Ticket != b.Ticket, "each has their own ticket");
                Expect(Vector3.Distance(a.Body.position, b.Body.position) > 0.9f, "they stand side by side, apart");
                Expect(station.SideSpot(0) && station.SideSpot(1), "there's a coaster in front of each");
                foreach (var stool in new[] { "ENV_Stool_L", "ENV_Stool_R" })
                {
                    var st = GameObject.Find(stool);
                    if (!st) continue;
                    var sb = st.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
                    Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
                    Expect(Vector2.Distance(Flat(a.Body.position), Flat(sb.center)) > sb.extents.x + 0.15f && Vector2.Distance(Flat(b.Body.position), Flat(sb.center)) > sb.extents.x + 0.15f,
                        $"neither stands inside {stool}");
                }
                Expect(a.Voice && b.Voice, "both have a voice");
                Expect(!a.GotGift && !b.GotGift && game.GiftWaiting(game.Party[0]) && game.GiftWaiting(game.Party[1]), "their gifts wait on the shelf until the player hands them over");
                Expect(a.Order?.Name == "Cozy Cup" && b.Order?.Name == "Golden Standard", "on the gift visit they order their usual drinks");
                var shelf = game.Shelf;
                var bell = shelf.OnShelf[game.Party[1]];
                var mallows = shelf.OnShelf[game.Party[0]];
                Vector3 bellHome = bell.transform.position;
                int tipA = a.Order.Tip, tipB = b.Order.Tip;
                // the wrong one: Vex's bell on Cloudy's coaster
                Expect(station.PlaceGift(bell, 1) && Vector3.Distance(bell.BottomWorld, station.SideSpot(0).position) < 0.02f, "a gift stands upright on a coaster");
                bool wrong = game.TryGiveGift(bell, 0, out string why);
                Expect(!wrong && !a.GotGift && game.GiftWaiting(game.Party[1]), $"Cloudy won't take Vex's bell ({why})");
                Expect(a.LastLine != null && a.LastLine.Contains("someone else"), $"...and says her wrong-gift line ({a.LastLine})");
                Physics.SyncTransforms();
                Expect(Vector3.Distance(bell.transform.position, bellHome) < 0.02f, "the bell goes back to its place on the shelf");
                // the right ones, both at once with the bell
                Expect(station.PlaceGift(mallows, 1) && station.PlaceGift(bell, 2), "the marshmallows on Cloudy's coaster, the bell on Vex's");
                station.Serve();
                Expect(a.GotGift && b.GotGift && a.GiftsReceived == 1 && !game.GiftWaiting(game.Party[0]) && !game.GiftWaiting(game.Party[1]), "ringing the bell gives both their gifts");
                Expect(a.Order.Tip == 2 * tipA && b.Order.Tip == 2 * tipB, $"...and they tip double for their drinks ({tipA}->{a.Order.Tip}, {tipB}->{b.Order.Tip})");
                Expect(a.LastLine != null && a.LastLine.Contains("marshmallows"), $"Cloudy says her thank-you ({a.LastLine})");
                Expect(shelf.OnShelf.Count == 3 && !shelf.OnShelf.ContainsKey(game.Party[0]), "the given gifts leave the shelf");
                bool wrongSide = game.TryServe(Make("Golden Standard"), 0, out _);
                Expect(!wrongSide || game.Seats[game.Party[1]].Order != null, "a drink on Cloudy's coaster goes to Cloudy, not Vex");
                bool okVex = game.TryServe(Make("Golden Standard"), 1, out _);
                Expect(okVex && b.Order == null && b.Bubble.Showing, "Vex's usual on his coaster goes to him, and he says his closing line");
                bool okCloudy = a.Order == null || game.TryServe(Make("Cozy Cup"), -1, out _);
                Expect(okCloudy && a.Order == null, "the middle coaster gives Cloudy her usual (the best match)");
                Expect(game.Phase == DrinkGame.Visit.Served, "once both are served they get ready to leave");
            });
            yield return (0.2f, "end day 4", () => game.EndDayNow());
            yield return (fade, "day break 4", () => Expect(Pressed(db.StoreButton), "the store opens"));
            yield return (0.2f, "store: Day 4", () =>
            {
                var giftNames = db.Shown.Select(i => db.Items[i]).Where(i => i.effect == DayBreak.Effect.Gift).Select(i => $"{i.name} for {game.Seats[i.forCustomer].DisplayName}").ToList();
                Expect(giftNames.Count == 4 && giftNames.Contains("Guitar pin for Sabre") && giftNames.Contains("Custom bass guitar for Razor")
                       && giftNames.Contains("Anime figurine for Sniper") && giftNames.Contains("Brass pocket compass for Apollo"),
                       $"the evening before Day 5 the store sells the four Day 5 gifts, and the Day 4 ones are gone ({string.Join(", ", giftNames)})");
                foreach (int i in db.Shown.ToList())
                    if (db.Items[i].name.Contains("bass") || db.Items[i].name.Contains("pin")) Expect(Pressed(db.BuyButton(i)), $"buy {db.Items[i].name}");
                for (int r = 0; r < db.Shown.Count; r++)
                    Expect(db.RowModel(r) == DayBreak.ModelKey(db.Items[db.Shown[r]]), $"store row {r + 1} spins its model ({db.RowModel(r)})");
                Expect(Pressed(db.StoreNextDayButton), "Next day from the store");
            });
            yield return (fade, "day 5", () =>
            {
                Expect(game.DayNumber == 5, "Day 5 starts");
                var keys = game.Shelf.OnShelf.Values.Select(g => g.Key).OrderBy(k => k).ToList();
                Expect(keys.SequenceEqual(new[] { "bass", "guitarpin" }), $"the shelf holds the two gifts bought; Day 4's ungiven ones are gone ({string.Join(", ", keys)})");
            });
            yield return WaitFor(0.5f, "day 5: valor", () => game.Phase == DrinkGame.Visit.AtBar && game.CurrentOrder != null, 30f, "Day 5's first customer orders");
            yield return (0.1f, "valor", () =>
            {
                if (game.CurrentOrder == null) return;
                var seat = game.Seats[game.Current];
                Expect(seat.DisplayName == "Valor" && seat.Visit?.Number == 1 && game.CurrentOrder.Name == "Orchard Lime", $"Day 5 opens with Valor's first visit (got {seat.DisplayName})");
                Expect(game.TryServe(Make("Orchard Lime"), out _), "Valor gets his Orchard Lime");
            });
            yield return WaitFor(0.5f, "day 5: the band", () => game.Party.Count == 3 && game.Party.All(i => game.Seats[i].Order != null), 60f,
                "then Sabre, Razor and Sniper come in together and all three order");
            yield return (0.1f, "three at once", () =>
            {
                if (game.Party.Count != 3) return;
                var band = game.Party.Select(i => game.Seats[i]).ToList();
                Expect(band.Select(c => c.DisplayName).SequenceEqual(new[] { "Sabre", "Razor", "Sniper" }) && band.Select(c => c.Slot).SequenceEqual(new[] { 0, 2, 1 }),
                    $"in serving order Sabre, Razor, Sniper: left, middle, right ({string.Join(", ", band.Select(c => c.DisplayName + " " + c.Slot))})");
                Expect(band.Select(c => c.Ticket).Distinct().Count() == 3, "each has their own ticket");
                Expect(band.All(c => !c.Companion) && band.All(c => c.Visit?.HasGift == true), "all three are on their gift visit");
                var xs = band.Select(c => c.Body.position.x).ToList();
                Expect(Mathf.Abs(xs[0] - xs[1]) > 0.45f && Mathf.Abs(xs[1] - xs[2]) > 0.45f, "they stand apart");
                var bass = game.Shelf.OnShelf[game.Party[1]];
                var pin = game.Shelf.OnShelf[game.Party[0]];
                Expect(!game.TryGiveGift(pin, 1, out _) && game.GiftWaiting(game.Party[0]), "Sniper hands back Sabre's guitar pin");
                Expect(band[2].LastLine != null && band[2].LastLine.Contains("mix-up"), $"...with his wrong-gift line ({band[2].LastLine})");
                Expect(game.TryGiveGift(bass, -1, out _) && band[1].GotGift, "the bass on the middle coaster goes to Razor");
                Expect(game.TryServe(Make(band[1].Order.Name), -1, out _) && band[1].Order == null, "a drink on the middle coaster goes to Razor in the middle");
                Expect(game.TryServe(Make(band[0].Order.Name), 0, out _) && game.TryServe(Make(band[2].Order.Name), 1, out _), "the side coasters serve Sabre and Sniper");
                Expect(game.Phase == DrinkGame.Visit.Served, "once all three are served they get ready to leave");
            });
            yield return WaitFor(0.5f, "day 5: apollo and valor", () => game.Party.Count == 2 && game.Party.All(i => game.Seats[i].Order != null), 80f,
                "Apollo comes back, with Valor trailing behind");
            yield return (0.1f, "valor again", () =>
            {
                if (game.Party.Count != 2) return;
                var a = game.Seats[game.Party[0]];
                var v = game.Seats[game.Party[1]];
                Expect(a.DisplayName == "Apollo" && v.DisplayName == "Valor" && v.Visit?.Number == 2 && v.Order?.Name == "Orchard Lime",
                    $"Apollo first, then Valor on his second visit of the day, the same drink again (got {a.DisplayName}, {v.DisplayName} visit {v.Visit?.Number})");
            });
        }

        /// <summary>A perfect serve of a catalogue drink.</summary>
        static ServedDrink Make(string recipe)
        {
            var r = Recipes.All.First(x => x.Name == recipe);
            return new ServedDrink { Stats = r.Stats, Method = r.Method, GlassVariant = r.GlassVariant, Cold = r.Cold, Color = r.Color };
        }

        /// <summary>The story files: read without problems, the right days, mood tags anywhere in a line.</summary>
        static void StoryChecks(DrinkGame game)
        {
            Expect(game.HasStory && game.Scripts.Count == 10 && game.StoryDays == 5, $"the ten story scripts are read ({game.Scripts.Count} scripts, {game.StoryDays} days)");
            Expect(game.StoryProblems.Count == 0, "the story files have no problems: " + string.Join("; ", game.StoryProblems));
            var problems = new List<string>();
            var schedule = StorySchedule.Build(game.Scripts, problems);
            string Day(int d) => string.Join(" | ", schedule.Days[d].Select(g => string.Join(" & ", g.Select(e => $"{e.Script.Name}{e.Visit + 1}"))));
            Expect(Day(0) == "Ember1 | Sabre1 | Vex1 & Cloudy1", "Day 1: Ember, Sabre, then Vex and Cloudy together, Vex served first (" + Day(0) + ")");
            Expect(Day(1) == "Apollo1 | Razor1 | Cloudy2 | Vex2 | Haon1 & Hajun1", "Day 2 follows the overview (" + Day(1) + ")");
            Expect(Day(2) == "Razor2 | Ember2 | Sabre2 & Sniper1 | Haon2 & Hajun2", "Day 3 follows the overview (" + Day(2) + ")");
            Expect(Day(3) == "Cloudy3 & Vex3 | Ember3 | Haon3 & Hajun3 | Sniper2 | Apollo2", "Day 4 follows the overview, Cloudy served first (" + Day(3) + ")");
            Expect(Day(4) == "Valor1 | Sabre3 & Razor3 & Sniper3 | Apollo3 & Valor2", "Day 5: Valor, the band of three, then Apollo with Valor again (" + Day(4) + ")");
            var sabre = game.Scripts.First(x => x.Name == "Sabre");
            Expect(sabre.Visits[0].Companions.SequenceEqual(new[] { "Razor", "Sniper" }), "on Day 1 Razor and Sniper come in with Sabre");
            Expect(game.Scripts.All(x => x.Usual != null), "everyone has a usual drink for their gift visit");
            Expect(game.Scripts.Count(x => x.GiftVisit != null) == 9 && game.Scripts.First(x => x.Name == "Razor").GiftVisit.GiftPrice == 60, "nine gifts; Razor's bass guitar is 60");
            var vex = game.Scripts.First(x => x.Name == "Vex");
            Expect(vex.Usual?.Name == "Golden Standard" && vex.Visits[2].GiftPrice == 40 && !string.IsNullOrEmpty(vex.Visits[2].Closing), "Vex: usual drink, closing line, gift price");
            Expect(game.Scripts.SelectMany(x => x.Visits).All(v => (v.Before + v.Closing + string.Concat(v.Options.Select(o => o.After))).IndexOf("Friday", StringComparison.OrdinalIgnoreCase) < 0),
                "the band's concert is on Thursday everywhere");
            Expect(vex.Visits[1].Options.Select(o => o.Label + ":" + o.Recipe.Name).SequenceEqual(new[] { "Bitter:Orange Tonic", "Sweet:Orchard Caramel" }), "Vex's choice: Bitter or Sweet");
            var ember = game.Scripts.First(x => x.Name == "Ember");
            Expect(ember.Mistakes.All(m => !string.IsNullOrEmpty(m)), "Ember has her mistake lines");
            var allLines = game.Scripts.SelectMany(x => x.Visits.SelectMany(v => new[] { v.Before, v.GiftBought, v.GiftDeclined, v.Closing }
                .Concat(v.Options.Select(o => o.After)))).Where(l => !string.IsNullOrEmpty(l)).ToList();
            var bubbles = allLines.SelectMany(DrinkGame.Sentences).Select(b => System.Text.RegularExpressions.Regex.Replace(b, @"<[^>]*>|\[[^\]]*\]", "").Trim()).ToList();
            int longest = bubbles.Max(b => b.Length);
            Expect(longest <= 110, $"every bubble is a sentence or so, never a wall of text (longest {longest} letters: \"{bubbles.First(b => b.Length == longest)}\")");
            var emberBubbles = DrinkGame.Sentences("[happy] Hayo, my name's Ember, and I'm the only spirit caster in town! [sparkle] I'm currently working on a spell. Isn't that awesome!? Anyway, I'd like something simple, yet sweet.");
            Expect(emberBubbles.Count == 3, $"a long line plays as several bubbles, short sentences paired ({string.Join(" | ", emberBubbles)})");
            Expect(DrinkGame.SentenceSeconds("Precisely!") < DrinkGame.SentenceSeconds("One shall not lower the bar simply because others are too afraid to reach it."), "a longer sentence shows longer");
            var tags = new List<(int at, Expression mood)>();
            string line = FaceExpressions.TakeTags("Hello! [shy] May I sit? [sad] Oh. [note] ok", tags);
            Expect(line == "Hello! May I sit? Oh. [note] ok" && tags.Count == 2 && tags[0].mood == Expression.Shy && tags[1].mood == Expression.Wince,
                $"mood tags come out of the middle of a line, [sad] is the wince ({line})");
            Expect(FaceExpressions.TryParseTag("surprised", out var e1) && e1 == Expression.Shocked && FaceExpressions.TryParseTag("shock", out var e2) && e2 == Expression.Shocked,
                "[shock] and [surprised] are the shocked face");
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
