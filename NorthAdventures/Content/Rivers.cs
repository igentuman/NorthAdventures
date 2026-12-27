using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace NorthAdventures.Content
{
    // Build once per world. Heightmap workers only read the completed segment lists.
    internal sealed class Rivers
    {
        private const int CellSize = 192;
        private const float Valley = 165;
        private readonly Vector2 noiseOffset;
        private readonly Dictionary<(int, int), List<Segment>> cells = new Dictionary<(int, int), List<Segment>>();

        private readonly struct Segment
        {
            private readonly Vector2 start, delta;
            private readonly float inverseLengthSquared, width, change;

            internal Segment(Vector2 a, Vector2 b, float from, float to)
            {
                start = a;
                delta = b - a;
                inverseLengthSquared = 1 / Mathf.Max(.001f, delta.sqrMagnitude);
                width = from;
                change = to - from;
            }

            internal float BankDistance(Vector2 point)
            {
                Vector2 v = point - start;
                float t = Mathf.Clamp01(Vector2.Dot(v, delta) * inverseLengthSquared);
                return (v - t * delta).magnitude - (width + t * change);
            }
        }

        private static int Cell(float x) => Mathf.FloorToInt(x / CellSize);

        private void Add(Vector2 a, Vector2 b, float from, float to)
        {
            var segment = new Segment(a, b, from, to);
            float margin = Valley + Mathf.Max(from, to);
            for (int i = Cell(Mathf.Min(a.x, b.x) - margin); i <= Cell(Mathf.Max(a.x, b.x) + margin); i++)
            for (int j = Cell(Mathf.Min(a.y, b.y) - margin); j <= Cell(Mathf.Max(a.y, b.y) + margin); j++)
            {
                if (!cells.TryGetValue((i, j), out var list))
                    cells[(i, j)] = list = new List<Segment>();
                list.Add(segment);
            }
        }

        internal Rivers(int seed)
        {
            var rng = new Random(seed ^ 0x45d9f3b);
            float Range(float low, float high) => Mathf.Lerp(low, high, (float)rng.NextDouble());
            for (int i = 0; i < 9; i++)
            {
                float angle = Range(0, Mathf.PI);
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float offset = (i - 4) * 1950 + Range(-800, 800);
                Vector2 start = Vector2.Perpendicular(axis) * offset - axis * 11500;
                Trace(start, axis, 23000, Range(16, 23), true);
            }
            noiseOffset = new Vector2(Range(12000, 64000), Range(12000, 64000));

            void Trace(Vector2 start, Vector2 axis, float length, float width, bool main)
            {
                Vector2 side = Vector2.Perpendicular(axis);
                float phase = Range(0, 1000);
                Vector2 previous = start;
                float lastWidth = width;
                float bend = Range(650, 1250);
                float drift = main ? Range(1800, 3200) : 0;
                float nextFork = Range(1800, 4200);
                float nextPool = Range(350, 1100);
                for (float d = 32; d <= length; d += 32)
                {
                    float wave = drift * (Mathf.PerlinNoise(d / 2450, phase + 12) - .5f) +
                        bend * (Mathf.PerlinNoise(phase, d / 1250) - .5f) +
                        340 * (Mathf.PerlinNoise(d / 360, phase) - .5f) +
                        65 * (Mathf.PerlinNoise(phase + 7, d / 117) - .5f);
                    Vector2 p = start + d * axis + side * (wave * Mathf.Clamp01(d / 600));
                    // Vary the half-width without drawing from the stream that lays out forks and bends.
                    float flow = Mathf.PerlinNoise(phase + 23, d / 175);
                    float w = width * Mathf.SmoothStep(main ? .6f : .75f, main ? 2.25f : 1.85f, (flow - .17f) / .66f);
                    Add(previous, p, lastWidth, w);
                    if (d >= nextPool || (!main && d + 32 > length))
                    {
                        // Offset the pool so it forms a sheltered inlet along one bank.
                        Vector2 normal = Vector2.Perpendicular(p - previous).normalized;
                        float sign = rng.Next(2) == 0 ? -1 : 1;
                        Add(p, p + normal * (sign * (w + Range(5, 28))), w, Range(19, 39));
                        nextPool += Range(700, 2100);
                    }
                    if (main && d >= nextFork)
                    {
                        Vector2 branch = (side * (rng.Next(2) == 0 ? -1 : 1) + axis * Range(-1, 1)).normalized;
                        Trace(p, branch, Range(1400, 3800), Range(8, 12), false);
                        nextFork += Range(2600, 5100);
                    }
                    previous = p;
                    lastWidth = w;
                }
            }
        }

        internal float Carve(float x, float z, float land, float detail, float drifts)
        {
            if (!cells.TryGetValue((Cell(x), Cell(z)), out var segments)) return land;
            var point = new Vector2(x, z);
            float bank = Valley;
            foreach (var segment in segments)
                bank = Mathf.Min(bank, segment.BankDistance(point));
            if (bank >= Valley) return land;

            // Sample the same relief as the surrounding land on each bank. Even the
            // narrowest tributary has a 6 m radius, so a spur cannot cut it in two.
            Vector2 sample = point + noiseOffset;
            if (bank < 50)
            {
                float ripple = Mathf.PerlinNoise(sample.x / 11, sample.y / 11);
                float spur = 18 * (detail - .5f) + 10 * (drifts - .5f) + 4 * (ripple - .5f);
                bank += Mathf.Clamp(spur, -9, 5) * Mathf.SmoothStep(1, 0, (bank - 10) / 40);
            }

            float steep = Mathf.SmoothStep(0, 1, (Mathf.PerlinNoise(sample.x / 73, sample.y / 73) - .25f) * 2);
            float grade = Mathf.Lerp(.12f, .95f, steep * steep);
            float rise = bank < 0 ? 5 : Mathf.Lerp(1.6f, 6, steep);
            // SmoothStep has a derivative of 1.5 at its midpoint. Match the slope
            // across the waterline even when the bank is lower than the bed is deep.
            float profile = Mathf.SmoothStep(30 - rise, 30 + rise, .5f + bank * grade / (3 * rise));
            return Mathf.SmoothStep(profile, land, bank / Valley);
        }
    }
}
