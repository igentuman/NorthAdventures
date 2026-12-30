using System;

namespace NorthAdventures.Content
{
    internal static class Rules
    {
        internal const int Width = 1250;
        internal static int Zone(float radius) => Math.Min(8, 1 + (int)(radius / Width));

        internal static bool IsDeerOrBoar(string name) =>
            name == "Deer" || name == "Deer_White" || name == "Boar" || name == "Boar_piggy";

        internal static bool Excluded(string name, int zone) =>
            name == "Leech" || name == "Leech_cave" || name == "Neck" || name == "Greyling" ||
            name == "Deathsquito" || (zone > 2 && IsDeerOrBoar(name));

        internal static int LocationQuantity(int zone, string name, int quantity)
        {
            if (zone == 3)
                return name.StartsWith("SunkenCrypt", StringComparison.Ordinal) ? 0 : Math.Min(400, quantity);
            // The game places 20. A zero means the fortress is disabled and stays that way.
            if (zone == 7 && name == "CharredFortress" && quantity > 0) return 30;
            if (zone != 1 && zone != 2) return quantity;

            // Limit surface structures without thinning dungeons, traders or runestones.
            bool structure = name.StartsWith("Wood", StringComparison.Ordinal)
                || name.StartsWith("Stone", StringComparison.Ordinal)
                || name.StartsWith("Ruin", StringComparison.Ordinal)
                || name.StartsWith("Dolmen", StringComparison.Ordinal)
                || name.StartsWith("ShipSetting", StringComparison.Ordinal)
                || name.StartsWith("FortressRuins", StringComparison.Ordinal)
                || name.StartsWith("AbandonedLogCabin", StringComparison.Ordinal);
            if (zone == 1) return Math.Min(structure ? 1 : 12, quantity);

            int capped = Math.Min(110, quantity);
            return structure && capped > 0 ? Math.Max(1, (int)Math.Round(capped * 0.4)) : capped;
        }

        internal static bool HasAncientPots(string name) =>
            name == "CharredRuins1" || name == "CharredRuins2" || name == "CharredRuins3" ||
            name == "CharredRuins4" || name == "CharredTowerRuins1";

        internal static int ExtraRuinCount(int ring, int ashlandsCount)
        {
            int percent = ring switch { 3 => 10, 4 => 20, 5 => 35, 6 => 55, _ => 0 };
            // Equal-width rings have areas proportional to 2r - 1. Scale density relative to ring 7.
            return (int)Math.Round(ashlandsCount * (2 * ring - 1) * percent / 1300.0);
        }

        internal static bool HasYggdrasilRoot(int zone, string name) => zone == 6 &&
            (name == "Mistlands_GuardTower1_new" || name == "Mistlands_GuardTower2_new" ||
             name == "Mistlands_GuardTower3_new" || name == "Mistlands_Lighthouse1_new");

        internal const int ScrapPiles = 20;

        // One pile per equal slice of the third ring, alternating between its inner and outer half.
        internal static (float x, float z) ScrapPile(int index, float turn)
        {
            double angle = (index + turn) * 2 * Math.PI / ScrapPiles;
            double radius = Width * (index % 2 == 0 ? 2.25 : 2.75);
            return ((float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle)));
        }

        internal const int HordeCell = 600, HordeDays = 7, HordeMin = 30, HordeMax = 50;

        // The map is split into square cells. Every cell gets a new random place for its horde each week.
        internal static int HordeCellOf(float coordinate) => (int)Math.Floor(coordinate / HordeCell);

        // Every client has to find the same place, so the seed must not depend on the runtime's hash codes.
        internal static Random HordeRandom(int seed, int cellX, int cellZ, int week) =>
            new Random(unchecked(((seed * 397 ^ cellX) * 397 ^ cellZ) * 397 ^ week));

        internal static bool HordeArcher(int roll) => roll < 4;

        // Skeletons fill the hordes near the start. The tougher draugr make up to 60% further out.
        internal static bool HordeDraugr(int zone, int roll) => roll < Math.Min(60, 10 * zone);

        internal static bool NightRollDue(long last, long now) =>
            last == 0 || now - last >= 20 * TimeSpan.TicksPerMinute;

        internal static bool NightSpawn(int zone, int roll) => roll < 1 + 2 * (zone - 1); // Each of 200 outcomes represents 0.5%.

        private static readonly int[] Guest = { 0, 12, 7, 5, 4, 3, 2, 1 };
        private static readonly int[] OneStar = { 0, 0, 6, 10, 14, 18, 22, 27, 30 };
        private static readonly int[] TwoStars = { 0, 0, 0, 1, 2, 3, 5, 7, 10 };
        private static readonly int[] BonusMetalChance = { 0, 3, 5, 8, 10, 13, 16, 20, 25 };

        // All probability rolls use the half-open interval [0, 100).
        internal static int Origin(int zone, int roll)
        {
            for (int i = 1; i <= 8; i++)
            {
                roll -= Guest[Math.Abs(zone - i)];
                if (roll < 0) return i;
            }
            return zone;
        }

        // The Abbys and the female draugr join the local species of every zone from the third on.
        // Checking both values keeps them away from guests in zones 1 and 2.
        internal static bool HasRestored(int zone, int origin) => Math.Min(zone, origin) >= 3;

        internal static int Level(int zone, int roll) =>
            roll < TwoStars[zone] ? 3 : roll < TwoStars[zone] + OneStar[zone] ? 2 : 1;

        // Preserve the offering share of each original material pool.
        internal static int OfferingOdds(int zone) => zone == 3 || zone == 6 ? 8 : zone == 4 ? 6 : 7;
        internal static float GiftFraction(int index, int count) => (index + 1f) / (count + 1);
        internal static bool ValidDropHeight(float height, float terrain) =>
            height > 31 && Math.Abs(height - terrain) <= 8;

        internal static bool BonusMetal(int zone, int roll) => roll < BonusMetalChance[zone];
        internal static int Stacks(int zone) => 2 + (zone - 1) / 2;
        internal static int Category(int roll) => roll < 30 ? 0 : roll < 55 ? 1 : roll < 75 ? 2 : 3;
    }
}
