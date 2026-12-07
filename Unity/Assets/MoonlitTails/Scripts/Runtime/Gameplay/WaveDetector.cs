using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Spots the player waving: an empty hand raised to about head height, in front, swinging side to side a few times.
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
        public float belowEyes = 0.2f;

        class Hand
        {
            public InteractorHandedness side;
            public readonly List<XRBaseInteractor> interactors = new List<XRBaseInteractor>();
            public bool tracking;
            public float extreme;   // furthest point of the current swing, along the head's right
            public int dir;         // +1 right, -1 left, 0 not started
            public float start;
            public readonly List<float> turns = new List<float>();

            public void Restart() { tracking = false; dir = 0; turns.Clear(); }
        }

        readonly Hand[] hands = { new Hand { side = InteractorHandedness.Left }, new Hand { side = InteractorHandedness.Right } };
        Transform head;
        float foundAt = -100f;

        /// <summary>Look for the hands and the head again on the next tick (e.g. after the rig changes).</summary>
        public void Rescan()
        {
            head = null;
            foreach (var h in hands) h.interactors.Clear();
            foundAt = -100f;
        }

        /// <summary>Forget any half-done wave (e.g. when a new customer comes in).</summary>
        public void Restart()
        {
            foreach (var h in hands) h.Restart();
        }

        /// <summary>Call once a frame while it matters. True on the frame a wave completes.</summary>
        public bool Tick(float now)
        {
            if (!head || hands[0].interactors.Count + hands[1].interactors.Count == 0)
            {
                if (now - foundAt < 2f) return false;   // look again now and then, not every frame
                Find(now);
                if (!head) return false;
            }
            Vector3 eyes = head.position;
            Vector3 forward = head.forward; forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) return false;
            forward.Normalize();
            Vector3 right = new Vector3(forward.z, 0f, -forward.x);

            bool waved = false;
            foreach (var h in hands)
            {
                XRBaseInteractor tracked = null;
                bool holding = false;
                foreach (var i in h.interactors)
                {
                    if (!i || !i.isActiveAndEnabled) continue;
                    if (i.hasSelection) holding = true;
                    if (!tracked) tracked = i;
                }
                if (!tracked) { h.Restart(); continue; }

                Vector3 p = tracked.transform.position;
                Vector3 rel = p - eyes;
                bool raised = rel.y > -belowEyes && Vector3.Dot(rel, forward) > 0.05f;
                if (holding || !raised) { h.Restart(); continue; }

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

        void Find(float now)
        {
            foundAt = now;
            var cam = Camera.main;
            head = cam ? cam.transform : null;
            foreach (var h in hands) h.interactors.Clear();
            foreach (var i in UnityEngine.Object.FindObjectsByType<XRBaseInteractor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!(i is NearFarInteractor || i is XRDirectInteractor)) continue;
                if (i.handedness == InteractorHandedness.Left) hands[0].interactors.Add(i);
                else if (i.handedness == InteractorHandedness.Right) hands[1].interactors.Add(i);
            }
        }
    }
}
