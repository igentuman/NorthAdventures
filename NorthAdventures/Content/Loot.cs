using UnityEngine;
using ItemType = ItemDrop.ItemData.ItemType;
using Random = UnityEngine.Random;

namespace NorthAdventures.Content
{
    internal static class Loot
    {
        internal const string Frost = "MeadFrostResist";
        private static readonly string[][] Forage = {
            new[] { "Raspberry", "Mushroom", "Honey" }, new[] { "Blueberries", "MushroomYellow", "Honey" },
            new[] { "Mushroom", "Blueberries" }, new[] { "MushroomYellow", "Raspberry" },
            new[] { "Cloudberry", "Mushroom" }, new[] { "MushroomJotunPuffs", "MushroomMagecap" },
            new[] { "Vineberry", "MushroomSmokePuff" }, new[] { "Lingonberry", "MushroomMagecap" }
        };
        private static readonly string[][] Metals = {
            new[] { "Flint" }, new[] { "Copper", "Tin", "Bronze" }, new[] { "Iron" }, new[] { "Silver" },
            new[] { "BlackMetal" }, new[] { "Eitr" }, new[] { "FlametalNew" }, new[] { "Gold" }
        };
        // A wider crafting pool must not dilute the odds of finding an offering.
        private static readonly string[] Offerings = { "TrophyDeer", "AncientSeed", "WitheredBone", "DragonEgg",
            "GoblinTotem", "DvergrKeyFragment", "BellFragment" };
        private static readonly string[][] Materials = {
            new[] { "LeatherScraps", "RawMeat", "TrophyBoar", "DeerHide", "DeerMeat", "TrophyDeerWhite",
                "NeckTail", "Feathers", "QueenBee", "Resin", "Dandelion",
                "BeechSeeds", "BirchSeeds", "Acorn", "FreshSeaweed", "Fish1", "Fish2" },
            new[] { "FineWood", "RoundLog", "CarrotSeeds", "Thistle", "SurtlingCore", "Chitin", "PineCone",
                "FirCone", "CopperOre", "TinOre", "BoneFragments", "GreydwarfEye", "Fish3", "Fish5" },
            new[] { "Turnip", "TurnipSeeds", "Chain", "ElderBark", "Guck", "Bloodbag", "TrophyLeech", "Entrails",
                "IronScrap", "Ooze", "SerpentMeat", "SerpentScale", "TrophySerpent", "Fish6" },
            new[] { "OnionSeeds", "Obsidian", "WolfPelt", "WolfFang", "FreezeGland", "Crystal",
                "SilverOre", "WolfHairBundle", "Fish4_cave", "Fish7" },
            new[] { "Flax", "LinenThread", "Barley", "Tar", "Needle", "LoxPelt", "BlackMetalScrap",
                "Fish8", "Fish9" },
            new[] { "BlackCore", "BlackMarble", "YggdrasilWood", "Carapace", "Sap", "RoyalJelly", "DvergrNeedle",
                "Softtissue", "Mandible", "ScaleHide", "GiantBloodSack", "Fish10" },
            new[] { "Blackwood", "CharredBone", "AskHide", "CelestialFeather", "MoltenCore", "VineberrySeeds",
                "Fiddleheadfern", "Grausten", "SulfurStone", "FlametalOreNew", "BonemawSerpentTooth",
                "BonemawSerpentScale", "BoneMawSerpentMeat", "VoltureEgg", "Fish11" },
            new[] { "MemorialCoal", "Frostwood", "FrostCore", "MooseHide", "SealHide", "NornThread",
                "OatSeeds", "KaleSeeds", "PoteitrSeeds", "GoldOre", "Ice", "Fish12" }
        };

