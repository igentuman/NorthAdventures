using System;

namespace NorthAdventures.Content
{
    internal static class Bosses
    {
        // Defeat keys in progression order.
        internal static readonly string[] Keys = {
            "defeated_eikthyr",
            "defeated_gdking",
            "defeated_bonemass",
            "defeated_dragon",
            "defeated_goblinking",
            "defeated_queen",
            "defeated_fader",
            "defeated_frozenking_p3"
        };

        // The number matches the zone and the index in Locations.Required. Zero means all are defeated.
        internal static int Next(Func<string, bool> defeated) => Array.FindIndex(Keys, key => !defeated(key)) + 1;
    }
}
