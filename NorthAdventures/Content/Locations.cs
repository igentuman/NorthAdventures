using System;
using System.Linq;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;
using Site = ZoneSystem.ZoneLocation;
using Biome = Heightmap.Biome;

namespace NorthAdventures.Content
{
    internal static class Locations
    {
        internal static readonly string[] Required = { "StartTemple", "Eikthyrnir", "GDKing", "Bonemass",
            "Dragonqueen", "GoblinKing", "Mistlands_DvergrBossEntrance1", "FaderLocation", "DN_Bossroom" };
        internal static readonly Biome[] Biomes = { Biome.None, Biome.Meadows, Biome.BlackForest, Biome.Swamp,
            Biome.Mountain, Biome.Plains, Biome.Mistlands, Biome.AshLands, Biome.DeepNorth };

        internal static void Configure(ZoneSystem system)
        {
            foreach (var site in system.m_locations.Where(s => s.m_enable))
            {
                int required = Array.IndexOf(Required, site.m_prefabName);
                int zone = required >= 0 ? required : Array.IndexOf(Biomes, site.m_biome);
                if (zone < 0) zone = Array.FindIndex(Biomes, b => (site.m_biome & b) != 0);
                if (zone < 0 || !string.IsNullOrEmpty(site.AltBiomeParent))
                {
                    site.m_quantity = 0;
                    continue;
                }
                site.m_biome = Biome.DeepNorth;
                site.m_biomeArea = Heightmap.BiomeArea.Everything;
                site.m_minDistance = site.m_maxDistance = 0;
                site.m_centerFirst = false;
                site.m_minDistanceFromCenter = zone == 0 ? 0 : (zone - 1) * Rules.Width + 48;
                site.m_maxDistanceFromCenter = zone == 0 ? 40 : zone * Rules.Width - 48;
                site.m_minimumVegetation = 0;
                site.m_maximumVegetation = 1;
                site.m_surroundCheckVegetation = site.m_inForest = false;
                site.m_maxDistanceFromSimilar = 0;
                // Five variants compete for space in the same forest ring.
                float spacing = site.m_prefabName.StartsWith("StoneTowerRuins") && zone == 2 ? 96 : 120;
                site.m_minDistanceFromSimilar = Mathf.Min(site.m_minDistanceFromSimilar, spacing);
                if (site.m_prefabName == "WoodVillage1" || site.m_prefabName == "WoodVillage2")
                    site.m_minDistanceFromCenter = 650;
                if (required >= 0)
                {
                    site.m_quantity = 1;
                    site.m_prioritized = site.m_unique = true;
                    if (required == 0) site.m_iconAlways = true;
                    if (required > 0) site.m_iconAlways = site.m_iconPlaced = false;
                }
                if (site.m_snapToWater || site.m_maxAltitude < 0)
                {
                    // Open sea, shipwrecks and lava islands cannot fit in a river.
                    site.m_quantity = 0;
                    continue;
                }
                if (required < 0)
                    site.m_quantity = Rules.LocationQuantity(zone, site.m_prefabName, site.m_quantity);
                site.m_minAltitude = 2;
                site.m_maxAltitude = 200;
                site.m_minTerrainDelta = 0;
                site.m_maxTerrainDelta = Mathf.Max(3, site.m_maxTerrainDelta);
            }
            // SetupLocations has already indexed the originals by hash for loading and networking.
            var ruins = system.m_locations.Where(s => s.m_enable && s.m_quantity > 0 &&
                Rules.HasAncientPots(s.m_prefabName) && Rules.Zone(s.m_minDistanceFromCenter) == 7).ToArray();
            for (int ring = 3; ring <= 6; ring++)
            {
                // Round the running total so small variants still contribute to the ring's quota.
                int total = 0;
                foreach (var ruin in ruins)
                {
                    int count = Rules.ExtraRuinCount(ring, total + ruin.m_quantity) - Rules.ExtraRuinCount(ring, total);
                    total += ruin.m_quantity;
                    if (count == 0) continue;
                    var copy = ruin.Clone();
                    copy.m_quantity = count;
                    copy.m_minDistanceFromCenter = (ring - 1) * Rules.Width + 48;
                    copy.m_maxDistanceFromCenter = ring * Rules.Width - 48;
                    system.m_locations.Add(copy);
                }
            }

            // Counts are kept low enough to leave room for driving a sled between the obstacles.
            foreach (var plant in system.m_vegetation)
            {
                if (!plant.m_prefab) continue;
                switch (plant.m_prefab.name)
                {
                    case "Pickable_Stone":
                    case "Pickable_Flint":
                    case "Beech1":
                    case "Beech_small1":
                        plant.m_biome = Biome.DeepNorth;
                        plant.m_maxDistanceFromCenter = Rules.Width;
                        plant.m_maxAltitude = 100;
                        plant.m_inForest = false;
                        if (plant.m_prefab.name == "Beech1") Trees(plant, 2, 4, .32f);
                        if (plant.m_prefab.name == "Beech_small1") Trees(plant, 0, 2, .48f);
                        // The game expects flint only on the shore and loose stones mostly on slopes.
                        // Here they cover the whole ring, so the original counts litter the ground.
                        if (plant.m_prefab.name == "Pickable_Flint") Count(plant, 10, 10);
                        if (plant.m_prefab.name == "Pickable_Stone")
                            if (plant.m_minTilt > 0) Count(plant, 5, 5); else Count(plant, 1, 2);
                        break;
                    case "Rock_3_deepnorth":
                        Count(plant, 0, 1);
                        plant.m_scaleMin = 4;
                        break;
                    // Below 1 the maximum is a chance per zone. Flat boulders used to pile up.
                    case "Rock_4_deepnorth":
                        Count(plant, 0, .15f);
                        break;
                    case "Rock_7_deepnorth":
                    case "StumpLog":
                        Count(plant, 0, .25f);
                        break;
                    case "stubbe_deepnorth":
                    case "FirTree_oldLog_deepnorth":
                        Count(plant, 0, 2);
                        break;
                    // Bushes grow in clumps. Thinning the clumps keeps lingonberries as easy to find.
                    case "Bush01_deepnorth":
                        Clump(plant, 2, 5);
                        break;
                    case "LingonberryBush":
                        Clump(plant, 1, 3);
                        break;
                    // The Deep North has no huge boulders on land.
                    case "rock4_forest":
                        Boulders(plant, 0, .08f, 0, 35);
                        // The original offsets sink these two so deep that a metre of snow hides them.
                        plant.m_groundOffset = 2;
                        plant.m_scaleMin = 1;
                        plant.m_scaleMax = 1.4f;
                        break;
                    case "rock2_mountain":
                        Boulders(plant, 0, .125f, 0, 35);
                        plant.m_groundOffset = 0;
                        break;
                    case "rock3_mountain":
                        Boulders(plant, 0, 1, 15, 50);
                        break;
                    case "rock1_mountain":
                        Boulders(plant, 0, 2, 30, 80);
                        break;
                    case "YggaShoot1":
                    case "YggaShoot2":
                    case "YggaShoot3":
                    case "YggaShoot_small1":
                        // The second small-shoot entry uses the same seed and a Mistlands forest check.
                        if (plant.m_inForest || !string.IsNullOrEmpty(plant.AltBiomeParent)) break;
                        plant.m_biome = Biome.DeepNorth;
                        plant.m_minDistanceFromCenter = 5 * Rules.Width;
                        // The vegetation check includes its maximum, but 7,500 m belongs to ring 7.
                        plant.m_maxDistanceFromCenter = 6 * Rules.Width - .001f;
                        // Mistlands shoots normally grow on cliffs. Plant these on the forest floor.
                        plant.m_snapToStaticSolid = false;
                        plant.m_blockCheck = true;
                        plant.m_terrainDeltaRadius = 0;
                        plant.m_maxTilt = 45;
                        plant.m_minAltitude = 4;
                        Trees(plant, 0, plant.m_prefab.name == "YggaShoot_small1" ? 2 : 1, .38f);
                        break;
                    case "SnowFirTree":
                    case "SnowFirTree 2":
                        Trees(plant, 2, 5, .45f);
                        break;
                    case "Pinetree_Snow":
                        Trees(plant, 3, 6, .38f);
                        break;
                    case "Pinetree_Snow_dead":
                        Trees(plant, 0, 2, .34f);
                        break;
                    case "SnowFirTree_small":
                        Trees(plant, 3, 7, .52f);
                        break;
                    case "FrozenGD":
                    case "FrozenSkeleton_Pose1":
                    case "FrozenSkeleton_Pose2":
                    case "StumpHut":
                    case "StumpHole":
                        plant.m_minDistanceFromCenter = 7 * Rules.Width;
                        break;
                }
            }
            // Added last, so that no crystal takes the place of a tree or a boulder.
            foreach (string name in IceCrystals.Names)
            {
                var prefab = PrefabManager.Instance.GetPrefab(name);
                if (!prefab) continue;
                var crystal = new ZoneSystem.ZoneVegetation
                {
                    m_name = name, m_prefab = prefab, m_scaleMin = .8f, m_scaleMax = 1.4f,
                    m_terrainDeltaRadius = 4, m_maxTerrainDelta = 4
                };
                Boulders(crystal, 0, .15f, 0, 30);
                system.m_vegetation.Add(crystal);
            }
        }

