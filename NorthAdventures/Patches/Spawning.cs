using System;
using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Spawning
    {
        [HarmonyPrefix, HarmonyPatch(typeof(SpawnSystem), "UpdateSpawning")]
        private static bool AllowGroups(SpawnSystem __instance) => !Weather.SevereAt(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
        private static bool AllowResident(CreatureSpawner __instance) => !Weather.SevereAt(__instance);

        [HarmonyPrefix, HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
        private static bool AllowReinforcements(SpawnArea __instance) => !Weather.SevereAt(__instance);

        // UpdateSpawning already verified zone ownership and collected nearby players.
        [HarmonyPrefix, HarmonyPatch(typeof(SpawnSystem), "UpdateSpawnList")]
        private static void ReplaceGroups(SpawnSystem __instance, ref List<SpawnSystem.SpawnData> spawners,
            DateTime currentTime, bool eventSpawners, string groupSalt, ZNetView ___m_nview, List<Player> ___m_tempNearPlayers)
        {
            if (eventSpawners || groupSalt != "b_") return;
            if (spawners == __instance.m_spawnLists[0].m_spawners)
                Encounters.TryGroup(__instance, ___m_tempNearPlayers, ___m_nview.GetZDO(), currentTime);
            spawners = spawners.FindAll(Encounters.Ambient);
            for (int i = 0; i < spawners.Count; i++)
            {
                var rule = spawners[i];
                if (!rule.m_prefab || rule.m_prefab.name != "Spawner_TrollFrost") continue;
                // The world reuses its spawn rules, so halve the chance only on this pass's copy.
                var adjusted = rule.Clone();
                adjusted.m_spawnChance *= 0.5f;
                spawners[i] = adjusted;
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IsEnemy), typeof(Character), typeof(Character))]
        private static void IgnoreFaction(Character a, Character b, ref bool __result)
        {
            if (__result && Wild(a) && Wild(b)) __result = false;
        }

        private static bool Wild(Character mob)
        {
            if (mob.IsPlayer() || !mob.TryGetComponent<ZNetView>(out var view) ||
                view.GetZDO()?.GetBool(Encounters.Mark) != true) return false;
            return !mob.IsTamed() && !mob.InInterior() &&
                !(mob.GetBaseAI() is MonsterAI monster && monster.IsEventCreature());
        }
    }
}
