using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Progression
    {
        private static int requested;
        private static float nextCheck;

        [HarmonyPrefix, HarmonyPatch(typeof(Minimap), "GetCompleteTexturePath")]
        private static void SeparateCache(ref string maskTextureName) => maskTextureName += "_north";

        [HarmonyPostfix, HarmonyPatch(typeof(Minimap), "Awake")]
        private static void Reset()
        {
            requested = 0;
            nextCheck = 0;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Minimap), "Update")]
        private static void Discover(bool ___m_hasGenerated)
        {
            if (!___m_hasGenerated || !Player.m_localPlayer || !ZoneSystem.instance || Time.time < nextCheck) return;
            nextCheck = Time.time + 2;
            for (int i = 0; i < Bosses.Stages.Length; i++)
            {
                if ((requested & (1 << i)) != 0 || !ZoneSystem.instance.GetGlobalKey(Bosses.Stages[i].Key)) continue;
                // The server resolves the saved location. Minimap.DiscoverLocation deduplicates pins.
                Game.instance.DiscoverClosestLocation(Locations.Required[i + 2], Vector3.zero, Bosses.Stages[i].Next,
                    (int)Minimap.PinType.Boss, false);
                requested |= 1 << i;
            }
        }

        // The owner invokes this once even when the ragdoll handles the regular drops.
        [HarmonyPostfix, HarmonyPatch(typeof(CharacterDrop), "OnDeath")]
        private static void Reward(CharacterDrop __instance, Character ___m_character)
        {
            if (!___m_character || !___m_character.IsBoss() || !___m_character.IsOwner()) return;
            var pool = Bosses.RewardPool(___m_character.m_defeatSetGlobalKey, Random.Range(0, 100));
            if (pool.Length == 0) return;

            var item = Loot.Create(pool[Random.Range(0, pool.Length)], 1);
            if (item == null) return;
            item.m_cheated = __instance.m_cheated;
            var center = ___m_character.GetCenterPoint() + __instance.transform.TransformVector(__instance.m_spawnOffset);
            ItemDrop.DropItem(item, 1, center + Random.insideUnitSphere * 0.5f, Quaternion.identity);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "SpawnLocation")]
        private static void LocationStones(GameObject __result)
        {
            if (__result) Filter(__result);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(DungeonGenerator), "PlaceRoom", typeof(DungeonDB.RoomData),
            typeof(Vector3), typeof(Quaternion), typeof(RoomConnection), typeof(ZoneSystem.SpawnMode))]
        private static void RoomStones(Room __result)
        {
            if (__result) Filter(__result.gameObject);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetView), "Awake")]
        private static void NetworkStone(ZNetView __instance)
        {
            if (__instance.TryGetComponent<Vegvisir>(out var stone) && !Keep(stone))
                stone.gameObject.SetActive(false);
        }

        private static void Filter(GameObject root)
        {
            foreach (var stone in root.GetComponentsInChildren<Vegvisir>(true))
                if (!Keep(stone)) stone.gameObject.SetActive(false);
        }

        private static bool Keep(Vegvisir stone) => !stone.name.StartsWith("Vegvisir", System.StringComparison.OrdinalIgnoreCase)
            || (stone.name.StartsWith("Vegvisir_Eikthyr") && stone.transform.position.sqrMagnitude < 60 * 60);

        [HarmonyPrefix, HarmonyPatch(typeof(Vegvisir), nameof(Vegvisir.Interact))]
        private static bool Read(Vegvisir __instance, bool hold, ref bool __result)
        {
            if (!Keep(__instance)) return false;
            if (!__instance.name.StartsWith("Vegvisir_Eikthyr")) return true;
            if (!hold)
                Game.instance.DiscoverClosestLocation(Locations.Required[1], Vector3.zero, "$enemy_eikthyr",
                    (int)Minimap.PinType.Boss);
            __result = !hold;
            return false;
        }
    }
}
