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
        /// <summary>Raised with where it happened.</summary>
        public static event Action<Vector3> Happened;

        public static void Report(Vector3 where) => Happened?.Invoke(where);
    }
}
