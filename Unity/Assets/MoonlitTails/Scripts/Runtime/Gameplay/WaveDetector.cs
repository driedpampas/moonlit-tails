using System;
using System.Collections.Generic;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Spots the player waving: an empty hand raised to about shoulder height or higher, in front, swinging side to side
    /// a few times. Works with controllers and tracked hands alike, and after switching between them (see <see cref="PlayerHands"/>).
    /// A plain class with no Update of its own: <see cref="DrinkGame"/> ticks it only while a customer can see you.
    /// Per frame it is a few sums on two hand positions, no physics.
    /// </summary>
    [Serializable]
    public class WaveDetector
    {
        [Tooltip("How far (m) each swing must go before it counts.")]
        public float swing = 0.07f;
        [Tooltip("Direction changes needed within the window: 2 = left, right, left.")]
        public int turnsNeeded = 2;
        [Tooltip("Seconds the swings must fit in.")]
        public float window = 1.5f;
        [Tooltip("How far (m) below the eyes the hand may be and still count as raised.")]
        public float belowEyes = 0.35f;

        class Swing
        {
            public bool tracking;
            public float extreme;   // furthest point of the current swing, along the head's right
            public int dir;         // +1 right, -1 left, 0 not started
            public float start;
            public readonly List<float> turns = new List<float>();

            public void Restart() { tracking = false; dir = 0; turns.Clear(); }
        }

        readonly Swing[] swings = { new Swing(), new Swing() };
        /// <summary>The player's hands (shared with head pats and boops). Set by the Drink Game; made here if not.</summary>
        [NonSerialized] public PlayerHands Hands;

        /// <summary>Look for the hands again on the next tick (e.g. after the rig changes).</summary>
        public void Rescan() => Hands?.Rescan();

        /// <summary>Forget any half-done wave (e.g. when a new customer comes in).</summary>
        public void Restart()
        {
            foreach (var s in swings) s.Restart();
        }

        /// <summary>Call once a frame while it matters. True on the frame a wave completes.</summary>
        public bool Tick(float now)
        {
            Hands ??= new PlayerHands();
            Hands.Tick(now);
            var cam = Camera.main;
            if (!cam) return false;
            Transform head = cam.transform;
            Vector3 eyes = head.position;
            Vector3 forward = head.forward; forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) return false;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);

            bool waved = false;
            int k = 0;
            foreach (var hand in Hands.Both)
            {
                var h = swings[k++];
                if (!hand.Tracked) { h.Restart(); continue; }
                Vector3 p = hand.Position;
                Vector3 rel = p - eyes;
                bool raised = rel.y > -belowEyes && Vector3.Dot(rel, forward) > 0.05f;
                if (hand.Holding || !raised) { h.Restart(); continue; }

                float x = Vector3.Dot(p, right);
                if (!h.tracking) { h.tracking = true; h.start = x; h.extreme = x; continue; }
                if (h.dir == 0)
                {
                    if (Mathf.Abs(x - h.start) >= swing) { h.dir = x > h.start ? 1 : -1; h.extreme = x; }
                    continue;
                }
                if ((x - h.extreme) * h.dir > 0f) { h.extreme = x; continue; }   // still going the same way
                if ((h.extreme - x) * h.dir >= swing)                             // came back far enough: a turn
                {
                    h.dir = -h.dir;
                    h.extreme = x;
                    h.turns.Add(now);
                }
                while (h.turns.Count > 0 && now - h.turns[0] > window) h.turns.RemoveAt(0);
                if (h.turns.Count >= turnsNeeded) { waved = true; h.Restart(); }
            }
            return waved;
        }
    }
}
