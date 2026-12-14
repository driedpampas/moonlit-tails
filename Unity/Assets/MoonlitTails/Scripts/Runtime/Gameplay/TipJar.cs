using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// The tip jar from the store, standing on the counter once it's bought (<see cref="DrinkGame.AddTipBonus"/>). It
    /// earns its coins by itself; you can also pick it up and shake it at a customer, who has something to say about
    /// that (<see cref="DrinkGame.TipJarShaken"/>). Shaking it rattles; it earns nothing extra.
    /// </summary>
    public class TipJar : MonoBehaviour
    {
        [Tooltip("How fast (m/s) the jar must move for a swing to count.")]
        public float shakeSpeed = 0.8f;
        [Tooltip("Direction changes within a second that make it a shake.")]
        public int reversals = 3;
        [Tooltip("Pitch of the rattle (the shaker's sound, higher).")]
        public float rattlePitch = 1.6f;

        public XRGrabInteractable Grab { get; private set; }
        public PropRespawn Home { get; private set; }
        public bool IsHeld => Grab && Grab.isSelected;
        /// <summary>Being shaken right now.</summary>
        public bool Shaking => Time.time < shakingUntil;
        /// <summary>Times it was shaken (for tests).</summary>
        public int Shakes { get; private set; }

        DrinkGame game;
        Vector3 lastPos, swingDir;
        bool hadPos;
        float shakingUntil, lastReport = float.NegativeInfinity;
        readonly List<float> turns = new List<float>();
        AudioSource rattle;

        /// <summary>Makes the jar standing at <paramref name="at"/> (its home), inside <paramref name="space"/> (the bar).</summary>
        public static TipJar Make(DrinkGame game, Vector3 at, Quaternion facing, Transform space)
        {
            var prefab = GiftModels.Prefab("tipjar");
            if (!prefab) return null;
            // like the gifts: the collider before the grab, the body and grab before PropRespawn
            var go = Instantiate(prefab, at, facing, space);
            go.name = "PROP_TipJar";
            var mf = go.GetComponent<MeshFilter>();
            var b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.up * 0.05f, Vector3.one * 0.08f);
            if (!go.TryGetComponent<BoxCollider>(out var box)) box = go.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = Vector3.Max(b.size, Vector3.one * 0.01f);
            // stand on the counter, not in it
            go.transform.position += go.transform.up * (-b.min.y * go.transform.lossyScale.y + 0.002f);

            var body = go.AddComponent<Rigidbody>();
            body.mass = 0.3f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.centerOfMass = new Vector3(b.center.x, b.min.y + 0.01f, b.center.z);
            body.automaticCenterOfMass = false;

            var grab = go.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;
            grab.useDynamicAttach = true;

            var home = go.AddComponent<PropRespawn>();
            home.space = space;

            var jar = go.AddComponent<TipJar>();
            jar.game = game;
            jar.Grab = grab;
            jar.Home = home;
            return jar;
        }

        void Update()
        {
            float now = Time.time;
            Vector3 p = transform.position;
            if (!IsHeld) { hadPos = false; turns.Clear(); SetRattle(false); return; }
            if (hadPos && Time.deltaTime > 1e-4f)
            {
                Vector3 v = (p - lastPos) / Time.deltaTime;
                if (v.magnitude >= shakeSpeed)
                {
                    Vector3 dir = v.normalized;
                    if (swingDir != Vector3.zero && Vector3.Dot(dir, swingDir) < -0.3f) turns.Add(now);   // swung back
                    swingDir = dir;
                }
            }
            lastPos = p;
            hadPos = true;
            while (turns.Count > 0 && now - turns[0] > 1f) turns.RemoveAt(0);
            if (turns.Count >= reversals) Shake(now);
            SetRattle(Shaking);
        }

        /// <summary>It's being shaken (the jar calls this itself; tests may too).</summary>
        public void Shake(float now)
        {
            shakingUntil = now + 0.4f;
            if (now - lastReport < 0.5f) return;
            lastReport = now;
            Shakes++;
            if (game) game.TipJarShaken(transform.position);
        }

        void SetRattle(bool on)
        {
            bool was = rattle && rattle.isPlaying;
            BarAudio.SetLoopPlaying(gameObject, ref rattle, BarAudio.ShakeClip, on);
            if (rattle && on && !was) rattle.pitch = rattlePitch;
        }
    }
}
