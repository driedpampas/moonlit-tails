using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>
    /// What a customer says: their greetings, the story they tell one line per correct drink, and how they react.
    /// One asset per character (Assets > Create > Moonlit Tails > Customer Profile), edited in the Inspector.
    /// </summary>
    [CreateAssetMenu(menuName = "Moonlit Tails/Customer Profile", fileName = "CustomerProfile")]
    public class CustomerProfile : ScriptableObject
    {
        public string displayName = "Customer";
        [Tooltip("Their name's colour in the store and on gift labels, so it's clear who a gift is for. Clear (alpha 0) = the colour GameVisuals has for them.")]
        public Color nameColor = new Color(0, 0, 0, 0);
        [TextArea] public string[] greetings = { "Hi! Can I order?" };
        [Tooltip("Told one line per correct drink, in order.")]
        [TextArea] public string[] story = new string[0];
        [TextArea] public string[] thanks = { "Thanks!" };
        [TextArea] public string[] wrong = { "That's not what I ordered." };
        [Tooltip("Said after every story line has been told.")]
        [TextArea] public string storyDone = "Thanks!";
        [Tooltip("Their gibberish voice: made up from nothing, one blip per syllable (see CustomerVoice).")]
        public VoiceSettings voice = new VoiceSettings();

        /// <summary>A profile made at runtime (destroy it when done), for a seat that has none.</summary>
        public static CustomerProfile Fallback(string displayName)
        {
            var p = CreateInstance<CustomerProfile>();
            p.name = "Fallback " + displayName;
            p.displayName = string.IsNullOrEmpty(displayName) ? "Customer" : displayName;
            return p;
        }
    }
}
