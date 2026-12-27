using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(Player))]
    internal static class SledBuilding
    {
        // PieceRayTest rejects every rigidbody. These four previews only snap to a sled.
        private static SledModules? Target(Player player, int mask)
        {
            var camera = GameCamera.instance.transform;
            if (!Physics.Raycast(camera.position, camera.forward, out var hit, 50, mask) ||
                Vector3.Distance(hit.point, player.GetEyePoint()) >= player.m_maxPlaceDistance) return null;
            return hit.collider.GetComponentInParent<SledModules>();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Piece), nameof(Piece.CanBeRemoved))]
        private static void ProtectSleeper(Piece __instance, ref bool __result)
        {
            if (__result && __instance.TryGetComponent<SledModules>(out var sled) && sled.Occupied) __result = false;
        }

        [HarmonyPrefix, HarmonyPatch("UpdatePlacementGhost")]
        private static bool Preview(Player __instance, GameObject ___m_placementGhost, int ___m_placeRayMask,
            ref Player.PlacementStatus ___m_placementStatus, bool flashGuardStone)
        {
            var ghost = ___m_placementGhost;
            if (!ghost || !SledModules.IsModule(ghost.name)) return true;
            var target = Target(__instance, ___m_placeRayMask);
            bool valid = target && target!.CanInstall(ghost.name, flashGuardStone);
            ___m_placementStatus = valid ? Player.PlacementStatus.Valid : Player.PlacementStatus.Invalid;
            ghost.SetActive(valid);
            if (valid) ghost.transform.SetPositionAndRotation(target!.transform.position, target.transform.rotation);
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(Player.TryPlacePiece))]
        private static bool Install(Player __instance, Piece piece, int ___m_placeRayMask, ref bool __result)
        {
            if (!SledModules.IsModule(piece.name)) return true;
            var target = Target(__instance, ___m_placeRayMask);
            if (!target || !target!.CanInstall(piece.name, true))
            {
                __instance.Message(MessageHud.MessageType.Center, "$msg_invalidplacement");
                return false;
            }
            target.Install(piece);
            __instance.FaceLookDirection();
            var hammer = __instance.GetInventory().GetEquippedItems().Find(i => i.m_shared.m_buildPieces);
            if (hammer != null) __instance.GetComponent<ZSyncAnimation>().SetTrigger(hammer.m_shared.m_attack.m_attackAnimation);
            // UpdatePlacement handles material cost, stamina and tool wear on success.
            __result = true;
            return false;
        }
    }
}
