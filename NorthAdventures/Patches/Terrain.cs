using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(WorldGenerator))]
    internal static class Terrain
    {
        private static readonly ConditionalWeakTable<WorldGenerator, Rivers> Channels =
            new ConditionalWeakTable<WorldGenerator, Rivers>();

        [HarmonyPrefix, HarmonyPatch("Pregenerate")]
        private static bool SkipVanillaRivers(WorldGenerator __instance, ref List<Vector2> ___m_lakes)
        {
            if (__instance.m_world.m_menu) return true;
            Channels.Add(__instance, new Rivers(__instance.GetSeed()));
            ___m_lakes = new List<Vector2>();
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(WorldGenerator.GetBiome), typeof(float), typeof(float), typeof(float), typeof(bool))]
        private static bool Biome(WorldGenerator __instance, ref Heightmap.Biome __result)
        {
            if (__instance.m_world.m_menu) return true;
            __result = Heightmap.Biome.DeepNorth;
            return false;
        }

        // Some callers bypass GetBiome for snow, boiling water, waves and map tint.
        [HarmonyPrefix, HarmonyPatch(nameof(WorldGenerator.IsAshlands))]
        private static bool NoAsh(ref bool __result)
        {
            if (WorldGenerator.instance?.m_world.m_menu != false) return true;
            __result = false;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(WorldGenerator.IsDeepnorth))]
        private static bool Snow(ref bool __result)
        {
            if (WorldGenerator.instance?.m_world.m_menu != false) return true;
            __result = true;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(WorldGenerator.GetAshlandsOceanGradient), typeof(float), typeof(float))]
        private static bool ColdWater(ref float __result)
        {
            if (WorldGenerator.instance?.m_world.m_menu != false) return true;
            __result = -1;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(WorldGenerator.DeepNorthWaveFade))]
        private static bool Rivers(ref double __result)
        {
            if (WorldGenerator.instance?.m_world.m_menu != false) return true;
            __result = 1;
            return false;
        }

        // Both the biome grid and the terrain worker must sample exactly the same surface.
        [HarmonyPrefix, HarmonyPatch(nameof(WorldGenerator.GetBiomeHeight))]
        private static bool Height(WorldGenerator __instance, float wx, float wy, ref Color mask, ref float __result)
        {
            if (__instance.m_world.m_menu) return true;
            int seed = __instance.m_world.m_seed;
            float x = wx + (seed & 65535);
            float z = wy + ((seed >> 16) & 65535);
            float distance = Mathf.Sqrt(wx * wx + wy * wy);
            float hills = Mathf.PerlinNoise(x * .002f, z * .002f);
            float rolls = Mathf.PerlinNoise(x * .0065f, z * .0065f);
            float detail = Mathf.PerlinNoise(x * .016f, z * .016f);
            float drifts = Mathf.PerlinNoise(x * .042f, z * .042f);
            float range = Mathf.PerlinNoise(x * .00094f, z * .00094f);
            float mountain = Mathf.SmoothStep(0, 1, (range - .52f) / .37f) *
                Mathf.SmoothStep(0, 1, (distance - 360) / 520);
            float ridge = 1 - Mathf.Abs(2 * Mathf.PerlinNoise(x * .0033f, z * .0033f) - 1);
            // Squaring the broad layers leaves gentle valley floors between the hills.
            float land = 33 + 30 * hills * hills + 22 * rolls * rolls + 7 * detail + 2 * drifts +
                mountain * (92 + 145 * ridge * ridge + 32 * hills + 18 * detail);
            float height = Channels.TryGetValue(__instance, out var rivers) ? rivers.Carve(wx, wy, land) : land;
            // StartTemple has a 25 m exterior radius. Keep its footprint level plus a small margin.
            __result = Mathf.SmoothStep(42, height, (distance - 30) / 90);
            // Green controls deep snow. Leave buildable ground near spawn and on windswept slopes.
            float snow = Mathf.SmoothStep(0, .55f, (distance - 300) / 950) *
                Mathf.SmoothStep(0, 1, (detail - .25f) * 2);
            // ZoneSystem checks the alpha channel separately for each tree species.
            float forest = .75f * Mathf.PerlinNoise(z * .0028f, x * .0028f) + .25f * detail;
            forest *= 1 - Mathf.SmoothStep(0, 1, (height - 125) / 85);
            mask = new Color(0, snow, 0, forest);
            return false;
        }
    }
}
