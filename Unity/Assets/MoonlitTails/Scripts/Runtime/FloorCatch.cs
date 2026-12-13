using MoonlitTails.Gameplay;
using UnityEngine;

namespace MoonlitTails
{
    /// <summary>
    /// Invisible floor trigger covering the room. Any released prop that touches it goes back to its Default Slot
    /// (or to the front of the bar counter if it is a glass or mixing vessel with liquid inside).
    /// </summary>
    public class FloorCatch : MonoBehaviour
    {
        void OnTriggerEnter(Collider other) => Catch(other);
        void OnTriggerStay(Collider other) => Catch(other);

        PropRespawn lastCaught;   // a prop with several colliders is caught once per collider: one shatter is enough
        float lastCaughtAt;

        void Catch(Collider other)
        {
            var prop = other.GetComponentInParent<PropRespawn>();
            if (!prop || prop.Attached || prop.IsHeld) return;
            Vector3 where = prop.transform.position;
            prop.ResetToHome();
            Mishaps.Report(where, "dropped_glass");
            if (!prop.IsGlassware || (prop == lastCaught && Time.time - lastCaughtAt < 0.5f)) return;
            lastCaught = prop;
            lastCaughtAt = Time.time;
            BarAudio.PlayGlassShatter(where);
        }
    }
}
