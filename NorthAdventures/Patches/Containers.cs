using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Containers
    {
        internal const string Gift = "na.gift";
        internal static bool CreatingGift;
        private static Vector3? entrance;

        [HarmonyPostfix, HarmonyPatch(typeof(Player), nameof(Player.OnSpawned))]
        private static void StartKit(Player __instance)
        {
            if (__instance == Player.m_localPlayer) Loot.Starter(__instance);
        }

        // Dungeon rooms may extend across a ring boundary. Their loot belongs to the exterior.
        [HarmonyPrefix, HarmonyPatch(typeof(ZoneSystem), "SpawnLocation")]
        private static void Enter(Vector3 pos, out Vector3? __state)
        {
            __state = entrance;
            entrance = pos;
        }

        [HarmonyFinalizer, HarmonyPatch(typeof(ZoneSystem), "SpawnLocation")]
        private static void Exit(Vector3? __state) => entrance = __state;

        // The proxy is created once during generation, while the location asset is still loaded.
        [HarmonyPrefix, HarmonyPatch(typeof(ZoneSystem), "CreateLocationProxy")]
        private static void BearHoney(ZoneSystem.ZoneLocation location, Vector3 pos, Quaternion rotation,
            ZoneSystem.SpawnMode mode, List<GameObject> spawnedGhostObjects)
        {
            if (location.m_prefabName != "BearCave" || mode == ZoneSystem.SpawnMode.Client) return;

            var root = location.m_prefab.Asset.transform;
            // The sleeping bear is optional, but its marker still identifies the den.
            var bed = root.Find("Interior/room (1)/Bear/Spawner_Bjorn_sleeping");
            if (!bed) return;

            var honey = Loot.Create("Honey", 15);
            if (honey == null) return;
            var point = pos + rotation * root.InverseTransformPoint(bed.position) + Vector3.up * 0.5f;
            bool ghost = mode == ZoneSystem.SpawnMode.Ghost;
            if (ghost) ZNetView.StartGhostInit();
            try
            {
                var drop = ItemDrop.DropItem(honey, honey.m_stack, point, Quaternion.identity);
                if (ghost) spawnedGhostObjects.Add(drop.gameObject);
            }
            finally
            {
                if (ghost) ZNetView.FinishGhostInit();
            }
        }

        // Both starter cabins normally roll their only chest at 50%. Keep the original
        // random draw so subsequent objects in the building still use the same seed.
        [HarmonyPrefix, HarmonyPatch(typeof(RandomSpawn), nameof(RandomSpawn.Randomize))]
        private static void GuaranteeChest(RandomSpawn __instance, Vector3 pos, out float __state)
        {
            __state = __instance.m_chanceToSpawn;
            if (Utils.LengthXZ(pos) < 400 && __instance.name.StartsWith("TreasureChest_meadows"))
                __instance.m_chanceToSpawn = 100;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(RandomSpawn), nameof(RandomSpawn.Randomize))]
        private static void RestoreChance(RandomSpawn __instance, float __state) =>
            __instance.m_chanceToSpawn = __state;

        [HarmonyPrefix, HarmonyPatch(typeof(Container), "AddDefaultItems")]
        private static bool Fill(Container __instance, ZNetView ___m_nview, Inventory ___m_inventory)
        {
            if (CreatingGift)
            {
                ___m_nview.GetZDO().Set(Gift, true);
                Loot.Fill(___m_inventory, Rules.Zone(Utils.LengthXZ(__instance.transform.position)), true);
                return false;
            }
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Container), "AddDefaultItems")]
        private static void Supplement(Container __instance, Inventory ___m_inventory)
        {
            string name = __instance.name;
            if (CreatingGift || !(name.StartsWith("TreasureChest_") || name.StartsWith("loot_deepNorth_") ||
                name.StartsWith("Morkhalla_Chest") || name.StartsWith("shipwreck_"))) return;
            float radius = Utils.LengthXZ(entrance ?? __instance.transform.position);
            Loot.Fill(___m_inventory, Rules.Zone(radius), false, radius < 400);
        }
    }
}
