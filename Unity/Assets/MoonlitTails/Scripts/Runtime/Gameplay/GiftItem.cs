using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// A bought gift on the shelf behind the bar: pick it up, put it on a coaster and ring the bell to give it. The right
    /// customer takes it; anyone else hands it back (it flies home to the shelf).
    /// </summary>
    public class GiftItem : MonoBehaviour
    {
        /// <summary>Who it's for (their number in the Drink Game's Customers list).</summary>
        public int ForSeat { get; private set; } = -1;
        public string GiftName { get; private set; }
        public string Key { get; private set; }
        public XRGrabInteractable Grab { get; private set; }
        public Rigidbody Body { get; private set; }
        public PropRespawn Home { get; private set; }
        public bool IsHeld => Grab && Grab.isSelected;
        /// <summary>The bottom of the model, in the world (it stands on this).</summary>
        public Vector3 BottomWorld => transform.TransformPoint(new Vector3(localBounds.center.x, localBounds.min.y, localBounds.center.z));

        public static readonly List<GiftItem> All = new List<GiftItem>();
        Bounds localBounds;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        /// <summary>
        /// Makes a grabbable gift standing at <paramref name="at"/> (its home), inside <paramref name="space"/> (the bar).
        /// Velocity-tracked like the glasses; the weight sits low, so it doesn't tip over.
        /// </summary>
        public static GiftItem Make(string key, int seat, string giftName, Vector3 at, Quaternion facing, Transform space)
        {
            var prefab = GiftModels.Prefab(key);
            if (!prefab) return null;
            // the order matters: the collider before the grab (it collects colliders when added), the body and grab before
            // PropRespawn (it hooks both when added, and takes its home from where the gift stands)
            var go = Instantiate(prefab, at, facing, space);
            go.name = "Gift " + giftName;
            var mf = go.GetComponent<MeshFilter>();
            var b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.up * 0.03f, Vector3.one * 0.06f);
            if (!go.TryGetComponent<BoxCollider>(out var box)) box = go.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = Vector3.Max(b.size, Vector3.one * 0.01f);

            var body = go.AddComponent<Rigidbody>();
            body.mass = 0.2f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.centerOfMass = new Vector3(b.center.x, b.min.y + 0.005f, b.center.z);
            body.automaticCenterOfMass = false;

            var grab = go.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
            grab.throwOnDetach = true;
            grab.useDynamicAttach = true;

            var home = go.AddComponent<PropRespawn>();
            home.space = space;

            var gift = go.AddComponent<GiftItem>();
            gift.ForSeat = seat;
            gift.GiftName = giftName;
            gift.Key = key;
            gift.Grab = grab;
            gift.Body = body;
            gift.Home = home;
            gift.localBounds = b;
            return gift;
        }

        void Start()
        {
            if (Grab) Grab.selectExited.AddListener(OnReleased);
        }

        void OnDestroy()
        {
            if (Grab) Grab.selectExited.RemoveListener(OnReleased);
        }

        void OnReleased(SelectExitEventArgs args)
        {
            if (args.isCanceled) return;
            StartCoroutine(SnapAfterRelease());
        }

        System.Collections.IEnumerator SnapAfterRelease()
        {
            yield return new WaitForFixedUpdate();   // after XRI's throw, like the glasses
            if (!this || IsHeld) yield break;
            foreach (var s in FindObjectsByType<ServeStation>(FindObjectsSortMode.None)) if (s.TrySnapGift(this)) yield break;
        }

        /// <summary>Back to its place on the shelf (a customer handed it back, or the reset button).</summary>
        public void SendHome() { if (Home) Home.ResetToHome(); }
    }
}
