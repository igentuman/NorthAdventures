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
        private static bool AllowGroups(SpawnSystem __instance, ZNetView ___m_nview)
        {
            if (Weather.SevereAt(__instance)) return false;
            if (___m_nview.IsValid() && Player.m_localPlayer && !SpawnSystem.m_nospawn && EnvMan.IsNight())
                Encounters.TryNight(__instance, Player.m_localPlayer);
            return true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SpawnSystem), "Awake")]
        private static void WatchForHorde(SpawnSystem __instance, ZNetView ___m_nview) =>
            __instance.StartCoroutine(Hordes.Watch(__instance, ___m_nview));

        [HarmonyPrefix, HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
        private static bool AllowResident(CreatureSpawner __instance) => !Weather.SevereAt(__instance);

        // A weighted group can pick a different spawner from the one running UpdateSpawner.
        [HarmonyPrefix, HarmonyPatch(typeof(CreatureSpawner), "Spawn")]
        private static bool AllowSpecies(CreatureSpawner __instance) => !Encounters.Excluded(__instance.m_creaturePrefab, __instance.transform.position);

        [HarmonyPostfix, HarmonyPatch(typeof(SpawnArea), "Awake")]
        private static void FilterArea(SpawnArea __instance) =>
            __instance.m_prefabs.RemoveAll(entry => Encounters.Excluded(entry.m_prefab, __instance.transform.position));

        [HarmonyPrefix, HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
        private static bool AllowReinforcements(SpawnArea __instance) => !Weather.SevereAt(__instance);

        // UpdateSpawning already verified zone ownership and collected nearby players.
        [HarmonyPrefix, HarmonyPatch(typeof(SpawnSystem), "UpdateSpawnList")]
        private static void ReplaceGroups(SpawnSystem __instance, ref List<SpawnSystem.SpawnData> spawners,
            DateTime currentTime, bool eventSpawners, string groupSalt, ZNetView ___m_nview, List<Player> ___m_tempNearPlayers)
        {
            var position = __instance.transform.position;
            if (eventSpawners || groupSalt != "b_")
            {
                spawners = spawners.FindAll(rule => !Encounters.Excluded(rule.m_prefab, position));
                return;
            }
            if (spawners == __instance.m_spawnLists[0].m_spawners)
                Encounters.TryGroup(__instance, ___m_tempNearPlayers, ___m_nview.GetZDO(), currentTime);
            spawners = spawners.FindAll(rule => !Encounters.Excluded(rule.m_prefab, position) && Encounters.Ambient(rule));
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
    }
}
