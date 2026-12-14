using System.Collections.Generic;
using MoonlitTails.Drinks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    public enum ContainerKind
    {
        /// <summary>A serving glass. Takes a whole drink from the Shake Mixer (mixed), or layers from the Stir Cup.</summary>
        Glass,
        /// <summary>Mix two things by stirring (bar spoon) or shaking by hand. Pouring into a glass adds one layer.</summary>
        StirCup,
        /// <summary>Mix two things the same way. Pouring into a glass pours the whole drink as a mixed drink.</summary>
        ShakeMixer,
    }

    /// <summary>
    /// A glass, the Stir Cup or the Shake Mixer, with what's in it.
    ///
    /// Mixing vessels (Stir Cup, Shake Mixer) hold at most two unmixed parts. Stir or shake to combine them; the wrong
    /// method does nothing, and the same ingredient can't go in twice. A single combined liquid can be poured on:
    /// into the other vessel (as one part), or into a glass. From the Shake Mixer the whole drink goes into the glass
    /// as a mixed drink. From the Stir Cup each tilt pours one 1-unit layer, as many times as the drink has units.
    ///
    /// Glasses hold either one mixed drink or up to their capacity of layers, plus ice, a garnish and the
    /// end-of-drink stat adjustment. Tip anything out over nothing to empty it.
    /// </summary>
    public class DrinkContainer : Pourer
    {
        public static readonly List<DrinkContainer> All = new List<DrinkContainer>();
        public const int VesselCapacity = 5;

        public ContainerKind kind;
        [Tooltip("For glasses: the variant customers ask for, e.g. Highball. For the vessels: Stir Cup / Shake Mixer.")] public string variant;
        public GlassLength length = GlassLength.Medium;
        [Tooltip("The label shows while a hand is closer than this (m). 0 = always.")]
        [SerializeField] float showNearHand = -1f;   // -1 = default: 0.2 m for glasses, 0.4 m for the vessels (you pour into them from above)
        [Tooltip("A vessel that has to be closed with its cap (a Container Cap) before it can be shaken.")]
        [SerializeField] bool needsCap;
        [Tooltip("The liquid's outline, bottom to top: (radius, height) in metres from the model's origin (its bottom centre), " +
                 "just inside the wall from the inner floor to just under the rim. Values come from LIQUID_SHAPES in " +
                 "Art/Bar/moonlit_kit.py. Empty = a plain cylinder inside the bounds.")]
        [SerializeField] Vector2[] liquidShape;

        // mixing vessels
        readonly List<Liquid> parts = new List<Liquid>();
        int layersPoured;   // layers already poured from the Stir Cup's drink
        int LayerPoursLeft => parts.Count == 1 && parts[0].IsPrepared ? parts[0].Units - layersPoured : 0;

        // glasses
        Liquid mixed;
        readonly List<Liquid> layers = new List<Liquid>();
        LayerResult? layered;   // Layering.Resolve(layers), kept until a layer is added or the glass is cleared
        LayerResult Layered => layered ??= Layering.Resolve(layers, length);
        Taste adjust;
        public bool Cold { get; private set; }
        public Garnish Garnish { get; private set; }

        public FloatingLabel Label { get; private set; }
        public bool IsGlass => kind == ContainerKind.Glass;
        public bool NeedsCap => needsCap;
        /// <summary>The cap on this vessel, or null. While it's on, nothing pours in or out.</summary>
        public ContainerCap Cap { get; private set; }
        public bool Capped => Cap;
        public bool IsHeld => grab.isSelected;
        public int Capacity => IsGlass ? Glass.Capacity(length) : VesselCapacity;

        XRGrabInteractable grab;
        PropRespawn home;
        Transform liquidRoot;
        readonly List<MeshRenderer> liquidBits = new List<MeshRenderer>();   // a pool: reused, never destroyed
        GameObject iceBits;   // a copy of the Ice prefab, made the first time the glass gets ice

        // refreshes are batched: a change marks the container, and DrinkGame's LateUpdate redraws each one once
        static readonly HashSet<DrinkContainer> dirty = new HashSet<DrinkContainer>();
        static readonly List<DrinkContainer> refreshing = new List<DrinkContainer>();

        // shake detection
        Vector3 lastPos, lastDir;
        readonly Queue<float> reversals = new Queue<float>();
        float lastShakeTime = -10f;
        float lastShakeMotionTime = -10f;
        AudioSource shakeSource;

        void Awake()
        {
            if (string.IsNullOrEmpty(variant))
            {
                Debug.LogError($"[Moonlit] {name}: DrinkContainer has no variant name set", this);
                enabled = false;   // never enabled, so it's never in All and nothing below is reached
                return;
            }
            MeasureShape();
            grab = GetComponent<XRGrabInteractable>();
            home = GetComponent<PropRespawn>();

            liquidRoot = new GameObject("Liquid").transform;
            liquidRoot.SetParent(transform, false);
            liquidRoot.localRotation = Quaternion.FromToRotation(Vector3.up, upAxis);
            if (liquidShape == null || liquidShape.Length < 2)
            {
                // no outline set: a cylinder inside the bounds, measured from their bottom centre
                liquidRoot.localPosition = bounds.center - upAxis * HalfHeight;
                float r = GameVisuals.Radius(bounds, upAxis) * 0.78f;
                liquidShape = new[] { new Vector2(r, HalfHeight * 0.1f), new Vector2(r, HalfHeight * 1.72f) };
            }

            Label = FloatingLabel.Create(transform, OpeningWorld.y - transform.position.y + 0.05f, IsGlass ? 0.22f : 0.26f);
            Label.showNearHand = showNearHand >= 0f ? showNearHand : IsGlass ? 0.2f : 0.4f;
            lastPos = transform.position;
            RefreshNow();
        }

        void OnEnable() => All.Add(this);
        protected override void OnDisable()
        {
            base.OnDisable();
            All.Remove(this);
            lastShakeMotionTime = -10f;
            if (Label) Label.suppress = false;
            BarAudio.SetLoopPlaying(gameObject, ref shakeSource, BarAudio.ShakeClip, false);
        }

        // ------------------------------------------------------------------ geometry
        float HalfHeight => GameVisuals.Extent(bounds, upAxis);
        public Vector3 OpeningWorld => transform.TransformPoint(bounds.center + upAxis * HalfHeight);
        public Vector3 BottomWorld => transform.TransformPoint(bounds.center - upAxis * HalfHeight);
        public Vector3 CenterWorld => transform.TransformPoint(bounds.center);
        public float OpeningRadiusWorld => GameVisuals.Radius(bounds, upAxis) * transform.lossyScale.x;
        bool Upright => Vector3.Angle(transform.TransformDirection(upAxis), Vector3.up) < 45f;

        /// <summary>The container whose mouth is under a pouring spout.</summary>
        public static DrinkContainer FindBelow(Vector3 spout, DrinkContainer except)
        {
            DrinkContainer best = null; float bestD = float.MaxValue;
            foreach (var c in All)
            {
                if (c == except || !c.Upright || c.Capped) continue;
                Vector3 o = c.OpeningWorld;
                float dy = spout.y - o.y;
                if (dy < -0.03f || dy > 0.6f) continue;
                float d = new Vector2(spout.x - o.x, spout.z - o.z).magnitude;
                if (d > c.OpeningRadiusWorld + 0.035f) continue;
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        /// <summary>The closest upright glass whose rim is within <paramref name="reach"/> of a point.</summary>
        public static DrinkContainer FindGlassNear(Vector3 p, float reach)
        {
            DrinkContainer best = null; float bestD = reach;
            foreach (var c in All)
            {
                if (!c.IsGlass || !c.Upright) continue;
                Vector3 o = c.OpeningWorld;
                float horizontal = new Vector2(p.x - o.x, p.z - o.z).magnitude;
                float d = Mathf.Max(0, horizontal - c.OpeningRadiusWorld) + Mathf.Abs(p.y - o.y) * 0.5f;
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        /// <summary>The closest open vessel that needs a cap, with its mouth within <paramref name="reach"/> of a point.</summary>
        public static DrinkContainer FindNeedingCap(Vector3 p, float reach)
        {
            DrinkContainer best = null; float bestD = reach;
            foreach (var c in All)
            {
                if (!c.needsCap || c.Capped) continue;
                float d = Vector3.Distance(p, c.OpeningWorld);
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        /// <summary>The mixing vessel a point (a spoon tip) is inside.</summary>
        public static DrinkContainer FindVesselContaining(Vector3 p)
        {
            foreach (var c in All)
            {
                if (c.IsGlass || !c.Upright || c.Capped) continue;
                Vector3 o = c.OpeningWorld, b = c.BottomWorld;
                if (p.y < b.y - 0.01f || p.y > o.y + 0.03f) continue;
                if (new Vector2(p.x - o.x, p.z - o.z).magnitude <= c.OpeningRadiusWorld * 1.15f + 0.01f) return c;
            }
            return null;
        }

        // ------------------------------------------------------------------ state
        /// <summary>Unmixed parts in a Stir Cup / Shake Mixer (0, 1 or 2).</summary>
        public int PartCount => parts.Count;
        public bool IsEmpty => IsGlass ? mixed == null && layers.Count == 0 : parts.Count == 0;
        public int Units
        {
            get
            {
                if (IsGlass) return mixed != null ? mixed.Units : layers.Count;
                int units = -layersPoured;
                foreach (var p in parts) units += p.Units;
                return units;
            }
        }
        public PrepMethod Method => mixed != null ? PrepMethod.Mixed : PrepMethod.Layered;
        public int AdjustmentLeft => IsEmpty ? 0 : Finishing.AdjustmentPoints(Method) - adjust.AbsTotal;

        /// <summary>The drink's stats before the end-of-drink adjustment.</summary>
        public Taste RawStats
        {
            get
            {
                if (mixed != null) return mixed.Stats;
                if (layers.Count > 0) return Layered.Stats;
                return Taste.Zero;
            }
        }

        public Taste FinalStats => RawStats + adjust;

        public ServedDrink ToServed() => new ServedDrink
        {
            Stats = FinalStats, Method = Method, GlassVariant = variant, Cold = Cold, Color = Garnish ? Garnish.color : null,
        };

        // ------------------------------------------------------------------ receiving
        public bool ReceiveIngredient(Ingredient ingredient, out string message)
        {
            if (IsGlass)
            {
                message = "Make it in the Stir Cup or Shake Mixer first";
                return false;
            }
            return AddPart(Liquid.Of(ingredient), ingredient.DisplayName, out message);
        }

        bool AddPart(Liquid l, string what, out string message)
        {
            if (parts.Count >= 2) { message = "Mix what's in here first"; return false; }
            if (layersPoured > 0) { message = "Finish pouring this drink (or tip it out) first"; return false; }
            if (parts.Count == 1 && parts[0].SharesIngredientWith(l)) { message = "Already in here (no self-mixing)"; return false; }
            if (Units + l.Units > VesselCapacity) { message = "Too full"; return false; }
            parts.Add(l);
            message = parts.Count == 2 ? $"+ {what}: now stir or shake" : $"+ {what}";
            Refresh();
            return true;
        }

        bool ReceiveMixed(Liquid l, out string message)
        {
            if (!l.IsPrepared) { message = "A drink needs a base and a modifier"; return false; }
            if (!IsEmpty) { message = "Empty the glass first"; return false; }
            if (l.Units > Capacity) { message = $"Too much for this glass ({l.Units}/{Capacity} units)"; return false; }
            mixed = l;
            message = "Mixed drink poured";
            Refresh();
            return true;
        }

        /// <summary>Returns true if the layer went in (even if it collapsed; then <paramref name="collapsed"/> is true).</summary>
        bool ReceiveLayer(Liquid l, out string message, out bool collapsed)
        {
            collapsed = false;
            if (!l.IsPrepared) { message = "Layers must be prepared drinks (base + modifier)"; return false; }
            if (mixed != null) { message = "This glass already has a mixed drink"; return false; }
            if (layers.Count >= Capacity) { message = "The glass is full"; return false; }
            int collapsedBefore = layers.Count > 0 ? CollapsedCount() : 0;
            layers.Add(l);
            layered = null;
            collapsed = CollapsedCount() > collapsedBefore;
            message = collapsed ? "The layers collapsed!" : $"Layer {layers.Count} poured";
            Refresh();
            return true;
        }

        int CollapsedCount()
        {
            int n = 0;
            foreach (bool c in Layered.Collapsed) if (c) n++;
            return n;
        }

        public bool AddIce(out string message)
        {
            if (!IsGlass) { message = "Ice goes in the glass"; return false; }
            if (Cold) { message = "Already has ice"; return false; }
            Cold = true;
            message = "Ice: Cold";
            Refresh();
            return true;
        }

        public void AttachGarnish(Garnish g)
        {
            if (Garnish && Garnish != g) Garnish.Detach(true);
            Garnish = g;
            Vector3 side = Vector3.Cross(Vector3.up, transform.right).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.forward;
            g.AttachTo(this, OpeningWorld + side * OpeningRadiusWorld * 0.9f);
            BarAudio.PlayPop(g.transform.position);
            Label.Flash($"Garnish: {g.color}", GameVisuals.Good);
            Refresh();
        }

        public void ForgetGarnish(Garnish g) { if (Garnish == g) { Garnish = null; Refresh(); } }

        /// <summary>Called by the cap when it snaps on (the cap) or is taken off (null).</summary>
        public void SetCap(ContainerCap cap)
        {
            Cap = cap;
            if (cap)
            {
                BarAudio.PlayShakerCapOn();
                Label.Flash(parts.Count == 2 ? "Cap on: shake it!" : "Cap on", GameVisuals.Good);
            }
            else
            {
                BarAudio.PlayShakerCapOff();
                Label.Flash("Cap off", GameVisuals.Ink, 1.5f);
            }
        }

        public bool TryAdjust(Taste delta, out string message)
        {
            if (!IsGlass || IsEmpty) { message = "Nothing to adjust"; return false; }
            var next = adjust + delta;
            int allowed = Finishing.AdjustmentPoints(Method);
            if (next.AbsTotal > allowed) { message = $"Only {allowed} adjustment point{(allowed == 1 ? "" : "s")} for a {Method.ToString().ToLower()} drink"; return false; }
            adjust = next;
            message = null;
            Refresh();
            return true;
        }

        // ------------------------------------------------------------------ mixing
        public void TryMix(MixMethod method)
        {
            if (IsGlass || parts.Count < 2) return;
            if (method == MixMethod.Shake && needsCap && !Capped)
            {
                BarAudio.PlayError();
                Label.Flash("Put the cap on before you shake", GameVisuals.Bad);
                return;
            }
            var result = Mixing.Combine(parts[0], parts[1], method);
            switch (result.Outcome)
            {
                case MixOutcome.Mixed:
                    parts.Clear();
                    parts.Add(result.Liquid);
                    layersPoured = 0;
                    Label.Flash(method == MixMethod.Stir ? "Stirred!" : "Shaken!", GameVisuals.Good);
                    break;
                case MixOutcome.WrongMethod:
                    Mishaps.Report(transform.position);
                    BarAudio.PlayError();
                    var need = Mixing.RequiredMethod(parts[0], parts[1]);
                    Label.Flash(need == MixMethod.Stir
                        ? "Nothing happens: same density, stir it"
                        : "Nothing happens: different density, shake it", GameVisuals.Bad);
                    break;
                default:
                    Mishaps.Report(transform.position);
                    BarAudio.PlayError();
                    Label.Flash("Can't mix an ingredient with itself", GameVisuals.Bad);
                    break;
            }
            Refresh();
        }

        protected override void Update()
        {
            base.Update();   // pouring
            if (IsGlass) return;
            // hand shaking: quick back-and-forth while held
            Vector3 p = transform.position;
            float dt = Time.deltaTime;
            if (dt > 0 && IsHeld)
            {
                Vector3 v = (p - lastPos) / dt;
                float speed = v.magnitude;
                if (speed > 0.55f) lastShakeMotionTime = Time.time;
                if (speed > 0.6f)
                {
                    Vector3 dir = v / speed;
                    if (lastDir == Vector3.zero) lastDir = dir;
                    float dot = Vector3.Dot(dir, lastDir);
                    if (dot < -0.2f)
                    {
                        reversals.Enqueue(Time.time);
                        lastDir = dir;
                        lastShakeMotionTime = Time.time;
                        if (Capped) lastShakeTime = Time.time;
                    }
                    else if (dot > 0.5f) lastDir = dir;
                }
            }
            else
            {
                lastDir = Vector3.zero;
                lastShakeMotionTime = -10f;
            }
            lastPos = p;
            while (reversals.Count > 0 && Time.time - reversals.Peek() > 1.5f) reversals.Dequeue();
            if (reversals.Count >= 6)
            {
                reversals.Clear();
                TryMix(MixMethod.Shake);
            }
            bool shaking = IsHeld && Capped && (Time.time - lastShakeTime) < 0.4f;
            if (Label) Label.suppress = IsHeld && (shaking || (Time.time - lastShakeMotionTime) < 0.4f);
            BarAudio.SetLoopPlaying(gameObject, ref shakeSource, BarAudio.ShakeClip, shaking);
        }

        // ------------------------------------------------------------------ pouring out
        public override bool HasSomethingToPour => !IsEmpty && !Capped;
        protected override bool CanDump => true;
        public override Color StreamColor => IsGlass ? GameVisuals.LiquidColor(RawStats) : GameVisuals.LiquidColor(parts.Count > 0 ? parts[0].Stats : Taste.Zero);

        public override bool PourInto(DrinkContainer target, out string message)
        {
            if (IsGlass) { message = "Serve the glass at the serve spot"; return false; }
            if (parts.Count != 1) { message = "Mix it first"; return false; }
            var drink = parts[0];
            bool ok;
            if (!target.IsGlass)
            {
                if (layersPoured > 0) { message = "Part of it is already poured as layers"; return false; }
                ok = target.AddPart(drink, OrderGenerator.Describe(drink), out message);
                if (ok) Clear();
                return ok;
            }
            if (kind == ContainerKind.ShakeMixer)
            {
                ok = target.ReceiveMixed(drink, out message);
                if (ok) Clear();
                return ok;
            }
            bool landed = target.ReceiveLayer(drink, out message, out bool collapsed);
            if (landed)
            {
                layersPoured++;
                if (LayerPoursLeft <= 0) Clear(); else Refresh();
            }
            return landed && !collapsed;
        }

        public override void Dump()
        {
            if (IsEmpty && !Cold && !Garnish) return;
            Mishaps.Report(transform.position, "spill");
            Clear();
            Label.Flash("Emptied", GameVisuals.Ink, 1.5f);
        }

        public void Clear()
        {
            parts.Clear();
            layersPoured = 0;
            mixed = null;
            layers.Clear();
            layered = null;
            adjust = Taste.Zero;
            if (IsGlass)
            {
                Cold = false;
                if (Garnish) Garnish.Detach(true);
                Garnish = null;
            }
            Refresh();
        }

        /// <summary>After serving: empty it and put it back where it started.</summary>
        public void ServedAndReturned()
        {
            Clear();
            if (home) home.SendHome();
        }

        // ------------------------------------------------------------------ visuals
        /// <summary>Marks the label and liquid for redrawing at the end of the frame (several changes, one redraw).</summary>
        void Refresh() => dirty.Add(this);

        /// <summary>Redraws every container that changed this frame. Called once per frame by the Drink Game.</summary>
        public static void RefreshChanged()
        {
            if (dirty.Count == 0) return;
            refreshing.AddRange(dirty);
            dirty.Clear();
            for (int i = 0; i < refreshing.Count; i++) if (refreshing[i]) refreshing[i].RefreshNow();
            refreshing.Clear();
        }

        void RefreshNow()
        {
            RebuildLiquid();

            if (IsGlass)
            {
                string head = $"<b>{variant}</b> <size=75%>{length} · {Units}/{Capacity} units</size>";
                if (IsEmpty && !Cold && !Garnish) { Label.SetTitle(head); Label.ShowBars(null); return; }
                var extras = new List<string> { IsEmpty ? "empty" : Method.ToString() };
                if (Cold) extras.Add("Cold");
                if (Garnish) extras.Add(Garnish.color);
                if (!IsEmpty && AdjustmentLeft > 0) extras.Add($"{AdjustmentLeft} adjust left");
                Label.SetTitle(head + "\n<size=75%>" + string.Join(" · ", extras) + "</size>");
                Label.ShowBars(IsEmpty ? (Taste?)null : FinalStats);
                return;
            }

            string name = kind == ContainerKind.StirCup ? "Stir Cup" : "Shake Mixer";
            string role = kind == ContainerKind.StirCup ? "pours layers" : "pours a mixed drink";
            if (parts.Count == 0) { Label.SetTitle($"<b>{name}</b> <size=70%>({role})</size>"); Label.ShowBars(null); return; }
            if (parts.Count == 1)
            {
                int left = LayerPoursLeft;
                string pours = kind == ContainerKind.StirCup && parts[0].IsPrepared ? $" · {left} layer pour{(left == 1 ? "" : "s")} left" : "";
                Label.SetTitle($"<b>{name}</b>\n<size=70%>{OrderGenerator.Describe(parts[0])} · {Units}u · density {parts[0].Stats.BaseValue}{pours}</size>");
                Label.ShowBars(parts[0].Stats);
                return;
            }
            Label.SetTitle($"<b>{name}</b>\n<size=70%>{OrderGenerator.Describe(parts[0])} (density {parts[0].Stats.BaseValue})  +  {OrderGenerator.Describe(parts[1])} (density {parts[1].Stats.BaseValue})</size>");
            Label.ShowBars(parts[0].Stats + parts[1].Stats, "unmixed");
        }

        void RebuildLiquid()
        {
            float floor = liquidShape[0].y, depth = liquidShape[liquidShape.Length - 1].y - floor;
            float y = floor;
            int used = 0;

            void Add(float units, Color c)
            {
                float top = y + depth * units / Capacity;
                if (used == liquidBits.Count)
                {
                    var bit = GameVisuals.Spawn<MeshRenderer>("Liquid", liquidRoot);
                    bit.GetComponent<MeshFilter>().sharedMesh = new Mesh { name = "Liquid" };
                    liquidBits.Add(bit);
                }
                var piece = liquidBits[used++];
                piece.sharedMaterial = GameVisuals.Flat(c);
                ShapeLiquid(piece.GetComponent<MeshFilter>().sharedMesh, y, top);
                if (!piece.gameObject.activeSelf) piece.gameObject.SetActive(true);
                y = top;
            }

            if (IsGlass)
            {
                if (mixed != null) Add(mixed.Units, GameVisuals.LiquidColor(mixed.Stats));
                else if (layers.Count > 0)
                {
                    var collapsed = Layered.Collapsed;
                    for (int i = 0; i < layers.Count; i++)
                        Add(1, collapsed[i] ? new Color(0.45f, 0.45f, 0.5f) : GameVisuals.LiquidColor(layers[i].Stats));
                }
            }
            else for (int i = 0; i < parts.Count; i++) Add(parts[i].Units - (i == 0 ? layersPoured : 0), GameVisuals.LiquidColor(parts[i].Stats));
            for (int i = used; i < liquidBits.Count; i++)
                if (liquidBits[i].gameObject.activeSelf) liquidBits[i].gameObject.SetActive(false);

            if (IsGlass && Cold && !iceBits)
            {
                // the Ice prefab is three cubes sized for a glass of radius 1; they float in the top part
                float iceY = floor + depth * 0.7f;
                iceBits = GameVisuals.Spawn<GameObject>("Ice", liquidRoot);
                iceBits.transform.localPosition = new Vector3(0, iceY, 0);
                iceBits.transform.localScale = Vector3.one * (LiquidRadius(iceY) * 0.9f);
            }
            if (iceBits && iceBits.activeSelf != Cold) iceBits.SetActive(Cold);
        }

        const int LiquidSides = 16;
        static readonly List<Vector3> shapeVerts = new List<Vector3>();
        static readonly List<int> shapeTris = new List<int>();

        /// <summary>Fills <paramref name="mesh"/> with the liquid between two heights: rings that follow the outline, capped top and bottom.</summary>
        void ShapeLiquid(Mesh mesh, float bottom, float top)
        {
            shapeVerts.Clear();
            shapeTris.Clear();
            shapeVerts.Add(new Vector3(0, bottom, 0));
            AddRing(bottom);
            foreach (var p in liquidShape) if (p.y > bottom && p.y < top) AddRing(p.y);
            AddRing(top);
            shapeVerts.Add(new Vector3(0, top, 0));

            int rings = (shapeVerts.Count - 2) / LiquidSides, centreTop = shapeVerts.Count - 1, lastRing = 1 + (rings - 1) * LiquidSides;
            for (int i = 0; i < LiquidSides; i++)
            {
                int j = (i + 1) % LiquidSides;
                Tri(0, 1 + i, 1 + j);   // bottom, facing down
                for (int r = 0; r + 1 < rings; r++)
                {
                    int a = 1 + r * LiquidSides, b = a + LiquidSides;
                    Tri(a + i, b + i, b + j);
                    Tri(a + i, b + j, a + j);
                }
                Tri(centreTop, lastRing + j, lastRing + i);   // top, facing up
            }
            mesh.Clear();
            mesh.SetVertices(shapeVerts);
            mesh.SetTriangles(shapeTris, 0);
            mesh.RecalculateBounds();
        }

        void AddRing(float y)
        {
            float r = LiquidRadius(y);
            for (int i = 0; i < LiquidSides; i++)
            {
                float a = i * 2f * Mathf.PI / LiquidSides;
                shapeVerts.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
            }
        }

        static void Tri(int a, int b, int c) { shapeTris.Add(a); shapeTris.Add(b); shapeTris.Add(c); }

        /// <summary>The liquid's radius at a height, a little inside the outline so its corners stay within the glass's flat facets.</summary>
        float LiquidRadius(float y)
        {
            int i = 1;
            while (i < liquidShape.Length - 1 && liquidShape[i].y < y) i++;
            Vector2 a = liquidShape[i - 1], b = liquidShape[i];
            return Mathf.Lerp(a.x, b.x, Mathf.InverseLerp(a.y, b.y, y)) * 0.96f;
        }
    }
}
