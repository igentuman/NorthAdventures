using System;

namespace NorthAdventures.Content
{
    internal static class SledFire
    {
        internal const int Capacity = 20;
        internal static int Wood(long now, long end, long interval) =>
            end <= now ? 0 : (int)Math.Ceiling((double)(end - now) / interval);

        // A clock that only runs while lit, including time spent outside loaded zones.
        internal static long Burned(long now, long end, long supplied) =>
            Math.Max(0, supplied - Math.Max(0, end - now));

        internal static int Roast(long elapsed, long duration) =>
            elapsed >= duration * 2 ? 2 : elapsed >= duration ? 1 : 0;
    }
}
