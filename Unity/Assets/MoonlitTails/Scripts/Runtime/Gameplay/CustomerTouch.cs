using System;
using System.Collections.Generic;
using VRCharacters;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// Spots the player patting a customer's head or booping their nose, with an empty hand (controller or tracked hand).
    /// A plain class ticked by <see cref="DrinkGame"/> for the customers standing at the bar; per frame it is a few
    /// distance checks per hand and customer, no physics.
    ///
    /// The head is found from the customer's head bone (baked into their <see cref="FaceExpressions"/>): the top of the
    /// head is the top of their model (ears count), the nose is between the eyes, a little forward and down, scaled to
    /// the size of the character's eyes.
    /// </summary>
    [Serializable]
    public class CustomerTouch
    {
        public enum Kind { None, HeadPat, Boop }

        [Header("Head pat")]
        [Tooltip("How far (m) sideways from the middle of the head the hand may be.")]
        public float patRadius = 0.12f;
        [Tooltip("How far (m) below the top of the head the hand may be.")]
        public float patBelowTop = 0.10f;
        [Tooltip("How far (m) above the top of the head the hand may be.")]
        public float patAboveTop = 0.12f;
        [Tooltip("Seconds the hand must stay over the head...")]
        public float patSeconds = 0.5f;
        [Tooltip("...and how far (m) it must move there in all, so passing by isn't a pat.")]
        public float patPath = 0.10f;

        [Header("Boop")]
        [Tooltip("How close (m) the fingertip must come to the nose.")]
        public float boopReach = 0.04f;
        [Tooltip("How fast (m/s) the fingertip must be moving towards the face.")]
        public float boopSpeed = 0.2f;
        [Tooltip("Where the nose is, for a character with eyes 6.5 cm apart: this far (m) in front of the eyes...")]
        public float noseForward = 0.04f;
        [Tooltip("...and this far (m) below them. Scaled with the character's eye spacing.")]
        public float noseDown = 0.03f;

        [Tooltip("Seconds before the same customer reacts to the same touch again.")]
        public float cooldown = 6f;

        class Track
        {
            public float patTime, patMoved, lastPat = float.NegativeInfinity, lastBoop = float.NegativeInfinity, outSince;
            public Vector3 lastHand;
            public bool inZone;
            public float top = float.NaN;   // the top of the model above its feet (m), measured once standing
        }

        readonly Dictionary<Transform, Track> tracks = new Dictionary<Transform, Track>();

        /// <summary>Forget a customer's measurements (they walked in again; their head may be elsewhere).</summary>
        public void Forget(Transform body)
        {
            if (body && tracks.TryGetValue(body, out var t)) { t.top = float.NaN; t.patTime = t.patMoved = 0f; t.inZone = false; }
        }

        /// <summary>The top of the customer's head, or null when their model has no head bone.</summary>
        public Vector3? HeadTop(Transform body, FaceExpressions face)
        {
            if (!body || !face || !face.head) return null;
            var t = TrackFor(body);
            if (float.IsNaN(t.top))
            {
                float top = face.head.position.y - body.position.y;
                foreach (var r in body.GetComponentsInChildren<Renderer>())
                    if (r.enabled && r is SkinnedMeshRenderer or MeshRenderer) top = Mathf.Max(top, r.bounds.max.y - body.position.y);
                t.top = top;
            }
            Vector3 h = face.head.position;
            return new Vector3(h.x, body.position.y + t.top, h.z);
        }

        /// <summary>The tip of the customer's nose, or null when their model has no head bone or eyes.</summary>
        public Vector3? Nose(FaceExpressions face)
        {
            if (!face || !face.head || face.eyeCentre == null || face.eyeCentre.Length < 2) return null;
            var head = face.head;
            Vector3 a = head.TransformPoint(face.eyeCentre[0]), b = head.TransformPoint(face.eyeCentre[1]);
            float size = Mathf.Clamp(Vector3.Distance(a, b) / 0.065f, 0.3f, 3f);
            Vector3 fwd = head.TransformDirection(face.headForward).normalized;
            Vector3 up = head.TransformDirection(face.headUp).normalized;
            return (a + b) * 0.5f + fwd * (noseForward * size) - up * (noseDown * size);
        }

        /// <summary>Checks both hands against one customer. Returns the touch that just happened, if any.</summary>
        public Kind Tick(float now, float dt, PlayerHands hands, Transform body, FaceExpressions face)
        {
            if (!body || !face || !face.head) return Kind.None;
            var t = TrackFor(body);
            Vector3? top = HeadTop(body, face);
            Vector3? nose = Nose(face);

            // a boop: the fingertip at the nose, moving towards the face
            if (nose.HasValue && now - t.lastBoop >= cooldown)
            {
                foreach (var h in hands.Both)
                {
                    if (!h.Tracked || h.Holding) continue;
                    Vector3 toNose = nose.Value - h.Tip;
                    if (toNose.magnitude > boopReach) continue;
                    Vector3 fwd = face.head.TransformDirection(face.headForward).normalized;   // the face points this way
                    if (Vector3.Dot(h.TipVelocity, -fwd) < boopSpeed) continue;
                    t.lastBoop = now;
                    return Kind.Boop;
                }
            }

            // a pat: an empty hand over the head for a moment, moving about
            if (top.HasValue)
            {
                bool any = false;
                foreach (var h in hands.Both)
                {
                    if (!h.Tracked || h.Holding) continue;
                    Vector3 p = h.Position;
                    Vector3 flat = p - top.Value; float dy = flat.y; flat.y = 0f;
                    if (flat.magnitude > patRadius || dy < -patBelowTop || dy > patAboveTop) continue;
                    any = true;
                    if (t.inZone) t.patMoved += Vector3.Distance(p, t.lastHand);
                    t.lastHand = p;
                    break;
                }
                if (any)
                {
                    t.inZone = true;
                    t.outSince = now;
                    t.patTime += dt;
                    if (t.patTime >= patSeconds && t.patMoved >= patPath && now - t.lastPat >= cooldown)
                    {
                        t.lastPat = now;
                        t.patTime = t.patMoved = 0f;
                        return Kind.HeadPat;
                    }
                }
                else if (t.inZone && now - t.outSince > 0.25f)   // a short slip out of the zone doesn't end the pat
                {
                    t.inZone = false;
                    t.patTime = t.patMoved = 0f;
                }
            }
            return Kind.None;
        }

        Track TrackFor(Transform body)
        {
            if (!tracks.TryGetValue(body, out var t)) tracks[body] = t = new Track();
            return t;
        }
    }
}
