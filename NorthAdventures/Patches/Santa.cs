using System;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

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
            if (!ZNet.instance || ZNet.instance.IsDedicated() || !___m_nview || !___m_nview.IsValid() ||
                !___m_nview.GetZDO().GetBool(Containers.Gift)) return;
            SantaView.DressGift(__instance);
            __instance.gameObject.AddComponent<GiftClearing>();
        }
    }

    // A dedicated server drops gifts without the terrain loaded, so the client that owns
    // the gift digs it out. Repeating the check also covers snow that settles back.
    internal sealed class GiftClearing : MonoBehaviour
    {
        private void Start() => InvokeRepeating(nameof(Dig), .5f, 1);

        private void Dig()
        {
            var view = GetComponent<ZNetView>();
            var player = Player.m_localPlayer;
            if (!player || !view.IsValid() || !view.IsOwner()) return;
            var land = Heightmap.FindHeightmap(transform.position);
            if (land && land.GetCultivationMask(transform.position) > player.m_deepSnowBuildHeight)
                Instantiate(player.m_snowShovelDefault, transform.position + Vector3.up * .5f, Quaternion.identity);
        }
    }
}
