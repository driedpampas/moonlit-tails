using System;
using UnityEngine;

namespace MoonlitTails
{
    /// <summary>
    /// Small accidents at the bar: a prop dropped on the floor, a drink poured out over nothing, a mix that didn't
    /// work. The props report them here; the customers react (a shocked face).
    /// </summary>
    public static class Mishaps
    {
        /// <summary>Raised with where it happened and the reaction tag customers may say something about (or null).</summary>
        public static event Action<Vector3, string> Happened;

        /// <param name="reaction">A reaction model event tag for it, like "spill" or "dropped_glass"; null for a face only.</param>
        public static void Report(Vector3 where, string reaction = null) => Happened?.Invoke(where, reaction);
    }
}