        // The rock spire is about 62 m tall. Its lowest statues stand 33.5 m up and stay above ground.
        internal static float Sink(Site site) => site.m_prefabName == "Mistlands_RockSpire1" ? 31 : 0;

        private static void Count(ZoneSystem.ZoneVegetation plant, float min, float max)
        {
            plant.m_min = min;
            plant.m_max = max;
        }

        private static void Clump(ZoneSystem.ZoneVegetation plant, int min, int max)
        {
            plant.m_groupSizeMin = min;
            plant.m_groupSizeMax = max;
        }

        private static void Boulders(ZoneSystem.ZoneVegetation plant, float min, float max, float minTilt, float maxTilt)
        {
            if (!string.IsNullOrEmpty(plant.AltBiomeParent)) return;
            Count(plant, min, max);
            plant.m_biome = Biome.DeepNorth;
            plant.m_minTilt = minTilt;
            plant.m_maxTilt = maxTilt;
            // Keep the river channels and the starting stones open.
            plant.m_minAltitude = 4;
            plant.m_minDistanceFromCenter = 100;
        }

        private static void Trees(ZoneSystem.ZoneVegetation plant, int min, int max, float cover)
        {
            Count(plant, min, max);
            plant.m_minVegetation = cover;
            plant.m_maxVegetation = 1;
        }

