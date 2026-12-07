using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// The pause between two days. After the day's last customer leaves, everything fades to black and a panel floats
    /// in front of the player with the day's takings and two choices: <b>Go to the store</b> (buy gifts and the tip jar
    /// with the coins you've earned) or <b>Next day</b> (the bar fades back in and the next day's first customer comes).
    /// Nothing happens in the bar until the player picks Next day.
    ///
    /// A gift is for one customer: on their gift visit (their next visit, without a story) they thank you and tip double
    /// for that drink. The tip jar adds coins to every drink served from then on. What's for sale is the Items list
    /// below, plus the gifts from the story files (see <see cref="UseGifts"/>).
    ///
    /// The panel is the prefab <c>Prefabs/UI/DayBreakPanel.prefab</c>; its buttons are the same poke buttons as the
    /// serve panel's. The Drink Game opens it (its Day Break field).
    /// </summary>
    public class DayBreak : MonoBehaviour
    {
        public enum Effect { Gift, TipJar }
        public enum Page { Closed, Summary, Store }

        [Serializable]
        public class Item
        {
            public string name = "Gift";
            [Tooltip("One short line under the name.")] public string description = "";
            public int price = 15;
            public Effect effect = Effect.Gift;
            [Tooltip("Gift: who it's for (their number in the Drink Game's Customers list, from 0).")] public int forCustomer;
            [Tooltip("Gift: what they say when they get it.")] [TextArea] public string thanks = "For me? Thank you!";
            [Tooltip("Tip jar: extra coins on every drink served.")] public int tipBonus = 2;
        }

        /// <summary>One row of the store: its text and its Buy button.</summary>
        [Serializable]
        public class Row
        {
            public TMP_Text text;
            public TMP_Text price;
            public XRBaseInteractable buy;
            public TMP_Text buyCaption;
        }

        [Header("For sale")]
        [SerializeField] List<Item> items = new List<Item>();

        [Header("Look")]
        [Tooltip("How far in front of the player's eyes (m) the panel floats, and how far below eye level.")]
        public float distance = 0.55f;
        public float below = 0.12f;
        [Tooltip("Seconds to fade to black, and back.")]
        public float fadeSeconds = 0.6f;

        [Header("Set in the prefab")]
        [SerializeField] GameObject panel;
        [SerializeField] GameObject summaryPage;
        [SerializeField] GameObject storePage;
        [SerializeField] TMP_Text summaryTitle;
        [SerializeField] TMP_Text summaryBody;
        [SerializeField] TMP_Text storeTitle;
        [SerializeField] List<Row> rows = new List<Row>();
        [SerializeField] XRBaseInteractable storeButton;
        [SerializeField] XRBaseInteractable nextDayButton;
        [SerializeField] XRBaseInteractable backButton;
        [SerializeField] XRBaseInteractable storeNextDayButton;
        [Tooltip("A see-through black material for the fade (Resources/Moonlit/FadeBlack.mat).")]
        [SerializeField] Material fadeMaterial;

        public Page Current { get; private set; } = Page.Closed;
        /// <summary>True while fading in or out: the buttons do nothing.</summary>
        public bool Busy { get; private set; }
        public IReadOnlyList<Item> Items => items;
        public XRBaseInteractable StoreButton => storeButton;
        public XRBaseInteractable NextDayButton => nextDayButton;
        public XRBaseInteractable BackButton => backButton;
        public XRBaseInteractable StoreNextDayButton => storeNextDayButton;
        public XRBaseInteractable BuyButton(int item) => item >= 0 && item < rows.Count ? rows[item].buy : null;
        /// <summary>How many renderers are switched off while the panel shows.</summary>
        public int HiddenCount => hidden.Count;

        DrinkGame game;
        readonly HashSet<int> bought = new HashSet<int>();   // one-off items (the tip jar) already bought
        readonly List<Renderer> hidden = new List<Renderer>();
        readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        Camera cam;
        CameraClearFlags clearBefore;
        Color backgroundBefore;
        Transform fade;
        Material fadeInstance;
        bool hooked;

        void Awake()
        {
            panel.SetActive(false);
            Hook(true);
        }

        void OnDestroy()
        {
            Hook(false);
            if (fadeInstance) Destroy(fadeInstance);
        }

        void Hook(bool on)
        {
            if (on == hooked) return;
            hooked = on;
            Bind(storeButton, OpenStore, on);
            Bind(nextDayButton, NextDay, on);
            Bind(backButton, BackToSummary, on);
            Bind(storeNextDayButton, NextDay, on);
            for (int i = 0; i < rows.Count; i++)
            {
                int k = i;
                if (!rows[i].buy) continue;
                if (on) rows[i].buy.selectEntered.AddListener(_ => Buy(k));
                else rows[i].buy.selectEntered.RemoveAllListeners();
            }
        }

        static void Bind(XRBaseInteractable b, Action a, bool on)
        {
            if (!b) return;
            if (on) b.selectEntered.AddListener(_ => a());
            else b.selectEntered.RemoveAllListeners();
        }

        // ------------------------------------------------------------------ opening and closing
        /// <summary>Fades to black and shows the day's summary. The Drink Game calls this when the day ends.</summary>
        public void Open(DrinkGame owner)
        {
            if (Current != Page.Closed || Busy) return;
            game = owner;
            StartCoroutine(OpenRoutine());
        }

        IEnumerator OpenRoutine()
        {
            Busy = true;
            yield return Fade(0f, 1f);
            HideWorld(true);
            PlaceInFront();
            panel.SetActive(true);
            ShowPage(Page.Summary);
            yield return Fade(1f, 0f);
            Busy = false;
        }

        /// <summary>Next day: fades out, brings the bar back and starts the next day.</summary>
        public void NextDay()
        {
            if (Current == Page.Closed || Busy) return;
            StartCoroutine(CloseRoutine());
        }

        IEnumerator CloseRoutine()
        {
            Busy = true;
            yield return Fade(0f, 1f);
            panel.SetActive(false);
            Current = Page.Closed;
            HideWorld(false);
            if (game) game.BeginNextDay();
            yield return Fade(1f, 0f);
            Busy = false;
        }

        void PlaceInFront()
        {
            var head = Cam() ? Cam().transform : transform;
            Vector3 forward = head.forward; forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 pos = head.position + forward * distance + Vector3.down * below;
            panel.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head.position, Vector3.up));
        }

        Camera Cam()
        {
            if (!cam) cam = Camera.main;
            return cam;
        }

        /// <summary>
        /// Switches off everything that draws except the player's hands and this panel, and makes the background
        /// black; or puts it all back exactly as it was.
        /// </summary>
        void HideWorld(bool hide)
        {
            var c = Cam();
            if (hide)
            {
                hidden.Clear();
                hiddenCanvases.Clear();
                Transform rig = c ? RigRoot(c.transform) : null;
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!r.enabled || r.transform.IsChildOf(transform) || (rig && r.transform.IsChildOf(rig)) || (fade && r.transform == fade)) continue;
                    r.enabled = false;
                    hidden.Add(r);
                }
                foreach (var cv in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!cv.enabled || cv.transform.IsChildOf(transform) || (rig && cv.transform.IsChildOf(rig))) continue;
                    cv.enabled = false;
                    hiddenCanvases.Add(cv);
                }
                if (c)
                {
                    clearBefore = c.clearFlags;
                    backgroundBefore = c.backgroundColor;
                    c.clearFlags = CameraClearFlags.SolidColor;
                    c.backgroundColor = Color.black;
                }
            }
            else
            {
                foreach (var r in hidden) if (r) r.enabled = true;
                foreach (var cv in hiddenCanvases) if (cv) cv.enabled = true;
                hidden.Clear();
                hiddenCanvases.Clear();
                if (c)
                {
                    c.clearFlags = clearBefore;
                    c.backgroundColor = backgroundBefore;
                }
            }
        }

        /// <summary>The XR rig the camera belongs to (its hands stay visible), or the camera itself.</summary>
        static Transform RigRoot(Transform camera)
        {
            var t = camera;
            while (t.parent) t = t.parent;
            return t;
        }

        void LateUpdate()
        {
            // something may switch a renderer back on while it's hidden (a label's text, a pour stream): keep it off
            if (Current == Page.Closed || hidden.Count == 0) return;
            for (int i = 0; i < hidden.Count; i++)
                if (hidden[i] && hidden[i].enabled) hidden[i].enabled = false;
            if (fade && Cam()) fade.SetPositionAndRotation(Cam().transform.position, Cam().transform.rotation);
        }

        /// <summary>A black sphere around the player's head, from see-through to solid (or back).</summary>
        IEnumerator Fade(float from, float to)
        {
            var c = Cam();
            if (!c || !fadeMaterial || fadeSeconds <= 0f) yield break;
            if (!fade)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Day Break Fade";
                Destroy(go.GetComponent<Collider>());
                go.transform.localScale = Vector3.one * 0.3f;   // around the eyes, inside reach of nothing
                fadeInstance = new Material(fadeMaterial);
                go.GetComponent<MeshRenderer>().sharedMaterial = fadeInstance;
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fade = go.transform;
            }
            fade.gameObject.SetActive(true);
            for (float t = 0f; ; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.Clamp01(t / fadeSeconds);
                fadeInstance.SetColor("_BaseColor", new Color(0f, 0f, 0f, Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, k))));
                fade.SetPositionAndRotation(c.transform.position, c.transform.rotation);
                if (k >= 1f) break;
                yield return null;
            }
            if (to <= 0f) fade.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ pages
        void ShowPage(Page page)
        {
            Current = page;
            summaryPage.SetActive(page == Page.Summary);
            storePage.SetActive(page == Page.Store);
            if (page == Page.Summary) DrawSummary();
            if (page == Page.Store) DrawStore();
        }

        public void OpenStore() { if (!Busy && Current == Page.Summary) ShowPage(Page.Store); }
        public void BackToSummary() { if (!Busy && Current == Page.Store) ShowPage(Page.Summary); }

        void DrawSummary()
        {
            if (!game) return;
            summaryTitle.text = $"{GameVisuals.MoonIcon} <b>Day {game.DayNumber} is over</b>";
            var lines = new List<string>
            {
                $"Earned today   {GameVisuals.CoinIcon} <b>{game.DayCoins}</b>",
                $"Drinks served   {GameVisuals.GlassIcon} <b>{game.DayServed}</b>",
                $"In your purse   {GameVisuals.CoinIcon} <b>{game.Money}</b>",
            };
            var gifts = game.Seats.Select((s, i) => (s, i)).Where(p => game.GiftWaiting(p.i)).Select(p => p.s.DisplayName).ToList();
            if (gifts.Count > 0) lines.Add($"<size=80%><color=#FFE699>Gift wrapped for {string.Join(", ", gifts)}</color></size>");
            lines.Add($"<size=80%>Tomorrow is Day {game.NextDayNumber}</size>");
            summaryBody.text = string.Join("\n", lines);
        }

        void DrawStore()
        {
            if (!game) return;
            storeTitle.text = $"<b>Store</b>   <size=80%>you have {GameVisuals.CoinIcon} <b>{game.Money}</b></size>";
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                bool has = i < items.Count;
                row.text.transform.parent.gameObject.SetActive(has);
                if (!has) continue;
                var item = items[i];
                string who = item.effect == Effect.Gift && item.forCustomer >= 0 && item.forCustomer < game.Seats.Count
                    ? $"For {game.Seats[item.forCustomer].DisplayName}: " : "";
                row.text.text = $"<b>{item.name}</b>\n<size=70%>{who}{item.description}</size>";
                row.price.text = $"{GameVisuals.CoinIcon}{item.price}";
                row.buyCaption.text = State(i) switch
                {
                    Stock.Wrapped => "<size=80%>Wrapped</size>",
                    Stock.Owned => "<size=80%>Owned</size>",
                    Stock.TooLate => "<color=#BFBFBF><size=70%>Too late</size></color>",
                    Stock.TooDear => "<color=#FF9A8F><size=80%>Need more</size></color>",
                    _ => "Buy",
                };
            }
        }

        enum Stock { ForSale, TooDear, Wrapped, Owned, TooLate }

        Stock State(int i)
        {
            var item = items[i];
            if (item.effect == Effect.TipJar && bought.Contains(i)) return Stock.Owned;
            if (item.effect == Effect.Gift && game.GiftWaiting(item.forCustomer)) return Stock.Wrapped;
            if (item.effect == Effect.Gift && game.GiftTooLate(item.forCustomer)) return Stock.TooLate;
            return game.Money < item.price ? Stock.TooDear : Stock.ForSale;
        }

        /// <summary>
        /// Puts these gifts on sale in place of the gifts set in the Inspector (other items, like the tip jar, stay).
        /// The Drink Game calls it at the start with the gifts from the story files. Only as many items as there are
        /// rows on the store page show.
        /// </summary>
        public void UseGifts(IEnumerable<Item> gifts)
        {
            var kept = items.Where(it => it.effect != Effect.Gift).ToList();
            items = gifts.Concat(kept).ToList();
            bought.Clear();
            if (items.Count > rows.Count)
                Debug.LogWarning($"[Moonlit] {name}: {items.Count} things for sale but only {rows.Count} rows in the store; the rest don't show", this);
        }

        /// <summary>Buys item <paramref name="i"/> if it's for sale and affordable. True if it was bought.</summary>
        public bool Buy(int i)
        {
            if (Busy || Current != Page.Store || !game || i < 0 || i >= items.Count || State(i) != Stock.ForSale) return false;
            var item = items[i];
            if (!game.Spend(item.price)) return false;
            if (item.effect == Effect.Gift) game.WrapGift(item.forCustomer, item.name, item.thanks);
            else { game.AddTipBonus(item.tipBonus); bought.Add(i); }
            DrawStore();
            return true;
        }
    }
}
