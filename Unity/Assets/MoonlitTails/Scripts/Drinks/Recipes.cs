using System;
using System.Collections.Generic;
using System.Linq;
using static MoonlitTails.Drinks.Ingredients;

namespace MoonlitTails.Drinks
{
    /// <summary>
    /// A named drink recipe in the bar's catalogue. Stats and per-step stir/shake methods are computed directly from
    /// <see cref="Mixing"/> and <see cref="Layering"/> so recipes can never drift out of sync with the game rules.
    /// </summary>
    public sealed class DrinkRecipe
    {
        public readonly string Name;
        /// <summary>0 = character signature drink, 1–5 = recipe worksheet day.</summary>
        public readonly int Day;
        public readonly PrepMethod Method;
        public readonly string GlassVariant;
        public readonly bool Cold;
        public readonly string Color;
        /// <summary>1 component for a single-vessel drink, 2+ components (bottom to top) for multi-layer drinks.</summary>
        public readonly IReadOnlyList<IReadOnlyList<Ingredient>> Components;
        public readonly Taste Stats;
        public readonly string Steps;
        public readonly string Hint;

        public DrinkRecipe(string name, int day, PrepMethod method, string glassVariant, bool cold, string color, params Ingredient[][] components)
        {
            Name = name;
            Day = day;
            Method = method;
            GlassVariant = glassVariant;
            Cold = cold;
            Color = color;
            Components = components;

            var built = new Liquid[components.Length];
            var stepParts = new string[components.Length];
            for (int i = 0; i < components.Length; i++)
                (built[i], stepParts[i]) = BuildComponent(components[i]);

            if (method == PrepMethod.Layered)
            {
                var res = Layering.Resolve(built, GlassLength.Long);
                Stats = res.Stats;
            }
            else
            {
                Stats = built[0].Stats;
            }

            if (components.Length == 1)
            {
                string vessel = method == PrepMethod.Mixed ? "Shake Mixer" : "Stir Cup";
                Steps = $"{stepParts[0]} -> {vessel}";
                Hint = Steps;
            }
            else
            {
                Steps = $"Bottom: {stepParts[0]}  |  Top: {stepParts[1]} -> Stir Cup";
                Hint = "Layer " + string.Join(", ", built.Select(OrderGenerator.Describe));
            }
        }

        public DrinkOrder ToOrder(int tip = 0) => new DrinkOrder
        {
            Name = Name,
            Target = Stats,
            Method = Method,
            GlassVariant = GlassVariant,
            Cold = Cold,
            Color = Color,
            Hint = Hint,
            Tip = tip,
        };

        static (Liquid liquid, string steps) BuildComponent(IReadOnlyList<Ingredient> ings)
        {
            var cur = Liquid.Of(ings[0]);
            var parts = new List<string> { ings[0].DisplayName };
            for (int i = 1; i < ings.Count; i++)
            {
                var add = Liquid.Of(ings[i]);
                var m = Mixing.RequiredMethod(cur, add);
                var r = Mixing.Combine(cur, add, m);
                if (!r.Succeeded) throw new InvalidOperationException($"Invalid recipe step adding {ings[i].DisplayName}: {r.Outcome}");
                cur = r.Liquid;
                parts.Add($"+ {ings[i].DisplayName} ({(m == MixMethod.Stir ? "stir" : "shake")})");
            }
            return (cur, string.Join(" ", parts));
        }
    }

    /// <summary>The full bar drink catalogue: 4 character signature drinks plus the 95 daily worksheet recipes.</summary>
    public static class Recipes
    {
        static DrinkRecipe Single(int day, string name, PrepMethod method, string glass, bool cold, string color, params Ingredient[] ings)
            => new DrinkRecipe(name, day, method, glass, cold, color, ings);

        static DrinkRecipe Layered(int day, string name, string glass, bool cold, string color, Ingredient[] bottom, Ingredient[] top)
            => new DrinkRecipe(name, day, PrepMethod.Layered, glass, cold, color, bottom, top);

