using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    // Runs before CreatureWinter copies the mesh and the bones for its layer of frost.
    [HarmonyPatch, HarmonyPriority(Priority.First)]
    internal static class DraugrArmor
    {
        [HarmonyPostfix, HarmonyPatch(typeof(VisEquipment), "AttachArmor")]
        private static void Armor(VisEquipment __instance, List<GameObject>? __result)
        {
            if (__result == null) return;
            foreach (var part in __result) UndeadArmor.Refit(__instance, part);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(VisEquipment), "AttachItem")]
        private static void Helmet(VisEquipment __instance, GameObject? __result)
        {
            if (__result) UndeadArmor.Refit(__instance, __result!);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "OnDestroy")]
        private static void Clear() => UndeadArmor.Clear();
    }
}