        internal static ItemDrop.ItemData? Create(string name, int count)
        {
            var prefab = ObjectDB.instance.GetItemPrefab(name);
            if (!prefab || !prefab.TryGetComponent<ItemDrop>(out var drop))
            {
                Plugin.Log.LogWarning($"Missing item {name}");
                return null;
            }
            var item = drop.m_itemData.Clone();
            item.m_dropPrefab = prefab;
            item.m_worldLevel = (byte)Game.m_worldLevel;
            item.m_stack = Mathf.Min(count, item.m_shared.m_maxStackSize);
            item.m_quality = 1;
            item.m_durability = item.GetMaxDurability();
            return item;
        }

        internal static void Starter(Player player)
        {
            string key = "NA.starter." + ZNet.instance.GetWorldUID();
            if (player.m_customData.ContainsKey(key)) return;
            foreach (var (name, count) in new[] { (Frost, 1), ("Wood", 10), ("Stone", 5), ("Torch", 1),
                (BossLantern.Name, 1) })
            {
                var item = Create(name, count);
                if (item == null) continue;
                if (!player.GetInventory().AddItem(item))
                    ItemDrop.DropItem(item, item.m_stack, player.transform.position + Vector3.up, Quaternion.identity);
            }
            player.m_customData[key] = "1";
        }

        private static int Roll() => Random.Range(0, 100);
        private static string Pick(string[] list) => list[Random.Range(0, list.Length)];

        private static string Potion(int zone)
        {
            if (Roll() < (zone <= 2 ? 50 : 25)) return Frost;
            if (zone == 3 && Roll() < 50) return "MeadPoisonResist";
            if (zone >= 6 && Roll() < 30) return "MeadEitrMinor";
            if (Roll() < 50) return zone < 3 ? "MeadHealthMinor" : zone < 6 ? "MeadHealthMedium" : "MeadHealthMajor";
            return zone < 4 ? "MeadStaminaMinor" : "MeadStaminaMedium";
        }

        private static int RemoveEquipment(Inventory inventory)
        {
            int removed = 0;
            var items = inventory.GetAllItems();
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                var type = item.m_shared.m_itemType;
                // Valheim also classifies torches and drinking vessels as weapons.
                if (item.m_shared.m_questItem || type == ItemType.Torch) continue;
                if (type == ItemType.OneHandedWeapon && item.m_dropPrefab && item.m_dropPrefab.name.StartsWith("Tankard"))
                    continue;
                if (item.IsWeapon() || type == ItemType.Shield || type == ItemType.Helmet ||
                    type == ItemType.Chest || type == ItemType.Legs || type == ItemType.Hands || type == ItemType.Shoulder)
                {
                    if (inventory.RemoveItem(i)) removed++;
                }
            }
            return removed;
        }

        internal static void Fill(Inventory inventory, int zone, bool gift, bool nearStart = false)
        {
            void Add(string name, int count)
            {
                if (inventory.GetEmptySlots() == 0) return;
                var item = Create(name, count);
                if (item != null) inventory.AddItem(item);
            }

            int index = zone - 1;
            void AddMetal() => Add(Pick(Metals[index]), Random.Range(1, 4));

            int replacements = gift ? 0 : RemoveEquipment(inventory);
            if (nearStart && !gift) Add(Frost, 1);
            if (Rules.BonusMetal(zone, Roll())) replacements++;
            for (int i = 0; i < replacements; i++) AddMetal();

            int stacks = gift ? 1 : Rules.Stacks(zone) + Random.Range(0, 2);
            for (int i = 0; i < stacks && inventory.GetEmptySlots() > 0; i++)
            {
                switch (Rules.Category(Roll()))
                {
                    case 0: Add(Pick(Forage[index]), Random.Range(3, 7)); break;
                    case 1: Add(Potion(zone), Random.Range(1, 3)); break;
                    case 2: AddMetal(); break;
                    case 3:
                        bool offering = index < Offerings.Length && Random.Range(0, Rules.OfferingOdds(zone)) == 0;
                        Add(offering ? Offerings[index] : Pick(Materials[index]), Random.Range(2, 6));
                        break;
                }
            }
        }
    }
}
