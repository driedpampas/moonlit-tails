using System;
using System.Collections.Generic;
using System.Linq;
using MoonlitTails.Drinks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using VRCharacters;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// The night at the bar: the customers and their orders (shown on a ticket on the ticket rail, a speech
    /// bubble over each customer, the check when a drink is served), the reset button, and putting props back when
    /// they leave the bar.
    ///
    /// The game runs in days. Each day the customers listed for it come one at a time, in that order: one walks in
    /// from the door to the bar, orders one of that day's drinks, and waits until they get a drink they'll take. Then
    /// they pay, tell the next line of their story, walk out, and the next one comes in. After the last one everything
    /// fades to black and the Day Break screen shows the day's coins and drinks, with a store for gifts, until the player
    /// picks Next day (the last day repeats). Without a Day Break screen, a card shows for a few seconds instead.
    /// With no days set, customers come in a random order and order any drink.
    /// Only the customer in the bar is switched on, so the others cost nothing to draw or animate.
    ///
    /// It lives on the "Drink Game" object in the scene; the customers, their tickets, the serve panel and the reset
    /// button are set on it in the Inspector. The props carry their own gameplay components, set in their prefabs.
    /// </summary>
    public class DrinkGame : MonoBehaviour
    {
        /// <summary>A customer: who they are, their character model, and which ticket on the rail is theirs.</summary>
        [Serializable]
        public class Seat
        {
            public CustomerProfile profile;
            [Tooltip("The character model.")] public Transform body;
            [Tooltip("The ticket on the rail that shows their order. Customers can share one: it is blank unless they have an order.")] public Transform ticketSpot;
        }

        /// <summary>A customer during play. Read it from tools; change it only through DrinkGame's methods.</summary>
        public sealed class SeatState
        {
            public CustomerProfile Profile { get; internal set; }
            public string DisplayName => Profile.displayName;
            public Transform Body { get; internal set; }
            public Transform TicketSpot { get; internal set; }
            public FloatingLabel Bubble { get; internal set; }
            /// <summary>Their eye expressions, or null if the character model has none.</summary>
            public FaceExpressions Face { get; internal set; }
            public FloatingLabel Ticket { get; internal set; }
            public DrinkOrder Order { get; internal set; }
            public int StoryIndex { get; internal set; }
            public bool Missed { get; internal set; }
            /// <summary>Waved at (and waved back) this visit.</summary>
            public bool WavedThisVisit { get; internal set; }
            /// <summary>What they said when they ordered, so a wave hello can keep it on screen.</summary>
            internal string OrderLine;
            /// <summary>Gifts they've been given so far.</summary>
            public int GiftsReceived { get; internal set; }
        }

        /// <summary>One day: who comes in, in order.</summary>
        [Serializable]
        public class Day
        {
            [Tooltip("The customers who come in this day, in this order (their numbers in the Customers list, from 0).")]
            public int[] customers = new int[0];
        }

        /// <summary>Where the customer whose turn it is has got to. DayOver: the day's card is showing.</summary>
        public enum Visit { Away, WalkingIn, AtBar, Served, WalkingOut, DayOver }

        [Header("Customers")]
        [Tooltip("The customers. Who comes in when is set in Days below.")]
        [SerializeField] List<Seat> seats = new List<Seat>();
        [Tooltip("The way in, from the door to the spot at the bar. Customers leave the same way back.")]
        [SerializeField] Transform[] walkPath = new Transform[0];
        [Tooltip("Metres per second.")]
        public float walkSpeed = 1.2f;
        [Tooltip("How high (m) a walking customer bobs, and how many bobs per metre.")]
        public float hopHeight = 0.04f;
        public float hopsPerMetre = 2.5f;
        [Tooltip("Seconds a served customer stays to say their line before they leave.")]
        public float leaveDelay = 5f;
        [Tooltip("Seconds between one customer leaving and the next one coming in.")]
        public float nextCustomerDelay = 2f;

        [Header("Days")]
        [Tooltip("One entry per day, in order. Each day's customers order that day's drinks from the recipe list (Day 1, Day 2…). After the last day, it repeats. Empty = a random customer each time, ordering any drink.")]
        [SerializeField] List<Day> days = new List<Day>();
        [Tooltip("The pause between days: black, the day's takings, the store, and Next day. Empty = a card shows for Day Break seconds and the next day starts by itself.")]
        [SerializeField] DayBreak dayBreakScreen;
        [Tooltip("Seconds the end-of-day card shows before the next day starts (only without a Day Break screen).")]
        public float dayBreak = 6f;

        [Header("Money")]
        [Tooltip("Each order's tip is random between Min and Max. Pay Percent is how much of it a drink with 0, 1, 2… penalty points pays; with more the customer refuses it.")]
        [SerializeField] PayRules pay = new PayRules();

        [Header("Scene")]
        [SerializeField] ServeStation serve;
        [Tooltip("Where the player stands (MK_PlayerStart).")]
        [SerializeField] Transform playerSpot;
        [Tooltip("Waving at a customer: an empty hand raised to head height, swinging side to side. They smile and say hi, once a visit.")]
        [SerializeField] WaveDetector wave = new WaveDetector();
        [SerializeField] string[] waveHellos = { "Hi!", "Oh, hi!", "Hey there!" };
        [SerializeField] IceScoop iceScoop;
        [Tooltip("Pressing it puts every prop back where it started.")]
        [SerializeField] XRBaseInteractable resetButton;
        [Tooltip("The rules written on the chalkboard.")]
        [SerializeField] Transform menuBoardText;
        [Tooltip("Editor/dev shortcut: R on the keyboard resets the props too.")]
        [SerializeField] bool keyboardReset = true;

        public IReadOnlyList<SeatState> Seats => states;
        public int ServedCount { get; private set; }
        /// <summary>Coins earned so far, over all days.</summary>
        public int Money { get; private set; }
        /// <summary>The day being played, from 1 (0 when no days are set).</summary>
        public int DayNumber => days.Count > 0 ? dayIndex + 1 : 0;
        /// <summary>The day after this one (the last day repeats).</summary>
        public int NextDayNumber => days.Count > 0 ? Mathf.Min(dayIndex + 1, days.Count - 1) + 1 : 0;
        public DayBreak DayBreakScreen => dayBreakScreen;
        /// <summary>Extra coins on every drink served (the store's tip jar).</summary>
        public int TipBonus { get; private set; }
        public int DayCoins { get; private set; }
        public int DayServed { get; private set; }
        public PayRules Pay => pay;
        /// <summary>The customer in the bar (an index into <see cref="Seats"/>), or -1 between customers.</summary>
        public int Current { get; private set; } = -1;
        public DrinkOrder CurrentOrder => Current >= 0 && Current < states.Count ? states[Current].Order : null;
        public Visit Phase { get; private set; }
        public ServeStation Station => serve;
        public Transform PlayerSpot => playerSpot;
        public WaveDetector Wave => wave;
        public IceScoop IceScoop => iceScoop;
        public Transform MenuBoardText => menuBoardText;
        public Transform ResetButtonObject => resetButton ? resetButton.transform : null;

        readonly List<SeatState> states = new List<SeatState>();
        readonly List<CustomerProfile> runtimeProfiles = new List<CustomerProfile>();
        IReadOnlyList<GlassVariant> glasses = new GlassVariant[0];
        IReadOnlyList<string> garnishColors = new string[0];
        System.Random rng;
        bool ordersEnabled, resetHooked;
        int lastCustomer = -1, pathIndex, dayIndex, visitIndex;
        float phaseUntil, walked;
        readonly HashSet<string> orderedToday = new HashSet<string>();
        readonly Dictionary<int, (string name, string thanks)> gifts = new Dictionary<int, (string, string)>();
        FloatingLabel dayCard;

        // ------------------------------------------------------------------ start
        void Start()
        {
            rng = new System.Random();
            glasses = FindObjectsByType<DrinkContainer>(FindObjectsSortMode.None).Where(c => c.IsGlass && !string.IsNullOrEmpty(c.variant))
                .GroupBy(c => c.variant).Select(g => new GlassVariant(g.Key, g.First().length)).OrderBy(g => g.Name).ToList();
            garnishColors = FindObjectsByType<Garnish>(FindObjectsSortMode.None).Where(g => !string.IsNullOrEmpty(g.color))
                .Select(g => g.color).Distinct().OrderBy(c => c).ToList();

            ordersEnabled = true;
            if (!serve) { Debug.LogError($"[Moonlit] {name}: no ServeStation set, so drinks can't be served", this); ordersEnabled = false; }
            if (seats.Count == 0) { Debug.LogError($"[Moonlit] {name}: no customer seats set", this); ordersEnabled = false; }
            if (glasses.Count == 0) { Debug.LogError($"[Moonlit] {name}: no glasses in the scene, so customers can't order", this); ordersEnabled = false; }
            if (walkPath.Length < 2 || walkPath.Any(p => !p)) { Debug.LogError($"[Moonlit] {name}: the walk path needs at least a door and a bar spot", this); ordersEnabled = false; }
            for (int d = 0; d < days.Count; d++)
                if (days[d].customers.Length == 0 || days[d].customers.Any(i => i < 0 || i >= seats.Count))
                { Debug.LogError($"[Moonlit] {name}: Day {d + 1} needs customers, each a number from 0 to {seats.Count - 1}", this); ordersEnabled = false; }

            var tickets = new Dictionary<Transform, FloatingLabel>();
            foreach (var seat in seats)
            {
                if (!seat.body) continue;
                var profile = seat.profile;
                if (!profile) { profile = CustomerProfile.Fallback(seat.body.name); runtimeProfiles.Add(profile); }
                var s = new SeatState { Profile = profile, Body = seat.body, TicketSpot = seat.ticketSpot,
                                        Face = seat.body.GetComponentInChildren<FaceExpressions>(true) };
                s.Bubble = FloatingLabel.Create(seat.body, HeadHeight(seat.body) + 0.24f, 0.48f);
                s.Bubble.ConfigureDialogueBubble(0.48f, 1.05f);
                if (seat.ticketSpot)
                {
                    if (!tickets.TryGetValue(seat.ticketSpot, out var ticket))
                        tickets[seat.ticketSpot] = ticket = FloatingLabel.Create(seat.ticketSpot, 0.06f, 0.2f);
                    s.Ticket = ticket;
                }
                states.Add(s);
                ShowTicket(states.Count - 1);
                if (ordersEnabled) seat.body.gameObject.SetActive(false);   // away until it's their turn
            }
            phaseUntil = Time.time + nextCustomerDelay;
            if (walkPath.Length > 0 && walkPath[walkPath.Length - 1])
                dayCard = FloatingLabel.Create(walkPath[walkPath.Length - 1], 1.25f, 0.8f);
            HookReset(true);

            Debug.Log($"[Moonlit] DrinkGame ready: {FindObjectsByType<IngredientSource>(FindObjectsSortMode.None).Length} ingredient props, " +
                      $"{DrinkContainer.All.Count(c => c.IsGlass)} glasses, {FindObjectsByType<Garnish>(FindObjectsSortMode.None).Length} garnishes, " +
                      $"{states.Count} customers.");
        }

        void OnEnable() { HookReset(true); Mishaps.Happened += OnMishap; }
        void OnDisable() { HookReset(false); Mishaps.Happened -= OnMishap; }

        void OnDestroy()
        {
            foreach (var p in runtimeProfiles) if (p) Destroy(p);
            runtimeProfiles.Clear();
        }

        void HookReset(bool on)
        {
            if (!resetButton || on == resetHooked) return;
            resetHooked = on;
            if (on) resetButton.selectEntered.AddListener(OnResetPressed); else resetButton.selectEntered.RemoveListener(OnResetPressed);
        }

        void OnResetPressed(SelectEnterEventArgs _) => ResetAllProps();

        int lastResetAudioFrame = -1;

        /// <summary>Every prop back where it started, including ones in a hand or behind the bar. Contents stay.</summary>
        public void ResetAllProps()
        {
            if (lastResetAudioFrame != Time.frameCount)
            {
                lastResetAudioFrame = Time.frameCount;
                BarAudio.PlayError();
            }
            PropRespawn.ResetAll();
        }

        static float HeadHeight(Transform body)
        {
            float top = 1f;
            foreach (var r in body.GetComponentsInChildren<Renderer>())
                top = Mathf.Max(top, r.bounds.max.y - body.position.y);
            return top;
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (keyboardReset && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ResetAllProps();
            for (int i = 0; i < PropRespawn.All.Count; i++)
            {
                PropRespawn.All[i].CheckLost();
                PropRespawn.All[i].UpdateHomeRing();
            }

            if (!ordersEnabled || states.Count == 0) return;
            WatchForWave();
            switch (Phase)
            {
                case Visit.Away: if (Time.time >= phaseUntil) ComeIn(); break;
                case Visit.WalkingIn: if (Walk(+1)) Order(); break;
                case Visit.Served: if (Time.time >= phaseUntil) { Phase = Visit.WalkingOut; pathIndex = walkPath.Length - 2; } break;
                case Visit.WalkingOut: if (Walk(-1)) GoAway(); break;
                case Visit.DayOver: if (!dayBreakScreen && Time.time >= phaseUntil) NextDay(); break;
            }
        }

        // ------------------------------------------------------------------ days
        void EndDay()
        {
            Phase = Visit.DayOver;
            if (dayBreakScreen) { dayBreakScreen.Open(this); return; }
            phaseUntil = Time.time + dayBreak;
            if (dayCard) dayCard.Flash($"<b>Day {DayNumber} done</b>\n{GameVisuals.CoinIcon} {DayCoins}    {GameVisuals.GlassIcon} {DayServed}", GameVisuals.Ink, dayBreak);
        }

        /// <summary>Starts the next day if this one is over. The Day Break screen calls it from Next day.</summary>
        public void BeginNextDay()
        {
            if (Phase == Visit.DayOver) NextDay();
        }

        /// <summary>Ends the day now: the customer in the bar (if any) leaves without their drink. For tests and the demo.</summary>
        public void EndDayNow()
        {
            if (days.Count == 0 || Phase == Visit.DayOver) return;
            if (Current >= 0)
            {
                var c = states[Current];
                c.Bubble.Flash("", GameVisuals.Ink, 0f);
                c.Order = null;
                ShowTicket(Current);
                c.Body.gameObject.SetActive(false);
                Current = -1;
            }
            visitIndex = days[dayIndex].customers.Length;
            EndDay();
        }

        // ------------------------------------------------------------------ the store
        /// <summary>Takes coins from the purse. False (and nothing taken) if there aren't enough.</summary>
        public bool Spend(int coins)
        {
            if (coins < 0 || coins > Money) return false;
            Money -= coins;
            return true;
        }

        /// <summary>Is there a gift waiting for this customer's next visit?</summary>
        public bool GiftWaiting(int seat) => gifts.ContainsKey(seat);

        /// <summary>A gift for a customer: on their next visit they say <paramref name="thanks"/> and tip double for that drink.</summary>
        public void WrapGift(int seat, string giftName, string thanks)
        {
            if (seat >= 0 && seat < states.Count) gifts[seat] = (giftName, thanks);
        }

        public void AddTipBonus(int coins) => TipBonus += Mathf.Max(0, coins);

        void NextDay()
        {
            dayIndex = Mathf.Min(dayIndex + 1, days.Count - 1);   // the last day repeats
            visitIndex = 0;
            DayCoins = DayServed = 0;
            orderedToday.Clear();
            Phase = Visit.Away;
            phaseUntil = Time.time + nextCustomerDelay;
        }

        // ------------------------------------------------------------------ a customer's visit
        void ComeIn()
        {
            if (days.Count > 0)
            {
                if (visitIndex == 0 && dayCard) dayCard.Flash($"{GameVisuals.MoonIcon} <b>Day {DayNumber}</b>", GameVisuals.Ink, 3f);
                Current = days[dayIndex].customers[visitIndex];
            }
            else
                do Current = rng.Next(states.Count); while (Current == lastCustomer && states.Count > 1);
            lastCustomer = Current;
            var body = states[Current].Body;
            body.SetPositionAndRotation(walkPath[0].position, Quaternion.LookRotation(Flat(walkPath[1].position - walkPath[0].position)));
            body.gameObject.SetActive(true);
            pathIndex = 1;
            walked = 0f;
            states[Current].WavedThisVisit = false;
            states[Current].OrderLine = null;
            wave.Restart();
            Phase = Visit.WalkingIn;
        }

        /// <summary>Moves the customer along the walk path, bobbing. True once they're past its end (+1) or its start (-1).</summary>
        bool Walk(int direction)
        {
            var body = states[Current].Body;
            Vector3 target = walkPath[pathIndex].position;
            Vector3 at = body.position; at.y = target.y;
            Vector3 to = target - at;
            float step = walkSpeed * Time.deltaTime;
            if (to.magnitude <= step) { at = target; pathIndex += direction; }
            else
            {
                at += to.normalized * step;
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(Flat(to)), 360f * Time.deltaTime);
            }
            walked += step;
            bool done = pathIndex < 0 || pathIndex >= walkPath.Length;
            float hop = done ? 0f : Mathf.Abs(Mathf.Sin(walked * hopsPerMetre * Mathf.PI)) * hopHeight;
            body.position = at + Vector3.up * hop;
            return done;
        }

        void Order()
        {
            var c = states[Current];
            if (playerSpot) c.Body.rotation = Quaternion.LookRotation(Flat(playerSpot.position - c.Body.position));
            Phase = Visit.AtBar;
            var settings = new OrderGenerator.Settings { Day = DayNumber, Exclude = orderedToday };
            if (!OrderGenerator.TryGenerate(rng, glasses, garnishColors, out var order, settings)) return;
            if (!string.IsNullOrEmpty(order.Name)) orderedToday.Add(order.Name);
            order.Tip = pay.RollTip(rng);
            string hello = FaceExpressions.TakeTag(Pick(c.Profile.greetings), out var mood);
            if (mood.HasValue) Face(Current, mood.Value, StoryMoodSeconds);
            if (gifts.TryGetValue(Current, out var gift))
            {
                Face(Current, Expression.Sparkle, 3.5f);
                gifts.Remove(Current);
                c.GiftsReceived++;
                order.Tip *= 2;
                hello = $"<color=#FFB3C7>{gift.thanks}</color>\n<size=80%>({gift.name}: tip x2 today)</size>";
            }
            c.Order = order;
            c.Missed = false;
            string ask = string.IsNullOrEmpty(order.Name) ? "" : $"\n<color=#FFE699>I'd like a <b>{order.Name}</b>.</color>";
            c.OrderLine = hello + ask;
            Say(Current, c.OrderLine, GameVisuals.Ink, 7f);
            ShowTicket(Current);
        }

        /// <summary>
        /// While a customer walks in or waits at the bar, a wave makes them smile and say hi, once a visit. Cheap: only
        /// two hand positions a frame, and nothing at all once they've waved back.
        /// </summary>
        void WatchForWave()
        {
            if (Current < 0 || (Phase != Visit.WalkingIn && Phase != Visit.AtBar)) return;
            var c = states[Current];
            if (c.WavedThisVisit || !wave.Tick(Time.time)) return;
            WaveBack(Current);
        }

        /// <summary>The customer waves back: a happy face and a hello (their order stays in the bubble). Used by tests too.</summary>
        public void WaveBack(int seat)
        {
            var c = states[seat];
            if (c.WavedThisVisit) return;
            c.WavedThisVisit = true;
            Face(seat, Expression.Happy, 2.5f);
            string hi = waveHellos.Length > 0 ? Pick(waveHellos) : "Hi!";
            bool ordered = !string.IsNullOrEmpty(c.OrderLine);
            Say(seat, ordered ? hi + "\n" + c.OrderLine : hi, GameVisuals.Ink, ordered ? 6f : 2.5f);
        }

        void GoAway()
        {
            var c = states[Current];
            c.Bubble.Flash("", GameVisuals.Ink, 0f);
            c.Body.gameObject.SetActive(false);
            Current = -1;
            Phase = Visit.Away;
            phaseUntil = Time.time + nextCustomerDelay;
            if (days.Count > 0 && ++visitIndex >= days[dayIndex].customers.Length) EndDay();
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v : Vector3.forward; }

        void LateUpdate() => DrinkContainer.RefreshChanged();

        void FixedUpdate()
        {
            for (int i = 0; i < PropRespawn.All.Count; i++) PropRespawn.All[i].ApplyPendingHome();
        }

        // ------------------------------------------------------------------ orders
        /// <summary>Gives a customer this order (replacing theirs) and redraws their ticket. Used by the demo and tests.</summary>
        public void SetOrder(int seat, DrinkOrder order)
        {
            if (order.Tip <= 0) order.Tip = pay.RollTip(rng);
            var c = states[seat];
            c.Order = order;
            c.Missed = false;
            ShowTicket(seat);
        }

        /// <summary>Redraws a customer's ticket from their current order.</summary>
        public void ShowTicket(int seat)
        {
            var c = states[seat];
            if (!c.Ticket) return;
            if (c.Order == null) { c.Ticket.SetTitle(""); c.Ticket.ShowBars(null); return; }   // blank, so customers can share one ticket
            var o = c.Order;
            var extras = new List<string> { o.Method.ToString(), o.GlassVariant };
            if (o.Cold) extras.Add("Cold");
            if (o.Color != null) extras.Add(o.Color + " garnish");
            string tipLine = o.Tip > 0 ? $"  {GameVisuals.CoinIcon}{o.Tip}" : "";
            string drinkName = string.IsNullOrEmpty(o.Name) ? "" : $"\n<color=#FFE699><b>{o.Name}</b></color>";
            string hint = c.Missed ? $"\n<size=60%><color=#BFE3FF>Tip: {o.Hint}</color></size>" : "";
            c.Ticket.SetTitle($"<b>{c.DisplayName}</b>{tipLine}{drinkName}\n<size=75%>{string.Join(" · ", extras)}</size>{hint}");
            c.Ticket.ShowBars(o.Target);
        }

        /// <summary>How long a mood tagged on a story line or greeting shows (seconds).</summary>
        const float StoryMoodSeconds = 6f;

        /// <summary>Shows an eye expression on a customer, if their model has them.</summary>
        public void Face(int seat, Expression e, float seconds)
        {
            var f = seat >= 0 && seat < states.Count ? states[seat].Face : null;
            if (f && f.isActiveAndEnabled) f.Show(e, seconds);
        }

        void FaceThen(int seat, Expression first, float firstSeconds, Expression then, float thenSeconds)
        {
            var f = seat >= 0 && seat < states.Count ? states[seat].Face : null;
            if (f && f.isActiveAndEnabled) f.ShowThen(first, firstSeconds, then, thenSeconds);
        }

        /// <summary>Something dropped, spilled or botched: the customer at the bar looks shocked.</summary>
        void OnMishap(Vector3 where)
        {
            if (Current < 0 || (Phase != Visit.AtBar && Phase != Visit.Served)) return;
            Face(Current, Expression.Shocked, 2f);
        }

        /// <summary>Shows a line in a customer's speech bubble.</summary>
        public void Say(int seat, string text, Color color, float seconds)
        {
            states[seat].Bubble.Flash(text, color, seconds);
        }

        /// <summary>
        /// Hands a drink over to the open order it matches best (fewest penalty points) and says how it went. When
        /// <see cref="PayRules.Accepts"/> allows the penalty count, the customer takes it and pays (less for each
        /// penalty); otherwise they refuse it and keep waiting.
        /// </summary>
        public bool TryServe(ServedDrink drink, out string summary)
        {
            int best = -1, penalties = int.MaxValue;
            for (int i = 0; i < states.Count; i++)
            {
                if (states[i].Order == null) continue;
                int p = Finishing.Penalties(states[i].Order, drink);
                if (p < penalties) { penalties = p; best = i; }
            }
            if (best < 0) { summary = "Nobody's waiting for a drink"; return false; }

            var c = states[best];
            var miss = Finishing.Check(c.Order, drink);
            string detail = miss == Mismatch.None ? "" : Explain(c.Order, drink, miss);
            string what = string.IsNullOrEmpty(detail) ? "" : "\n<size=80%>" + detail + "</size>";
            string points = penalties == 1 ? "1 penalty" : $"{penalties} penalties";
            if (pay.Accepts(penalties))
            {
                int coins = pay.Pay(c.Order.Tip, penalties) + TipBonus;
                ServedCount++;
                DayServed++;
                Money += coins;
                DayCoins += coins;
                var story = c.Profile.story;
                string line = c.StoryIndex < story.Length ? story[c.StoryIndex++] : c.Profile.storyDone;
                line = FaceExpressions.TakeTag(line, out var mood);
                // A perfect drink gets the happy face; "close enough" gets no reaction. Then the story line's mood, if tagged.
                if (penalties == 0 && mood.HasValue) FaceThen(best, Expression.Happy, 2f, mood.Value, StoryMoodSeconds);
                else if (penalties == 0) Face(best, Expression.Happy, 3f);
                else if (mood.HasValue) Face(best, mood.Value, StoryMoodSeconds);
                string reaction = penalties == 0
                    ? $"{Pick(c.Profile.thanks)} +{coins}{GameVisuals.CoinIcon}"
                    : $"Close enough — I'll take it. +{coins}{GameVisuals.CoinIcon} <size=80%>({points})</size>";
                Say(best, reaction + what + "\n<size=85%>" + line + "</size>", GameVisuals.Good, 10f);
                c.Order = null;
                if (best == Current && Phase == Visit.AtBar) { Phase = Visit.Served; phaseUntil = Time.time + leaveDelay; }
                ShowTicket(best);
                summary = penalties == 0
                    ? $"{c.DisplayName} loved it! +{coins}{GameVisuals.CoinIcon}"
                    : $"{c.DisplayName} took it: +{coins}{GameVisuals.CoinIcon} ({points})\n<size=75%>{detail}</size>";
                return true;
            }

            c.Missed = true;
            Face(best, Expression.Confused, 3f);   // polite: a puzzled tilt and a question mark
            Say(best, Pick(c.Profile.wrong) + $"\n<size=80%>{points}: {detail}</size>", GameVisuals.Bad, 8f);
            ShowTicket(best);
            summary = $"{c.DisplayName} refused it ({points})\n<size=75%>{detail}</size>";
            return false;
        }

        static string Explain(DrinkOrder o, ServedDrink d, Mismatch m)
        {
            var bits = new List<string>();
            if ((m & Mismatch.Taste) != 0)
            {
                if (d.Stats.Bitter != o.Target.Bitter) bits.Add(d.Stats.Bitter > o.Target.Bitter ? "too bitter" : "not bitter enough");
                if (d.Stats.Sweet != o.Target.Sweet) bits.Add(d.Stats.Sweet > o.Target.Sweet ? "too sweet" : "not sweet enough");
                if (d.Stats.Sour != o.Target.Sour) bits.Add(d.Stats.Sour > o.Target.Sour ? "too sour" : "not sour enough");
            }
            if ((m & Mismatch.Method) != 0) bits.Add(o.Method == PrepMethod.Layered ? "I wanted it layered" : "I wanted it mixed");
            if ((m & Mismatch.Glass) != 0) bits.Add($"in a {o.GlassVariant} glass, please");
            if ((m & Mismatch.Cold) != 0) bits.Add("with ice");
            if ((m & Mismatch.Color) != 0) bits.Add($"with a {o.Color} garnish");
            return "(" + string.Join(", ", bits) + ")";
        }

        string Pick(string[] lines) => lines.Length == 0 ? "" : lines[rng.Next(lines.Length)];
    }
}
