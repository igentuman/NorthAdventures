using System.Collections;
using System.Collections.Generic;
using Jotunn.Managers;
using NorthAdventures.Patches;
using UnityEngine;
using Random = UnityEngine.Random;

namespace NorthAdventures.Content
{
    // Crowds of slow, armored undead standing in the woods.
    internal static class Hordes
    {
        internal const string Skeleton = "NA_HordeSkeleton", SkeletonArcher = "NA_HordeSkeletonArcher";
        internal const string Draugr = "NA_HordeDraugr", DraugrFem = "NA_HordeDraugrFem";

        private const float Radius = 22;
        private const float WalkSpeed = 1, ChaseSpeed = 1.6f;
        // The densest trees of the mod grow above this value of the forest mask.
        private const float Woods = .5f;

        private static readonly int Week = "na.hordeWeek".GetStableHashCode();
        private static readonly Dictionary<(int x, int z), Vector3?> Places = new Dictionary<(int x, int z), Vector3?>();
        private static WorldGenerator? owner;
        private static int placesWeek;

        internal static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            Add(Skeleton, "Skeleton_NoArcher", "skeleton_sword");
            Add(SkeletonArcher, "Skeleton", "skeleton_bow");
            Add(Draugr, "Draugr", "draugr_axe");
            Add(DraugrFem, Creatures.DraugrFem, "draugr_axe");
        }

        private static void Add(string name, string source, string weapon)
        {
            var arm = PrefabManager.Instance.GetPrefab(weapon);
            var prefab = PrefabManager.Instance.GetPrefab(source)
                ? PrefabManager.Instance.CreateClonedPrefab(name, source) : null;
            if (!arm || !prefab)
            {
                Plugin.Log.LogWarning($"{name} unavailable. {source} or {weapon} is missing.");
                return;
            }
            var mob = prefab!.GetComponent<Humanoid>();
            mob.m_randomWeapon = new[] { arm };
            if (name == SkeletonArcher) mob.m_randomShield = new GameObject[0];
            mob.m_randomSets = UndeadArmor.Sets(name);
            // An alerted monster always asks to run, so its running speed is a brisk walk.
            mob.m_speed = mob.m_walkSpeed = WalkSpeed;
            mob.m_runSpeed = ChaseSpeed;

            var ai = prefab.GetComponent<MonsterAI>();
            ai.m_randomMoveInterval = 5;
            // Dozens of them would groan without a pause.
            ai.m_idleSoundChance = .08f;
            PrefabManager.Instance.AddPrefab(prefab);
        }

        internal static Vector3? Place(int cellX, int cellZ, int week)
        {
            var world = WorldGenerator.instance;
            if (owner != world || placesWeek != week)
            {
                Places.Clear();
                owner = world;
                placesWeek = week;
            }
            if (Places.TryGetValue((cellX, cellZ), out var known)) return known;

            var rng = Rules.HordeRandom(world.GetSeed(), cellX, cellZ, week);
            Vector3? place = null;
            for (int attempt = 0; attempt < 24 && place == null; attempt++)
            {
                var point = new Vector3((cellX + (float)rng.NextDouble()) * Rules.HordeCell, 0,
                    (cellZ + (float)rng.NextDouble()) * Rules.HordeCell);
                float distance = Utils.LengthXZ(point);
                // A new player needs room to find the first tools.
                if (distance > 600 && distance < 9800 && Wooded(world, ref point)) place = point;
            }
            Places[(cellX, cellZ)] = place;
            return place;
        }

        private static bool Wooded(WorldGenerator world, ref Vector3 point)
        {
            float low = float.MaxValue, high = float.MinValue, middle = 0;
            for (int i = 0; i <= 6; i++)
            {
                var side = i == 0 ? Vector3.zero : Quaternion.Euler(0, 60 * i, 0) * Vector3.forward * Radius;
                float height = world.GetBiomeHeight(Heightmap.Biome.DeepNorth, point.x + side.x, point.z + side.z, out var mask);
                if (mask.a < Woods) return false;
                if (i == 0) middle = height;
                low = Mathf.Min(low, height);
                high = Mathf.Max(high, height);
            }
            point.y = middle;
            // The water level is 30.
            return low > 32 && high - low < 18;
        }

        internal static int CurrentWeek() =>
            (int)(ZNet.instance.GetTimeSeconds() / (EnvMan.instance.m_dayLengthSec * (double)Rules.HordeDays));

