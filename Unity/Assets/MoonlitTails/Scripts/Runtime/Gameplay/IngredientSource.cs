using System.Collections.Generic;
using MoonlitTails.Drinks;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// A bottle of one ingredient. Tip it over the Stir Cup or Shake Mixer to pour 1 unit.
    /// Its floating tag (name and taste) shows only on the bottle your hand is over, not on every bottle near it.
    /// </summary>
    public class IngredientSource : Pourer
    {
        [Tooltip("What this bottle pours.")]
        [SerializeField] IngredientId ingredient;
        [Tooltip("How far above the top of the bottle (m) its label floats.")]
        [SerializeField] float labelHeight = 0.04f;
        [SerializeField] float labelSize = 0.22f;
        [Tooltip("The floating tag shows on the one bottle a hand is over: the nearest to that hand, if the hand is within this many metres of the bottle.")]
        [SerializeField] float tagRadius = 0.08f;

        public Ingredient Ingredient { get; private set; }
        public IngredientId Id => ingredient;
        /// <summary>Its floating tag (name and taste).</summary>
        public FloatingLabel Tag => label;
        FloatingLabel label;

        void Awake()
        {
            Ingredient = Ingredients.Get(ingredient);
            if (Ingredient == null)
            {
                Debug.LogError($"[Moonlit] {name}: IngredientSource has no ingredient set", this);
                enabled = false;
                return;
            }
            MeasureShape();

            label = FloatingLabel.Create(transform, SpoutWorld.y - transform.position.y + labelHeight, labelSize);
            label.showNearHand = tagRadius;
            label.nearestOnly = true;
            label.SetTitle(Title(Ingredient));
        }

        public static string Title(Ingredient i)
        {
            // each taste as its icon and number: coffee bean = bitter, candy = sweet, lemon = sour
            var parts = new List<string>();
            var t = i.Taste;
            if (t.Bitter != 0) parts.Add($"{GameVisuals.BitterIcon}<b>{GameVisuals.Signed(t.Bitter)}</b>");
            if (t.Sweet != 0) parts.Add($"{GameVisuals.SweetIcon}<b>{GameVisuals.Signed(t.Sweet)}</b>");
            if (t.Sour != 0) parts.Add($"{GameVisuals.SourIcon}<b>{GameVisuals.Signed(t.Sour)}</b>");
            string kind = i.Kind == IngredientKind.Base ? " <size=70%>(base)</size>" : "";
            return $"<b>{i.DisplayName}</b>{kind}\n{string.Join("   ", parts)}";
        }

        public override bool HasSomethingToPour => true;
        public override Color StreamColor => GameVisuals.LiquidColor(Ingredient.Taste);
        public override bool PourInto(DrinkContainer target, out string message) => target.ReceiveIngredient(Ingredient, out message);
    }
}
