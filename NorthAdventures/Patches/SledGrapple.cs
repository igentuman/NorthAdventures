using System;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    // A sled rider can shoot the grappling hook. The rope then pulls the sled along the ground
    // instead of lifting the player.
    [HarmonyPatch]
    internal static class SledGrapple
    {
        private static readonly Action<GrapplingPoint> DrawRope =
            AccessTools.MethodDelegate<Action<GrapplingPoint>>(AccessTools.Method(typeof(GrapplingPoint), "UpdateLinePosition"));

        internal static bool IsHook(ItemDrop.ItemData? weapon)
        {
            var shot = weapon?.m_shared.m_attack.m_attackProjectile;
            return shot && shot!.TryGetComponent<Projectile>(out var projectile) &&
                projectile.m_spawnOnHit && projectile.m_spawnOnHit.GetComponent<GrapplingPoint>();
        }

        // Vanilla treats an attack as a wish to leave the seat. Reloading already works while seated.
        [HarmonyPrefix, HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static void Shoot(Player __instance, ref bool attack, ref bool attackHold,
            ref bool secondaryAttack, ref bool secondaryAttackHold)
        {
            if (!attack && !attackHold && !secondaryAttack && !secondaryAttackHold) return;
            if (!(__instance.GetDoodadController() is SledBody)) return;
            var weapon = __instance.GetCurrentWeapon();
            if (!IsHook(weapon)) return;
            if (attack || attackHold) Fire(__instance, weapon);
            attack = attackHold = secondaryAttack = secondaryAttackHold = false;
        }

        // The game's firing animation is a full-body one that competes with the sitting pose, so the
        // shot can't wait for its animation event. This covers what Attack does around that event.
        private static void Fire(Player player, ItemDrop.ItemData weapon)
        {
            if (!player.IsWeaponLoaded() || player.IsStaggering()) return;
            var attack = weapon.m_shared.m_attack.Clone();
            float stamina = attack.m_attackStamina * (1 + player.GetEquipmentAttackStaminaModifier());
            player.GetSEMan().ModifyAttackStaminaUsage(stamina, ref stamina);
            if (!player.HaveStamina(stamina + .1f))
            {
                Hud.instance.StaminaBarEmptyFlash();
                return;
            }
            var body = player.transform;
            weapon.m_shared.m_startEffect.Create(body.position, body.rotation, body, 1, -1, player.GetZDOID());
            attack.StartWithoutAnimation(player, player.GetComponent<Rigidbody>(), player.GetVisEquipment(), weapon);
            player.UseStamina(stamina);
        }

        // Aiming down or backwards sends the hook through the rider's own sled.
        [HarmonyPrefix, HarmonyPatch(typeof(Projectile), nameof(Projectile.OnHit))]
        private static bool PassOwnSled(Collider collider, Character ___m_owner) =>
            !collider || !(___m_owner is Player player) || !(player.GetDoodadController() is SledBody sled) ||
            collider.GetComponentInParent<SledBody>() != sled;

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingPoint), nameof(GrapplingPoint.Activate))]
        private static void Attach(GrapplingPoint __instance, Character character, ZSyncAnimation ___m_anim)
        {
            if (character != Player.m_localPlayer ||
                !(Player.m_localPlayer.GetDoodadController() is SledBody sled)) return;
            // Both belong to a player who hangs on the rope, one as a pose and one as a stamina drain.
            ___m_anim.SetBool("grappling", false);
            Player.m_localPlayer.m_grappling = 0;
            sled.Hook(__instance);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GrapplingPoint), "Update")]
        private static bool Hold(GrapplingPoint __instance)
        {
            var player = Player.m_localPlayer;
            if (!player || !(player.GetDoodadController() is SledBody sled) || !sled.IsHooked(__instance)) return true;
            DrawRope(__instance);
            // The hook can't be loaded again before it comes back.
            player.m_blockReload = Mathf.Max(player.m_blockReload, .2f);
            return false;
        }
    }
}
