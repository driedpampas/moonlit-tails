using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Where the player's two hands are right now, whichever of the rig's interactors is switched on: the controllers'
    /// or the tracked hands' (the Quest turns one set off and the other on when you put the controllers down or pick
    /// them up). Used by the wave detector, head pats and boops.
    ///
    /// It keeps every interactor it found, switched on or not, and each tick uses the first one that is on. It looks
    /// for interactors again every few seconds, and sooner when a hand has none switched on, so a rig that changes
    /// (or one that switches its hands on late) is always picked up. Per tick it is a few comparisons, no physics.
    /// </summary>
    public sealed class PlayerHands
    {
        /// <summary>One hand: where it is, its fingertip, how it moves, and whether it holds something.</summary>
        public sealed class Hand
        {
            public readonly InteractorHandedness Side;
            internal readonly List<XRBaseInteractor> grips = new List<XRBaseInteractor>();   // near-far and direct interactors
            internal readonly List<XRBaseInteractor> pokes = new List<XRBaseInteractor>();   // poke interactors (fingertips)
            /// <summary>A switched-on interactor for this hand was found this tick.</summary>
            public bool Tracked { get; internal set; }
            /// <summary>The hand (or controller) position.</summary>
            public Vector3 Position { get; internal set; }
            /// <summary>The index fingertip with hand tracking; a point just in front of the controller otherwise.</summary>
            public Vector3 Tip { get; internal set; }
            /// <summary>How fast the fingertip moves (m/s, world space).</summary>
            public Vector3 TipVelocity { get; internal set; }
            /// <summary>Something is grabbed with this hand.</summary>
            public bool Holding { get; internal set; }
            /// <summary>The interactor the position came from (null when not tracked).</summary>
            public XRBaseInteractor Source { get; internal set; }
            internal bool hadTip;
            internal Hand(InteractorHandedness side) { Side = side; }
        }

        [Tooltip("How far in front of a controller its 'fingertip' is (m), for boops with controllers.")]
        public float controllerTipReach = 0.05f;

        public readonly Hand Left = new Hand(InteractorHandedness.Left);
        public readonly Hand Right = new Hand(InteractorHandedness.Right);
        public IEnumerable<Hand> Both { get { yield return Left; yield return Right; } }

        float foundAt = float.NegativeInfinity, missingSince = float.NegativeInfinity, tickedAt = float.NegativeInfinity;
        int tickedFrame = -1;

        /// <summary>Look for the interactors again on the next tick (e.g. a test added a hand).</summary>
        public void Rescan() => foundAt = float.NegativeInfinity;

        /// <summary>Updates both hands. Cheap to call more than once a frame: only the first call does the work.</summary>
        public void Tick(float now)
        {
            if (tickedFrame == Time.frameCount) return;
            tickedFrame = Time.frameCount;
            float dt = Mathf.Max(1e-4f, now - tickedAt);
            bool fresh = now - tickedAt > 0.25f;   // after a pause the old positions say nothing about speed
            tickedAt = now;

            // every few seconds anyway, and sooner (at most every 2 s) while a hand has had nothing switched on for a moment
            if (now - foundAt > 5f || (missingSince > float.NegativeInfinity && now - missingSince > 0.5f && now - foundAt > 2f))
                Find(now);

            bool missing = false;
            foreach (var h in Both)
            {
                XRBaseInteractor grip = First(h.grips), poke = First(h.pokes);
                h.Source = grip ? grip : poke;
                h.Tracked = h.Source;
                if (!h.Tracked) { missing = true; h.hadTip = false; h.TipVelocity = Vector3.zero; h.Holding = false; continue; }
                h.Holding = false;
                foreach (var i in h.grips) if (Live(i) && i.hasSelection) h.Holding = true;
                h.Position = h.Source.transform.position;
                Vector3 tip = poke ? (poke.attachTransform ? poke.attachTransform.position : poke.transform.position)
                                   : h.Source.transform.position + h.Source.transform.forward * controllerTipReach;
                h.TipVelocity = h.hadTip && !fresh ? (tip - h.Tip) / dt : Vector3.zero;
                h.Tip = tip;
                h.hadTip = true;
            }
            if (!missing) missingSince = float.NegativeInfinity;
            else if (missingSince == float.NegativeInfinity) missingSince = now;
        }

        static bool Live(XRBaseInteractor i) => i && i.isActiveAndEnabled;

        static XRBaseInteractor First(List<XRBaseInteractor> list)
        {
            for (int i = 0; i < list.Count; i++) if (Live(list[i])) return list[i];
            return null;
        }

        void Find(float now)
        {
            foundAt = now;
            foreach (var h in Both) { h.grips.Clear(); h.pokes.Clear(); }
            foreach (var i in Object.FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var h = i.handedness == InteractorHandedness.Left ? Left : i.handedness == InteractorHandedness.Right ? Right : null;
                if (h == null) continue;
                if (i is XRPokeInteractor) h.pokes.Add(i);
                else if (i is NearFarInteractor || i is XRDirectInteractor) h.grips.Add(i);
            }
        }
    }
}
