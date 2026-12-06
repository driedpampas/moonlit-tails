using MoonlitTails.Drinks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>The bar spoon. Swirl its tip around inside the Stir Cup or Shake Mixer to stir.</summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class StirTool : MonoBehaviour
    {
        [Tooltip("How far the tip has to travel inside a vessel (metres) to count as a stir.")]
        public float stirDistance = 0.35f;

        Vector3 axis;
        Vector3 center;
        float half;
        DrinkContainer current;
        Vector3 lastTip;
        float travelled;
        float lastStirTime = -10f;
        AudioSource stirSource;

        void OnDisable()
        {
            BarAudio.SetLoopPlaying(gameObject, ref stirSource, BarAudio.StirClip, false);
        }

        void Awake()
        {
            var b = GameVisuals.LocalBounds(gameObject);
            Vector3 e = b.extents;
            axis = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
            half = GameVisuals.Extent(b, axis);
            center = b.center;
        }

        Vector3 Tip()
        {
            Vector3 a = transform.TransformPoint(center + axis * half * 0.9f);
            Vector3 c = transform.TransformPoint(center - axis * half * 0.9f);
            return a.y < c.y ? a : c;   // the end that's lower is the one in the drink
        }

        void Update()
        {
            Vector3 tip = Tip();
            var vessel = DrinkContainer.FindVesselContaining(tip);
            if (vessel != current)
            {
                current = vessel;
                travelled = 0;
                lastTip = tip;
                BarAudio.SetLoopPlaying(gameObject, ref stirSource, BarAudio.StirClip, false);
                return;
            }
            if (!vessel)
            {
                BarAudio.SetLoopPlaying(gameObject, ref stirSource, BarAudio.StirClip, false);
                return;
            }
            Vector3 d = tip - lastTip; d.y = 0;
            float dist = d.magnitude;
            travelled += dist;
            lastTip = tip;
            if (!vessel.IsEmpty && Time.deltaTime > 0 && dist / Time.deltaTime > 0.05f)
                lastStirTime = Time.time;
            bool stirring = !vessel.IsEmpty && (Time.time - lastStirTime) < 0.25f;
            BarAudio.SetLoopPlaying(gameObject, ref stirSource, BarAudio.StirClip, stirring);
            if (travelled >= stirDistance)
            {
                travelled = 0;
                vessel.TryMix(MixMethod.Stir);
            }
        }
    }
}