        public static readonly IReadOnlyList<DrinkRecipe> All = new[]
        {
            // Signatures (Day 0)
            Single(0, "Neon Storm", PrepMethod.Mixed, "Mug", true, "Cherry", Whiskey, Espresso, Cola),
            Layered(0, "Spirit Order", "Coupe", false, "Cherry", new[] { Bourbon, Grenadine }, new[] { Bourbon, DarkCaramel }),
            Single(0, "Golden Standard", PrepMethod.Mixed, "Martini", true, "Orange", Tequila, LimeJuice, OrangePeel, Syrup),
            Single(0, "Cozy Cup", PrepMethod.Mixed, "Mug", false, "Mint", Bourbon, DarkCaramel, Syrup),


            // Day 1
            Single(1, "Quiet Tonic", PrepMethod.Layered, "Shot", true, "Lime", Whiskey, TonicWater),
            Single(1, "Cola Lantern", PrepMethod.Mixed, "Rocks", true, "Cherry", Whiskey, Cola),
            Single(1, "Velvet Cask", PrepMethod.Mixed, "Mug", false, "Orange", Whiskey, DarkCaramel),
            Single(1, "Limewire", PrepMethod.Layered, "Coupe", true, "Lime", Whiskey, LimeJuice),
            Single(1, "Soft Ember", PrepMethod.Layered, "Highball", false, "Lemon", Bourbon, TonicWater),
            Single(1, "Sweet Thunder", PrepMethod.Mixed, "Martini", true, "Cherry", Bourbon, Cola),
            Single(1, "Caramel Cloud", PrepMethod.Mixed, "Wine", false, "Mint", Bourbon, DarkCaramel),
            Single(1, "Orchard Lime", PrepMethod.Layered, "Rocks", true, "Lime", Bourbon, LimeJuice),
            Single(1, "Double Green", PrepMethod.Mixed, "Highball", true, "Lemon", Whiskey, TonicWater, LimeJuice),
            Single(1, "Caramel Cola", PrepMethod.Mixed, "Coupe", false, "Cherry", Bourbon, TonicWater, DarkCaramel),

            // Day 2
            Single(2, "Copper Spark", PrepMethod.Mixed, "Shot", true, "Orange", Whiskey, OrangePeel),
            Single(2, "Coffee Lantern", PrepMethod.Mixed, "Rocks", false, "Cherry", Whiskey, Espresso),
            Single(2, "Orchard Rocket", PrepMethod.Mixed, "Mug", true, "Orange", Whiskey, AppleCider),
            Single(2, "Golden Peel", PrepMethod.Mixed, "Coupe", true, "Lemon", Bourbon, OrangePeel),
            Single(2, "Night Roast", PrepMethod.Mixed, "Highball", false, "Cherry", Bourbon, Espresso),
            Single(2, "Orange Tonic", PrepMethod.Mixed, "Martini", true, "Orange", Whiskey, OrangePeel, TonicWater),
            Single(2, "Cola Comet", PrepMethod.Mixed, "Wine", true, "Cherry", Whiskey, OrangePeel, Cola),
            Single(2, "Dark Citrus", PrepMethod.Mixed, "Rocks", false, "Mint", Whiskey, OrangePeel, DarkCaramel),
            Single(2, "Cola Quake", PrepMethod.Mixed, "Highball", true, "Lime", Bourbon, Cola, TonicWater),
            Single(2, "Lime Thunder", PrepMethod.Mixed, "Coupe", true, "Lemon", Bourbon, Cola, LimeJuice),
            Single(2, "Apple Sky", PrepMethod.Mixed, "Rocks", true, "Orange", Bourbon, AppleCider),
            Single(2, "Apple Tonic", PrepMethod.Mixed, "Mug", true, "Lime", Whiskey, AppleCider, TonicWater),
            Single(2, "Lime Roast", PrepMethod.Mixed, "Coupe", false, "Cherry", Whiskey, Espresso, LimeJuice),
            Single(2, "Cider Fizz", PrepMethod.Mixed, "Highball", true, "Lemon", Bourbon, AppleCider, TonicWater),
            Single(2, "Peel Lime", PrepMethod.Mixed, "Martini", true, "Orange", Bourbon, OrangePeel, LimeJuice),
            Single(2, "Citrus Coffee", PrepMethod.Mixed, "Shot", true, "Orange", Whiskey, OrangePeel, AppleCider),
            Single(2, "Cider Cola", PrepMethod.Mixed, "Rocks", true, "Cherry", Bourbon, Cola, AppleCider),
            Single(2, "Espresso Lime", PrepMethod.Mixed, "Mug", false, "Lime", Whiskey, Espresso, LimeJuice),
            Single(2, "Orange Cola", PrepMethod.Layered, "Coupe", true, "Orange", Bourbon, OrangePeel, Cola),
            Single(2, "Orchard Caramel", PrepMethod.Mixed, "Highball", false, "Mint", Bourbon, DarkCaramel, AppleCider),

            // Day 3
            Single(3, "Cola Tonic", PrepMethod.Layered, "Shot", true, "Cherry", Whiskey, TonicWater, Cola),
            Single(3, "Caramel Tonic", PrepMethod.Layered, "Rocks", false, "Mint", Whiskey, TonicWater, DarkCaramel),
            Single(3, "Orange Signal", PrepMethod.Layered, "Mug", true, "Orange", Whiskey, TonicWater, OrangePeel),
            Single(3, "Black Tea Circuit", PrepMethod.Layered, "Highball", false, "Lemon", Whiskey, TonicWater, Cola, BlackTea),
            Single(3, "Grenadine Circuit", PrepMethod.Layered, "Coupe", true, "Cherry", Whiskey, TonicWater, Cola, Grenadine),
            Single(3, "Threefold", PrepMethod.Layered, "Martini", false, "Lime", Bourbon, TonicWater, LimeJuice),
            Single(3, "Blue Current", PrepMethod.Layered, "Wine", true, "Lime", Tequila, TonicWater, LimeJuice),
            Single(3, "Lime Orchard", PrepMethod.Layered, "Shot", true, "Orange", Tequila, LimeJuice, Cola),
            Single(3, "Caramel Grove", PrepMethod.Layered, "Mug", false, "Mint", Tequila, LimeJuice, DarkCaramel),
            Single(3, "Orange Tide", PrepMethod.Layered, "Rocks", true, "Orange", Tequila, LimeJuice, OrangePeel),
            Single(3, "Tidal Roast", PrepMethod.Layered, "Shot", false, "Cherry", Tequila, LimeJuice, Espresso),
            Single(3, "Three-Way Tide", PrepMethod.Layered, "Rocks", true, "Lime", Tequila, TonicWater, LimeJuice, Cola),
            Single(3, "Caramel Orchard", PrepMethod.Layered, "Coupe", false, "Orange", Tequila, LimeJuice, DarkCaramel, AppleCider),
            Single(3, "Violet Current", PrepMethod.Layered, "Highball", false, "Lemon", Tequila, LimeJuice, OrangePeel, BlackTea),
            Single(3, "Pomegranate Tide", PrepMethod.Layered, "Martini", true, "Cherry", Tequila, LimeJuice, OrangePeel, Grenadine),
            Single(3, "Black Tea Lime", PrepMethod.Mixed, "Shot", false, "Lemon", Whiskey, BlackTea, LimeJuice),
            Single(3, "Grenadine Apple", PrepMethod.Mixed, "Rocks", true, "Orange", Tequila, Grenadine, AppleCider),
            Single(3, "Scarlet Cola", PrepMethod.Mixed, "Mug", true, "Cherry", Tequila, Grenadine, Cola),
            Single(3, "Violet Peel", PrepMethod.Mixed, "Coupe", false, "Mint", Bourbon, BlackTea, OrangePeel),
            Single(3, "Ruby Tonic", PrepMethod.Mixed, "Highball", true, "Lime", Bourbon, Grenadine, TonicWater),

            // Day 4
            Single(4, "Tea at Dusk", PrepMethod.Mixed, "Shot", false, "Lemon", Whiskey, TonicWater, BlackTea),
            Single(4, "Crimson Peel", PrepMethod.Layered, "Rocks", true, "Cherry", Whiskey, OrangePeel, Grenadine),
            Single(4, "Sour Espresso", PrepMethod.Layered, "Mug", false, "Orange", Whiskey, Espresso, SourMix),
            Single(4, "Grapefruit Silk", PrepMethod.Mixed, "Coupe", true, "Lime", Whiskey, Syrup, GrapefruitAcid),
            Single(4, "Bourbon Sunrise", PrepMethod.Mixed, "Highball", true, "Orange", Bourbon, TonicWater, OrangePeel),
            Single(4, "Orchard Velvet", PrepMethod.Layered, "Martini", false, "Orange", Bourbon, OrangePeel, AppleCider),
            Single(4, "Grenadine Tea", PrepMethod.Layered, "Wine", false, "Cherry", Bourbon, BlackTea, Grenadine),
            Single(4, "Tequila Tempest", PrepMethod.Mixed, "Rocks", true, "Lemon", Tequila, TonicWater, SourMix),
            Single(4, "Cola Coast", PrepMethod.Layered, "Coupe", true, "Lime", Tequila, OrangePeel, Cola),
            Single(4, "Cider Espresso", PrepMethod.Layered, "Mug", false, "Orange", Tequila, Espresso, AppleCider),
            Layered(4, "Amber over Gold", "Rocks", true, "Orange", new[] { Whiskey, TonicWater }, new[] { Whiskey, OrangePeel }),
            Layered(4, "Cola Veil", "Coupe", true, "Cherry", new[] { Whiskey, Cola }, new[] { Bourbon, DarkCaramel }),
            Layered(4, "Ember Reef", "Highball", false, "Lime", new[] { Tequila, OrangePeel }, new[] { Bourbon, SourMix }),
            Layered(4, "Sweet Current", "Martini", true, "Mint", new[] { Whiskey, Syrup }, new[] { Tequila, Cola }),
            Layered(4, "Cider Stone", "Wine", true, "Lemon", new[] { Whiskey, GrapefruitAcid }, new[] { Bourbon, SourMix }),
            Layered(4, "Black Gold", "Shot", false, "Cherry", new[] { Whiskey, TonicWater }, new[] { Whiskey, BlackTea }),
            Layered(4, "Twin Peel", "Rocks", true, "Orange", new[] { Whiskey, OrangePeel }, new[] { Bourbon, OrangePeel }),
            Layered(4, "Caramel Ribbon", "Coupe", false, "Mint", new[] { Whiskey, Syrup }, new[] { Whiskey, DarkCaramel }),
            Layered(4, "Bourbon Bloom", "Highball", true, "Lemon", new[] { Bourbon, TonicWater }, new[] { Bourbon, OrangePeel }),
            Layered(4, "Sour Orbit", "Martini", true, "Lime", new[] { Tequila, LimeJuice }, new[] { Tequila, GrapefruitAcid }),
            Single(4, "Tequila Syrup", PrepMethod.Mixed, "Shot", true, "Orange", Tequila, Syrup, GrapefruitAcid),
            Single(4, "Cola Sour", PrepMethod.Mixed, "Rocks", true, "Lemon", Whiskey, SourMix, Cola),
            Single(4, "Ruby Fizz", PrepMethod.Layered, "Mug", false, "Cherry", Bourbon, Syrup, GrapefruitAcid),
            Single(4, "Grenadine Storm", PrepMethod.Layered, "Coupe", true, "Lime", Whiskey, Grenadine, SourMix),
            Single(4, "Tart Tequila", PrepMethod.Mixed, "Highball", false, "Mint", Tequila, Syrup, SourMix),

            // Day 5
            Single(5, "Sour Tonic", PrepMethod.Mixed, "Shot", true, "Lemon", Whiskey, TonicWater, SourMix),
            Single(5, "Violet Sunset", PrepMethod.Layered, "Rocks", false, "Mint", Whiskey, OrangePeel, BlackTea),
            Single(5, "Grapefruit Ember", PrepMethod.Layered, "Mug", true, "Lemon", Whiskey, OrangePeel, SourMix),
            Single(5, "Syrup Cola", PrepMethod.Mixed, "Coupe", true, "Cherry", Whiskey, Syrup, Cola),
            Single(5, "Caramel Bourbon", PrepMethod.Mixed, "Highball", false, "Mint", Bourbon, TonicWater, DarkCaramel),
            Single(5, "Ruby Grapefruit", PrepMethod.Layered, "Martini", true, "Orange", Bourbon, OrangePeel, GrapefruitAcid),
            Single(5, "Cider Roast", PrepMethod.Layered, "Wine", false, "Cherry", Bourbon, Espresso, AppleCider),
            Single(5, "Tequila Grapefruit", PrepMethod.Mixed, "Rocks", true, "Lime", Tequila, TonicWater, GrapefruitAcid),
            Single(5, "Caramel Coast", PrepMethod.Layered, "Coupe", false, "Orange", Tequila, OrangePeel, DarkCaramel),
            Single(5, "Violet Grenadine", PrepMethod.Layered, "Mug", true, "Cherry", Tequila, BlackTea, Grenadine),
            Layered(5, "Night Ribbon", "Rocks", false, "Cherry", new[] { Whiskey, Espresso }, new[] { Bourbon, OrangePeel }),
            Layered(5, "Grenadine Sunrise", "Coupe", true, "Orange", new[] { Tequila, Grenadine }, new[] { Whiskey, Cola }),
            Layered(5, "Velvet Tide", "Highball", false, "Mint", new[] { Whiskey, DarkCaramel }, new[] { Tequila, Grenadine }),
            Layered(5, "Pink Horizon", "Martini", true, "Lemon", new[] { Tequila, GrapefruitAcid }, new[] { Whiskey, AppleCider }),
            Layered(5, "Midnight Foam", "Wine", false, "Lime", new[] { Whiskey, TonicWater }, new[] { Bourbon, BlackTea }),
            Layered(5, "Bitter Veil", "Shot", true, "Lemon", new[] { Whiskey, TonicWater }, new[] { Whiskey, Espresso }),
            Layered(5, "Violet Gold", "Rocks", false, "Orange", new[] { Whiskey, OrangePeel }, new[] { Whiskey, BlackTea }),
            Layered(5, "Espresso Reef", "Mug", true, "Cherry", new[] { Whiskey, Espresso }, new[] { Tequila, OrangePeel }),
            Layered(5, "Cola Bourbon", "Coupe", false, "Lime", new[] { Bourbon, TonicWater }, new[] { Bourbon, Cola }),
            Layered(5, "Orchard Lime Layer", "Highball", true, "Mint", new[] { Whiskey, LimeJuice }, new[] { Whiskey, AppleCider }),
        };

        /// <summary>Returns all catalogue recipes whose glass and garnish are available in the bar.</summary>
        public static List<DrinkRecipe> Matching(IReadOnlyList<GlassVariant> glasses, IReadOnlyList<string> garnishColors)
        {
            var glassMap = new Dictionary<string, GlassLength>();
            if (glasses != null)
                foreach (var g in glasses) glassMap[g.Name] = g.Length;
            var colorSet = garnishColors != null ? new HashSet<string>(garnishColors) : new HashSet<string>();

            var list = new List<DrinkRecipe>();
            foreach (var r in All)
            {
                if (!glassMap.TryGetValue(r.GlassVariant, out var len)) continue;
                int unitsNeeded = r.Method == PrepMethod.Layered ? r.Components.Count : r.Components[0].Count;
                if (!Glass.Fits(unitsNeeded, len)) continue;
                if (r.Color != null && !colorSet.Contains(r.Color)) continue;
                list.Add(r);
            }
            return list;
        }
    }
}
