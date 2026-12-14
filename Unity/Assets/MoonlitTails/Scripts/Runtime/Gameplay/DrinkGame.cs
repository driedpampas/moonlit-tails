using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MoonlitTails.Drinks;
using MoonlitTails.Gameplay.Reactions;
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
    /// The game follows the characters' story scripts (Markdown files in Resources/Story, see
    /// Docs/Characters/STORY_FORMAT.md). Each script says on which days the character comes in and in which place in the
    /// queue, what they say, and which drink they ask for. Two characters with the same place come in together and sit
    /// side by side, each with their own coaster and ticket. On a choice visit the ticket shows two drinks: the one the
    /// player serves is the answer, and the character says that answer's line. On the gift visit they react to the gift
    /// (if the player bought it in the store) and order their usual drink. After the last scripted day the bar stays
    /// open: every character comes in once a day and orders a random drink.
    ///
    /// Each group comes in from the door, orders when they reach the bar, and waits until they get a drink they'll take.
    /// When everyone in the group has been served they leave, and the next group comes in. After the day's last group
    /// everything fades to black and the Day Break screen shows the day's coins and drinks, with a store, until the
    /// player picks Next day. Only the customers in the bar are switched on, so the others cost nothing.
    ///
    /// Without story files, the Days list below says who comes in (one at a time, ordering that day's drinks), and with
    /// no days either customers come in a random order and order any drink.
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
            [Tooltip("Who they are. Their story script is the file in Resources/Story whose Name matches the profile's display name.")]
            public CustomerProfile profile;
            [Tooltip("The character model.")] public Transform body;
            [Tooltip("The ticket on the rail that shows their order when they sit alone in the middle. Customers can share one: it is blank unless they have an order.")] public Transform ticketSpot;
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
            /// <summary>Their gibberish voice.</summary>
            public CustomerVoice Voice { get; internal set; }
            /// <summary>The ticket showing their order this visit (theirs, or the one for their side when two sit together).</summary>
            public FloatingLabel Ticket { get; internal set; }
            /// <summary>The open order (on a choice visit, the first of the drinks they'd take), or null.</summary>
            public DrinkOrder Order { get; internal set; }
            /// <summary>Every drink they'd take now. One, or more on a choice visit.</summary>
            public IReadOnlyList<DrinkOrder> Orders => orders;
            internal readonly List<DrinkOrder> orders = new List<DrinkOrder>();
            public int StoryIndex { get; internal set; }
            public bool Missed { get; internal set; }
            /// <summary>Waved at (and waved back) this visit.</summary>
            public bool WavedThisVisit { get; internal set; }
            /// <summary>Said something about a mishap this visit.</summary>
            public bool RemarkedThisVisit { get; internal set; }
            /// <summary>Times they waved back this visit.</summary>
            public int WavesThisVisit { get; internal set; }
            /// <summary>When they reached the bar this visit.</summary>
            public float ArrivedAt { get; internal set; }
            /// <summary>When they last reacted out loud to something the player did (a wave, a pat, the bell, a mishap...).</summary>
            public float LastRemarkAt { get; internal set; } = float.NegativeInfinity;
            internal float lastWaveAt = float.NegativeInfinity, lastTipJarAt = float.NegativeInfinity;
            /// <summary>What they said when they ordered, so a wave hello can keep it on screen.</summary>
            internal string OrderLine;   // the small line under each sentence while they wait (their order)
            /// <summary>Gifts they've been given so far.</summary>
            public int GiftsReceived { get; internal set; }
            /// <summary>Their story script, or null.</summary>
            public StoryScript Script { get; internal set; }
            /// <summary>This visit's part of their script, or null (no script, or after the story).</summary>
            public StoryVisit Visit { get; internal set; }
            /// <summary>Story visits played so far.</summary>
            public int VisitsDone { get; internal set; }
            /// <summary>Where they sit: -1 the middle spot (alone), 0 and 1 the two spots side by side, 2 the middle spot when three come in.</summary>
            public int Slot { get; internal set; } = -1;
            /// <summary>Only came in with someone this visit (a story's "Comes in with"): stands at the bar, orders nothing.</summary>
            public bool Companion { get; internal set; }
            /// <summary>At the bar (done walking in).</summary>
            public bool Arrived { get; internal set; }
            /// <summary>Got their gift on this visit.</summary>
            public bool GotGift { get; internal set; }
            internal Animator animator;
            internal RuntimeAnimatorController idleController;
            internal AnimatorOverrideController walkController;
            internal bool walkingAnim;
            internal int pathIndex;
            internal float walked, startAt;
            internal float stepTravel;   // metres walked since their last footstep
            internal bool walking, outside;
            internal readonly List<(float at, Expression mood, float seconds)> cues = new List<(float, Expression, float)>();
            /// <summary>The sentences still to say, one bubble each, and how long each shows.</summary>
            internal readonly List<(string text, float seconds)> talk = new List<(string, float)>();
            internal float talkNext, talkEnds;
            internal Color talkColor;
            internal string talkFooter, talkCurrent;
            /// <summary>Talking: a sentence is showing or waiting to show.</summary>
            public bool Talking => talk.Count > 0 || Time.time < talkEnds;
            /// <summary>The last thing they were told to say, whole (all its sentences).</summary>
            public string LastLine { get; internal set; }
            /// <summary>The sentence in the bubble now (without the small line under it), or null.</summary>
            public string Saying => Time.time < talkEnds ? talkCurrent : null;
        }

        /// <summary>One day: who comes in, in order (used only without story files).</summary>
        [Serializable]
        public class Day
        {
            [Tooltip("The customers who come in this day, in this order (their numbers in the Customers list, from 0).")]
            public int[] customers = new int[0];
        }

        /// <summary>Where the customers whose turn it is have got to. DayOver: the day's card is showing.</summary>
        public enum Visit { Away, WalkingIn, AtBar, Served, WalkingOut, DayOver }

        [Header("Customers")]
        [Tooltip("The customers. Who comes in when is set by the story files (or Days below).")]
        [SerializeField] List<Seat> seats = new List<Seat>();
        [Tooltip("The way in, from the door to the middle spot at the bar. Customers leave the same way back.")]
        [SerializeField] Transform[] walkPath = new Transform[0];
        [Tooltip("The two spots at the bar for two customers who come in together (instead of the walk path's last point).")]
        [SerializeField] Transform[] sideBySideSpots = new Transform[2];
        [Tooltip("The tickets for those two spots.")]
        [SerializeField] Transform[] sideBySideTickets = new Transform[2];
        [Tooltip("When three come in together: the middle spot between those two (usually the walk path's last point), and its ticket.")]
        [SerializeField] Transform middleSpot;
        [SerializeField] Transform middleTicket;
        [Tooltip("Seconds the second of two customers waits before following the first in (and out).")]
        public float followDelay = 1.2f;
        [Tooltip("Metres per second.")]
        public float walkSpeed = 1.2f;
        [Tooltip("The walk cycle (Animations/Customer_Walk.anim, made by Tools > Moonlit Tails > Make Walk Cycle). It replaces the idle while they walk.")]
        [SerializeField] AnimationClip walkClip;
        [Tooltip("Metres covered by one loop of the walk cycle (two steps), so the feet keep up with the walking speed.")]
        public float metresPerCycle = 0.7f;
        [Tooltip("How high (m) a walking customer bobs, and how many bobs per metre.")]
        public float hopHeight = 0.04f;
        public float hopsPerMetre = 2.5f;
        [Tooltip("Seconds served customers stay to say their line before they leave (longer lines stay longer).")]
        public float leaveDelay = 5f;
        [Tooltip("Seconds between one group leaving and the next one coming in.")]
        public float nextCustomerDelay = 2f;

        [Header("Story")]
        [Tooltip("What customers call the player: it replaces (player) in the story files.")]
        public string playerName = "bartender";

        [Header("Days")]
        [Tooltip("Only without story files: one entry per day, in order. Each day's customers order that day's drinks from the recipe list (Day 1, Day 2…). After the last day, it repeats. Empty = a random customer each time, ordering any drink.")]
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
        [Tooltip("The shelf under the recipe board where bought gifts wait: the player puts one on a coaster and rings the bell to give it. Empty = gifts are given by themselves when their customer arrives.")]
        [SerializeField] GiftShelf giftShelf;
        [Tooltip("Where the player stands (MK_PlayerStart).")]
        [SerializeField] Transform playerSpot;
        [Tooltip("Waving at a customer: an empty hand raised to about shoulder height, swinging side to side. They smile and say hi.")]
        [SerializeField] WaveDetector wave = new WaveDetector();
        [SerializeField] string[] waveHellos = { "Hi!", "Oh, hi!", "Hey there!" };
        [Tooltip("After waving back, a customer waves back again only after this many seconds. The third wave in a visit gets a 'hi again'.")]
        [SerializeField] float waveAgainSeconds = 20f;
        [Tooltip("Patting a customer's head or booping their nose with an empty hand.")]
        [SerializeField] CustomerTouch touch = new CustomerTouch();
        [Tooltip("Customers word their reactions (wave, mishaps, drinks outside their story) with the reaction model: live lines from the team's server when it answers, otherwise the lines shipped in Resources/Reactions. Story lines are never replaced.")]
        [SerializeField] bool useReactionModel = true;
        [Tooltip("Chance a customer says something about a spill or a dropped prop. They always make a face.")]
        [Range(0f, 1f)] [SerializeField] float mishapRemarkChance = 1f;
        [Tooltip("Seconds between remarks about spills and dropped props (the customer who spoke up least recently says the next one).")]
        [SerializeField] float mishapRemarkGap = 8f;

        [Header("Bell reactions")]
        [Tooltip("This many rings within Bell Spam Seconds is ringing it too much.")]
        [SerializeField] int bellSpamRings = 3;
        [SerializeField] float bellSpamSeconds = 4f;
        [Tooltip("A ring within this many seconds of a customer reaching the bar welcomes them.")]
        [SerializeField] float bellWelcomeSeconds = 3f;
        [Tooltip("Seconds between remarks about the bell.")]
        [SerializeField] float bellRemarkGap = 15f;

        [Header("Tip jar")]
        [Tooltip("Where the tip jar stands once bought, from the middle coaster: x along the counter, z towards the customers.")]
        [SerializeField] Vector3 tipJarOffset = new Vector3(-0.8f, 0f, 0f);
        [Tooltip("Shaking the jar gets a remark from the nearest customer within this many metres.")]
        [SerializeField] float tipJarReach = 1.5f;
        [Tooltip("Seconds before the same customer reacts to the jar again.")]
        [SerializeField] float tipJarRemarkGap = 10f;

        [Header("Subtitles")]
        [Tooltip("What customers say, low in your view: when their speech bubble is out of sight (the default), always, or never.")]
        [SerializeField] Subtitles.Mode subtitles = Subtitles.Mode.WhenBubbleHidden;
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
        /// <summary>The day being played, from 1 (0 with no story and no days).</summary>
        public int DayNumber => HasStory || days.Count > 0 ? dayIndex + 1 : 0;
        /// <summary>The day after this one (without a story the last day repeats).</summary>
        public int NextDayNumber => HasStory ? dayIndex + 2 : days.Count > 0 ? Mathf.Min(dayIndex + 1, days.Count - 1) + 1 : 0;
        public DayBreak DayBreakScreen => dayBreakScreen;
        /// <summary>Extra coins on every drink served (the store's tip jar).</summary>
        public int TipBonus { get; private set; }
        public int DayCoins { get; private set; }
        public int DayServed { get; private set; }
        public PayRules Pay => pay;
        /// <summary>The customers in the bar now (indices into <see cref="Seats"/>), in the order they came in.</summary>
        public IReadOnlyList<int> Party => party;
        /// <summary>A customer in the bar (the first still waiting for a drink, else the first), or -1 between customers.</summary>
        public int Current
        {
            get
            {
                for (int i = 0; i < party.Count; i++) if (states[party[i]].Order != null) return party[i];
                return party.Count > 0 ? party[0] : -1;
            }
        }
        public DrinkOrder CurrentOrder => Current >= 0 ? states[Current].Order : null;
        public Visit Phase { get; private set; }
        public ServeStation Station => serve;
        public GiftShelf Shelf => giftShelf;
        public Transform PlayerSpot => playerSpot;
        public WaveDetector Wave => wave;
        /// <summary>The player's hands (shared by waving, head pats and boops).</summary>
        public PlayerHands Hands => hands;
        public CustomerTouch Touch => touch;
        /// <summary>The tip jar on the counter, once bought (else null).</summary>
        public TipJar TipJarProp => tipJar;
        public Subtitles SubtitleBar => subtitleBar;
        public IceScoop IceScoop => iceScoop;
        public Transform MenuBoardText => menuBoardText;
        public Transform ResetButtonObject => resetButton ? resetButton.transform : null;
        /// <summary>True when story files were found and are being played.</summary>
        public bool HasStory => schedule != null && schedule.Days.Count > 0;
        /// <summary>Days with a script (after them the bar runs free play).</summary>
        public int StoryDays => HasStory ? schedule.Days.Count : 0;
        public IReadOnlyList<StoryScript> Scripts => scripts;
        /// <summary>Problems found reading the story files (also logged as warnings).</summary>
        public IReadOnlyList<string> StoryProblems => storyProblems;

        readonly List<SeatState> states = new List<SeatState>();
        readonly List<CustomerProfile> runtimeProfiles = new List<CustomerProfile>();
        readonly List<int> party = new List<int>();
        readonly List<StoryScript> scripts = new List<StoryScript>();
        readonly List<string> storyProblems = new List<string>();
        readonly Dictionary<string, string> answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        StorySchedule schedule;
        List<List<(int seat, int visit)>> todaysGroups;
        IReadOnlyList<GlassVariant> glasses = new GlassVariant[0];
        IReadOnlyList<string> garnishColors = new string[0];
        System.Random rng;
        bool ordersEnabled, resetHooked;
        bool doorHeard;   // the door sound has played for the group coming in
        int lastCustomer = -1, dayIndex, visitIndex;
        float phaseUntil;
        readonly HashSet<string> orderedToday = new HashSet<string>();
        readonly Dictionary<int, (string name, string thanks, string key)> gifts = new Dictionary<int, (string, string, string)>();
        readonly Dictionary<int, (string name, string key)> shelfView = new Dictionary<int, (string, string)>();
        readonly Dictionary<Transform, FloatingLabel> ticketLabels = new Dictionary<Transform, FloatingLabel>();
        FloatingLabel dayCard;
        readonly PlayerHands hands = new PlayerHands();
        readonly List<float> bellRings = new List<float>();
        readonly List<int> talkingAtRing = new List<int>();
        float lastBellRemark = float.NegativeInfinity, lastMishapRemark = float.NegativeInfinity;
        TipJar tipJar;
        Subtitles subtitleBar;

        static readonly Regex PlayerWord = new Regex(@"\(player(?: name)?\)", RegexOptions.IgnoreCase);

        // ------------------------------------------------------------------ start
        void Start()
        {
            rng = new System.Random();
            wave.Hands = hands;
            if (subtitles != Subtitles.Mode.Off) subtitleBar = Subtitles.Create(subtitles);
            if (useReactionModel) ReactionService.Ensure();   // loads the shipped lines and looks for the server early
            glasses = FindObjectsByType<DrinkContainer>(FindObjectsSortMode.None).Where(c => c.IsGlass && !string.IsNullOrEmpty(c.variant))
                .GroupBy(c => c.variant).Select(g => new GlassVariant(g.Key, g.First().length)).OrderBy(g => g.Name).ToList();
            garnishColors = FindObjectsByType<Garnish>(FindObjectsSortMode.None).Where(g => !string.IsNullOrEmpty(g.color))
                .Select(g => g.color).Distinct().OrderBy(c => c).ToList();

            ordersEnabled = true;
            if (!serve) { Debug.LogError($"[Moonlit] {name}: no ServeStation set, so drinks can't be served", this); ordersEnabled = false; }
            if (seats.Count == 0) { Debug.LogError($"[Moonlit] {name}: no customer seats set", this); ordersEnabled = false; }
            if (glasses.Count == 0) { Debug.LogError($"[Moonlit] {name}: no glasses in the scene, so customers can't order", this); ordersEnabled = false; }
            if (walkPath.Length < 2 || walkPath.Any(p => !p)) { Debug.LogError($"[Moonlit] {name}: the walk path needs at least a door and a bar spot", this); ordersEnabled = false; }

            foreach (var seat in seats)
            {
                if (!seat.body) continue;
                var profile = seat.profile;
                if (!profile) { profile = CustomerProfile.Fallback(seat.body.name); runtimeProfiles.Add(profile); }
                var s = new SeatState { Profile = profile, Body = seat.body, TicketSpot = seat.ticketSpot,
                                        Face = seat.body.GetComponentInChildren<FaceExpressions>(true) };
                SetUpWalk(s);
                s.Voice = seat.body.gameObject.AddComponent<CustomerVoice>();
                s.Voice.Configure(profile.voice, profile.displayName);
                s.Bubble = FloatingLabel.Create(seat.body, HeadHeight(seat.body) + 0.24f, 0.48f);
                s.Bubble.ConfigureDialogueBubble(0.48f, 1.05f);
                s.Ticket = TicketLabel(seat.ticketSpot);
                states.Add(s);
                ShowTicket(states.Count - 1);
                if (ordersEnabled) seat.body.gameObject.SetActive(false);   // away until it's their turn
            }
            foreach (var t in sideBySideTickets) TicketLabel(t);
            TicketLabel(middleTicket);

            LoadStory();
            if (!HasStory)
                for (int d = 0; d < days.Count; d++)
                    if (days[d].customers.Length == 0 || days[d].customers.Any(i => i < 0 || i >= states.Count))
                    { Debug.LogError($"[Moonlit] {name}: Day {d + 1} needs customers, each a number from 0 to {states.Count - 1}", this); ordersEnabled = false; }
            PlanDay();

            phaseUntil = Time.time + nextCustomerDelay;
            if (walkPath.Length > 0 && walkPath[walkPath.Length - 1])
                dayCard = FloatingLabel.Create(walkPath[walkPath.Length - 1], 1.25f, 0.8f);
            HookReset(true);

            Debug.Log($"[Moonlit] DrinkGame ready: {FindObjectsByType<IngredientSource>(FindObjectsSortMode.None).Length} ingredient props, " +
                      $"{DrinkContainer.All.Count(c => c.IsGlass)} glasses, {FindObjectsByType<Garnish>(FindObjectsSortMode.None).Length} garnishes, " +
                      $"{states.Count} customers, {scripts.Count} story scripts over {StoryDays} days.");
        }

        /// <summary>A copy of their animator setup with the walk cycle in place of the idles (tail and ears layers kept).</summary>
        void SetUpWalk(SeatState s)
        {
            s.animator = s.Body.GetComponentInChildren<Animator>(true);
            if (!walkClip || !s.animator || !s.animator.runtimeAnimatorController) return;
            s.idleController = s.animator.runtimeAnimatorController;
            s.walkController = new AnimatorOverrideController(s.idleController) { name = s.idleController.name + " (walking)" };
            var swaps = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            s.walkController.GetOverrides(swaps);
            for (int i = 0; i < swaps.Count; i++)
                if (swaps[i].Key && swaps[i].Key.name.StartsWith("Idle")) swaps[i] = new KeyValuePair<AnimationClip, AnimationClip>(swaps[i].Key, walkClip);
            s.walkController.ApplyOverrides(swaps);
        }

        void SetWalking(SeatState c, bool on)
        {
            if (c.walkingAnim == on || !c.walkController || !c.animator) return;
            c.walkingAnim = on;
            c.animator.runtimeAnimatorController = on ? c.walkController : c.idleController;
            c.animator.speed = on ? walkSpeed / Mathf.Max(0.1f, metresPerCycle) * walkClip.length : 1f;
        }

        FloatingLabel TicketLabel(Transform spot)
        {
            if (!spot) return null;
            if (!ticketLabels.TryGetValue(spot, out var label))
                ticketLabels[spot] = label = FloatingLabel.Create(spot, 0.06f, 0.2f);
            return label;
        }

        /// <summary>Reads the story files, matches each to the customer with that name, and builds the days from them.</summary>
        void LoadStory()
        {
            foreach (var s in StoryScript.LoadAll(storyProblems))
            {
                int seat = states.FindIndex(c => string.Equals(c.DisplayName, s.Name, StringComparison.OrdinalIgnoreCase));
                if (seat < 0) { storyProblems.Add($"{s.Source}: no customer called {s.Name} in the Drink Game's Customers list, so they don't come in"); continue; }
                states[seat].Script = s;
                scripts.Add(s);
            }
            schedule = StorySchedule.Build(scripts, storyProblems);
            foreach (var p in storyProblems) Debug.LogWarning("[Moonlit] Story: " + p, this);
            if (dayBreakScreen && scripts.Count > 0) dayBreakScreen.UseGifts(StoryGifts());
        }

        /// <summary>The gifts the scripts ask for, as store items.</summary>
        List<DayBreak.Item> StoryGifts()
        {
            var list = new List<DayBreak.Item>();
            for (int i = 0; i < states.Count; i++)
            {
                var g = states[i].Script?.GiftVisit;
                if (g == null) continue;
                list.Add(new DayBreak.Item
                {
                    name = g.Gift, price = g.GiftPrice, effect = DayBreak.Effect.Gift, forCustomer = i,
                    description = "", thanks = g.GiftBought, model = GiftModels.KeyFor(g.Gift, g.GiftModel),
                });
            }
            return list;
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
            PlayCues();
            PlayTalk();
            WatchForWave();
            WatchForTouch();
            switch (Phase)
            {
                case Visit.Away: if (Time.time >= phaseUntil) ComeIn(); break;
                case Visit.WalkingIn:
                case Visit.AtBar: WalkIn(); break;
                case Visit.Served: if (Time.time >= phaseUntil) LeaveBar(); break;
                case Visit.WalkingOut: if (WalkOut()) GoAway(); break;
                case Visit.DayOver: if (!dayBreakScreen && Time.time >= phaseUntil) NextDay(); break;
            }
        }

        // ------------------------------------------------------------------ days
        /// <summary>Who comes in today, group by group: from the story, from Days, or (free play) everyone once.</summary>
        void PlanDay()
        {
            todaysGroups = new List<List<(int, int)>>();
            if (HasStory && dayIndex < schedule.Days.Count)
            {
                foreach (var group in schedule.Days[dayIndex])
                {
                    var g = group.Select(e => (states.FindIndex(c => c.Script == e.Script), e.Visit)).Where(e => e.Item1 >= 0).ToList();
                    // people who only come in with them: after those who order, while there's room at the bar
                    foreach (var name in group.SelectMany(e => e.Data.Companions))
                    {
                        int seat = states.FindIndex(c => string.Equals(c.DisplayName, name, StringComparison.OrdinalIgnoreCase));
                        if (seat >= 0 && g.Count < StorySchedule.MaxTogether && !g.Any(e => e.Item1 == seat)) g.Add((seat, CompanionVisit));
                    }
                    if (g.Count > 0) todaysGroups.Add(g);
                }
                if (todaysGroups.Count > 0) return;
            }
            if (HasStory)
            {
                // after the story: every character once, in a random order, ordering random drinks
                var everyone = Enumerable.Range(0, states.Count).Where(i => states[i].Script != null).OrderBy(_ => rng.Next()).ToList();
                foreach (var i in everyone) todaysGroups.Add(new List<(int, int)> { (i, -1) });
                return;
            }
            if (days.Count > 0)
                foreach (var i in days[dayIndex].customers) todaysGroups.Add(new List<(int, int)> { (i, -1) });
        }

        void EndDay()
        {
            Phase = Visit.DayOver;
            BarAudio.DayEnded();
            if (dayBreakScreen) { dayBreakScreen.Open(this); return; }
            phaseUntil = Time.time + dayBreak;
            if (dayCard) dayCard.Flash($"<b>Day {DayNumber} done</b>\n{GameVisuals.CoinIcon} {DayCoins}    {GameVisuals.GlassIcon} {DayServed}", GameVisuals.Ink, dayBreak);
        }

        /// <summary>Starts the next day if this one is over. The Day Break screen calls it from Next day.</summary>
        public void BeginNextDay()
        {
            if (Phase == Visit.DayOver) NextDay();
        }

        /// <summary>Ends the day now: the customers in the bar (if any) leave without their drinks. For tests and the demo.</summary>
        public void EndDayNow()
        {
            if ((!HasStory && days.Count == 0) || Phase == Visit.DayOver) return;
            foreach (int i in party)
            {
                var c = states[i];
                c.Bubble.Flash("", GameVisuals.Ink, 0f);
                StopTalking(c);
                ClearOrder(c);
                ShowTicket(i);
                c.Body.gameObject.SetActive(false);
                if (c.Visit != null) c.VisitsDone++;
                c.Visit = null;
                c.Companion = false;
            }
            party.Clear();
            visitIndex = todaysGroups.Count;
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

        /// <summary>True when a customer's gift visit has already happened, so a gift for them can't be given any more.</summary>
        public bool GiftTooLate(int seat)
        {
            if (seat < 0 || seat >= states.Count) return false;
            var c = states[seat];
            if (c.Script == null) return false;
            int giftVisit = c.Script.Visits.FindIndex(v => v.HasGift);
            return giftVisit >= 0 && c.VisitsDone > giftVisit;
        }

        /// <summary>
        /// A gift for a customer: on their gift visit (with a story; otherwise their next visit) they say
        /// <paramref name="thanks"/> and tip double for that drink.
        /// </summary>
        public void WrapGift(int seat, string giftName, string thanks, string model = null)
        {
            if (seat >= 0 && seat < states.Count) gifts[seat] = (giftName, thanks, GiftModels.KeyFor(giftName, model));
        }

        /// <summary>Puts the gifts bought (and not given) on the shelf, and drops the ones whose visit has gone by.</summary>
        public void RefreshGiftShelf()
        {
            // gone with them: their gift visit has been, or its day has passed (a day ended early)
            foreach (int seat in gifts.Keys.Where(k => GiftTooLate(k) || (GiftDay(k) > 0 && GiftDay(k) < DayNumber)).ToList()) gifts.Remove(seat);
            if (!giftShelf) return;
            shelfView.Clear();
            foreach (var kv in gifts) shelfView[kv.Key] = (kv.Value.name, kv.Value.key);
            giftShelf.Sync(shelfView);
        }

        /// <summary>The note under a customer's order while their gift waits on the shelf.</summary>
        const string ShelfNote = "\n<color=#FFB3C7><size=80%>Their gift is on the shelf behind you</size></color>";

        /// <summary>
        /// A gift put on a coaster and handed over with the bell. <paramref name="slot"/> is the coaster's, as for
        /// <see cref="TryServe(ServedDrink, int, out string)"/>; the middle coaster gives it to the one it's for, if they're
        /// at the bar. If it's theirs they take it (their "buys it" line, and double tips this visit); otherwise they say
        /// their "Wrong gift" line and it goes back to the shelf. True if it was taken.
        /// </summary>
        public bool TryGiveGift(GiftItem gift, int slot, out string summary)
        {
            int target = GiftTarget(gift, slot);
            if (target < 0) { summary = "Nobody's here to give it to"; if (gift) gift.SendHome(); return false; }
            var c = states[target];
            if (gift && target == gift.ForSeat && gifts.TryGetValue(target, out var g))
            {
                gifts.Remove(target);
                c.GiftsReceived++;
                c.GotGift = true;
                foreach (var o in c.orders) o.Tip *= 2;
                c.OrderLine = (c.OrderLine ?? "").Replace(ShelfNote, "");
                if (c.orders.Count > 0) c.OrderLine += $"\n({g.name}: tip x2 today)";
                string thanks = string.IsNullOrEmpty(g.thanks) ? "[sparkle] Thank you!" : g.thanks;
                Face(target, Expression.Happy, 2.5f);
                float talking = Speak(target, $"<color=#FFB3C7>{thanks}</color>", GameVisuals.Ink, 0f, c.OrderLine);
                if (Phase == Visit.Served) phaseUntil = Mathf.Max(phaseUntil, Time.time + talking + 1f);
                ShowTicket(target);
                if (giftShelf) giftShelf.Remove(target); else Destroy(gift.gameObject);
                summary = $"{c.DisplayName} loved the gift!";
                return true;
            }
            string no = c.Script?.WrongGift ?? "Hm? I don't think this one's for me.";
            Face(target, Expression.Confused, 3f);
            float said = Speak(target, no, GameVisuals.Bad, 0f, c.OrderLine);
            if (Phase == Visit.Served) phaseUntil = Mathf.Max(phaseUntil, Time.time + said + 1f);
            if (gift) gift.SendHome();
            summary = $"That gift isn't {c.DisplayName}'s";
            return false;
        }

        /// <summary>Who gets a gift put on this coaster: whoever sits there; on the middle coaster the one it's for (if here), else whoever sits in the middle.</summary>
        int GiftTarget(GiftItem gift, int slot)
        {
            var here = party.Where(i => states[i].Arrived && states[i].Body.gameObject.activeSelf).ToList();
            if (here.Count == 0) return -1;
            if (slot >= 0) foreach (int i in here) if (states[i].Slot == slot) return i;
            if (gift && here.Contains(gift.ForSeat)) return gift.ForSeat;
            foreach (int i in here) if (states[i].Slot == -1 || states[i].Slot == 2) return i;
            return here[0];
        }

        public void AddTipBonus(int coins)
        {
            TipBonus += Mathf.Max(0, coins);
            EnsureTipJar();
        }

        /// <summary>The answer a character gave on their choice visit (the label of the drink served, e.g. "Sweet"), or null.</summary>
        public string StoryAnswer(string character) => answers.TryGetValue(character, out var a) ? a : null;

        void NextDay()
        {
            dayIndex = HasStory ? dayIndex + 1 : Mathf.Min(dayIndex + 1, Mathf.Max(0, days.Count - 1));   // without a story the last day repeats
            visitIndex = 0;
            DayCoins = DayServed = 0;
            orderedToday.Clear();
            RefreshGiftShelf();
            PlanDay();
            Phase = Visit.Away;
            phaseUntil = Time.time + nextCustomerDelay;
            BarAudio.DayBegan();
        }

        // ------------------------------------------------------------------ a visit
        /// <summary>In a day's group: this one only comes in with the others and orders nothing.</summary>
        const int CompanionVisit = -2;

        /// <summary>
        /// The spot at the bar for each of <paramref name="count"/> customers coming in together (-1: the middle, alone).
        /// Two take the side spots; three take left, middle and right, and when only one of them orders, they get the middle.
        /// </summary>
        int[] Slots(int count, int ordering)
        {
            var none = Enumerable.Repeat(-1, count).ToArray();
            bool sides = sideBySideSpots.Length >= 2 && sideBySideSpots[0] && sideBySideSpots[1];
            if (count == 2 && sides) return new[] { 0, 1 };
            if (count == 3 && sides && middleSpot) return ordering == 1 ? new[] { 2, 0, 1 } : new[] { 0, 2, 1 };
            return none;
        }

        Transform SpotFor(int slot) => slot == 2 ? middleSpot : slot >= 0 && slot < sideBySideSpots.Length ? sideBySideSpots[slot] : null;
        Transform TicketFor(int slot) => slot == 2 ? middleTicket : slot >= 0 && slot < sideBySideTickets.Length ? sideBySideTickets[slot] : null;

        /// <summary>The day (from 1) of this customer's gift visit in the story, or -1 (no story or no gift).</summary>
        public int GiftDay(int seat)
        {
            if (!HasStory || seat < 0 || seat >= states.Count || states[seat].Script == null) return -1;
            var script = states[seat].Script;
            int giftVisit = script.Visits.FindIndex(v => v.HasGift);
            if (giftVisit < 0) return -1;
            for (int d = 0; d < schedule.Days.Count; d++)
                if (schedule.Days[d].Any(g => g.Any(e => e.Script == script && e.Visit == giftVisit))) return d + 1;
            return -1;
        }

        void ComeIn()
        {
            List<(int seat, int visit)> group;
            if (todaysGroups.Count > 0)
            {
                if (visitIndex >= todaysGroups.Count) { EndDay(); return; }
                if (visitIndex == 0 && dayCard) dayCard.Flash($"{GameVisuals.MoonIcon} <b>Day {DayNumber}</b>", GameVisuals.Ink, 3f);
                group = todaysGroups[visitIndex];
            }
            else
            {
                int pick;
                do pick = rng.Next(states.Count); while (pick == lastCustomer && states.Count > 1);
                group = new List<(int, int)> { (pick, -1) };
            }

            party.Clear();
            var slots = Slots(group.Count, group.Count(g => g.visit != CompanionVisit));
            for (int k = 0; k < group.Count; k++)
            {
                int i = group[k].seat;
                var c = states[i];
                c.Companion = group[k].visit == CompanionVisit;
                if (!c.Companion) lastCustomer = i;
                c.Visit = group[k].visit >= 0 && c.Script != null && group[k].visit < c.Script.Visits.Count ? c.Script.Visits[group[k].visit] : null;
                c.Slot = slots[k];
                c.Ticket = TicketFor(c.Slot) ? TicketLabel(TicketFor(c.Slot)) : TicketLabel(c.TicketSpot);
                c.Arrived = c.walking = c.outside = c.GotGift = false;
                c.WavedThisVisit = c.RemarkedThisVisit = false;
                c.WavesThisVisit = 0;
                c.LastRemarkAt = c.lastWaveAt = c.lastTipJarAt = float.NegativeInfinity;
                touch.Forget(c.Body);
                c.OrderLine = null;
                c.cues.Clear();
                StopTalking(c);
                c.startAt = Time.time + k * followDelay;
                c.pathIndex = 1;
                c.walked = c.stepTravel = 0f;
                c.Body.SetPositionAndRotation(walkPath[0].position, Quaternion.LookRotation(Flat(walkPath[1].position - walkPath[0].position)));
                c.Body.gameObject.SetActive(false);
                party.Add(i);
            }
            wave.Restart();
            doorHeard = false;
            Phase = Visit.WalkingIn;
        }

        /// <summary>The walk path's point <paramref name="i"/> for this customer: the last one is their spot at the bar.</summary>
        Vector3 PathPoint(SeatState c, int i)
            => i == walkPath.Length - 1 && SpotFor(c.Slot) ? SpotFor(c.Slot).position : walkPath[i].position;

        void WalkIn()
        {
            foreach (int i in party)
            {
                var c = states[i];
                if (c.Arrived || Time.time < c.startAt) continue;
                if (!c.Body.gameObject.activeSelf)
                {
                    c.Body.gameObject.SetActive(true);
                    // the door, once for the group, where they come in
                    if (!doorHeard) { doorHeard = true; BarAudio.PlayCustomerEnter(walkPath[0].position); }
                }
                if (!Walk(c, +1)) continue;
                c.Arrived = true;
                c.ArrivedAt = Time.time;
                if (!c.Companion) { Order(i); continue; }
                if (playerSpot) c.Body.rotation = Quaternion.LookRotation(Flat(playerSpot.position - c.Body.position));
                if (Phase == Visit.WalkingIn) Phase = Visit.AtBar;
                FinishIfAllServed();   // they may come in after the others are already served
            }
        }

        bool WalkOut()
        {
            bool allOut = true;
            foreach (int i in party)
            {
                var c = states[i];
                if (c.outside) continue;
                allOut = false;
                if (Time.time < c.startAt) continue;
                if (Walk(c, -1)) { c.outside = true; c.Body.gameObject.SetActive(false); }
            }
            return allOut;
        }

        /// <summary>Moves a customer along the walk path, bobbing. True once they're past its end (+1) or its start (-1).</summary>
        bool Walk(SeatState c, int direction)
        {
            var body = c.Body;
            Vector3 target = PathPoint(c, c.pathIndex);
            Vector3 at = body.position; at.y = target.y;
            Vector3 to = target - at;
            float step = walkSpeed * Time.deltaTime;
            if (to.magnitude <= step) { at = target; c.pathIndex += direction; }
            else
            {
                at += to.normalized * step;
                body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(Flat(to)), 360f * Time.deltaTime);
            }
            c.walked += step;
            bool done = c.pathIndex < 0 || c.pathIndex >= walkPath.Length;
            SetWalking(c, !done);
            // a footstep every half walk cycle (one cycle is two steps), at their feet
            c.stepTravel += step;
            float stride = Mathf.Max(0.1f, metresPerCycle) * 0.5f;
            if (!done && c.stepTravel >= stride) { c.stepTravel -= stride; BarAudio.PlayFootstep(at); }
            float hop = done || c.walkingAnim ? 0f : Mathf.Abs(Mathf.Sin(c.walked * hopsPerMetre * Mathf.PI)) * hopHeight;   // the bob, when there's no walk cycle
            body.position = at + Vector3.up * hop;
            return done;
        }

        void Order(int seat)
        {
            var c = states[seat];
            if (playerSpot) c.Body.rotation = Quaternion.LookRotation(Flat(playerSpot.position - c.Body.position));
            if (Phase == Visit.WalkingIn) Phase = Visit.AtBar;
            ClearOrder(c);
            c.Missed = false;
            int tip = pay.RollTip(rng);

            if (c.Visit != null) { OrderFromScript(seat, tip); return; }

            var settings = new OrderGenerator.Settings { Day = DayNumber, Exclude = orderedToday };
            if (!OrderGenerator.TryGenerate(rng, glasses, garnishColors, out var order, settings)) return;
            if (!string.IsNullOrEmpty(order.Name)) orderedToday.Add(order.Name);
            order.Tip = tip;
            string hello = Pick(c.Profile.greetings);
            string note = "";
            if (c.Script == null && gifts.TryGetValue(seat, out var gift))   // no story: the gift comes on their next visit
            {
                gifts.Remove(seat);
                c.GiftsReceived++;
                BarAudio.PlaySuccess();
                order.Tip *= 2;
                hello = $"[sparkle] <color=#FFB3C7>{gift.thanks}</color>";
                note = $"\n({gift.name}: tip x2 today)";
            }
            if (useReactionModel) ReactionService.Ensure().Prefetch(c.DisplayName, ReactionTags.LikelyOnVisit);
            c.orders.Add(order);
            c.Order = order;
            c.OrderLine = (string.IsNullOrEmpty(order.Name) ? "" : $"<color=#FFE699>I'd like a <b>{order.Name}</b>.</color>") + note;
            Speak(seat, hello, GameVisuals.Ink, 0f, c.OrderLine);
            ShowTicket(seat);
        }

        void OrderFromScript(int seat, int tip)
        {
            var c = states[seat];
            var v = c.Visit;
            var lines = new List<string>();
            string note = "";
            if (v.HasGift)
            {
                if (giftShelf && gifts.ContainsKey(seat)) note = ShelfNote;   // the player hands it over (TryGiveGift)
                else if (gifts.TryGetValue(seat, out var gift))
                {
                    gifts.Remove(seat);
                    c.GiftsReceived++;
                    c.GotGift = true;
                    BarAudio.PlaySuccess();
                    tip *= 2;
                    string thanks = string.IsNullOrEmpty(gift.thanks) ? "[sparkle] Thank you!" : gift.thanks;
                    lines.Add($"<color=#FFB3C7>{thanks}</color>");
                    note = $"\n({gift.name}: tip x2 today)";
                }
                else if (!string.IsNullOrEmpty(v.GiftDeclined)) lines.Add(v.GiftDeclined);
            }
            if (!string.IsNullOrEmpty(v.Before)) lines.Add(v.Before);

            if (v.Options.Count == 0)
            {
                var usual = c.Script.Usual;
                if (usual == null) return;
                c.orders.Add(usual.ToOrder(tip));
                c.OrderLine = $"<color=#FFE699>My usual, please: <b>{usual.Name}</b>.</color>";
            }
            else
            {
                foreach (var o in v.Options) c.orders.Add(o.Recipe.ToOrder(tip));
                c.OrderLine = v.IsChoice
                    ? "<color=#FFE699>" + string.Join("  or  ", v.Options.Select(o => $"{o.Label}: <b>{o.Recipe.Name}</b>")) + "</color>"
                    : $"<color=#FFE699>I'd like a <b>{v.Options[0].Recipe.Name}</b>.</color>";
            }
            c.OrderLine += note;
            c.Order = c.orders[0];
            Speak(seat, string.Join("\n", lines), GameVisuals.Ink, 0f, c.OrderLine);
            ShowTicket(seat);
        }

        static void ClearOrder(SeatState c)
        {
            c.Order = null;
            c.orders.Clear();
        }

        /// <summary>
        /// While customers are in the bar (walking in, waiting, or served), a wave makes them smile and say hi; they
        /// wave back again after <see cref="waveAgainSeconds"/>. Cheap: only two hand positions a frame, and nothing at
        /// all while nobody would wave back.
        /// </summary>
        void WatchForWave()
        {
            if (party.Count == 0 || (Phase != Visit.WalkingIn && Phase != Visit.AtBar && Phase != Visit.Served)) return;
            bool someone = false;
            foreach (int i in party) if (states[i].Body.gameObject.activeSelf && CanWaveBack(states[i])) someone = true;
            if (!someone || !wave.Tick(Time.time)) return;
            foreach (int i in party) if (states[i].Body.gameObject.activeSelf) WaveBack(i);
        }

        bool CanWaveBack(SeatState c) => !c.WavedThisVisit || Time.time - c.lastWaveAt >= waveAgainSeconds;

        /// <summary>
        /// The customer waves back: a happy face and a hello (their order stays in the bubble). The third wave in a visit
        /// gets a "hi again". Used by tests too.
        /// </summary>
        public void WaveBack(int seat)
        {
            var c = states[seat];
            if (!CanWaveBack(c)) return;
            c.WavedThisVisit = true;
            c.lastWaveAt = c.LastRemarkAt = Time.time;
            c.WavesThisVisit++;
            c.cues.Clear();
            Face(seat, Expression.Happy, 2.5f);
            string hi = React(c, c.WavesThisVisit >= 3 ? "wave_again" : "wave") ?? (waveHellos.Length > 0 ? Pick(waveHellos) : "Hi!");
            SayFirst(c, hi);
        }

        /// <summary>
        /// Says a line in front of whatever the customer was saying (which then starts again from that sentence).
        /// </summary>
        void SayFirst(SeatState c, string line)
        {
            if (c.Talking && c.talkCurrent != null) c.talk.Insert(0, (c.talkCurrent, SentenceSeconds(c.talkCurrent)));
            if (!c.Talking) { c.talkColor = GameVisuals.Ink; c.talkFooter = c.OrderLine; }
            c.talk.Insert(0, (line, line.Length > 12 ? SentenceSeconds(line) : 1.6f));
            c.talkNext = 0f;
            PlayTalk();
        }

        /// <summary>
        /// A customer at the bar reacts out loud to something the player did: a face, then a line from the reaction model
        /// for <paramref name="tag"/> (see Docs/REACTION_MODEL.md), said before whatever they were saying. False if they
        /// aren't at the bar or have no line for it (the face still shows).
        /// </summary>
        public bool Remark(int seat, string tag, Expression face, float faceSeconds)
        {
            if (seat < 0 || seat >= states.Count || !party.Contains(seat)) return false;
            var c = states[seat];
            if (!c.Arrived) return false;
            c.cues.Clear();
            Face(seat, face, faceSeconds);
            c.LastRemarkAt = Time.time;
            string line = React(c, tag);
            if (string.IsNullOrEmpty(line)) return false;
            SayFirst(c, line);
            return true;
        }

        /// <summary>The customer at the bar who spoke up least recently, or -1.</summary>
        int LeastRecentlyRemarked()
        {
            int who = -1;
            foreach (int i in party)
            {
                var c = states[i];
                if (!c.Arrived || !c.Body.gameObject.activeSelf) continue;
                if (who < 0 || c.LastRemarkAt < states[who].LastRemarkAt) who = i;
            }
            return who;
        }

        /// <summary>Head pats and boops on the customers at the bar.</summary>
        void WatchForTouch()
        {
            if (party.Count == 0 || (Phase != Visit.AtBar && Phase != Visit.Served)) return;
            hands.Tick(Time.time);
            foreach (int i in party)
            {
                var c = states[i];
                if (!c.Arrived || !c.Face || !c.Body.gameObject.activeSelf) continue;
                var kind = touch.Tick(Time.time, Time.deltaTime, hands, c.Body, c.Face);
                if (kind == CustomerTouch.Kind.HeadPat) Remark(i, "headpat", Expression.Happy, 2.5f);
                else if (kind == CustomerTouch.Kind.Boop)
                {
                    Remark(i, "boop", Expression.Shocked, 0.8f);
                    c.cues.Add((Time.time + 0.8f, Expression.Happy, 2f));
                }
            }
        }

        // ------------------------------------------------------------------ the bell
        /// <summary>Called by the serve station as the bell rings, before anything is served.</summary>
        public void BellRinging()
        {
            talkingAtRing.Clear();
            foreach (int i in party) if (states[i].Arrived && states[i].Talking) talkingAtRing.Add(i);
        }

        /// <summary>
        /// Called by the serve station after a ring. Ringing it 3 times in 4 seconds, while a customer talks (and nothing
        /// was served), or as a customer reaches the bar gets a remark, at most one every <see cref="bellRemarkGap"/> seconds.
        /// </summary>
        public void BellRung(bool servedSomething)
        {
            float now = Time.time;
            bellRings.Add(now);
            while (bellRings.Count > 0 && now - bellRings[0] > bellSpamSeconds) bellRings.RemoveAt(0);
            if (party.Count == 0 || (Phase != Visit.AtBar && Phase != Visit.Served) || now - lastBellRemark < bellRemarkGap) return;
            string tag = null;
            int who = -1;
            var face = Expression.SideEye;
            if (bellRings.Count >= bellSpamRings) { tag = "bell_spam"; who = LeastRecentlyRemarked(); }
            if (tag == null && !servedSomething)
                foreach (int i in party)
                    if (states[i].Arrived && now - states[i].ArrivedAt <= bellWelcomeSeconds) { tag = "bell_welcome"; who = i; face = Expression.Happy; break; }
            if (tag == null && !servedSomething)
                foreach (int i in talkingAtRing)
                    if (party.Contains(i) && states[i].Arrived) { tag = "bell_interrupt"; who = i; face = Expression.Confused; break; }
            if (tag == null || who < 0) return;
            if (!Remark(who, tag, face, 2f)) return;
            lastBellRemark = now;
            if (tag == "bell_spam") bellRings.Clear();
        }

        // ------------------------------------------------------------------ the tip jar
        /// <summary>Puts the tip jar on the counter once it's been bought (does nothing before, or if it's there).</summary>
        void EnsureTipJar()
        {
            if (tipJar || TipBonus <= 0 || !serve || !serve.ServeSpot) return;
            var spot = serve.ServeSpot;
            Vector3 at = spot.position + spot.right * tipJarOffset.x + spot.up * tipJarOffset.y + spot.forward * tipJarOffset.z;
            tipJar = TipJar.Make(this, at, Quaternion.LookRotation(Flat(-spot.forward)), spot.root);
        }

        /// <summary>The player shook the tip jar at the customers: the nearest one says something (once in a while).</summary>
        public void TipJarShaken(Vector3 at)
        {
            if (party.Count == 0 || (Phase != Visit.AtBar && Phase != Visit.Served)) return;
            float now = Time.time, best = tipJarReach;
            int who = -1;
            foreach (int i in party)
            {
                var c = states[i];
                if (!c.Arrived || !c.Body.gameObject.activeSelf || now - c.lastTipJarAt < tipJarRemarkGap) continue;
                float d = Vector3.Distance(Flat(at), Flat(c.Body.position));
                if (d < best) { best = d; who = i; }
            }
            if (who < 0) return;
            states[who].lastTipJarAt = now;
            if (Remark(who, "tip_begging", Expression.SideEye, 1.2f)) states[who].cues.Add((now + 1.2f, Expression.Happy, 2f));
        }

        /// <summary>Everyone is served and has said their line: they head back out, one after the other.</summary>
        void LeaveBar()
        {
            for (int k = 0; k < party.Count; k++)
            {
                var c = states[party[k]];
                c.pathIndex = walkPath.Length - 2;
                c.startAt = Time.time + k * followDelay;
            }
            Phase = Visit.WalkingOut;
        }

        void GoAway()
        {
            foreach (int i in party)
            {
                var c = states[i];
                c.Bubble.Flash("", GameVisuals.Ink, 0f);
                c.Body.gameObject.SetActive(false);
                c.cues.Clear();
                StopTalking(c);
                if (c.Visit != null) c.VisitsDone++;
                c.Visit = null;
                c.Companion = false;
            }
            party.Clear();
            RefreshGiftShelf();   // a gift that wasn't given on its visit goes away with them
            Phase = Visit.Away;
            phaseUntil = Time.time + nextCustomerDelay;
            if (todaysGroups.Count > 0 && ++visitIndex >= todaysGroups.Count) EndDay();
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
            ClearOrder(c);
            c.orders.Add(order);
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
            string tipLine = c.Order.Tip > 0 ? $"  {GameVisuals.CoinIcon}{c.Order.Tip}" : "";
            var labels = c.Visit != null && c.Visit.IsChoice && c.orders.Count == c.Visit.Options.Count ? c.Visit.Options.Select(o => o.Label).ToList() : null;
            if (c.orders.Count > 1)
            {
                var parts = new List<string>();
                for (int k = 0; k < c.orders.Count; k++)
                {
                    var o = c.orders[k];
                    string label = labels != null && !string.IsNullOrEmpty(labels[k]) ? labels[k] + ": " : "";
                    string hint = c.Missed ? $"\n<size=55%><color=#BFE3FF>Tip: {o.Hint}</color></size>" : "";
                    parts.Add($"<color=#FFE699>{label}<b>{o.Name}</b></color>\n<size=70%>{Extras(o)}</size>{hint}");
                }
                c.Ticket.SetTitle($"<b>{c.DisplayName}</b>{tipLine}\n<size=75%>one of:</size>\n" + string.Join("\n", parts));
                c.Ticket.ShowBars(null);
                return;
            }
            var order = c.Order;
            string drinkName = string.IsNullOrEmpty(order.Name) ? "" : $"\n<color=#FFE699><b>{order.Name}</b></color>";
            string tip = c.Missed ? $"\n<size=60%><color=#BFE3FF>Tip: {order.Hint}</color></size>" : "";
            c.Ticket.SetTitle($"<b>{c.DisplayName}</b>{tipLine}{drinkName}\n<size=75%>{Extras(order)}</size>{tip}");
            c.Ticket.ShowBars(order.Target);
        }

        static string Extras(DrinkOrder o)
        {
            var extras = new List<string> { o.Method.ToString(), o.GlassVariant };
            if (o.Cold) extras.Add("Cold");
            if (o.Color != null) extras.Add(o.Color + " garnish");
            return string.Join(" · ", extras);
        }

        /// <summary>The longest a mood from a line shows, if the line is short (seconds).</summary>
        const float StoryMoodSeconds = 6f;

        /// <summary>Shows an eye expression on a customer, if their model has them.</summary>
        public void Face(int seat, Expression e, float seconds)
        {
            var f = seat >= 0 && seat < states.Count ? states[seat].Face : null;
            if (f && f.isActiveAndEnabled) f.Show(e, seconds);
        }

        /// <summary>Plays the moods queued by <see cref="Speak"/> when their time comes.</summary>
        void PlayCues()
        {
            for (int p = 0; p < party.Count; p++)
            {
                var c = states[party[p]];
                if (c.cues.Count == 0 || Time.time < c.cues[0].at) continue;
                var cue = c.cues[0];
                c.cues.RemoveAt(0);
                Face(party[p], cue.mood, cue.seconds);
            }
        }

        /// <summary>Something dropped, spilled or botched: the customers at the bar look shocked.</summary>
        void OnMishap(Vector3 where, string reaction)
        {
            if (Phase != Visit.AtBar && Phase != Visit.Served) return;
            foreach (int i in party) if (states[i].Arrived) Face(i, Expression.Shocked, 2f);
            if (reaction == null || Time.time - lastMishapRemark < mishapRemarkGap || rng.NextDouble() > mishapRemarkChance) return;
            // the customer who spoke up least recently says something about it, before whatever they were saying
            int who = LeastRecentlyRemarked();
            if (who < 0 || !Remark(who, reaction, Expression.Shocked, 2f)) return;
            states[who].RemarkedThisVisit = true;
            lastMishapRemark = Time.time;
        }

        /// <summary>The reaction model's line for this customer and event (live or shipped), or null to keep the game's own line.</summary>
        string React(SeatState c, string tag)
        {
            if (!useReactionModel || c?.Profile == null) return null;
            return ReactionService.Ensure().Line(c.DisplayName, tag);
        }

        /// <summary>Shows a line in a customer's speech bubble.</summary>
        public void Say(int seat, string text, Color color, float seconds)
        {
            states[seat].Bubble.Flash(text, color, seconds);
        }

        /// <summary>Seconds a sentence shows: long enough to read it comfortably (about 15 letters a second, plus a beat).</summary>
        public static float SentenceSeconds(string text)
        {
            int letters = Regex.Replace(text ?? "", "<[^>]*>", "").Length;
            return Mathf.Clamp(1.1f + letters * 0.065f, 2.2f, 7f);
        }

        /// <summary>A sentence this short is said together with the next one, if both still fit.</summary>
        const int ShortSentence = 28, MaxTogether = 80, LongSentence = 100;
        static readonly Regex SentenceEnd = new Regex(@"(?<=[.!?\u2026][""'\u201D)]*)\s+");
        static readonly Regex Wrapper = new Regex(@"^((?:<[^>]+>)*)(.*?)((?:</[^>]+>)*)$", RegexOptions.Singleline);

        /// <summary>
        /// Cuts what a customer says into bubbles of a sentence or so: never a wall of text. Lines (\n) are cut at
        /// sentence ends; a very short sentence goes with the next; a very long one is cut at the comma nearest its
        /// middle. Markup round a whole line (a colour, italics) is kept on each piece.
        /// </summary>
        public static List<string> Sentences(string text)
        {
            var result = new List<string>();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var m = Wrapper.Match(raw.Trim());
                string open = m.Groups[1].Value, inner = m.Groups[2].Value.Trim(), close = m.Groups[3].Value;
                if (inner.Length == 0) continue;
                var pieces = new List<string>();
                foreach (var sentence in SentenceEnd.Split(inner))
                    if (sentence.Trim().Length > 0) SplitLong(sentence.Trim(), pieces);
                string chunk = null;
                foreach (var piece in pieces)
                {
                    if (chunk != null && Letters(chunk) < ShortSentence && Letters(chunk) + 1 + Letters(piece) <= MaxTogether) { chunk += " " + piece; continue; }
                    if (chunk != null) result.Add(open + chunk + close);
                    chunk = piece;
                }
                if (chunk != null) result.Add(open + chunk + close);
            }
            return result;
        }

        static void SplitLong(string sentence, List<string> into)
        {
            if (Letters(sentence) <= LongSentence) { into.Add(sentence); return; }
            int mid = sentence.Length / 2, cut = -1;
            for (int i = sentence.IndexOf(", "); i >= 0; i = sentence.IndexOf(", ", i + 1))
                if (cut < 0 || Mathf.Abs(i - mid) < Mathf.Abs(cut - mid)) cut = i;
            if (cut < 0) { into.Add(sentence); return; }
            SplitLong(sentence.Substring(0, cut + 1), into);
            SplitLong(sentence.Substring(cut + 2), into);
        }

        static int Letters(string text) => Regex.Replace(text, @"<[^>]*>|\[[^\]]*\]", "").Length;

        /// <summary>
        /// Says a line one sentence at a time (see <see cref="Sentences"/>), each for as long as it takes to read. Mood
        /// tags in it ("Hello! [shy] May I…") come out of the text and play on their face when their sentence shows. The
        /// moods start no sooner than <paramref name="delay"/> seconds (e.g. after the happy face for a perfect drink).
        /// <paramref name="footer"/> is a small line under every sentence (their order, the coins), still showing after
        /// the last one. Returns the seconds it takes.
        /// </summary>
        float Speak(int seat, string line, Color color, float delay, string footer = null)
        {
            var c = states[seat];
            line = PlayerWord.Replace(line ?? "", playerName);
            c.LastLine = line;
            StopTalking(c);
            c.cues.Clear();
            c.talkColor = color;
            c.talkFooter = footer;
            float t = 0f;
            var tags = new List<(int at, Expression mood)>();
            var moods = new List<(float at, Expression mood)>();
            foreach (var sentence in Sentences(line))
            {
                tags.Clear();
                string text = FaceExpressions.TakeTags(sentence, tags);
                if (Letters(text) == 0) { foreach (var g in tags) moods.Add((t, g.mood)); continue; }   // a tag on its own
                float seconds = SentenceSeconds(text);
                int length = Mathf.Max(1, Letters(text));
                foreach (var g in tags) moods.Add((t + seconds * 0.8f * Mathf.Clamp01(VisibleLength(text, g.at) / (float)length), g.mood));
                c.talk.Add((text, seconds));
                t += seconds;
            }
            if (c.talk.Count == 0 && !string.IsNullOrEmpty(footer)) { c.talk.Add(("", SentenceSeconds(footer))); t = c.talk[0].seconds; }
            for (int k = 0; k < moods.Count; k++)
            {
                float at = Mathf.Max(delay, moods[k].at);
                float end = k + 1 < moods.Count ? Mathf.Max(delay, moods[k + 1].at) : Mathf.Max(t, at + StoryMoodSeconds * 0.5f);
                c.cues.Add((Time.time + at, moods[k].mood, Mathf.Max(1.2f, end - at)));
            }
            c.talkNext = 0f;
            PlayTalk();
            PlayCues();
            return t;
        }

        static void StopTalking(SeatState c)
        {
            if (c.Voice) c.Voice.Stop();
            c.talk.Clear();
            c.talkEnds = 0f;
            c.talkCurrent = null;
        }

        /// <summary>Shows each customer's next sentence when the one before has had its time.</summary>
        void PlayTalk()
        {
            for (int p = 0; p < party.Count; p++)
            {
                var c = states[party[p]];
                if (c.talk.Count == 0 || Time.time < c.talkNext) continue;
                var (text, seconds) = c.talk[0];
                c.talk.RemoveAt(0);
                bool last = c.talk.Count == 0;
                string footer = string.IsNullOrEmpty(c.talkFooter) ? "" : $"<size=72%>{c.talkFooter}</size>";
                string shown = text.Length == 0 ? footer : footer.Length == 0 ? text : text + "\n" + footer;
                // the last sentence stays a little longer; the one before it stays up until the next replaces it
                Say(party[p], shown, c.talkColor, last ? seconds + 1.5f : seconds + 0.5f);
                c.talkCurrent = text;
                if (text.Length > 0 && c.Voice) c.Voice.Say(text);
                if (text.Length > 0 && subtitleBar) subtitleBar.Said(c.Bubble, GameVisuals.Named(c.Profile), text, last ? seconds + 1.5f : seconds + 0.5f);
                c.talkNext = Time.time + seconds;
                c.talkEnds = Time.time + seconds;
            }
        }

        /// <summary>How many characters a reader has seen at index <paramref name="upTo"/> of rich text (markup doesn't count).</summary>
        static int VisibleLength(string text, int upTo) => Regex.Replace(text.Substring(0, Mathf.Clamp(upTo, 0, text.Length)), "<[^>]*>", "").Length;

        /// <summary>Hands a drink to whoever it suits best. See <see cref="TryServe(ServedDrink, int, out string)"/>.</summary>
        public bool TryServe(ServedDrink drink, out string summary) => TryServe(drink, -1, out summary);

        /// <summary>
        /// Hands a drink over and says how it went. <paramref name="slot"/> -1 (the middle coaster) gives it to the open
        /// order it matches best (fewest penalty points); 0 or 1 (a side coaster) to the customer sitting there (or, with nobody there, as for -1). On a
        /// choice visit it counts as the answer it's closest to. When <see cref="PayRules.Accepts"/> allows the penalty
        /// count, the customer takes it and pays (less for each penalty); otherwise they refuse it and keep waiting.
        /// </summary>
        public bool TryServe(ServedDrink drink, int slot, out string summary)
        {
            if (slot >= 0 && !party.Any(i => states[i].Slot == slot)) slot = -1;   // nobody sits there: whoever it suits
            int best = -1, option = 0, penalties = int.MaxValue;
            for (int i = 0; i < states.Count; i++)
            {
                var s = states[i];
                if (s.Order == null) continue;
                if (slot >= 0 && !(party.Contains(i) && s.Slot == slot)) continue;
                for (int k = 0; k < s.orders.Count; k++)
                {
                    int p = Finishing.Penalties(s.orders[k], drink);
                    if (p < penalties) { penalties = p; best = i; option = k; }
                }
            }
            if (best < 0) { summary = slot >= 0 ? "Nobody's waiting at this spot" : "Nobody's waiting for a drink"; return false; }

            var c = states[best];
            var order = c.orders[option];
            var story = c.Visit != null && c.Script != null ? c.Visit : null;
            var miss = Finishing.Check(order, drink);
            string detail = miss == Mismatch.None ? "" : Explain(order, drink, miss);
            string what = string.IsNullOrEmpty(detail) ? "" : "\n<size=75%>" + detail + "</size>";
            string points = penalties == 1 ? "1 penalty" : $"{penalties} penalties";
            if (pay.Accepts(penalties))
            {
                int coins = pay.Pay(order.Tip, penalties) + TipBonus;
                ServedCount++;
                DayServed++;
                Money += coins;
                DayCoins += coins;
                string coinLine = $"+{coins}{GameVisuals.CoinIcon}" + (penalties > 0 ? $" ({points})" : "");

                string line;
                if (story != null)
                {
                    string mistake = penalties > 0 ? c.Script.Mistakes[Mathf.Min(penalties, 2) - 1] ?? "Close enough, I'll take it." : null;
                    string after = AfterLine(c, option);
                    line = (mistake != null ? $"<i>{mistake}</i>\n" : "") + after;
                }
                else
                {
                    var tale = c.Profile.story;
                    string next = c.StoryIndex < tale.Length ? tale[c.StoryIndex++] : c.Profile.storyDone;
                    string reaction = React(c, ReactionTags.ForServe(order, drink, miss, true));
                    line = (reaction ?? (penalties == 0 ? Pick(c.Profile.thanks) : "Close enough, I'll take it.")) + "\n" + next;
                }
                // A perfect drink gets the happy face first; "close enough" gets no reaction. Then the line's moods.
                if (penalties == 0) Face(best, Expression.Happy, 2f);
                Speak(best, line, GameVisuals.Good, penalties == 0 ? 2f : 0f, coinLine + (detail.Length > 0 ? " " + detail : ""));
                ClearOrder(c);
                ShowTicket(best);
                FinishIfAllServed();
                summary = penalties == 0
                    ? $"{c.DisplayName} loved it! +{coins}{GameVisuals.CoinIcon}"
                    : $"{c.DisplayName} took it: +{coins}{GameVisuals.CoinIcon} ({points})\n<size=75%>{detail}</size>";
                return true;
            }

            c.Missed = true;
            string no = story != null && c.Script.Mistakes[2] != null ? c.Script.Mistakes[2] : React(c, "refused") ?? Pick(c.Profile.wrong);
            Speak(best, no, GameVisuals.Bad, 0f, $"{points}: {detail}" + (string.IsNullOrEmpty(c.OrderLine) ? "" : "\n" + c.OrderLine));
            c.cues.Clear();
            Face(best, Expression.Confused, 3f);   // polite: a puzzled tilt and a question mark
            ShowTicket(best);
            summary = $"{c.DisplayName} refused it ({points})\n<size=75%>{detail}</size>";
            return false;
        }

        /// <summary>What a scripted customer says after the drink they took (and, on a choice visit, records their answer).</summary>
        string AfterLine(SeatState c, int option)
        {
            var v = c.Visit;
            if (v.Options.Count > 0)
            {
                var o = v.Options[Mathf.Clamp(option, 0, v.Options.Count - 1)];
                if (v.IsChoice && !string.IsNullOrEmpty(o.Label)) answers[c.Script.Name] = o.Label;
                return string.IsNullOrEmpty(o.After) ? Pick(c.Profile.thanks) : o.After;
            }
            // their usual, on the gift visit: the closing line if they got the gift (and gave that answer before)
            bool closes = !string.IsNullOrEmpty(v.Closing) && (!v.HasGift || c.GotGift)
                          && (string.IsNullOrEmpty(v.ClosingIf) || string.Equals(StoryAnswer(c.Script.Name), v.ClosingIf, StringComparison.OrdinalIgnoreCase));
            return closes ? v.Closing : Pick(c.Profile.thanks);
        }

        /// <summary>Once everyone at the bar has their drink, they stay for their lines, then leave.</summary>
        void FinishIfAllServed()
        {
            if (Phase != Visit.AtBar && Phase != Visit.WalkingIn) return;
            float longest = leaveDelay;
            foreach (int i in party)
            {
                var c = states[i];
                if (!c.Arrived || c.Order != null) return;
                longest = Mathf.Max(longest, c.cues.Count > 0 ? c.cues[c.cues.Count - 1].at + c.cues[c.cues.Count - 1].seconds - Time.time : 0f);
            }
            float reading = 0f;
            foreach (int i in party)
            {
                var c = states[i];
                float left = c.talkEnds - Time.time;
                foreach (var t in c.talk) left += t.seconds;
                reading = Mathf.Max(reading, left + 1f);
            }
            Phase = Visit.Served;
            phaseUntil = Time.time + Mathf.Max(longest, reading);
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

        string Pick(string[] lines) => lines == null || lines.Length == 0 ? "" : lines[rng.Next(lines.Length)];
    }
}
