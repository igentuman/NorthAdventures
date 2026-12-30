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
        public const string PluginVersion = "1.0.8";

        internal static BepInEx.Logging.ManualLogSource Log { get; private set; } = null!;

        private readonly Harmony _harmony = new Harmony(PluginGuid);

        private void Awake()
        {
            Log = Logger;
            Translations.Register();
            _harmony.PatchAll(typeof(Plugin).Assembly);
            new Terminal.ConsoleCommand("allowmap", "Enable the map and minimap for this world.",
                Patches.Progression.AllowMap, onlyServer: true, remoteCommand: true);
            PrefabManager.OnVanillaPrefabsAvailable += Content.BossLantern.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.EikthyrCape.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.Sled.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.IceCrystals.Register;
            PrefabManager.OnVanillaPrefabsAvailable += Content.Creatures.Register;
            // Uses the female draugr registered above.
            PrefabManager.OnVanillaPrefabsAvailable += Content.Hordes.Register;
            Logger.LogInfo($"{PluginName} {PluginVersion} loaded");
        }

        private void OnDestroy()
        {
            Patches.SnowWhirls.Clear();
            _harmony.UnpatchSelf();
        }
    }
}
