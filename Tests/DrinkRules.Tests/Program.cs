using System;
using System.Collections.Generic;
using System.Linq;
using MoonlitTails.Drinks;
using static MoonlitTails.Drinks.Ingredients;

static class Program
{
    static int passed, failed;

    static void Check(bool ok, string name)
    {
        if (ok) passed++; else { failed++; Console.WriteLine("FAIL: " + name); }
    }
    static void Eq<T>(T expected, T actual, string name)
    {
        bool ok = EqualityComparer<T>.Default.Equals(expected, actual);
        if (!ok) Console.WriteLine($"  expected {expected}, got {actual}");
        Check(ok, name);
    }

    static IEnumerable<List<T>> Combos<T>(List<T> items, int k, int start = 0)
    {
        if (k == 0) { yield return new List<T>(); yield break; }
        for (int i = start; i <= items.Count - k; i++)
            foreach (var rest in Combos(items, k - 1, i + 1))
            {
                rest.Insert(0, items[i]);
                yield return rest;
            }
    }

    static Liquid L(Ingredient i) => Liquid.Of(i);
    // A prepared drink: base + one modifier, mixed with whichever method the rules require.
    static Liquid Drink(Ingredient b, Ingredient m)
    {
        var a = L(b); var c = L(m);
        return Mixing.Combine(a, c, Mixing.RequiredMethod(a, c)).Liquid;
    }

    // Pours the ingredients one by one, mixing after each pour with the method the rules require.
    static Liquid Make(string who, params Ingredient[] pours)
    {
        var liquid = L(pours[0]);
        foreach (var i in pours.Skip(1))
        {
            var add = L(i);
            var r = Mixing.Combine(liquid, add, Mixing.RequiredMethod(liquid, add));
            Check(r.Succeeded, $"{who}: adding {i.DisplayName} mixes");
            if (r.Succeeded) liquid = r.Liquid;
        }
        return liquid;
    }

