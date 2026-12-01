using System;
using System.Collections.Generic;

namespace MoonlitTails.Drinks
{
    public enum PrepMethod { Mixed, Layered }

    /// <summary>What actually goes to the customer.</summary>
    public sealed class ServedDrink
    {
        public Taste Stats;
        public PrepMethod Method;
        public string GlassVariant;
        public bool Cold;
        /// <summary>From the garnish only (liquids never change colour), or null.</summary>
        public string Color;
    }

    /// <summary>What the customer asked for. Every point a stat is off, and every requested extra that's missing, is a penalty (see <see cref="PayRules"/>).</summary>
    public sealed class DrinkOrder
    {
        /// <summary>Optional drink name from the catalogue (e.g. "Copper Spark"), or null for an unnamed custom order.</summary>
        public string Name;
        public Taste Target;
        public PrepMethod Method;
        /// <summary>Exact glass variant (name), or null if any will do.</summary>
        public string GlassVariant;
        public bool Cold;
        /// <summary>Garnish colour, or null if not requested.</summary>
        public string Color;
        /// <summary>One recipe that makes it (shown after a wrong attempt). Not used for checking.</summary>
        public string Hint;
        /// <summary>Coins the customer pays for a perfect drink (see <see cref="PayRules"/>).</summary>
        public int Tip;
    }

    /// <summary>
    /// How a served drink is paid (the team's rules, 29 Nov 2026). Each order comes with a random tip. A perfect drink
    /// pays all of it, 1 penalty 75% and 2 penalties 25%; with more the customer won't take the drink and waits for
    /// another. Later the tip will depend on the customer's relationship with you. DrinkGame shows these in the
    /// Inspector.
    /// </summary>
    [Serializable]
    public sealed class PayRules
    {
        public int minTip = 8;
        public int maxTip = 15;
        /// <summary>Percent of the tip paid with 0, 1, 2… penalties. One penalty more than the list covers and the customer refuses it.</summary>
        public int[] payPercent = { 100, 75, 25 };

        public int RollTip(Random rng) => rng.Next(minTip, Math.Max(minTip, maxTip) + 1);
        public bool Accepts(int penalties) => payPercent != null && penalties >= 0 && penalties < payPercent.Length;
        /// <summary>Coins for a drink with this tip and this many penalties (0 if it's refused), rounded to the nearest coin.</summary>
        public int Pay(int tip, int penalties)
            => Accepts(penalties) ? (int)Math.Round(tip * payPercent[penalties] / 100.0, MidpointRounding.AwayFromZero) : 0;
    }

    [Flags]
    public enum Mismatch { None = 0, Taste = 1, Method = 2, Glass = 4, Cold = 8, Color = 16 }

    public static class Finishing
    {
        /// <summary>Stat adjustment points: 1 for a pure mix, 2 for a layered drink.</summary>
        public static int AdjustmentPoints(PrepMethod method) => method == PrepMethod.Layered ? 2 : 1;

        /// <summary>
        /// Applies the end-of-process bonus: any shifts to the stats as long as the total (ignoring sign) is within
        /// the allowance. Returns false and leaves the stats alone if it's too much.
        /// </summary>
        public static bool TryAdjust(Taste stats, PrepMethod method, Taste delta, out Taste adjusted)
        {
            adjusted = stats;
            if (delta.AbsTotal > AdjustmentPoints(method)) return false;
            adjusted = stats + delta;
            return true;
        }

        /// <summary>
        /// Penalty points: 1 for every point a stat is off (an order for 2 Sweet served with 3 is 1, with 4 is 2), plus 1 each
        /// for the wrong method (mixed or layered), the wrong glass, a missing Cold and the wrong garnish. Extras the
        /// customer didn't ask for cost nothing.
        /// </summary>
        public static int Penalties(DrinkOrder order, ServedDrink served)
        {
            var t = order.Target; var s = served.Stats;
            int p = Math.Abs(t.Bitter - s.Bitter) + Math.Abs(t.Sweet - s.Sweet) + Math.Abs(t.Sour - s.Sour);
            var m = Check(order, served);
            if ((m & Mismatch.Method) != 0) p++;
            if ((m & Mismatch.Glass) != 0) p++;
            if ((m & Mismatch.Cold) != 0) p++;
            if ((m & Mismatch.Color) != 0) p++;
            return p;
        }

        public static Mismatch Check(DrinkOrder order, ServedDrink served)
        {
            var m = Mismatch.None;
            if (order.Target != served.Stats) m |= Mismatch.Taste;
            if (order.Method != served.Method) m |= Mismatch.Method;
            if (order.GlassVariant != null && order.GlassVariant != served.GlassVariant) m |= Mismatch.Glass;
            if (order.Cold && !served.Cold) m |= Mismatch.Cold;
            if (order.Color != null && order.Color != served.Color) m |= Mismatch.Color;
            return m;
        }
    }
}