        private static readonly Func<ZoneSystem, Vector2s, bool> Generated = AccessTools.MethodDelegate<Func<ZoneSystem, Vector2s, bool>>(
            AccessTools.Method(typeof(ZoneSystem), "IsZoneGenerated"));
        private delegate void Register(ZoneSystem zones, Site site, Vector3 position, bool generated);
        private static readonly Register Add = AccessTools.MethodDelegate<Register>(
            AccessTools.Method(typeof(ZoneSystem), "RegisterLocation"));

        // Reserve whole sectors before ordinary sites compete for them. RegisterLocation also
        // updates the game's proximity caches and the list serialized with the world.
        internal static void Reserve(ZoneSystem zones)
        {
            for (int i = 0; i < Required.Length; i++)
                Reserve(zones, Required[i], i);
            Reserve(zones, "WoodHouse1", 1, 175);
            Reserve(zones, "WoodHouse2", 1, 240);
        }

        internal static void Reserve(ZoneSystem zones, string name, int zone, int near = 0, bool retry = false)
        {
            var site = zones.m_locations.Find(s => s.m_enable && s.m_prefabName == name);
            if (site == null)
            {
                Plugin.Log.LogError($"Missing location {name}");
                return;
            }
            if (zones.FindClosestLocation(name, Vector3.zero, out _)) return;
            var world = WorldGenerator.instance;
            var rng = new System.Random(world.GetSeed() ^ name.GetStableHashCode() ^ (retry ? 1 : 0));
            int occupied = 0, wet = 0, steep = 0;
            for (int i = 0; i < 2048; i++)
            {
                double angle = rng.NextDouble() * 2 * Math.PI;
                double r = zone == 0 ? 0 : near > 0 ? near + rng.NextDouble() * 45 :
                    (zone - 1) * Rules.Width + 320 + rng.NextDouble() * 720;
                Vector3 p = new Vector3((float)(r * Math.Cos(angle)), 0, (float)(r * Math.Sin(angle)));
                p = ZoneSystem.GetZonePos(ZoneSystem.GetZone(p));
                if (zones.ZoneHasLocation(p) || Generated(zones, ZoneSystem.GetZone(p)))
                {
                    occupied++;
                    continue;
                }
                p.y = world.GetHeight(p);
                float low = p.y, high = p.y;
                for (int k = 0; k < 16; k++)
                {
                    float a = k * Mathf.PI / 8;
                    float h = world.GetHeight(p.x + site.m_exteriorRadius * Mathf.Cos(a),
                        p.z + site.m_exteriorRadius * Mathf.Sin(a));
                    low = Mathf.Min(h, low);
                    high = Mathf.Max(h, high);
                }
                if (low < 33) { wet++; continue; }
                if (high - low > (!retry && i < 512 ? 3 : 6)) { steep++; continue; }
                Add(zones, site, p, false);
                Plugin.Log.LogInfo($"Seed {world.GetSeed()} | {name} {p} | {Utils.LengthXZ(p):F0} m");
                return;
            }
            Plugin.Log.LogError($"Seed {world.GetSeed()} | {name} missing. Occupied {occupied}, wet {wet}, steep {steep}");
        }
    }
}
