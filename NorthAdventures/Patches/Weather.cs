using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace NorthAdventures.Patches
{
    [HarmonyPatch(typeof(EnvMan))]
    internal static class Weather
    {
        internal const string Storm = "Twilight_SnowStorm";
        internal const string Severe = "NA_SevereSnowStorm";

        private static bool Outdoors => WorldGenerator.instance?.m_world.m_menu == false &&
            (!Player.m_localPlayer || !Player.m_localPlayer.InInterior());

        private static bool Allowed(string name) =>
            name == "Twilight_Clear" || name == "Twilight_Snow" || name == Storm || name == Severe;

        internal static string? OutdoorName => Outdoors && EnvMan.instance
            ? EnvMan.instance.GetCurrentEnvironment()?.m_name : null;

        internal static bool SevereOutside => OutdoorName == Severe;
        internal static bool IsStorm(string? name) => name == Storm || name == Severe;

        // ParticleMist uses the registered volumes for both rendering and visibility checks.
        [HarmonyPrefix, HarmonyPatch(typeof(Mister), "OnEnable")]
        private static bool AllowMist(Mister __instance) =>
            WorldGenerator.instance?.m_world.m_menu != false || Character.InInterior(__instance.transform);

        [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "SetupLocations")]
        private static void Register()
        {
            // Deep North weather arrives with the location lists, after EnvMan.Awake.
            lastPeriod = -1;
            var presets = EnvMan.instance.m_environments;
            var storm = presets.Find(e => e.m_name == Storm);
            if (storm == null)
            {
                Plugin.Log.LogWarning("Cannot register severe storm without " + Storm);
                return;
            }
            presets.RemoveAll(e => e.m_name == Severe);
            // The clone shares the already initialized snow, wind audio and aurora texture.
            var severe = storm.Clone();
            severe.m_name = Severe;
            severe.m_default = false;
            severe.m_isFreezing = true;
            severe.m_isCold = severe.m_isColdAtNight = false;
            severe.m_windMin = severe.m_windMax = 1f;
            presets.Insert(presets.IndexOf(storm) + 1, severe);
        }

        // Forced weather looks up the preset every frame. Share the same copy with normal transitions.
        private static readonly ConditionalWeakTable<EnvSetup, EnvSetup> OutdoorPresets =
            new ConditionalWeakTable<EnvSetup, EnvSetup>();

        private static EnvSetup WinterLight(EnvSetup source)
        {
            var env = source.Clone();
            bool clear = env.m_name == "Twilight_Clear";
            bool storm = IsStorm(env.m_name);
            env.m_ambColorDay = storm ? new Color(.33f, .35f, .35f) : new Color(.54f, .54f, .55f);
            env.m_sunColorDay = new Color(1f, .93f, .81f);
            env.m_lightIntensityDay = clear ? 0.85f : storm ? .45f : .75f;
            env.m_fogColorDay = storm ? new Color(.42f, .43f, .45f) : new Color(.64f, .65f, .66f);
            env.m_fogColorSunDay = new Color(.69f, .63f, .53f);
            env.m_ambientOcclusionColor = new Color(.05f, .045f, .04f);
            env.m_ambColorNight = Neutralize(env.m_ambColorNight);
            env.m_sunColorNight = Neutralize(env.m_sunColorNight);
            env.m_fogColorNight = Neutralize(env.m_fogColorNight);
            env.m_fogColorSunNight = Neutralize(env.m_fogColorSunNight);
            env.m_fogColorMorning = Neutralize(env.m_fogColorMorning);
            env.m_fogColorEvening = Neutralize(env.m_fogColorEvening);
            // The game's tone mapping darkens dim scenes further. Each factor halves the brightness
            // of the final picture at noon. Fog also colors the horizon, so dawn and dusk dim with it.
            float dim = clear ? .55f : storm ? .7f : .67f;
            env.m_lightIntensityDay *= dim;
            env.m_ambColorDay = Dim(env.m_ambColorDay, dim);
            env.m_fogColorDay = Dim(env.m_fogColorDay, dim);
            env.m_fogColorSunDay = Dim(env.m_fogColorSunDay, dim);
            env.m_fogColorMorning = Dim(env.m_fogColorMorning, dim);
            env.m_fogColorSunMorning = Dim(env.m_fogColorSunMorning, dim);
            env.m_fogColorEvening = Dim(env.m_fogColorEvening, dim);
            env.m_fogColorSunEvening = Dim(env.m_fogColorSunEvening, dim);
            if (!storm)
            {
                env.m_fogDensityDay = clear ? .003f : .007f;
                env.m_fogDensityMorning = env.m_fogDensityEvening = clear ? .006f : .01f;
                env.m_fogDensityNight = .01f;
            }
            return env;
        }

        private static Color Dim(Color color, float factor) =>
            new Color(color.r * factor, color.g * factor, color.b * factor, color.a);

        private static Color Neutralize(Color color)
        {
            float grey = color.grayscale;
            return Color.Lerp(color, new Color(grey, grey, grey, color.a), .7f);
        }

        [HarmonyPostfix, HarmonyPatch(nameof(EnvMan.GetAvailableEnvironments))]
        private static void Select(EnvMan __instance, ref List<EnvEntry> __result)
        {
            if (!Outdoors) return;
            __result = Choices(__instance);
        }

        private static List<EnvEntry> Choices(EnvMan manager)
        {
            var entries = new List<EnvEntry>(4);
            foreach (var env in manager.m_environments)
                if (Allowed(env.m_name))
                    entries.Add(new EnvEntry { m_environment = env.m_name, m_env = OutdoorPresets.GetValue(env, WinterLight),
                        m_weight = Weight(env.m_name) });
            return entries;
        }

        // The sum stays at 7, so changing the share of clear weather does not affect the storms.
        private static float Weight(string name) => name switch
        {
            "Twilight_Clear" => .75f,
            Storm => .75f,
            Severe => .25f,
            _ => 5.25f
        };

        private static readonly Func<EnvMan, List<EnvEntry>, EnvSetup> Pick =
            AccessTools.MethodDelegate<Func<EnvMan, List<EnvEntry>, EnvSetup>>(
                AccessTools.Method(typeof(EnvMan), "SelectWeightedEnvironment"));
        private static long lastPeriod = -1;
        private static string? periodWeather;

        internal static bool SevereAt(Component source) => At(source) == Severe;

        // Null in interiors, in the menu and before the weather is known.
        internal static string? At(Component source)
        {
            var manager = EnvMan.instance;
            if (!manager || WorldGenerator.instance?.m_world.m_menu != false ||
                Character.InInterior(source.transform)) return null;
            if (Player.m_localPlayer && !Player.m_localPlayer.InInterior())
                return manager.GetCurrentEnvironment()?.m_name;

            // A zone owner in a dungeon or without a camera has no local outdoor weather.
            // Reproduce EnvMan.UpdateEnvironment's seeded draw without advancing Unity's RNG.
            if (!ZNet.instance || manager.m_environmentDuration <= 0) return null;
            long period = (long)ZNet.instance.GetTimeSeconds() / manager.m_environmentDuration;
            if (period != lastPeriod)
            {
                var state = Random.state;
                try
                {
                    Random.InitState((int)period);
                    var choices = Choices(manager);
                    periodWeather = choices.Count > 0 ? Pick(manager, choices)?.m_name : null;
                    lastPeriod = period;
                }
                finally { Random.state = state; }
            }
            return periodWeather;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Fireplace), nameof(Fireplace.IsBurning))]
        private static void Extinguish(Fireplace __instance, ref bool __result)
        {
            if (!__result || !SevereAt(__instance)) return;
            string prefab = Utils.GetPrefabName(__instance.gameObject);
            if (prefab != "fire_pit" && prefab != "bonfire" && prefab != "hearth") return;
            // UpdateFireplace uses IsBurning both for fuel consumption and for the heat source.
            __result = Cover.IsUnderRoof(__instance.transform.position + Vector3.up * __instance.m_coverCheckOffset);
        }

        [HarmonyPostfix, HarmonyPatch("GetEnv")]
        private static void ByName(ref EnvSetup? __result)
        {
            if (__result != null && Allowed(__result.m_name) && Outdoors)
                __result = OutdoorPresets.GetValue(__result, WinterLight);
        }

        [HarmonyPostfix, HarmonyPatch("GetEnvironmentOverride")]
        private static void Override(ref string? __result)
        {
            if (Outdoors && __result != null && !Allowed(__result)) __result = null;
        }

        [HarmonyPrefix, HarmonyPatch(nameof(EnvMan.SetForceEnvironment))]
        private static void Force(ref string env)
        {
            if (Outdoors && !Allowed(env)) env = "";
        }
    }
}
