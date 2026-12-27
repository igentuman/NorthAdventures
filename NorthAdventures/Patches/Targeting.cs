using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(MonsterAI), "SetTarget")]
    internal static class Targeting
    {
        // Damage and nearby projectile hits can assign an attacker without an enemy search.
        [HarmonyPrefix]
        private static bool AllowRetaliation(Character ___m_character, Character attacker) =>
            !attacker || !WildPair(___m_character, attacker);

        private static bool WildPair(Character a, Character b) => Wild(a) && Wild(b);

        private static bool Wild(Character mob) =>
            !mob.IsPlayer() && mob.GetFaction() != Character.Faction.Players &&
            mob.GetFaction() != Character.Faction.PlayerSpawned && mob.GetBaseAI() && !mob.IsTamed();

        private static bool CanTarget(Character me, Character other) =>
            BaseAI.IsEnemy(me, other) && !WildPair(me, other);

        [HarmonyPatch]
        private static class EnemySearch
        {
            [HarmonyTargetMethods]
            private static IEnumerable<MethodBase> Searches()
            {
                yield return AccessTools.Method(typeof(BaseAI), "FindEnemy");
                yield return AccessTools.Method(typeof(BaseAI), nameof(BaseAI.FindClosestEnemy));
                yield return AccessTools.Method(typeof(BaseAI), nameof(BaseAI.FindRandomEnemy));
                // MonsterAI also rechecks its current target through the instance overload.
                yield return AccessTools.Method(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character) });
            }

            // Attacks, projectiles and area effects still use the original faction check for damage.
            [HarmonyTranspiler]
            private static IEnumerable<CodeInstruction> FilterTargets(IEnumerable<CodeInstruction> instructions) =>
                instructions.MethodReplacer(
                    AccessTools.Method(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) }),
                    AccessTools.Method(typeof(Targeting), nameof(CanTarget)));
        }
    }
}
