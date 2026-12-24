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

        [HarmonyPostfix, HarmonyPatch("ClearNonPlacedLocations")]
        private static void Reserve(ZoneSystem __instance) => Locations.Reserve(__instance);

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
