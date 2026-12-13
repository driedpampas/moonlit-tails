using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// The gift models: tiny flat-shaded meshes (a few dozen triangles each) that all share one material and one 8x2
    /// colour palette, made by Tools > Moonlit Tails > Build Gift Models into <c>Resources/Gifts/</c>. A gift's model is
    /// picked from its name ("A golden bell" → bell), or from a story file's "Gift model" line.
    /// </summary>
    public static class GiftModels
    {
        /// <summary>Every model there is, by key. The last one, a wrapped box, is for any gift not listed.</summary>
        public static readonly string[] Keys = { "marshmallows", "talisman", "bell", "hairclip", "scarf", "bass", "guitarpin", "compass", "figurine", "tipjar", "giftbox" };
        public const string Fallback = "giftbox";

        static readonly (string word, string key)[] Words =
        {
            ("marshmallow", "marshmallows"), ("talisman", "talisman"), ("bell", "bell"), ("hairclip", "hairclip"),
            ("hair clip", "hairclip"), ("scarf", "scarf"), ("bass", "bass"), ("pin", "guitarpin"), ("compass", "compass"),
            ("figurine", "figurine"), ("figure", "figurine"), ("jar", "tipjar"), ("star", "hairclip"),
        };

        static readonly Dictionary<string, GameObject> loaded = new Dictionary<string, GameObject>();

        /// <summary>The model for a gift called <paramref name="name"/>; <paramref name="chosen"/> (a key) wins when it's a real one.</summary>
        public static string KeyFor(string name, string chosen = null)
        {
            if (!string.IsNullOrEmpty(chosen) && System.Array.IndexOf(Keys, chosen.Trim().ToLowerInvariant()) >= 0) return chosen.Trim().ToLowerInvariant();
            string n = (name ?? "").ToLowerInvariant();
            foreach (var (word, key) in Words) if (n.Contains(word)) return key;
            return Fallback;
        }

        /// <summary>The model prefab (mesh and material only), or null if the models haven't been built.</summary>
        public static GameObject Prefab(string key)
        {
            key = string.IsNullOrEmpty(key) ? Fallback : key;
            if (loaded.TryGetValue(key, out var p) && p) return p;
            p = Resources.Load<GameObject>("Gifts/" + key) ?? Resources.Load<GameObject>("Gifts/" + Fallback);
            loaded[key] = p;
            return p;
        }

        /// <summary>A copy of the model with nothing else on it: for the store's spinning previews.</summary>
        public static GameObject Show(string key, Transform parent)
        {
            var prefab = Prefab(key);
            if (!prefab) return null;
            var go = Object.Instantiate(prefab, parent, false);
            go.name = key;
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            return go;
        }
    }
}
