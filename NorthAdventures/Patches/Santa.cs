using System;
using HarmonyLib;
using NorthAdventures.Content;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class SantaPatches
    {
        [HarmonyPostfix, HarmonyPatch(typeof(Game), "Start")]
        private static void Start(Game __instance) => __instance.gameObject.AddComponent<SantaVisit>();

        [HarmonyPrefix, HarmonyPatch(typeof(ZoneSystem), "RPC_SetGlobalKey")]
        private static bool ServerOnly(long sender, string name) => sender == ZNet.GetUID() ||
            !name.StartsWith(SantaVisit.Key, StringComparison.OrdinalIgnoreCase);
    }

    [HarmonyPatch(typeof(Container), "Awake")]
    internal static class GiftAppearance
    {
        private static void Postfix(Container __instance, ZNetView ___m_nview)
        {
            if (ZNet.instance && !ZNet.instance.IsDedicated() && ___m_nview && ___m_nview.IsValid() &&
                ___m_nview.GetZDO().GetBool(Containers.Gift)) SantaView.DressGift(__instance);
        }
    }
}
