using BepInEx;
using HarmonyLib;
using Jotunn.Utils;

namespace NorthAdventures
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInDependency(Jotunn.Main.ModGuid, "2.30.2")]
    [NetworkCompatibility(CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.igentuman.north_adventures";
        public const string PluginName = "NorthAdventures";
        public const string PluginVersion = "1.0.0";

        private readonly Harmony _harmony = new Harmony(PluginGuid);

        private void Awake()
        {
            _harmony.PatchAll(typeof(Plugin).Assembly);
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void OnDestroy()
        {
            _harmony.UnpatchSelf();
        }
    }
}
