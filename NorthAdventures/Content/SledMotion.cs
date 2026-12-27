using System;

namespace NorthAdventures.Content
{
    // Metres, seconds and degrees. Valheim's gravity is 20 m/s², so a sled gains speed fast.
    internal static class SledMotion
    {
        internal const float TopSpeed = 20;
        internal const float ImpactSpeed = 4;

        // Only a rider or tow rope can release a parked sled. Dismounting at speed
        // leaves it coasting until it slows on the ground.
        internal static bool Park(bool parked, bool inUse, bool grounded, float speed) =>
            !inUse && (parked || grounded && speed < .4f);

        // A straight hit can meet the curved runner or a round trunk at an angle.
        // Only glancing contacts lose power. A moving target cannot power a parked sled.
        internal static float Impact(float speed, float approach)
        {
            float strike = Math.Min(TopSpeed, Math.Min(speed, 3 * approach));
            return strike < ImpactSpeed ? 0 : strike * strike;
        }

        // The low constant part lets the sled coast far on level snow. Above the top speed
        // the resistance rises sharply, so a mountain side does not outrun zone loading.
        internal static float Slowdown(float speed) =>
            .8f + .008f * speed * speed + 2 * Math.Max(0, speed - TopSpeed);

        // Runners only bite while the sled moves, and a fast sled takes wider turns.
        internal static float TurnRate(float forwardSpeed) =>
            80 * Math.Clamp(forwardSpeed / 4, -1, 1) / (1 + Math.Abs(forwardSpeed) / 25);

        // A quarter of a second to full lean smooths the keys without making the sled feel sluggish.
        internal static float Lean(float lean, float input, float dt)
        {
            float step = 4 * dt;
            return lean + Math.Clamp(Math.Clamp(input, -1, 1) - lean, -step, step);
        }
    }
}