        // UpdateSpawning starts 10 seconds after the sector loads and only for a player inside it. By then
        // somebody walking towards the horde would already stand too close for it to appear.
        internal static IEnumerator Watch(SpawnSystem system, ZNetView view)
        {
            // Gives the trees and boulders time to load, so that nobody spawns inside them.
            yield return new WaitForSeconds(3);
            var pause = new WaitForSeconds(1);
            while (view && view.IsValid())
            {
                if (view.IsOwner() && Player.m_localPlayer && !SpawnSystem.m_nospawn && !Weather.SevereAt(system))
                    TrySpawn(system, view.GetZDO());
                yield return pause;
            }
        }

        private static void TrySpawn(SpawnSystem system, ZDO sector)
        {
            int week = CurrentWeek();
            // Zero means that the sector never had a horde.
            if (sector.GetInt(Week) == week + 1) return;
            if (!Find(system.transform.position, week, out var place)) return;
            // Come back later instead of dropping the crowd on somebody's head. Every member also keeps
            // the game's own distance of 40 m.
            if (Player.IsPlayerInRange(place, 45) || Crowded(place)) return;
            sector.Set(Week, week + 1);
            if (EffectArea.IsPointInsideArea(place, EffectArea.Type.PlayerBase, 40)) return;
            system.StartCoroutine(Spawn(system, place));
        }

        // A sector on the border of two cells can hold a place from either of them.
        private static bool Find(Vector3 middle, int week, out Vector3 place)
        {
            var sector = ZoneSystem.GetZone(middle);
            const float half = 32;
            int left = Rules.HordeCellOf(middle.x - half), right = Rules.HordeCellOf(middle.x + half);
            int bottom = Rules.HordeCellOf(middle.z - half), top = Rules.HordeCellOf(middle.z + half);
            for (int x = left; x <= right; x++)
            for (int z = bottom; z <= top; z++)
            {
                if (!(Place(x, z, week) is Vector3 found) || !ZoneSystem.GetZone(found).Equals(sector)) continue;
                place = found;
                return true;
            }
            place = default;
            return false;
        }

        // Last week's horde can still be around, and two at once would be too much for the game.
        private static bool Crowded(Vector3 place)
        {
            int near = 0;
            foreach (var ai in BaseAI.BaseAIInstances)
                if (ai && ai.name.StartsWith("NA_Horde") && Utils.DistanceXZ(ai.transform.position, place) < 150) near++;
            return near >= 10;
        }

        private static IEnumerator Spawn(SpawnSystem system, Vector3 place)
        {
            int count = Random.Range(Rules.HordeMin, Rules.HordeMax + 1), spawned = 0;
            int zone = Rules.Zone(Utils.LengthXZ(place));
            var rule = new SpawnSystem.SpawnData { m_biome = Heightmap.Biome.DeepNorth, m_minAltitude = 1, m_maxTilt = 40 };
            for (int attempt = 0; attempt < count * 10 && spawned < count; attempt++)
            {
                // The circle grows if boulders and trees leave too little room.
                var offset = Random.insideUnitCircle * (Radius + attempt * .03f);
                var point = place + new Vector3(offset.x, 0, offset.y);
                if (!Encounters.Valid(system, rule, ref point) || Location.IsInsideLocation(point, 2)) continue;
                var prefab = ZNetScene.instance.GetPrefab(Pick(zone));
                if (!prefab) yield break;
                var mob = Object.Instantiate(prefab, point + Vector3.up * .3f, Quaternion.Euler(0, Random.Range(0f, 360f), 0));
                int level = Rules.Level(zone, Random.Range(0, 100));
                if (level > 1) mob.GetComponent<Character>().SetLevel(level);
                spawned++;
                // Dressing fifty of them in one frame would freeze the picture.
                yield return null;
            }
            Plugin.Log.LogDebug($"Horde zone={zone} spawned={spawned}/{count} at {place.x:0} {place.z:0}");
        }

        private static string Pick(int zone)
        {
            if (Rules.HordeArcher(Random.Range(0, 100))) return SkeletonArcher;
            if (!Rules.HordeDraugr(zone, Random.Range(0, 100))) return Skeleton;
            return Random.Range(0, 3) == 0 ? DraugrFem : Draugr;
        }
    }
}
