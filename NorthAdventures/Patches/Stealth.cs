using HarmonyLib;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Stealth
    {
        // Hearing stays unchanged. Sneaking is silent, so poor sight helps it more than walking or running.
        // Turrets share this check but have no BaseAI. Alerted mobs keep full sight for combat.
        [HarmonyPrefix, HarmonyPatch(typeof(BaseAI), nameof(BaseAI.CanSeeTarget),
             typeof(Transform), typeof(Vector3), typeof(float), typeof(float), typeof(bool), typeof(bool), typeof(Character))]
        private static void SnowBlind(Transform me, ref float viewRange, ref float viewAngle, bool alerted, Character target)
        {
            if (alerted || !me || !target || !target.IsPlayer() ||
                !me.TryGetComponent<Character>(out var mob) || !mob.GetBaseAI() || mob.IsBoss()) return;
            var (range, angle) = Sight(Weather.At(me));
            viewRange *= range;
            viewAngle *= angle;
        }

        // The angle is measured to each side of the mob's gaze.
        private static (float range, float angle) Sight(string? weather) => weather switch
        {
            null => (1f, 1f),
            Weather.Severe => (.3f, .5f),
            Weather.Storm => (.45f, .6f),
            "Twilight_Clear" => (.8f, .85f),
            _ => (.65f, .7f)
        };
    }
}
