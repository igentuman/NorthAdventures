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

        // Lanterns also use the torch equipment slot.
        private static bool IsTorch(ItemDrop.ItemData? item) =>
            item?.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Torch &&
            item.m_durability > 0 && ObjectDB.instance && ObjectDB.instance.TryGetItemPrefab("Torch", out var torch) &&
            item.m_dropPrefab == torch;

        private static bool HoldingTorch(Player player) => IsTorch(player.RightItem) || IsTorch(player.LeftItem);

        [HarmonyPrefix, HarmonyPatch(typeof(Humanoid), "DrainEquipedItemDurability")]
        private static void BurnFaster(ItemDrop.ItemData item, ref float dt)
        {
            if (IsTorch(item) && Weather.IsStorm(Weather.OutdoorName)) dt *= 2f;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        private static void ReduceFreezing(Character __instance, HitData hit)
        {
            if (hit.m_hitType == HitData.HitType.Freezing && __instance == Player.m_localPlayer &&
                Weather.IsStorm(Weather.OutdoorName) && HoldingTorch(Player.m_localPlayer))
                hit.m_damage.m_damage *= .5f;
        }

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
            var weather = Weather.OutdoorName;
            if (weather != Weather.Severe)
            {
                if ((weather == "Twilight_Clear" || weather == "Twilight_Snow") && HoldingTorch(player))
                    return new Modifiers { m_frost = Modifier.Resistant };
                return player.GetDamageModifiers(spot);
            }

            var armor = default(Modifiers);
            Armor(player, ref armor);
            bool warm = armor.m_frost == Modifier.Resistant || armor.m_frost == Modifier.VeryResistant ||
                        armor.m_frost == Modifier.SlightlyResistant || armor.m_frost == Modifier.Immune;
            return warm && (HoldingTorch(player) || HasFrostMead(player))
                ? new Modifiers { m_frost = Modifier.Resistant } : default;
        }

        private static bool HasFrostMead(Player player)
        {
            if (!ObjectDB.instance || !ObjectDB.instance.TryGetItemPrefab(Loot.Frost, out var mead) ||
                !mead.TryGetComponent<ItemDrop>(out var item)) return false;
            var effect = item.m_itemData.m_shared.m_consumeStatusEffect;
            return effect && player.GetSEMan().HaveStatusEffect(effect.NameHash());
        }
    }
}
