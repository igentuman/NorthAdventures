using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class SledCooking
    {
        [HarmonyPostfix, HarmonyPatch(typeof(Player), nameof(Player.GetAvailableRecipes))]
        private static void Recipes(Player __instance, List<Recipe> available)
        {
            var station = __instance.GetCurrentCraftingStation();
            if (station && station.TryGetComponent<SledModules>(out var sled) && station == sled.stoveStation)
                sled.Kitchen.Recipes(available);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
        private static bool Cook(Player player, Recipe ___m_craftRecipe)
        {
            var station = player.GetCurrentCraftingStation();
            return !station || !station.TryGetComponent<SledModules>(out var sled) ||
                station != sled.stoveStation || sled.Kitchen.Craft(player, ___m_craftRecipe);
        }
    }
}
