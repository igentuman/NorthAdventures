using System;

namespace NorthAdventures.Content
{
    internal static class Bosses
    {
        internal const string RetoDefeated = "na_morkhalla_reto";
        internal const string GateOpen = "LastBossGate_Open";
        // Separate reply ID so a late Morkhalla response cannot redirect the beam after Reto dies.
        internal const int Morkhalla = 9;

        internal static int Destination(Func<string, bool> known)
        {
            int next = Next(known);
            return next == 8 && !known(GateOpen) && !known(RetoDefeated) ? Morkhalla : next;
        }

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
