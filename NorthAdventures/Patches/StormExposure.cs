using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;
using Modifier = HitData.DamageModifier;
using Modifiers = HitData.DamageModifiers;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(Player))]
    internal static class StormExposure
    {
        private delegate void ApplyArmor(Player player, ref Modifiers modifiers);
        private static readonly ApplyArmor Armor = AccessTools.MethodDelegate<ApplyArmor>(
            AccessTools.Method(typeof(Player), "ApplyArmorDamageMods"));

        [HarmonyPrefix, HarmonyPatch("CheckRun")]
        private static bool AllowRun() => !Weather.SevereOutside;

        // Only change the resistance read by the weather check. Combat, shelter, fire
        // and the game's own transitions between cold and freezing keep their logic.
        [HarmonyTranspiler, HarmonyPatch("UpdateEnvStatusEffects")]
        private static IEnumerable<CodeInstruction> WeatherResistance(IEnumerable<CodeInstruction> instructions)
        {
            return instructions.MethodReplacer(
                AccessTools.Method(typeof(Character), nameof(Character.GetDamageModifiers)),
                AccessTools.Method(typeof(StormExposure), nameof(Protection)));
        }

        private static Modifiers Protection(Player player, WeakSpot spot)
        {
            if (!Weather.SevereOutside) return player.GetDamageModifiers(spot);
            var armor = default(Modifiers);
            Armor(player, ref armor);
            bool warm = armor.m_frost == Modifier.Resistant || armor.m_frost == Modifier.VeryResistant ||
                        armor.m_frost == Modifier.SlightlyResistant || armor.m_frost == Modifier.Immune;
            if (warm && ObjectDB.instance && ObjectDB.instance.TryGetItemPrefab(Loot.Frost, out var mead) &&
                mead.TryGetComponent<ItemDrop>(out var item))
            {
                var effect = item.m_itemData.m_shared.m_consumeStatusEffect;
                if (effect && player.GetSEMan().HaveStatusEffect(effect.NameHash()))
                    return new Modifiers { m_frost = Modifier.Resistant };
            }
            return default;
        }
    }
}
