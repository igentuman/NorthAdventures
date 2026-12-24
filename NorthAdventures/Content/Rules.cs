using System;

namespace NorthAdventures.Content
{
    internal static class Rules
    {
        internal const int Width = 1250;
        internal static int Zone(float radius) => Math.Min(8, 1 + (int)(radius / Width));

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
