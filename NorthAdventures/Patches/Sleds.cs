using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(Vagon))]
    internal static class Sleds
    {
        [HarmonyPostfix, HarmonyPatch("AttachTo")]
        private static void Tow(Vagon __instance, ConfigurableJoint ___m_attachJoin)
        {
            if (__instance.TryGetComponent<SledBody>(out var sled)) sled.StartTowing(___m_attachJoin);
        }

        [HarmonyPostfix, HarmonyPatch(nameof(Vagon.GetHoverText))]
        private static void Actions(Vagon __instance, ref string __result)
        {
            if (!__instance.TryGetComponent<SledBody>(out _)) return;
            string alt = ZInput.IsNonClassicFunctionality() && ZInput.IsGamepadActive() ? "$KEY_AltKeys" : "$KEY_AltPlace";
            string pull = Player.m_localPlayer && __instance.IsAttached(Player.m_localPlayer) ? "$na_release" : "$na_pull";
            __result = Localization.instance.Localize(__instance.m_name +
                $"\n[<color=yellow><b>$KEY_Use</b></color>] {pull}" +
                $"\n[<color=yellow><b>{alt} + $KEY_Use</b></color>] $na_dismantle");
        }

        [HarmonyPrefix, HarmonyPatch(nameof(Vagon.Interact))]
        private static bool Dismantle(Vagon __instance, Humanoid character, bool hold, bool alt)
        {
            if (hold || !alt || !(character is Player player) ||
                !__instance.TryGetComponent<SledBody>(out var sled)) return true;
            sled.Dismantle(player);
            return false;
        }

        // Keeps the storage and the tow rope from taking the sled away under its rider.
        [HarmonyPostfix, HarmonyPatch(nameof(Vagon.InUse))]
        private static void Occupied(Vagon __instance, ref bool __result) =>
            __result |= __instance.TryGetComponent<SledBody>(out var sled) && (sled.Ridden || sled.GetComponent<SledModules>().Occupied);
    }
}
