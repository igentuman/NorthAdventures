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
            !attacker || !WildPair(___m_character, attacker) || CanTarget(___m_character, attacker);

        private static bool WildPair(Character a, Character b) => Wild(a) && Wild(b);

        internal static bool Wild(Character mob) =>
            !mob.IsPlayer() && mob.GetFaction() != Character.Faction.Players &&
            mob.GetFaction() != Character.Faction.PlayerSpawned && mob.GetBaseAI() && !mob.IsTamed();

        private static bool CanTarget(Character me, Character other) =>
            BaseAI.IsEnemy(me, other) && (me.GetFaction() == Character.Faction.Dverger || !WildPair(me, other));

        // Weapon hits also check the static overload, which normally excludes bosses from Dvergr enemies.
        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IsEnemy), typeof(Character), typeof(Character))]
        private static class DvergrEnemies
        {
            [HarmonyPostfix]
            private static void IncludeHostiles(Character a, Character b, ref bool __result)
            {
                if (!a || !b || a.GetFaction() != Character.Faction.Dverger || !WildPair(a, b) ||
                    b.GetFaction() == Character.Faction.Dverger) return;

                var group = a.GetGroup();
                var name = Utils.GetPrefabName(b.gameObject);
                __result = (group.Length == 0 || group != b.GetGroup()) && b.GetBaseAI() is MonsterAI &&
                    name != "Deer" && name != "Deer_White" && name != "Seal" && name != "Hare";
            }
        }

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

            // Keep the truce between other wild mobs limited to AI targeting.
            [HarmonyTranspiler]
            private static IEnumerable<CodeInstruction> FilterTargets(IEnumerable<CodeInstruction> instructions) =>
                instructions.MethodReplacer(
                    AccessTools.Method(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) }),
                    AccessTools.Method(typeof(Targeting), nameof(CanTarget)));
        }
    }
}
