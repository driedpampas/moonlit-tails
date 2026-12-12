using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// The little shelf under the recipe board, behind the player: the gifts bought in the store wait here, one per spot,
    /// until they're given. The Drink Game keeps it in step with the gifts bought (<see cref="Sync"/>).
    /// </summary>
    public class GiftShelf : MonoBehaviour
    {
        [Tooltip("Where gifts stand, left to right (their bottoms). Five is the most bought for one day.")]
        [SerializeField] Transform[] spots = new Transform[0];
        [Tooltip("The bar root: the gifts' homes are kept in its space, like every other prop.")]
        [SerializeField] Transform space;

        readonly Dictionary<int, GiftItem> onShelf = new Dictionary<int, GiftItem>();
        public IReadOnlyDictionary<int, GiftItem> OnShelf => onShelf;
        public IReadOnlyList<Transform> Spots => spots;

        /// <summary>
        /// Puts a model on the shelf for each gift bought and not given yet, and takes away the ones that are no longer
        /// waiting (given, or their visit has gone).
        /// </summary>
        public void Sync(IReadOnlyDictionary<int, (string name, string key)> waiting)
        {
            var gone = new List<int>();
            foreach (var kv in onShelf) if (!waiting.ContainsKey(kv.Key) || !kv.Value) gone.Add(kv.Key);
            foreach (int seat in gone) Remove(seat);
            foreach (var kv in waiting)
            {
                if (onShelf.ContainsKey(kv.Key)) continue;
                var spot = FreeSpot();
                if (!spot) { Debug.LogWarning($"[Moonlit] {name}: no free spot on the gift shelf for {kv.Value.name}", this); continue; }
                var gift = GiftItem.Make(kv.Value.key, kv.Key, kv.Value.name, spot.position, spot.rotation, space ? space : transform);
                if (gift) onShelf[kv.Key] = gift;
            }
        }

        /// <summary>Takes a gift away (it was given).</summary>
        public void Remove(int seat)
        {
            if (!onShelf.TryGetValue(seat, out var g)) return;
            onShelf.Remove(seat);
            if (g)
            {
                if (g.Grab && g.Grab.isSelected && g.Grab.interactionManager)
                    g.Grab.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)g.Grab);
                Destroy(g.gameObject);
            }
        }

        Transform FreeSpot()
        {
            foreach (var s in spots)
            {
                if (!s) continue;
                bool taken = false;
                foreach (var g in onShelf.Values)
                    if (g && Vector3.Distance(g.Home ? g.Home.HomePosition : g.transform.position, s.position) < 0.05f) taken = true;
                if (!taken) return s;
            }
            return null;
        }
    }
}
