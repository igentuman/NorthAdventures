using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    // Vegetation is rolled separately for each sector and cannot give an exact total, so the
    // piles get fixed places derived from the seed.
    internal static class ScrapPiles
    {
        internal const string Prefab = "mudpile2";
        private const float Scale = 1.5f;
        private const float Clearing = 7;

        private static readonly Type ClearArea = AccessTools.Inner(typeof(ZoneSystem), "ClearArea");
        private static readonly List<Vector3> Places = new List<Vector3>();
        private static ZoneSystem? owner;

        // Sectors that are already generated are not skipped. The places would otherwise
        // move every time a partly explored world is loaded.
        internal static List<Vector3> Sites(ZoneSystem zones)
        {
            if (owner == zones) return Places;
            owner = zones;
            Places.Clear();
            var world = WorldGenerator.instance;
            var rng = new System.Random(world.GetSeed() ^ "NA_ScrapPiles".GetStableHashCode());
            float turn = (float)rng.NextDouble();
            for (int i = 0; i < Rules.ScrapPiles; i++)
            {
                var (x, z) = Rules.ScrapPile(i, turn);
                bool found = false;
                for (int attempt = 0; attempt < 512 && !found; attempt++)
                {
                    // Search ever wider, but never far enough to leave the ring.
                    double reach = Math.Min(300, 40 + attempt) * Math.Sqrt(rng.NextDouble());
                    double angle = rng.NextDouble() * 2 * Math.PI;
                    var point = new Vector3(x + (float)(reach * Math.Cos(angle)), 0, z + (float)(reach * Math.Sin(angle)));
                    if (zones.ZoneHasLocation(point) || !Level(world, point)) continue;
                    Places.Add(point);
                    found = true;
                }
                if (!found) Plugin.Log.LogWarning($"Seed {world.GetSeed()} | no room for scrap pile {i}");
            }
            return Places;
        }

        private static bool Level(WorldGenerator world, Vector3 point)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4;
                float height = world.GetHeight(point.x + 5 * Mathf.Cos(a), point.z + 5 * Mathf.Sin(a));
                low = Mathf.Min(low, height);
                high = Mathf.Max(high, height);
            }
            return low > 33 && high - low < 3;
        }

        internal static void Place(ZoneSystem zones, Vector2s zone, IList clearAreas, ZoneSystem.SpawnMode mode,
            List<GameObject> spawned)
        {
            foreach (var site in Sites(zones))
            {
                if (ZoneSystem.GetZone(site) != zone) continue;
                var prefab = ZNetScene.instance.GetPrefab(Prefab);
                if (!prefab)
                {
                    Plugin.Log.LogError($"Missing prefab {Prefab}");
                    return;
                }
                var point = site;
                zones.GetGroundData(ref point, out var normal, out _, out _, out _);
                var rotation = Quaternion.FromToRotation(Vector3.up, normal) *
                    Quaternion.Euler(0, Mathf.Abs(site.x * 7 + site.z * 13) % 360, 0);

                bool ghost = mode == ZoneSystem.SpawnMode.Ghost;
                if (ghost) ZNetView.StartGhostInit();
                var pile = Object.Instantiate(prefab, point, rotation);
                pile.GetComponent<ZNetView>().SetLocalScale(Vector3.one * Scale);
                if (ghost)
                {
                    spawned.Add(pile);
                    ZNetView.FinishGhostInit();
                }
                // Keep trees and boulders from growing through the pile.
                clearAreas.Add(Activator.CreateInstance(ClearArea, point, Clearing));
            }
        }
    }
}
