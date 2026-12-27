using System.Collections.Generic;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    internal static class AshlandsGlow
    {
        private static readonly Dictionary<Texture, RenderTexture> Maps = new Dictionary<Texture, RenderTexture>();
        private static Material? filter;

        internal static void Clear()
        {
            foreach (var map in Maps.Values) Object.Destroy(map);
            Maps.Clear();
            if (filter) Object.Destroy(filter);
            filter = null;
        }

        internal static void Apply(GameObject mob, string name)
        {
            // The summoned and Dyrnwyn variants already have their own distinct glow.
            switch (name)
            {
                case "Charred_Archer": case "Charred_Melee": case "Charred_Mage":
                case "Charred_Twitcher": case "FallenValkyrie": case "BlobLava": break;
                default: return;
            }

            foreach (var light in mob.GetComponentsInChildren<Light>(true))
                if (Warm(light.color)) light.color = Ice(light.color);

            // LevelEffects activates the star particles later, including on remote clients.
            foreach (var particles in mob.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = particles.main;
                var start = main.startColor;
                if (start.mode == ParticleSystemGradientMode.Color && Warm(start.color))
                    main.startColor = Ice(start.color);

                var data = particles.customData;
                if (!data.enabled) continue;
                CoolGradient(data, ParticleSystemCustomData.Custom1);
                CoolGradient(data, ParticleSystemCustomData.Custom2);
            }

            // Override individual slots so shared materials and star upgrades stay intact.
            var block = new MaterialPropertyBlock();
            foreach (var renderer in mob.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    var mat = materials[i];
                    if (!mat) continue;
                    renderer.GetPropertyBlock(block, i);
                    if (mat.HasProperty("_EmissionMap") && mat.GetTexture("_EmissionMap") is Texture map &&
                        (map.name == "Charred_e" || name == "BlobLava"))
                        block.SetTexture("_EmissionMap", CoolMap(map));
                    if (mat.HasProperty("_EmissionColor") && Warm(mat.GetColor("_EmissionColor")))
                        block.SetColor("_EmissionColor", Ice(mat.GetColor("_EmissionColor")));
                    if (mat.shader.name == "Custom/FlowOpaque")
                    {
                        block.SetColor("_Color", Ice(mat.GetColor("_Color")));
                        block.SetColor("_FoamColor", Ice(mat.GetColor("_FoamColor")));
                    }
                    if (!block.isEmpty) renderer.SetPropertyBlock(block, i);
                }
            }
        }

        // The lava blob's flame shader reads two HDR gradients instead of the particle tint.
        private static void CoolGradient(ParticleSystem.CustomDataModule data, ParticleSystemCustomData channel)
        {
            if (data.GetMode(channel) != ParticleSystemCustomDataMode.Color) return;
            var colors = data.GetColor(channel);
            if (colors.mode != ParticleSystemGradientMode.Gradient) return;
            var gradient = colors.gradient;
            var keys = gradient.colorKeys;
            bool changed = false;
            for (int i = 0; i < keys.Length; i++)
            {
                if (!Warm(keys[i].color)) continue;
                keys[i].color = Ice(keys[i].color);
                changed = true;
            }
            if (!changed) return;
            gradient.colorKeys = keys;
            data.SetColor(channel, gradient);
        }

        private static bool Warm(Color c) => c.r > c.g && c.r > c.b;

        private static Color Ice(Color c) => new Color(.14f * c.r, .58f * c.r + .4f * c.g, c.r, c.a);

        // Charred_e contains red pixels even with white emission. Tinting alone cannot add blue.
        private static Texture CoolMap(Texture source)
        {
            if (Maps.TryGetValue(source, out var result)) return result;
            if (!filter)
            {
                var shader = WinterAssets.Load<Shader>("NorthGlow");
                if (!shader || !shader!.isSupported) return source;
                filter = new Material(shader);
            }
            result = new RenderTexture(source.width, source.height, 0)
            {
                useMipMap = true, filterMode = source.filterMode, wrapMode = source.wrapMode
            };
            var previous = RenderTexture.active;
            try { Graphics.Blit(source, result, filter); }
            finally { RenderTexture.active = previous; }
            Maps.Add(source, result);
            return result;
        }
    }
}
