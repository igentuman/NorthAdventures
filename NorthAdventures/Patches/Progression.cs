using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Progression
    {
        [HarmonyPrefix, HarmonyPatch(typeof(Minimap), "GetCompleteTexturePath")]
        private static void SeparateCache(ref string maskTextureName) => maskTextureName += "_north";

        // The game's own "no map" world option hides the map and the minimap for every player.
        [HarmonyPrefix, HarmonyPatch(typeof(ZoneSystem), nameof(ZoneSystem.SetStartingGlobalKeys))]
        private static void HideMap()
        {
            string key = GlobalKeys.NoMap.ToString().ToLower();
            if (!ZNet.World.m_startingGlobalKeys.Contains(key)) ZNet.World.m_startingGlobalKeys.Add(key);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Game), "Start")]
        private static void Reset() => BossLantern.Reset();

        [HarmonyPrefix, HarmonyPatch(typeof(Game), "RPC_DiscoverLocationResponse")]
        private static bool AimLantern(string pinName, int pinType, Vector3 pos)
        {
            if (pinName != BossLantern.Name) return true;
            BossLantern.Found(pinType, pos);
            return false;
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
