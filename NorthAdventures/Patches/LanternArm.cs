using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    // The game raises a torch only while the player stands still with nothing in the other hand.
    [HarmonyPatch(typeof(CharacterAnimEvent), "OnAnimatorIK")]
    internal static class LanternArm
    {
        [HarmonyPostfix]
        private static void Raise(Character ___m_character, Animator ___m_animator, VisEquipment ___m_visEquipment)
        {
            if (!(___m_character is Player player)) return;
            Raise(player, ___m_animator, ___m_visEquipment.m_rightHand, AvatarIKGoal.RightHand, HumanBodyBones.RightUpperArm);
            Raise(player, ___m_animator, ___m_visEquipment.m_leftHand, AvatarIKGoal.LeftHand, HumanBodyBones.LeftUpperArm);
        }

        private static void Raise(Player player, Animator animator, Transform hand, AvatarIKGoal goal, HumanBodyBones shoulder)
        {
            var lantern = hand.GetComponentInChildren<BossBeam>();
            if (lantern)
            {
                lantern.Raised = Mathf.MoveTowards(lantern.Raised, Busy(player) ? 0 : 1, Time.deltaTime * 4);
                bool right = goal == AvatarIKGoal.RightHand;
                Vector3 pace = player.GetVelocity();
                pace.y = 0;
                lantern.Reach = Mathf.MoveTowards(lantern.Reach, Mathf.InverseLerp(1.5f, 5, pace.magnitude), Time.deltaTime * 4);
                // A runner leans forward and swings the shoulders, so a bent arm would push the lantern into them.
                var reach = Vector3.Lerp(new Vector3(0, .12f, .4f), new Vector3(right ? .12f : -.12f, .12f, .6f), lantern.Reach);
                // Measured from the shoulder, so the hand follows the body when it leans or crouches.
                animator.SetIKPosition(goal, animator.GetBoneTransform(shoulder).position +
                    player.transform.rotation * reach);
                // The wrist of the standing torch pose. The lantern can hang only 45 degrees away from the hand's
                // own axis, so the turned wrist of a runner would hold it sideways.
                animator.SetIKRotation(goal, player.transform.rotation * Quaternion.Euler(347, right ? 336 : 24, right ? 266 : 94));
            }
            // The animator keeps the last weight, so an empty hand has to be released.
            float weight = lantern ? Mathf.SmoothStep(0, 1, lantern.Raised) : 0;
            animator.SetIKPositionWeight(goal, weight);
            animator.SetIKRotationWeight(goal, weight);
        }

        // These animations move the whole body or need the hand.
        private static bool Busy(Player player) => player.IsDead() || player.IsAttached() || player.IsSwimming() ||
            player.IsStaggering() || player.InDodge() || player.InEmote() || player.InMinorAction();
    }
}
