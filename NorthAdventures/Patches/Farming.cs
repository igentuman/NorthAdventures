using HarmonyLib;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Farming
    {
        // Placement previews and network instances both run Awake. Keep the normal
        // checks for cultivation, sunlight, support and space on each instance.
        [HarmonyPostfix, HarmonyPatch(typeof(Plant), nameof(Plant.Awake))]
        private static void Acclimate(Plant __instance)
        {
            __instance.m_biome |= Heightmap.Biome.DeepNorth;
            __instance.m_tolerateCold = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Beehive), "Awake")]
        private static void AllowHoney(Beehive __instance) =>
            __instance.m_biome |= Heightmap.Biome.DeepNorth;
    }
}
