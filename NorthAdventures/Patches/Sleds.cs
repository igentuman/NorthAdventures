using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(Player), "UpdateBaseValue")]
    internal static class SledRaids
    {
        private static void Postfix(Player __instance, float ___m_baseValueUpdateTimer, int ___m_baseValue)
        {
            // Vanilla resets the timer on each two-second sample. Only change the raid
            // report, leaving the player's actual base value intact for home safety.
            const int raidThreshold = 3;
            if (___m_baseValueUpdateTimer != 0f || ___m_baseValue >= raidThreshold) return;

            var data = ZNet.instance.m_serverSyncedPlayerData;
            string value = SledModules.IsNearSled(__instance.transform.position, 20f)
                ? raidThreshold.ToString() : ___m_baseValue.ToString();
            if (data.TryGetValue(Player.BaseValueKey, out var previous) && previous == value) return;
            data[Player.BaseValueKey] = value;
            RandEventSystem.SetRandomEventsNeedsRefresh();
        }
    }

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
