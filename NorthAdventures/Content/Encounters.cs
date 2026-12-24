using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;
using Spawn = SpawnSystem.SpawnData;

namespace NorthAdventures.Content
{
    internal static class Encounters
    {
        internal static readonly int Mark = "na.encounter".GetStableHashCode();
        private static readonly int Last = "na.lastEncounter".GetStableHashCode();
        private delegate bool Check(SpawnSystem system, Spawn rule, ref Vector3 point);
        private static readonly Check Valid = AccessTools.MethodDelegate<Check>(
            AccessTools.Method(typeof(SpawnSystem), "IsSpawnPointGood"));
        private static readonly Func<GameObject, Vector3, float, bool> Nearby =
            AccessTools.MethodDelegate<Func<GameObject, Vector3, float, bool>>(
                AccessTools.Method(typeof(SpawnSystem), "HaveInstanceInRange"));
        private static readonly List<ZDO> Population = new List<ZDO>();

        private static int Weight(string name)
        {
            switch (name)
            {
                case "Bjorn": case "Troll": case "Abomination": case "Writhan":
                case "StoneGolem": case "Lox": case "GoblinBrute": case "Unbjorn":
                case "Gjall": case "SeekerBrute": case "Morgen_NonSleeping": case "FallenValkyrie":
                case "JotunWarrior": case "JotunWitch": case "Barka": return 1;
                case "Greydwarf_Elite": case "Greydwarf_Shaman": case "Draugr_Elite": case "Wraith":
                case "BlobElite": case "Fenring": case "Hatchling": case "Deathsquito": case "Seeker":
                case "Asksvin": case "Charred_Melee": case "ElakingLantern": case "Moose":
                case "Greydwarf_Shaman_Frozen": return 3;
                default: return 6;
            }
        }

        internal static bool Ambient(Spawn rule) => !rule.m_prefab || !rule.m_prefab.GetComponent<Character>()
            || !string.IsNullOrEmpty(rule.m_requiredPersistentEvent);

        internal static void TryGroup(SpawnSystem system, List<Player> players, ZDO owner, DateTime now)
        {
            long last = owner.GetLong(Last);
            if (now.Ticks - last < 20 * TimeSpan.TicksPerSecond || SpawnSystem.m_nospawn) return;
            owner.Set(Last, now.Ticks);
            Population.Clear();
            ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(system.transform.position),
                SimulationDistance.OriginalDistance, Population);
            for (int attempt = 0; attempt < (last == 0 ? 3 : 1); attempt++)
            {
                var player = players[Random.Range(0, players.Count)];
                if (player.InInterior()) continue;
                float distance = Random.Range(40f, 80f);
                var center = player.transform.position + Quaternion.Euler(0, Random.Range(0f, 360f), 0)
                    * Vector3.forward * distance;
                int zone = Rules.Zone(Utils.LengthXZ(center));
                int origin = Rules.Origin(zone, Random.Range(0, 100));
                var selected = Choose(system, center, origin, distance);
                if (selected == null)
                {
                    Plugin.Log.LogDebug($"Encounter zone={zone} origin={origin} spawned=0");
                    continue;
                }
                int weight = Weight(selected.m_prefab.name);
                int count = Random.Range(1, weight == 6 ? 4 : weight == 3 ? 3 : 2);
                if (selected.m_maxSpawned > 0)
                    count = Mathf.Min(count, selected.m_maxSpawned - SpawnSystem.GetNrOfZDOInstances(selected.m_prefab, Population));
                int spawned = 0;
                for (int i = 0; i < count; i++)
                {
                    Vector2 offset = i == 0 ? Vector2.zero : Random.insideUnitCircle * selected.m_groupRadius;
                    var point = center + new Vector3(offset.x, 0, offset.y);
                    if (!Valid(system, selected, ref point)) continue;
                    point.y += selected.m_groundOffset + Random.Range(0, selected.m_groundOffsetRandom);
                    var mob = UnityEngine.Object.Instantiate(selected.m_prefab, point, Quaternion.identity);
                    var zdo = mob.GetComponent<ZNetView>().GetZDO();
                    zdo.Set(Mark, true);
                    Population.Add(zdo);
                    spawned++;
                    if (selected.m_maxLevel > 1)
                    {
                        int level = Rules.Level(Rules.Zone(Utils.LengthXZ(point)), Random.Range(0, 100));
                        mob.GetComponent<Character>().SetLevel(Mathf.Min(level, selected.m_maxLevel));
                    }
                    if (mob.TryGetComponent<BaseAI>(out var ai))
                    {
                        if (selected.m_huntPlayer && !ZoneSystem.instance.GetGlobalKey(GlobalKeys.PassiveMobs))
                            ai.SetHuntPlayer(true);
                        if (!selected.m_spawnAtDay && ai is MonsterAI monster) monster.SetDespawnInDay(true);
                    }
                }
                Plugin.Log.LogDebug($"Encounter zone={zone} origin={origin} spawned={spawned} species={selected.m_prefab.name}");
            }
            Population.Clear();
        }

        private static Spawn? Choose(SpawnSystem system, Vector3 center, int origin, float distance)
        {
            int sum = 0;
            Spawn? selected = null;
            var seen = new HashSet<GameObject>();
            foreach (var list in system.m_spawnLists)
            foreach (var rule in list.m_spawners)
            {
                if (!rule.m_enabled || !rule.m_prefab) continue;
                // Later global keys also unlock night raids by foreign species in the
                // meadows. Those rules must not make greydwarfs local to the start.
                if (rule.m_prefab.name.StartsWith("Greydwarf") && rule.m_biome == Heightmap.Biome.Meadows) continue;
                if (rule.m_biome != Locations.Biomes[origin] &&
                    !(origin == 1 && rule.m_prefab.name == "Deer")) continue;
                if (Ambient(rule) || rule.m_prefab.GetComponent<Character>().m_boss || seen.Contains(rule.m_prefab)) continue;
                if (!rule.m_spawnAtNight && EnvMan.IsNight() || !rule.m_spawnAtDay && EnvMan.IsDay() ||
                    !string.IsNullOrEmpty(rule.m_requiredGlobalKey) && !ZoneSystem.instance.GetGlobalKey(rule.m_requiredGlobalKey) ||
                    rule.m_requiredEnvironments.Count > 0 && !EnvMan.instance.IsEnvironment(rule.m_requiredEnvironments) ||
                    rule.m_spawnRadiusMax > 0 && distance > rule.m_spawnRadiusMax ||
                    rule.m_maxSpawned > 0 && SpawnSystem.GetNrOfZDOInstances(rule.m_prefab, Population) >= rule.m_maxSpawned ||
                    rule.m_spawnDistance > 0 && Nearby(rule.m_prefab, center, rule.m_spawnDistance)) continue;

                var candidate = rule.Clone();
                candidate.m_biome = Heightmap.Biome.DeepNorth;
                candidate.m_biomeArea = Heightmap.BiomeArea.Everything;
                candidate.m_minDistanceFromCenter = candidate.m_maxDistanceFromCenter = 0;
                if (candidate.m_minAltitude >= 100) candidate.m_minAltitude = 10;
                var point = center;
                if (!Valid(system, candidate, ref point)) continue;
                // Weighted reservoir over eligible species, independent of duplicate spawn rules.
                seen.Add(rule.m_prefab);
                int weight = Weight(rule.m_prefab.name);
                sum += weight;
                if (Random.Range(0, sum) < weight) selected = candidate;
            }
            return selected;
        }
    }
}
