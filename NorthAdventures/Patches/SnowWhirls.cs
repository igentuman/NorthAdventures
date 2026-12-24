using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(EnvMan))]
    internal static class SnowWhirls
    {
        private struct Gust
        {
            public Vector3 origin, direction;
            public float age, duration, curl;
        }

        private const int Steps = 16;
        private static readonly Gust[] Gusts = new Gust[10];
        private static readonly ParticleSystem.Particle[] Powder = new ParticleSystem.Particle[Gusts.Length * Steps];
        private static readonly ParticleSystem.Particle[] Snow = new ParticleSystem.Particle[Gusts.Length * Steps];
        private static ParticleSystem? dust, flakes;
        private static bool initialized;

        [HarmonyPostfix, HarmonyPatch("Update")]
        private static void Drift(EnvMan __instance)
        {
            var player = Player.m_localPlayer;
            if (!player || !Weather.SevereOutside || player.InShelter() || player.InIntro() ||
                player.IsTeleporting() || !ZoneSystem.instance)
            {
                if (initialized) Clear();
                return;
            }

            var position = player.transform.position;
            var wind = __instance.GetWindDir();
            if (!initialized)
            {
                initialized = true;
                var storm = __instance.m_environments.Find(e => e.m_name == Weather.Severe);
                if (storm == null) return;
                foreach (var root in storm.m_psystems)
                foreach (var source in root.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (!dust && source.name == "mist") dust = Create(__instance.transform, source);
                    if (!flakes && source.name == "Snow") flakes = Create(__instance.transform, source);
                }
                for (int i = 0; i < Gusts.Length; i++)
                    Gusts[i] = Start(position, wind, i, Mathf.Repeat(i * .618f, 1));
            }

            if (!dust && !flakes) return;
            int count = 0;
            for (int i = 0; i < Gusts.Length; i++)
            {
                ref var gust = ref Gusts[i];
                gust.age += Time.deltaTime / gust.duration;
                if (gust.age >= 1) gust = Start(position, wind, i, 0);
                var side = Vector3.Cross(Vector3.up, gust.direction);
                float life = Mathf.Sin(gust.age * Mathf.PI);
                var center = gust.origin + gust.direction * (gust.age * 38 - 19);
                var terrain = Heightmap.FindHeightmap(center);
                // The leading edge rolls back across the wind while its tail stays low.
                for (int j = 0; j < Steps; j++)
                {
                    float t = j / (Steps - 1f);
                    float angle = t * 5 + gust.age * 4 + i;
                    float lift = (.5f + .5f * Mathf.Sin(angle)) * t * life;
                    var point = center + gust.direction * (9 * t - 5 + 2 * t * Mathf.Cos(angle))
                        + side * (gust.curl * Mathf.Sin(angle) * (1 + t));
                    if (!terrain || !terrain.IsPointInside(point)) terrain = Heightmap.FindHeightmap(point);
                    if (!terrain || !terrain.GetWorldHeight(point, out float ground)) continue;
                    point.y = ground + .18f + lift * 2.6f;
                    float alpha = life * Mathf.Sin(Mathf.PI * t);
                    Powder[count] = Particle(point, 4.8f + lift * 2, angle * 20,
                        new Color(.92f, .96f, 1, alpha * .84f));
                    Snow[count] = Particle(point + Vector3.up * .32f, 4.4f + lift, angle * 65,
                        new Color(1, 1, 1, alpha));
                    count++;
                }
            }
            if (dust) dust!.SetParticles(Powder, count);
            if (flakes) flakes!.SetParticles(Snow, count);
        }

        private static Gust Start(Vector3 position, Vector3 wind, int lane, float age)
        {
            // Anchor each pass in the world so walking and turning never drag it along.
            float variation = Mathf.Sin(Time.time + lane * 17);
            return new Gust {
                direction = wind, age = age, duration = 4.6f + variation,
                origin = position + Vector3.Cross(Vector3.up, wind) * ((lane - (Gusts.Length - 1) * .5f) * 3.2f + variation * 2),
                curl = (lane % 2 == 0 ? 1 : -1) * (1.3f + .5f * variation)
            };
        }

        private static ParticleSystem.Particle Particle(Vector3 point, float size, float rotation, Color color) =>
            new ParticleSystem.Particle { position = point, rotation = rotation, startSize = size,
                startColor = color, startLifetime = 5,
                remainingLifetime = 5 - Mathf.Repeat(Time.time + rotation * .01f, 4.9f) };

        private static ParticleSystem Create(Transform parent, ParticleSystem source)
        {
            var root = new GameObject("NA_SnowWhirl");
            root.transform.SetParent(parent, false);
            var ps = root.AddComponent<ParticleSystem>();
            ps.Stop();
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Powder.Length;
            var emission = ps.emission;
            emission.enabled = false;
            var original = source.GetComponent<ParticleSystemRenderer>();
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = original.sharedMaterial;
            // Snow uses a single cluster texture. Mist blends adjacent frames of an atlas.
            var sheet = ps.textureSheetAnimation;
            if (source.textureSheetAnimation.enabled)
            {
                sheet.enabled = true;
                sheet.numTilesX = source.textureSheetAnimation.numTilesX;
                sheet.numTilesY = source.textureSheetAnimation.numTilesY;
            }
            var streams = new List<ParticleSystemVertexStream>();
            original.GetActiveVertexStreams(streams);
            renderer.SetActiveVertexStreams(streams);
            ps.Play();
            return ps;
        }

        [HarmonyPostfix, HarmonyPatch("OnDestroy")]
        internal static void Clear()
        {
            if (dust) Object.Destroy(dust!.gameObject);
            if (flakes) Object.Destroy(flakes!.gameObject);
            dust = flakes = null;
            initialized = false;
        }
    }
}