    static int Main()
    {
        // --- Taste
        Eq(3, new Taste(1, 2, 3).BaseValue, "base value is the highest stat");
        Eq(1, new Taste(-1, -1, 1).BaseValue, "base value with negatives");
        Eq(3, Taste.SharedPositive(new Taste(-1, 3, 2), new Taste(2, 2, 1)), "guide example: valid layer shares 3");
        Eq(2, Taste.SharedPositive(new Taste(-2, 3, 1), new Taste(3, 1, 1)), "guide example: old failed layer shares 2");
        Eq(0, Taste.SharedPositive(new Taste(-1, 0, 0), new Taste(-1, 0, 0)), "negatives share nothing");

        // --- Mixing
        var tonic = L(TonicWater); var syrup = L(Syrup); var peel = L(OrangePeel);
        Eq(MixMethod.Stir, Mixing.RequiredMethod(tonic, syrup), "equal base values need a stir");
        Eq(MixMethod.Shake, Mixing.RequiredMethod(tonic, peel), "unequal base values need a shake");
        var stirred = Mixing.Combine(tonic, syrup, MixMethod.Stir);
        Check(stirred.Succeeded && stirred.Liquid.Stats == new Taste(1, 1, 0), "tonic + syrup stirred = +1 bitter +1 sweet");
        Eq(MixOutcome.WrongMethod, Mixing.Combine(tonic, syrup, MixMethod.Shake).Outcome, "shaking a stir-only pair does nothing");
        Eq(MixOutcome.WrongMethod, Mixing.Combine(tonic, peel, MixMethod.Stir).Outcome, "stirring a shake-only pair does nothing");
        var shaken = Mixing.Combine(tonic, peel, MixMethod.Shake);
        Check(shaken.Succeeded && shaken.Liquid.Stats == new Taste(3, 0, 1), "tonic + orange peel shaken");
        Eq(MixOutcome.SelfMix, Mixing.Combine(tonic, tonic, MixMethod.Stir).Outcome, "no self-mixing");
        var whiskeyTonic = Drink(Whiskey, TonicWater);
        Eq(MixOutcome.SelfMix, Mixing.Combine(whiskeyTonic, tonic, MixMethod.Stir).Outcome, "no self-mixing with a drink already holding it");
        Eq(2, whiskeyTonic.Units, "units add up when mixing");
        Eq(3, Mixing.Combine(whiskeyTonic, L(LimeJuice), Mixing.RequiredMethod(whiskeyTonic, L(LimeJuice))).Liquid.Units, "three ingredients = 3 units");
        Check(whiskeyTonic.IsPrepared, "base + modifier is a prepared drink");
        Check(!L(Whiskey).IsPrepared && !tonic.IsPrepared, "raw ingredients are not prepared drinks");
        Eq(new Taste(2, 0, 0), whiskeyTonic.Stats, "whiskey + tonic stats");
        // order of mixing doesn't matter for the recipe identity
        Eq(Drink(Bourbon, Cola).RecipeKey, Mixing.Combine(L(Cola), L(Bourbon), Mixing.RequiredMethod(L(Cola), L(Bourbon))).Liquid.RecipeKey, "recipe key ignores order");

        // --- Layering
        var bourbonCola = Drink(Bourbon, Cola);     // (1,3,0)
        var whiskeyCola = Drink(Whiskey, Cola);     // (2,2,0)
        Check(Layering.Holds(bourbonCola.Stats, whiskeyCola.Stats), "different base values sharing 3 hold");
        Check(Layering.Holds(new Taste(0, 3, 0), new Taste(0, 2, 0)), "2 shared points hold now that the threshold is 2");
        Check(!Layering.Holds(new Taste(0, 3, 0), new Taste(0, 0, 0)), "1 or fewer shared points collapse");
        Check(!Layering.Holds(new Taste(0, 2, 0), new Taste(0, 2, 0)), "same base value collapses even when everything is shared");

        var r1 = Layering.Resolve(new[] { bourbonCola, whiskeyCola }, GlassLength.Short);
        Check(r1.Ok && r1.Stats == new Taste(3, 5, 0), "A,B adds up: (1,3,0) + (2,2,0) = (3,5,0)");
        var r2 = Layering.Resolve(new[] { bourbonCola, bourbonCola, whiskeyCola }, GlassLength.Short);
        Check(r2.Ok && r2.Stats == new Taste(3, 5, 0), "A,A,B: pouring the same drink again adds nothing");
        var r3 = Layering.Resolve(new[] { whiskeyCola }, GlassLength.Short);
        Check(r3.Ok && r3.Stats == new Taste(2, 2, 0), "a single layer is just that drink's stats");
        var r4 = Layering.Resolve(new[] { bourbonCola, whiskeyCola, bourbonCola }, GlassLength.Short);
        Check(r4.Ok && r4.Stats == new Taste(3, 5, 0), "A,B,A: a drink already in the glass adds nothing, even on top of another");
        var r4b = Layering.Resolve(new[] { Drink(Whiskey, SourMix), bourbonCola }, GlassLength.Short);
        Eq(new Taste(1, 2, 3), r4b.Stats, "negative stats add up too: (0,-1,3) + (1,3,0)");

        // Only the two layers that fail collapse when CollapseEnabled is true. A,B collapse (same base value); B,C would hold but B already collapsed.
        var a = Drink(Whiskey, TonicWater);    // (2,0,0)
        var b = Drink(Bourbon, Syrup);         // (0,2,0)
        var c = Drink(Bourbon, Cola);          // (1,3,0)
        var r5Off = Layering.Resolve(new[] { a, b, c }, GlassLength.Short);
        Check(r5Off.Ok && !r5Off.Collapsed.Any(x => x) && r5Off.Stats == new Taste(3, 5, 0), "with collapse off, all distinct layers add up");
        bool prevCollapse = Layering.CollapseEnabled;
        Layering.CollapseEnabled = true;
        try
        {
            var r5 = Layering.Resolve(new[] { a, b, c }, GlassLength.Short);
            Check(r5.Ok && r5.Collapsed[0] && r5.Collapsed[1] && !r5.Collapsed[2], "only the failing pair collapses");
            Eq(new Taste(1, 3, 0), r5.Stats, "collapsed layers add nothing");
            // A,B,C where only the middle pair fails: the third layer collapses along with the second, the first survives
            var r6 = Layering.Resolve(new[] { c, bourbonCola /*same drink, merges*/, whiskeyCola }, GlassLength.Short);
            Check(r6.Ok && !r6.Collapsed.Any(x => x), "same drink touching itself merges and does not collapse");
            // same drink again later on top of another layer is a separate layer and is checked against both neighbours
            var r7 = Layering.Resolve(new[] { bourbonCola, whiskeyCola, bourbonCola }, GlassLength.Short);
            Check(r7.Ok && !r7.Collapsed.Any(x => x), "A,B,A holds when each touching pair holds");

            Eq(LayerStatus.OverCapacity, Layering.Resolve(new[] { a, c, a, c }, GlassLength.Short).Status, "short glass holds 3 pours");
            Check(Layering.Resolve(new[] { bourbonCola, whiskeyCola, bourbonCola, whiskeyCola }, GlassLength.Medium).Ok, "medium glass holds 4 pours");
            Eq(LayerStatus.NotPrepared, Layering.Resolve(new[] { L(Cola) }, GlassLength.Long).Status, "raw ingredients can't be layered");
            Eq(LayerStatus.NotPrepared, Layering.Resolve(new[] { bourbonCola, L(Whiskey) }, GlassLength.Long).Status, "a bare base can't be layered");
            Eq(LayerStatus.Empty, Layering.Resolve(new Liquid[0], GlassLength.Long).Status, "empty glass");

            // Different recipes with the same stats are different drinks, so they collapse when touching.
            var d1 = Drink(Whiskey, Syrup);            // (1,1,0)
            var d2 = Drink(Bourbon, TonicWater);       // (1,1,0)
            Eq(d1.Stats, d2.Stats, "two recipes, same stats");
            var r8 = Layering.Resolve(new[] { d1, d2 }, GlassLength.Short);
            Check(r8.Ok && r8.Collapsed[0] && r8.Collapsed[1] && r8.Stats == Taste.Zero, "different recipes with equal stats collapse");
        }
        finally { Layering.CollapseEnabled = prevCollapse; }

        // --- Glass
        Eq(3, Glass.Capacity(GlassLength.Short), "short = 3");
        Eq(5, Glass.Capacity(GlassLength.Long), "long = 5");
        Check(Glass.Fits(3, GlassLength.Short) && !Glass.Fits(4, GlassLength.Short), "mixing: units must fit the glass");

        // --- Adjustments
        Taste r;
        Check(Finishing.TryAdjust(new Taste(1, 1, 0), PrepMethod.Mixed, new Taste(0, 1, 0), out r) && r == new Taste(1, 2, 0), "mix bonus: +1 on one stat");
        Check(Finishing.TryAdjust(new Taste(1, 1, 0), PrepMethod.Mixed, new Taste(0, -1, 0), out r) && r == new Taste(1, 0, 0), "mix bonus: -1 on one stat");
        Check(!Finishing.TryAdjust(new Taste(1, 1, 0), PrepMethod.Mixed, new Taste(1, 1, 0), out r) && r == new Taste(1, 1, 0), "mix bonus: 2 points rejected");
        Check(Finishing.TryAdjust(new Taste(1, 1, 0), PrepMethod.Layered, new Taste(1, 0, -1), out r) && r == new Taste(2, 1, -1), "layer bonus: 2 points split");
        Check(!Finishing.TryAdjust(new Taste(1, 1, 0), PrepMethod.Layered, new Taste(2, 1, 0), out r), "layer bonus: 3 points rejected");

        // --- Orders
        var order = new DrinkOrder { Target = new Taste(1, 2, 0), Method = PrepMethod.Mixed, GlassVariant = "Rocks_01", Cold = true, Color = "Lime" };
        var good = new ServedDrink { Stats = new Taste(1, 2, 0), Method = PrepMethod.Mixed, GlassVariant = "Rocks_01", Cold = true, Color = "Lime" };
        Eq(Mismatch.None, Finishing.Check(order, good), "perfect order");
        good.Stats = new Taste(1, 2, 1);
        Eq(Mismatch.Taste, Finishing.Check(order, good), "stats must match exactly");
        good.Stats = order.Target; good.Cold = false; good.Color = "Orange"; good.Method = PrepMethod.Layered;
        Eq(Mismatch.Method | Mismatch.Cold | Mismatch.Color, Finishing.Check(order, good), "several mismatches at once");
        var anyGlass = new DrinkOrder { Target = Taste.Zero, Method = PrepMethod.Mixed };
        Eq(Mismatch.None, Finishing.Check(anyGlass, new ServedDrink { Stats = Taste.Zero, Method = PrepMethod.Mixed, GlassVariant = "Mug_02", Cold = true, Color = "Pink" }), "unrequested extras are fine");

        // --- Penalties and pay
        var perfect = new ServedDrink { Stats = new Taste(1, 2, 0), Method = PrepMethod.Mixed, GlassVariant = "Rocks_01", Cold = true, Color = "Lime" };
        Eq(0, Finishing.Penalties(order, perfect), "a perfect drink has no penalties");
        perfect.Stats = new Taste(1, 3, 0);
        Eq(1, Finishing.Penalties(order, perfect), "Sweet 3 instead of 2 is 1 penalty");
        perfect.Stats = new Taste(1, 4, 0);
        Eq(2, Finishing.Penalties(order, perfect), "a stat off by 2 is 2 penalties");
        perfect.Stats = new Taste(0, 3, 0);
        Eq(2, Finishing.Penalties(order, perfect), "two stats off by 1 are 2 penalties");
        perfect.Stats = order.Target; perfect.Cold = false; perfect.Color = "Orange"; perfect.Method = PrepMethod.Layered; perfect.GlassVariant = "Wine";
        Eq(4, Finishing.Penalties(order, perfect), "method, glass, cold and garnish are 1 penalty each");
        Eq(0, Finishing.Penalties(anyGlass, new ServedDrink { Stats = Taste.Zero, Method = PrepMethod.Mixed, GlassVariant = "Mug_02", Cold = true, Color = "Pink" }), "unrequested extras cost nothing");
        var payRules = new PayRules();
        Eq(12, payRules.Pay(12, 0), "a perfect drink pays the whole tip");
        Eq(9, payRules.Pay(12, 1), "1 penalty pays 75% of the tip");
        Eq(3, payRules.Pay(12, 2), "2 penalties pay 25% of the tip");
        Eq(8, payRules.Pay(10, 1), "75% of 10 = 7.5 rounds to 8");
        Check(payRules.Accepts(2) && !payRules.Accepts(3), "3 penalties and the customer refuses it");
        Eq(0, payRules.Pay(12, 3), "a refused drink pays nothing");
        Check(!new PayRules { payPercent = null }.Accepts(0), "null payPercent refuses safely");
        var tipRng = new Random(5);
        Check(Enumerable.Range(0, 500).Select(_ => payRules.RollTip(tipRng)).All(t => t >= payRules.minTip && t <= payRules.maxTip), "tips are random between min and max");

        // --- Order generator: every order must be makeable with the rules (brute force check)
        var glasses = new[] { new GlassVariant("Shot", GlassLength.Short), new GlassVariant("Rocks", GlassLength.Medium), new GlassVariant("Highball", GlassLength.Long) };
        var colors = new[] { "Lime", "Cherry" };
        var prepared = Bases.SelectMany(x => Modifiers.Select(y => Drink(x, y))).ToList();
        var mixReach = new Dictionary<int, HashSet<Taste>>();   // capacity -> reachable mixed stats
        foreach (var cap in new[] { 3, 4, 5 })
        {
            var set = new HashSet<Taste>();
            foreach (var bs in Bases)
                for (int k = 1; k <= Math.Min(2, cap - 1); k++)
                    foreach (var combo in Combos(Modifiers.ToList(), k))
                    {
                        var t = bs.Taste; foreach (var m in combo) t = t + m.Taste; set.Add(t);
                    }
            mixReach[cap] = set;
        }
        var layerReach = new Dictionary<int, HashSet<Taste>>();
        foreach (var cap in new[] { 2, 3, 4, 5 })
        {
            var set = new HashSet<Taste>();
            foreach (var x in prepared) foreach (var y in prepared)
            {
                if (x.RecipeKey == y.RecipeKey || !Layering.Holds(x.Stats, y.Stats)) continue;
                set.Add(Layering.Resolve(new[] { x, y }, GlassLength.Long).Stats);
                if (cap < 3) continue;
                foreach (var z in prepared)
                    if (z.RecipeKey != x.RecipeKey && z.RecipeKey != y.RecipeKey && Layering.Holds(y.Stats, z.Stats))
                        set.Add(Layering.Resolve(new[] { x, y, z }, GlassLength.Long).Stats);
            }
            layerReach[cap] = set;
        }
        var rng = new Random(1234);
        var procSettings = new OrderGenerator.Settings { UseCatalog = false };
        bool allOk = true; int layeredCount = 0, coldCount = 0, colorCount = 0;
        for (int i = 0; i < 2000; i++)
        {
            var o = OrderGenerator.Generate(rng, glasses, colors, procSettings);
            var g = glasses.First(x => x.Name == o.GlassVariant);
            int cap = Glass.Capacity(g.Length);
            var reach = o.Method == PrepMethod.Mixed ? mixReach[cap] : layerReach[cap];
            int allowance = Finishing.AdjustmentPoints(o.Method);
            bool ok = reach.Any(t => Math.Abs(t.Bitter - o.Target.Bitter) + Math.Abs(t.Sweet - o.Target.Sweet) + Math.Abs(t.Sour - o.Target.Sour) <= allowance);
            if (!ok || string.IsNullOrEmpty(o.Hint)) { allOk = false; Console.WriteLine($"  unmakeable: {o.Target} {o.Method} {o.GlassVariant} ({o.Hint})"); break; }
            if (o.Method == PrepMethod.Layered) layeredCount++;
            if (o.Cold) coldCount++;
            if (o.Color != null) colorCount++;
        }
        Check(allOk, "2000 procedural orders are all makeable");
        Check(layeredCount > 400 && layeredCount < 1200, $"layered share is sensible ({layeredCount}/2000)");
        Check(coldCount > 700 && colorCount > 700, "cold and garnish requests appear");

        // --- Recipe catalogue (4 character signatures + 95 worksheet drinks)
        var allGlasses = new[]
        {
            new GlassVariant("Shot", GlassLength.Short),
            new GlassVariant("Rocks", GlassLength.Medium), new GlassVariant("Mug", GlassLength.Medium), new GlassVariant("Coupe", GlassLength.Medium),
            new GlassVariant("Highball", GlassLength.Long), new GlassVariant("Martini", GlassLength.Long), new GlassVariant("Wine", GlassLength.Long),
        };
        var allColors = new[] { "Blueberry", "Cherry", "Lemon", "Lime", "Mint", "Orange" };
        Eq(99, Recipes.All.Count, "catalogue has 99 named drinks (4 signatures + 95 daily recipes)");
        Eq(Recipes.All.Count, Recipes.All.Select(x => x.Name).Distinct().Count(), "every catalogue recipe has a unique name");
        Eq(99, Recipes.Matching(allGlasses, allColors).Count, "every catalogue recipe matches the bar's glasses and garnishes");
        bool catalogOk = true;
        foreach (var rec in Recipes.All)
        {
            var g = allGlasses.First(x => x.Name == rec.GlassVariant);
            var built = rec.Components.Select(comp => Make(rec.Name, comp.ToArray())).ToArray();
            Taste made;
            if (rec.Method == PrepMethod.Layered)
            {
                var lr = Layering.Resolve(built, g.Length);
                if (!lr.Ok) { catalogOk = false; Console.WriteLine($"  layered fail: {rec.Name} ({lr.Status})"); break; }
                made = lr.Stats;
            }
            else
            {
                if (!Glass.Fits(built[0].Units, g.Length)) { catalogOk = false; Console.WriteLine($"  mixed overfit: {rec.Name}"); break; }
                made = built[0].Stats;
            }
            var served = new ServedDrink { Stats = made, Method = rec.Method, GlassVariant = rec.GlassVariant, Cold = rec.Cold, Color = rec.Color };
            if (Finishing.Penalties(rec.ToOrder(), served) != 0)
            {
                catalogOk = false; Console.WriteLine($"  penalty mismatch on {rec.Name}: made {made}, order {rec.Stats}"); break;
            }
        }
        Check(catalogOk, "all 99 catalogue recipes can be made cleanly with 0 penalties");
        var catOrder = OrderGenerator.Generate(new Random(7), allGlasses, allColors);
        Check(!string.IsNullOrEmpty(catOrder.Name) && Recipes.All.Any(x => x.Name == catOrder.Name), "default OrderGenerator picks named catalogue recipes");
        var seenDay1 = new HashSet<string>();
        bool day1AllOk = true;
        for (int i = 0; i < 5; i++)
        {
            var dayOrder = OrderGenerator.Generate(new Random(10 + i), allGlasses, allColors, new OrderGenerator.Settings { Day = 1, Exclude = seenDay1 });
            if (!Recipes.All.Any(x => x.Name == dayOrder.Name && x.Day == 1) || !seenDay1.Add(dayOrder.Name)) { day1AllOk = false; break; }
        }
        Check(day1AllOk && seenDay1.Count == 5, "Day 1 OrderGenerator picks 5 distinct Day 1 recipes when excluding already-ordered names");
        Console.WriteLine($"Sample order: {catOrder.Name} {catOrder.Target} {catOrder.Method} in {catOrder.GlassVariant}, cold={catOrder.Cold}, color={catOrder.Color ?? "-"}; hint: {catOrder.Hint}");

        // --- Report on how reachable layering is at the current threshold
        var drinks = Bases.SelectMany(x => Modifiers.Select(y => Drink(x, y))).ToList();
        int pairs = 0, possible = 0;
        foreach (var x in drinks) foreach (var y in drinks)
        {
            if (x.RecipeKey == y.RecipeKey) continue;
            possible++;
            if (Layering.Holds(x.Stats, y.Stats)) pairs++;
        }
        int canLayer = drinks.Count(x => drinks.Any(y => y.RecipeKey != x.RecipeKey && Layering.Holds(x.Stats, y.Stats)));
        Console.WriteLine($"Layering at threshold {Layering.MinSharedPoints}: {pairs} of {possible} ordered pairs hold; {canLayer} of {drinks.Count} drinks have a partner.");

        // --- The characters' usual drinks (Docs/Characters, Docs/MENU_AND_CHARACTERS.md). Each is poured in this
        // order, mixing after every pour with the method the rules ask for, so these are the steps a player takes.
        var sabre = Make("Sabre", Whiskey, Espresso, Cola);
        Eq(new Taste(4, 1, 0), sabre.Stats, "Sabre's Neon Storm: Whiskey + Espresso + Cola");
        Check(Glass.Fits(sabre.Units, GlassLength.Medium), "Sabre's Neon Storm fits a Mug");

        var vex = Make("Vex", Tequila, LimeJuice, OrangePeel, Syrup);
        Eq(new Taste(2, 1, 3), vex.Stats, "Vex's Golden Standard: Tequila + Lime Juice + Orange Peel + Syrup");
        Check(Glass.Fits(vex.Units, GlassLength.Long), "Vex's Golden Standard fits a Martini glass");

        var cloudy = Make("Cloudy", Bourbon, DarkCaramel, Syrup);
        Eq(new Taste(0, 4, -1), cloudy.Stats, "Cloudy's Cozy Cup: Bourbon + Dark Caramel + Syrup");
        Check(Glass.Fits(cloudy.Units, GlassLength.Medium), "Cloudy's Cozy Cup fits a Mug");

        var emberRed = Drink(Bourbon, Grenadine);
        var emberDark = Drink(Bourbon, DarkCaramel);
        Check(Layering.Holds(emberRed.Stats, emberDark.Stats), "Ember's two layers hold");
        var ember = Layering.Resolve(new[] { emberRed, emberDark }, GlassLength.Medium);
        Check(ember.Ok && !ember.Collapsed.Any(c => c), "Ember's Spirit Order layers in a Coupe without collapsing");
        Eq(new Taste(-2, 7, -1), ember.Stats, "Ember's Spirit Order: Bourbon + Grenadine under Bourbon + Dark Caramel");

        // ---- ingredient ids (stored in prefabs: the numbers must never change)
        var pinned = new (IngredientId id, int value)[]
        {
            (IngredientId.None, 0), (IngredientId.Whiskey, 1), (IngredientId.Bourbon, 2), (IngredientId.Tequila, 3),
            (IngredientId.TonicWater, 10), (IngredientId.OrangePeel, 11), (IngredientId.Espresso, 12), (IngredientId.BlackTea, 13),
            (IngredientId.Syrup, 20), (IngredientId.Cola, 21), (IngredientId.DarkCaramel, 22), (IngredientId.Grenadine, 23),
            (IngredientId.LimeJuice, 30), (IngredientId.AppleCider, 31), (IngredientId.GrapefruitAcid, 32), (IngredientId.SourMix, 33),
        };
        foreach (var (id, value) in pinned) Eq(value, (int)id, $"IngredientId.{id} is stored as {value}");
        Eq(pinned.Length, Enum.GetValues(typeof(IngredientId)).Length, "every IngredientId has a pinned number");
        Check(Get(IngredientId.None) == null, "IngredientId.None is no ingredient");
        var all = Bases.Concat(Modifiers).ToList();
        foreach (var i in all) Check(i.Id != IngredientId.None && Get(i.Id) == i, $"{i.Id} has an IngredientId that maps back to it");
        Eq(all.Count, pinned.Length - 1, "one IngredientId per ingredient");

        // ---- no glasses: no order, no exception
        Check(!OrderGenerator.TryGenerate(new Random(1), new GlassVariant[0], colors, out var none) && none == null, "no glasses: TryGenerate returns false");
        Check(OrderGenerator.TryGenerate(new Random(1), glasses, colors, out var some) && some != null, "with glasses: TryGenerate makes an order");

        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}
