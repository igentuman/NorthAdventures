using BepInEx;
using HarmonyLib;
using Jotunn.Managers;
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
        public const string PluginVersion = "1.0.2";

        internal static BepInEx.Logging.ManualLogSource Log { get; private set; } = null!;

        private readonly Harmony _harmony = new Harmony(PluginGuid);

        private void Awake()
        {
            Log = Logger;
            _harmony.PatchAll(typeof(Plugin).Assembly);
            PrefabManager.OnVanillaPrefabsAvailable += Content.BossLantern.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.Sled.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.IceCrystals.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.Creatures.Register;
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void OnDestroy()
        {
            Patches.SnowWhirls.Clear();
            _harmony.UnpatchSelf();
        }
    }
}
