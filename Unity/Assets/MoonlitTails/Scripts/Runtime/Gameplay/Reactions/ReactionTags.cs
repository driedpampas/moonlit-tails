using MoonlitTails.Drinks;
using UnityEngine;

namespace MoonlitTails.Gameplay.Reactions
{
    /// <summary>
    /// Turns what happened at the bar into one of the reaction model's event tags (see EVENTS.md in the model release).
    /// The game decides what the customer reacts to; the model only words it.
    /// </summary>
    public static class ReactionTags
    {
        /// <summary>The tags a customer is likely to need on a visit: fetched from the server while they walk in.</summary>
        public static readonly string[] LikelyOnVisit = { "perfect", "refused", "wave", "headpat", "boop", "spill", "dropped_glass", "wrong_glass", "wanted_ice" };

        /// <summary>
        /// The tag for a drink the customer took or refused. Taste problems come first (two axes off in a known
        /// combination get the combined tag, otherwise the biggest single problem), then glass, ice, garnish, method.
        /// </summary>
        public static string ForServe(DrinkOrder order, ServedDrink drink, Mismatch miss, bool accepted)
        {
            if (!accepted) return "refused";
            if (miss == Mismatch.None) return "perfect";
            if ((miss & Mismatch.Taste) != 0) return ForTaste(drink.Stats.Bitter - order.Target.Bitter,
                                                              drink.Stats.Sweet - order.Target.Sweet,
                                                              drink.Stats.Sour - order.Target.Sour);
            if ((miss & Mismatch.Glass) != 0) return "wrong_glass";
            if ((miss & Mismatch.Cold) != 0) return order.Cold ? "wanted_ice" : "unwanted_ice";
            if ((miss & Mismatch.Color) != 0) return "wrong_garnish";
            if ((miss & Mismatch.Method) != 0) return order.Method == PrepMethod.Layered ? "wanted_layered" : "wanted_mixed";
            return "perfect";
        }

        /// <summary>Served minus wanted, per axis (positive = too much).</summary>
        public static string ForTaste(int bitter, int sweet, int sour)
        {
            int worst = Mathf.Max(Mathf.Abs(bitter), Mathf.Abs(sweet), Mathf.Abs(sour));
            if (worst == 0) return "perfect";
            string how = worst >= 2 ? "_very" : "_slightly";

            if (bitter < 0 && sweet < 0 && sour < 0) return "watery" + how;
            if (bitter > 0 && sweet > 0 && sour > 0) return "overpowering" + how;
            if (bitter > 0 && sweet < 0) return "harsh" + how;
            if (sweet > 0 && sour < 0) return "cloying" + how;
            if (sour > 0 && sweet < 0) return "sharp" + how;
            if (sweet > 0 && bitter > 0) return "muddled" + how;

            // one problem (or an unnamed pair): the biggest axis
            int ab = Mathf.Abs(bitter), asw = Mathf.Abs(sweet), aso = Mathf.Abs(sour);
            if (ab >= asw && ab >= aso) return (bitter > 0 ? "too_bitter" : "not_bitter") + how;
            if (asw >= aso) return (sweet > 0 ? "too_sweet" : "not_sweet") + how;
            return (sour > 0 ? "too_sour" : "not_sour") + how;
        }
    }
}
