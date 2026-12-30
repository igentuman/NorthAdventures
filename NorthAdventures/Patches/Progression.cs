using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Progression
    {
        private const string MapAllowed = "na_allowmap";

        [HarmonyPostfix, HarmonyPatch(typeof(CharacterDrop), nameof(CharacterDrop.GenerateDropList))]
        private static void WitheredBone(CharacterDrop __instance, List<KeyValuePair<GameObject, int>> __result)
        {
            if (Rules.Zone(Utils.LengthXZ(__instance.transform.position)) != 3) return;

            switch (Utils.GetPrefabName(__instance.gameObject))
            {
                case "Draugr": case "Draugr_Ranged": case "Draugr_Elite": case Creatures.DraugrFem:
                case "Skeleton": case "Skeleton_NoArcher": case "Skeleton_Poison":
                case Hordes.Draugr: case Hordes.DraugrFem: case Hordes.Skeleton: case Hordes.SkeletonArcher:
                    if (Random.Range(0, 100) >= 5) return;
                    var bone = ObjectDB.instance.GetItemPrefab("WitheredBone");
                    if (bone) __result.Add(new KeyValuePair<GameObject, int>(bone, 1));
                    break;
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Minimap), "GetCompleteTexturePath")]
        private static void SeparateCache(ref string maskTextureName) => maskTextureName += "_north";

        internal static void AllowMap(Terminal.ConsoleEventArgs args)
        {
            var zones = ZoneSystem.instance;
            zones.SetGlobalKey(MapAllowed);
            zones.RemoveGlobalKey(GlobalKeys.NoMap);
            args.Context.AddString("Map and minimap enabled for this world.");
        }

        // Remember the opt-in across world loads while respecting later changes to the world settings.
        [HarmonyPrefix, HarmonyPatch(typeof(ZoneSystem), nameof(ZoneSystem.SetStartingGlobalKeys))]
        private static void HideMap(ZoneSystem __instance)
        {
            if (__instance.GetGlobalKey(MapAllowed)) return;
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
