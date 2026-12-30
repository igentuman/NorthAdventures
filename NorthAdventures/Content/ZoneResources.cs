using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal static class ZoneResources
    {
        private static readonly Type ClearArea = AccessTools.Inner(typeof(ZoneSystem), "ClearArea");

        internal static void PlaceRoot(ZoneSystem zones, Vector2s zone, IList clearAreas,
            ZoneSystem.SpawnMode mode, List<GameObject> spawned)
        {
            if (!zones.m_locationInstances.TryGetValue(zone, out var site) || !site.m_placed ||
                !Rules.HasYggdrasilRoot(Rules.Zone(Utils.LengthXZ(site.m_position)), site.m_location.m_prefabName))
                return;

            // Choose the flattest dry spot on the edge of the clearing. Only this sector's
            // terrain is guaranteed to be loaded during ghost generation.
            float best = -1;
            Vector3 point = default;
            Quaternion rotation = Quaternion.identity;
            for (int i = 0; i < 16; i++)
            {
                var outward = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
                var p = site.m_position + outward * site.m_location.m_exteriorRadius;
                if (ZoneSystem.GetZone(p) != zone || Rules.Zone(Utils.LengthXZ(p)) != 6) continue;
                zones.GetGroundData(ref p, out var normal, out _, out _, out var ground);
                if (!ground || p.y <= zones.m_waterLevel || normal.y <= best || zones.IsBlocked(p)) continue;
                best = normal.y;
                point = p;
                // The long axis of YggdrasilRoot is local X. Run it alongside the building.
                rotation = Quaternion.LookRotation(outward, normal);
            }
            if (best < 0)
            {
                Plugin.Log.LogWarning($"No room for YggdrasilRoot at {site.m_position}");
                return;
            }
            if (!Spawn("YggdrasilRoot", point, rotation, mode, spawned)) return;
            for (int i = -1; i <= 1; i++)
                Clear(clearAreas, point + rotation * Vector3.right * (12 * i), 7);
        }

        internal static void Clear(IList areas, Vector3 point, float radius) =>
            areas.Add(Activator.CreateInstance(ClearArea, point, radius));

        internal static bool Spawn(string name, Vector3 point, Quaternion rotation,
            ZoneSystem.SpawnMode mode, List<GameObject> spawned, float scale = 1)
        {
            var prefab = ZNetScene.instance.GetPrefab(name);
            if (!prefab)
            {
                Plugin.Log.LogError($"Missing prefab {name}");
                return false;
            }
            bool ghost = mode == ZoneSystem.SpawnMode.Ghost;
            if (ghost) ZNetView.StartGhostInit();
            try
            {
                var resource = Object.Instantiate(prefab, point, rotation);
                if (ghost) spawned.Add(resource);
                if (scale != 1) resource.GetComponent<ZNetView>().SetLocalScale(Vector3.one * scale);
                return true;
            }
            finally
            {
                if (ghost) ZNetView.FinishGhostInit();
            }
        }
    }
}
