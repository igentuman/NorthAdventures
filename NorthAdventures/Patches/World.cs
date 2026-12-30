using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(ZoneSystem))]
    internal static class WorldPatches
    {
        [HarmonyPostfix, HarmonyPatch("SetupLocations")]
        private static void Configure(ZoneSystem __instance) => Locations.Configure(__instance);

        // Vanilla counts every instance of the prefab, including those saved in other rings.
        [HarmonyPrefix, HarmonyPatch("CountNrOfLocation")]
        private static bool CountRuins(ZoneSystem __instance, ZoneSystem.ZoneLocation location, ref int __result)
        {
            if (!Rules.HasAncientPots(location.m_prefabName)) return true;
            int ring = Rules.Zone(location.m_minDistanceFromCenter);
            __result = __instance.GetLocationList().Count(site => site.m_location.m_prefabName == location.m_prefabName &&
                Rules.Zone(Utils.LengthXZ(site.m_position)) == ring);
            return false;
        }

        [HarmonyPostfix, HarmonyPatch("ClearNonPlacedLocations")]
        private static void Reserve(ZoneSystem __instance) => Locations.Reserve(__instance);

        // Clients rebuild a site from its saved position, which is already lowered.
        [HarmonyPrefix, HarmonyPatch("SpawnLocation")]
        private static void Sink(ZoneSystem.ZoneLocation location, ref Vector3 pos, ZoneSystem.SpawnMode mode)
        {
            if (mode != ZoneSystem.SpawnMode.Client) pos.y -= Locations.Sink(location);
        }

        // Locations are already in place, but trees and boulders still respect new clearings.
        [HarmonyPrefix, HarmonyPatch("PlaceVegetation")]
        private static void Resources(ZoneSystem __instance, Vector2s zoneID, IList clearAreas,
            ZoneSystem.SpawnMode mode, List<GameObject> spawnedObjects)
        {
            ScrapPiles.Place(__instance, zoneID, clearAreas, mode, spawnedObjects);
            ZoneResources.PlaceRoot(__instance, zoneID, clearAreas, mode, spawnedObjects);
        }

        [HarmonyPostfix, HarmonyPatch("GenerateLocationsIfNeeded")]
        private static void Validate(ZoneSystem __instance)
        {
            if (!ZNet.instance.IsServer()) return;
            __instance.GenerateLocationsCompleted += () =>
            {
                for (int i = 0; i < Locations.Required.Length; i++)
                {
                    var name = Locations.Required[i];
                    var sites = __instance.GetLocationList().Where(l => l.m_location.m_prefabName == name);
                    if (!sites.Any()) Locations.Reserve(__instance, name, i, retry: true);
                    if (sites.Count() != 1 || Rules.Zone(Utils.LengthXZ(sites.First().m_position)) != Mathf.Max(i, 1))
                        Plugin.Log.LogError($"Invalid placement of {name} in seed {WorldGenerator.instance.GetSeed()}");
                }
            };
        }
    }
}
