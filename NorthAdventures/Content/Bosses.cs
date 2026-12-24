using System;

namespace NorthAdventures.Content
{
    internal static class Bosses
    {
        // The defeat key identifies the next biome even inside a dungeon or far from the altar.
        internal static readonly (string Key, string Next, string[] Weapons, string[] Armor)[] Stages = {
            ("defeated_eikthyr", "$enemy_gdking",
                new[] { "AxeBronze", "SwordBronze", "MaceBronze", "SpearBronze", "AtgeirBronze" },
                new[] { "HelmetBronze", "ArmorBronzeChest", "ArmorBronzeLegs",
                    "HelmetTrollLeather", "ArmorTrollLeatherChest", "ArmorTrollLeatherLegs", "CapeTrollHide" }),
            ("defeated_gdking", "$enemy_bonemass",
                new[] { "SwordIron", "AxeIron", "MaceIron", "AtgeirIron", "BowHuntsman" },
                new[] { "HelmetIron", "ArmorIronChest", "ArmorIronLegs" }),
            ("defeated_bonemass", "$enemy_dragon",
                new[] { "SwordSilver", "BowDraugrFang", "MaceSilver", "SpearWolfFang" },
                new[] { "HelmetDrake", "ArmorWolfChest", "ArmorWolfLegs" }),
            ("defeated_dragon", "$enemy_goblinking",
                new[] { "SwordBlackmetal", "AxeBlackMetal", "AtgeirBlackmetal", "KnifeBlackMetal" },
                new[] { "HelmetPadded", "ArmorPaddedCuirass", "ArmorPaddedGreaves" }),
            ("defeated_goblinking", "$enemy_seekerqueen",
                new[] { "SpearCarapace", "BowSpineSnap", "CrossbowArbalest", "AtgeirHimminAfl" },
                new[] { "HelmetCarapace", "ArmorCarapaceChest", "ArmorCarapaceLegs" }),
            ("defeated_queen", "$enemy_fader",
                new[] { "SwordNiedhogg", "BowAshlands", "MaceEldner", "SpearSplitner" },
                new[] { "HelmetFlametal", "ArmorFlametalChest", "ArmorFlametalLegs" }),
            ("defeated_fader", "$enemy_frozenking",
                new[] { "SwordGold", "BowGold", "AxeGold", "MaceGold" },
                new[] { "HelmetDNHeavy", "ArmorDeepNorthHeavyChest", "ArmorDeepNorthHeavylegs" })
        };

        internal static string[] RewardPool(string key, int roll)
        {
            foreach (var stage in Stages)
                if (stage.Key == key) return roll < 50 ? stage.Weapons : stage.Armor;
            return Array.Empty<string>();
        }
    }
}
