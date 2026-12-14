using System.Collections;
using System.Collections.Generic;
using MoonlitTails.Drinks;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// The serve spots and their panel: put a finished glass on a coaster, use the end-of-drink stat adjustment
    /// (1 point for a mixed drink, 2 for a layered one), then ring the bell to hand it over.
    ///
    /// The middle coaster serves whoever the drink suits best. When two customers sit side by side, each has a coaster
    /// in front of them (the side coasters), so the player chooses who gets which drink; with nobody on that side a
    /// side coaster works like the middle one. One ring of the bell serves every filled glass on a coaster. The panel
    /// shows the glass put down last.
    ///
    /// The coasters catch glasses: let go of one close to or just above one and it stands up straight in the middle,
    /// pinned upright, until someone picks it up again. Without this a glass let go at an angle tips over.
    /// </summary>
    public class ServeStation : MonoBehaviour
    {
        [Header("Scene")]
        [Tooltip("The coaster: where glasses snap and are served (MK_ServeSpot in the bar).")]
        [SerializeField] Transform serveSpot;
        [Tooltip("The coasters in front of the two side-by-side spots (MK_ServeSpot_L and _R): drinks put there go to the customer sitting on that side.")]
        [SerializeField] Transform[] sideSpots = new Transform[2];
        [SerializeField] DrinkGame game;
        [Tooltip("Ringing it serves the glass on the coaster.")]
        [SerializeField] XRBaseInteractable bell;

        [Header("Panel")]
        [SerializeField] TMP_Text title;
        [SerializeField] TMP_Text info;
        [SerializeField] StatBarsView bars = new StatBarsView();

        [Header("Coaster")]
        [Tooltip("How close (m) to the middle of the coaster a glass on it counts as being served.")]
        public float radius = 0.15f;
        [Tooltip("How far (m, sideways) from the middle of the coaster a released glass still snaps onto it.")]
        public float snapRadius = 0.13f;
        [Tooltip("How high above the coaster (m) a released glass still snaps onto it.")]
        public float snapHeight = 0.3f;

        public Transform ServeSpot => serveSpot;
        /// <summary>The side coaster for side-by-side spot <paramref name="slot"/> (0 or 1), or null.</summary>
        public Transform SideSpot(int slot) => slot >= 0 && slot < sideSpots.Length ? sideSpots[slot] : null;
        public Transform Bell => bell ? bell.transform : null;
        /// <summary>The panel with the title, the taste bars and the buttons.</summary>
        public Transform Panel => panel;
        /// <summary>The glass standing on the middle coaster, or null.</summary>
        public DrinkContainer CoasterGlass => coasters.Count > 0 ? coasters[0].glass : null;
        /// <summary>The glass the panel is showing (the one put on a coaster last), or null.</summary>
        public DrinkContainer PanelGlass => glass;

        /// <summary>One coaster: where it is, who it serves (-1 = best match), and the glass pinned on it.</summary>
        sealed class Coaster
        {
            public Transform spot;
            public int slot;
            public DrinkContainer glass;
            public Rigidbody body;
            public RigidbodyConstraints constraintsBefore;
        }
        readonly List<Coaster> coasters = new List<Coaster>();

        static readonly List<ServeStation> active = new List<ServeStation>();

        /// <summary>True if <paramref name="g"/> is currently snapped onto any coaster.</summary>
        public static bool IsOnAnyCoaster(DrinkContainer g)
        {
            if (!g) return false;
            for (int i = 0; i < active.Count; i++)
                if (active[i])
                    foreach (var c in active[i].coasters) if (c.glass == g) return true;
            return false;
        }

        Transform panel;
        GiftItem gift;              // a gift on a coaster, shown when there's no glass
        DrinkContainer glass;       // the glass the panel shows (on or near a coaster, not held)
        DrinkContainer lastPut;     // the glass put on a coaster last
        readonly List<XRGrabInteractable> watched = new List<XRGrabInteractable>();
        bool bellHooked;
        int shownState = int.MinValue;   // what the panel shows, as a hash: it's redrawn only when this changes
        float serveCooldownUntil;
        string lastResult;
        bool lastResultOk;
        float lastResultUntil;

        const RigidbodyConstraints Pinned =
            RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ | RigidbodyConstraints.FreezeRotation;

        void OnEnable() { if (!active.Contains(this)) active.Add(this); HookBell(true); }
        void OnDisable() { active.Remove(this); HookBell(false); }

        void Start()
        {
            if (!serveSpot || !game || !title || !info)
            {
                Debug.LogError($"[Moonlit] {name}: ServeStation needs its serve spot, Drink Game, title and info set", this);
                enabled = false;
                return;
            }
            panel = title.transform.parent;
            coasters.Add(new Coaster { spot = serveSpot, slot = -1 });
            for (int i = 0; i < sideSpots.Length; i++)
                if (sideSpots[i]) coasters.Add(new Coaster { spot = sideSpots[i], slot = i });
            HookBell(true);
            foreach (var c in DrinkContainer.All)
            {
                if (!c.IsGlass || !c.TryGetComponent<XRGrabInteractable>(out var grab)) continue;
                grab.selectEntered.AddListener(OnGlassGrabbed);
                grab.selectExited.AddListener(OnGlassReleased);
                watched.Add(grab);
            }
        }

        void OnDestroy()
        {
            foreach (var grab in watched)
            {
                if (!grab) continue;
                grab.selectEntered.RemoveListener(OnGlassGrabbed);
                grab.selectExited.RemoveListener(OnGlassReleased);
            }
            watched.Clear();
        }

        void HookBell(bool on)
        {
            if (!bell || on == bellHooked) return;
            bellHooked = on;
            if (on) bell.selectEntered.AddListener(OnBellRung); else bell.selectEntered.RemoveListener(OnBellRung);
            // the far ray (aim and pinch from across the bar) must not ring the bell by accident: only a hand or
            // controller within reach of it can hover or press it
            bellHoverFilter ??= new XRHoverFilterDelegate((i, _) => WithinBellReach(i.transform.position));
            bellSelectFilter ??= new XRSelectFilterDelegate((i, _) => WithinBellReach(i.transform.position));
            if (on) { bell.hoverFilters.Add(bellHoverFilter); bell.selectFilters.Add(bellSelectFilter); }
            else { bell.hoverFilters.Remove(bellHoverFilter); bell.selectFilters.Remove(bellSelectFilter); }
        }

        public const float BellReach = 0.3f;
        XRHoverFilterDelegate bellHoverFilter;
        XRSelectFilterDelegate bellSelectFilter;

        /// <summary>True when the interactor is close enough to the bell to ring it with a hand.</summary>
        public bool WithinBellReach(Vector3 handAt)
        {
            if (!bell) return false;
            float best = float.MaxValue;
            foreach (var c in bell.colliders)
                if (c && c.enabled) best = Mathf.Min(best, Vector3.Distance(handAt, c.ClosestPoint(handAt)));
            if (best == float.MaxValue) best = Vector3.Distance(handAt, bell.transform.position);
            return best <= BellReach;
        }

        void OnBellRung(SelectEnterEventArgs _) => Serve();

        // ------------------------------------------------------------------ the panel
        void Update()
        {
            if (lastResult != null && Time.time >= lastResultUntil) lastResult = null;
            glass = FindGlass();
            gift = glass ? null : FindGift();
            int state = PanelState() * 31 + (gift ? gift.GetInstanceID() : 0);
            if (state == shownState) return;
            shownState = state;
            string day = game.DayNumber > 0 ? $"{GameVisuals.MoonIcon}{game.DayNumber}   " : "";
            string wallet = $"{day}{GameVisuals.CoinIcon}{game.Money}   {GameVisuals.GlassIcon}{game.ServedCount}";
            if (!glass)
            {
                title.text = wallet;
                if (lastResult != null)
                {
                    string hex = lastResultOk ? "#8CF299" : "#FF8C80";
                    info.text = $"<color={hex}><b>{lastResult}</b></color>";
                }
                else if (gift)
                {
                    string forWho = gift.ForSeat >= 0 && gift.ForSeat < game.Seats.Count ? GameVisuals.Named(game.Seats[gift.ForSeat].Profile) : "someone";
                    info.text = $"<color=#FFB3C7><b>{gift.GiftName}</b></color> for {forWho}\n<size=80%>ring the bell to give it</size>";
                }
                else
                {
                    string waiting = WaitingFor();
                    string orderHint = waiting.Length > 0 ? waiting : "Put a glass on the coaster";
                    info.text = $"{orderHint}\n<size=80%>Recipes: the catalogue behind you</size>";
                }
                bars.Show(Taste.Zero, "");
                return;
            }
            title.text = $"<b>{glass.variant}</b> <size=70%>{(glass.IsEmpty ? "empty" : glass.Method.ToString())}</size>  ·  {wallet}";
            string extras = (glass.Cold ? "Cold" : "not cold") + " · " + (glass.Garnish ? glass.Garnish.color + " garnish" : "no garnish");
            if (lastResult != null && !lastResultOk)
                info.text = $"<color=#FF8C80><b>{lastResult}</b></color>";
            else
                info.text = $"{extras}\n<size=80%>Adjustment left: {glass.AdjustmentLeft} · ring the bell to serve</size>";
            bars.Show(glass.FinalStats, "");
        }

        /// <summary>The drinks the customers at the bar are waiting for, one line each ("A or B" on a choice).</summary>
        string WaitingFor()
        {
            var lines = new List<string>();
            foreach (int i in game.Party)
            {
                var c = game.Seats[i];
                if (c.Order == null) continue;
                var names = new List<string>();
                foreach (var o in c.Orders) if (!string.IsNullOrEmpty(o.Name)) names.Add($"<b>{o.Name}</b>");
                if (names.Count == 0) continue;
                string who = game.Party.Count > 1 ? $"{c.DisplayName}: " : "";
                lines.Add($"<color=#FFE699>{who}{string.Join(" or ", names)}</color>  {GameVisuals.CoinIcon}{c.Order.Tip}");
            }
            return string.Join("\n", lines);
        }

        int PanelState()
        {
            int orders = 0;
            foreach (int i in game.Party) if (game.Seats[i].Order != null) orders = orders * 31 + game.Seats[i].Order.GetHashCode();
            if (!glass) return System.HashCode.Combine(game.DayNumber, game.ServedCount, game.Money, lastResult, lastResultOk, orders);
            var s = glass.FinalStats;
            int flags = (glass.IsEmpty ? 1 : 0) | (glass.Cold ? 2 : 0) | ((int)glass.Method << 2);
            var h = new System.HashCode();
            h.Add(glass.GetInstanceID());
            h.Add(flags);
            h.Add(glass.Garnish ? glass.Garnish.color : null);
            h.Add(s.Bitter);
            h.Add(s.Sweet);
            h.Add(s.Sour);
            h.Add(glass.AdjustmentLeft);
            h.Add(game.Money);
            h.Add(lastResult);
            return h.ToHashCode();
        }

        /// <summary>The glass the panel shows: the one put down last if it's still on a coaster, else any glass on one.</summary>
        DrinkContainer FindGlass()
        {
            if (lastPut && !lastPut.IsHeld && CoasterOf(lastPut) != null) return lastPut;
            foreach (var c in coasters)
            {
                var g = FindGlass(c.spot);
                if (g) return g;
            }
            return null;
        }

        /// <summary>A gift standing on any coaster, or null.</summary>
        GiftItem FindGift()
        {
            foreach (var c in coasters)
            {
                var g = FindGift(c.spot);
                if (g) return g;
            }
            return null;
        }

        /// <summary>The gift standing on (or right next to) this coaster, not held, or null.</summary>
        GiftItem FindGift(Transform spot)
        {
            GiftItem best = null; float bestD = radius;
            foreach (var g in GiftItem.All)
            {
                if (!g || g.IsHeld) continue;
                Vector3 d = g.BottomWorld - spot.position;
                if (Mathf.Abs(d.y) > 0.2f) continue;
                d.y = 0;
                if (d.magnitude < bestD) { bestD = d.magnitude; best = g; }
            }
            return best;
        }

        /// <summary>
        /// Stands a gift let go close to or just above a coaster upright in its middle (a gift isn't pinned like a glass:
        /// its weight sits low). False if it's over none, or a glass or another gift is already there.
        /// </summary>
        public bool TrySnapGift(GiftItem g)
        {
            if (!g || g.IsHeld || coasters.Count == 0) return false;
            foreach (var c in coasters)
            {
                Vector3 p = c.spot.position, bottom = g.BottomWorld;
                float low = bottom.y - p.y;
                if (low < -0.05f || low > snapHeight) continue;
                Vector3 d = bottom - p; d.y = 0;
                if (d.magnitude >= snapRadius) continue;
                if (FindGlass(c.spot)) return false;
                var other = FindGift(c.spot);
                if (other && other != g) return false;
                return PlaceGift(g, c.spot);
            }
            return false;
        }

        /// <summary>Stands a gift upright in the middle of a coaster (0 = the middle one, then the side ones). For tests.</summary>
        public bool PlaceGift(GiftItem g, int coaster) => g && coaster >= 0 && coaster < coasters.Count && PlaceGift(g, coasters[coaster].spot);

        bool PlaceGift(GiftItem g, Transform spot)
        {
            var t = g.transform;
            Quaternion r = Quaternion.Euler(0f, t.eulerAngles.y, 0f);
            t.rotation = r;
            Vector3 bottom = g.BottomWorld, p = spot.position;
            Vector3 pos = t.position + new Vector3(p.x - bottom.x, p.y - bottom.y + 0.001f, p.z - bottom.z);
            t.position = pos;
            if (g.Body)
            {
                g.Body.position = pos; g.Body.rotation = r;
                if (!g.Body.isKinematic) { g.Body.linearVelocity = Vector3.zero; g.Body.angularVelocity = Vector3.zero; }
            }
            Physics.SyncTransforms();
            return true;
        }

        /// <summary>The glass standing on (or right next to) this coaster, not held, or null.</summary>
        DrinkContainer FindGlass(Transform spot)
        {
            DrinkContainer best = null; float bestD = radius;
            foreach (var c in DrinkContainer.All)
            {
                if (!c.IsGlass || c.IsHeld) continue;
                Vector3 d = c.transform.position - spot.position;
                if (Mathf.Abs(d.y) > 0.2f) continue;
                d.y = 0;
                if (d.magnitude < bestD) { bestD = d.magnitude; best = c; }
            }
            return best;
        }

        /// <summary>The coaster a glass stands on (within the serving radius), or null.</summary>
        Coaster CoasterOf(DrinkContainer g)
        {
            foreach (var c in coasters)
            {
                Vector3 d = g.transform.position - c.spot.position;
                if (Mathf.Abs(d.y) > 0.2f) continue;
                d.y = 0;
                if (d.magnitude < radius) return c;
            }
            return null;
        }

        // UnityEvent targets for the panel's buttons (one int each: +1 or -1)
        public void AdjustBitter(int delta) => Adjust(new Taste(delta, 0, 0));
        public void AdjustSweet(int delta) => Adjust(new Taste(0, delta, 0));
        public void AdjustSour(int delta) => Adjust(new Taste(0, 0, delta));

        void Adjust(Taste d)
        {
            if (!glass) { BarAudio.PlayError(); return; }
            if (glass.TryAdjust(d, out var msg))
            {
                BarAudio.PlayClick();
            }
            else
            {
                BarAudio.PlayError();
                if (msg != null) glass.Label.Flash(msg, GameVisuals.Bad);
            }
        }

        /// <summary>Hands every filled glass on a coaster to the customers. Ringing the bell calls this.</summary>
        public void Serve()
        {
            // not while switched off (Start does that when a reference is missing); one ring = one serve, even if two inputs fire
            if (!isActiveAndEnabled || Time.time < serveCooldownUntil) return;
            serveCooldownUntil = Time.time + 0.5f;
            BarAudio.PlayBell();
            if (game) game.BellRinging();
            // the side coasters first, so each customer there gets theirs before the middle one goes to the best match
            var served = new List<(DrinkContainer glass, int slot)>();
            var given = new List<(GiftItem gift, int slot)>();
            for (int k = coasters.Count - 1; k >= 0; k--)
            {
                var g = FindGlass(coasters[k].spot);
                if (g && !g.IsEmpty && !served.Exists(p => p.glass == g)) served.Add((g, coasters[k].slot));
                var present = FindGift(coasters[k].spot);
                if (present && !given.Exists(p => p.gift == present)) given.Add((present, coasters[k].slot));
            }
            if (served.Count == 0 && given.Count == 0)
            {
                BarAudio.PlayError();
                info.text = "Put a filled glass (or a gift) on the coaster first";   // stays until what the panel shows changes
                if (game) game.BellRung(false);
                return;
            }
            bool anyOk = false, anyRefused = false;
            var summaries = new List<string>();
            // gifts first: a customer who gets theirs before the drink tips double on it and says their closing line
            foreach (var (present, slot) in given)
            {
                bool ok = game.TryGiveGift(present, slot, out string summary);
                anyOk |= ok;
                anyRefused |= !ok;
                summaries.Add(summary);
            }
            foreach (var (g, slot) in served)
            {
                bool ok = game.TryServe(g.ToServed(), slot, out string summary);
                anyOk |= ok;
                anyRefused |= !ok;
                summaries.Add(summary);
                g.Label.Flash(summary, ok ? GameVisuals.Good : GameVisuals.Bad);
                if (ok) g.ServedAndReturned();
            }
            if (anyOk) BarAudio.PlaySuccess();
            if (anyRefused) BarAudio.PlayError();
            lastResult = string.Join("\n", summaries);
            lastResultOk = !anyRefused;
            lastResultUntil = Time.time + 7f;
            shownState = int.MinValue;
            glass = FindGlass();
            if (game) game.BellRung(true);
        }

        // ------------------------------------------------------------------ the coaster
        void OnGlassGrabbed(SelectEnterEventArgs args)
        {
            foreach (var c in coasters)
                if (c.glass && args.interactableObject.transform == c.glass.transform) Release(c);
        }

        void OnGlassReleased(SelectExitEventArgs args)
        {
            // a cancelled release (e.g. the reset button taking the glass away) isn't the player putting it down
            if (args.isCanceled) return;
            var g = args.interactableObject.transform.GetComponent<DrinkContainer>();   // only glasses are watched
            if (g && InReach(g)) StartCoroutine(SnapAfterRelease(g));
        }

        /// <summary>Is the glass close enough to a coaster to snap onto it?</summary>
        public bool InReach(DrinkContainer g) => Reach(g) != null;

        Coaster Reach(DrinkContainer g)
        {
            foreach (var c in coasters)
            {
                Vector3 p = c.spot.position;
                float low = Mathf.Min(g.BottomWorld.y, g.CenterWorld.y) - p.y;
                if (low < -0.05f || low > snapHeight) continue;
                Vector3 d = g.CenterWorld - p; d.y = 0;
                if (d.magnitude < snapRadius) return c;
            }
            return null;
        }

        IEnumerator SnapAfterRelease(DrinkContainer g)
        {
            // XRI applies the throw in LateUpdate after the release: snap on the next physics step, so it can't knock it off
            yield return new WaitForFixedUpdate();
            if (g && !g.IsHeld) TrySnap(g);
        }

        /// <summary>Stand the glass upright in the middle of the coaster it's over. False if it's over none, or another glass is there.</summary>
        public bool TrySnap(DrinkContainer g)
        {
            var c = Reach(g);
            return c != null && TrySnap(g, c);
        }

        /// <summary>Stand the glass upright in the middle of a coaster (0 = the middle one, then the side ones). For tests and the demo.</summary>
        public bool TrySnap(DrinkContainer g, int coaster) => coaster >= 0 && coaster < coasters.Count && TrySnap(g, coasters[coaster]);

        bool TrySnap(DrinkContainer g, Coaster coaster)
        {
            if (coaster.glass && coaster.glass != g)
            {
                if (OnCoaster(coaster.glass, coaster)) return false;
                Release(coaster);
            }
            foreach (var other in coasters) if (other != coaster && other.glass == g) Release(other);

            var t = g.transform;
            Quaternion r = Quaternion.FromToRotation(g.UpWorld, Vector3.up) * t.rotation;
            t.rotation = r;
            Vector3 mid = g.CenterWorld, p = coaster.spot.position;
            Vector3 pos = t.position + new Vector3(p.x - mid.x, p.y - g.BottomWorld.y + 0.001f, p.z - mid.z);
            t.position = pos;

            if (t.TryGetComponent(out Rigidbody body))
            {
                // teleport the body too: with interpolation on, moving only the transform gets overwritten
                body.position = pos; body.rotation = r;
                if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
                // pinned sideways and upright so it can't be knocked over; it can still be lifted off
                if (coaster.glass != g) coaster.constraintsBefore = body.constraints;
                body.constraints = Pinned;
            }
            if (coaster.glass != g) BarAudio.PlayGlassSnap(p);
            coaster.glass = g;
            coaster.body = body;
            lastPut = g;
            Physics.SyncTransforms();
            return true;
        }

        static bool OnCoaster(DrinkContainer g, Coaster c)
        {
            if (!g || g.IsHeld) return false;   // it can be destroyed while it stands here
            Vector3 d = g.CenterWorld - c.spot.position; d.y = 0;
            return d.magnitude < 0.03f && Mathf.Abs(g.BottomWorld.y - c.spot.position.y) < 0.05f;
        }

        static void Release(Coaster c)
        {
            if (c.body) c.body.constraints = c.constraintsBefore;
            c.glass = null;
            c.body = null;
        }

        void FixedUpdate()
        {
            // picked up, sent home by a reset, or returned after serving: let it go
            foreach (var c in coasters)
                if (c.glass != null && !OnCoaster(c.glass, c)) Release(c);
        }
    }
}
