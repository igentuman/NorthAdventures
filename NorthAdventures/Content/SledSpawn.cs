using HarmonyLib;
using UnityEngine;

namespace NorthAdventures.Content
{
    internal sealed class SledUse : MonoBehaviour, Hoverable, Interactable
    {
        private SledModules Sled => GetComponentInParent<SledModules>();
        public float GetHoverOffset() => 0;
        public string GetHoverName() => name switch
        {
            SledModules.Workbench => Sled.benchStation.GetHoverName(),
            SledModules.Bunk => "$na_shelf",
            SledModules.Mead => "$na_fermenter",
            _ => "$na_stove"
        };

        public string GetHoverText()
        {
            if (name == SledModules.Workbench) return Sled.benchStation.GetHoverText();
            if (name != SledModules.Bunk) return Localization.instance.Localize(Sled.Kitchen.Hint(name));
            string action = SledSpawn.Current(Sled) ? "$piece_bed_sleep" : "$piece_bed_setspawn";
            return Localization.instance.Localize($"$na_shelf\n[<color=yellow>$KEY_Use</color>] {action}");
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) =>
            name != SledModules.Bunk && name != SledModules.Workbench && user is Player player && Sled.Kitchen.Use(player, name, false, item);

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (!(user is Player player)) return false;
            var sled = Sled;
            if (name == SledModules.Workbench)
                return !hold && PrivateArea.CheckAccess(sled.transform.position) && sled.benchStation.Interact(player, false, alt);
            if (name != SledModules.Bunk) return sled.Kitchen.Use(player, name, hold);
            if (hold || player.IsAttached() || !PrivateArea.CheckAccess(transform.position)) return false;
            string message;
            if (!SledSpawn.Current(sled))
            {
                SledSpawn.Set(sled, player);
                message = "$msg_spawnpointset";
            }
            else if (sled.GetComponent<Vagon>().InUse()) message = "$msg_inuse";
            else if (!EnvMan.CanSleep()) message = "$msg_cantsleep";
            else if (player.IsSensed()) message = "$msg_bedenemiesnearby";
            else if (!EffectArea.IsPointInsideArea(transform.position, EffectArea.Type.Heat)) message = "$msg_bednofire";
            else if (player.GetSEMan().HaveStatusEffect(SEMan.s_statusEffectWet)) message = "$msg_bedwet";
            else
            {
                // Ignoring all sled colliders would also turn off the stove's heat trigger for the sleeper.
                player.AttachStart(transform, null, true, true, false, "attach_bed", new Vector3(1.4f, .2f, 0));
                return false;
            }
            player.Message(MessageHud.MessageType.Center, message);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class SledSpawn
    {
        private const string Locate = "NA_FindBunk", Result = "NA_BunkPosition";
        private static string Key => "NA_SledSpawn_" + ZNet.instance.GetWorldUID();
        private static long selected;
        private static SledModules? loaded;
        private static float nextQuery;
        private static ZDOID lastView = ZDOID.None;
        private static float nextPinUpdate;
        private static bool updating;
        private static PlayerProfile Profile => Game.instance.GetPlayerProfile();

        [HarmonyPostfix, HarmonyPatch(typeof(Game), "Start")]
        private static void Register()
        {
            selected = 0;
            loaded = null;
            lastView = ZDOID.None;
            nextPinUpdate = 0;
            nextQuery = 0;
            ZRoutedRpc.instance.Register<long, ZDOID>(Locate, Find);
            ZRoutedRpc.instance.Register<long, ZDOID, Vector3>(Result, Receive);
        }

        // ZDOIDs can change when a world is reloaded. Keep a permanent shelf ID per character and world.
        [HarmonyPostfix, HarmonyPatch(typeof(PlayerProfile), nameof(PlayerProfile.LoadPlayerData))]
        private static void Load(PlayerProfile __instance, Player player)
        {
            // The main menu also loads player data for the character preview, before a world exists.
            if (!Game.instance || !ZNet.instance || __instance != Profile) return;
            if (__instance.HaveCustomSpawnPoint() && player.m_customData.TryGetValue(Key, out var value))
                long.TryParse(value, out selected);
            else player.m_customData.Remove(Key);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerProfile), nameof(PlayerProfile.SetCustomSpawnPoint))]
        private static void Changed(PlayerProfile __instance) => Forget(__instance);

        [HarmonyPostfix, HarmonyPatch(typeof(PlayerProfile), nameof(PlayerProfile.ClearCustomSpawnPoint))]
        private static void Forget(PlayerProfile __instance)
        {
            if (updating || selected == 0 || !Game.instance || Profile != __instance) return;
            selected = 0;
            loaded = null;
            lastView = ZDOID.None;
            nextPinUpdate = 0;
            if (Player.m_localPlayer) Player.m_localPlayer.m_customData.Remove(Key);
        }

        internal static bool Current(SledModules sled) => selected != 0 && selected == sled.Checkpoint;

        internal static void Set(SledModules sled, Player player)
        {
            selected = sled.Checkpoint;
            player.m_customData[Key] = selected.ToString();
            Track(sled);
        }

        internal static void Track(SledModules sled)
        {
            if (!Current(sled)) return;
            loaded = sled;
            lastView = sled.Data.m_uid;
            Pin(sled.pillow.position);
        }

        private static void Pin(Vector3 position)
        {
            updating = true;
            try { Profile.SetCustomSpawnPoint(position); }
            finally { updating = false; }
        }

        // A companion can tow the sled beyond this client's loaded sectors.
        [HarmonyPrefix, HarmonyPatch(typeof(Minimap), "UpdateProfilePins")]
        private static void UpdatePin()
        {
            if (selected == 0 || loaded || !Player.m_localPlayer || Time.time < nextPinUpdate) return;
            nextPinUpdate = Time.time + 10;
            ZRoutedRpc.instance.InvokeRoutedRPC(Locate, selected, lastView);
        }

        private static void Find(long sender, long id, ZDOID hint)
        {
            if (!ZNet.instance.IsServer() || id == 0) return;
            var data = ZDOMan.instance.GetZDO(hint);
            if (data == null || data.GetLong(SledModules.BunkId) != id)
            {
                data = null;
                foreach (var uid in ZDOExtraData.GetAllZDOIDsWithHash(ZDOExtraData.Type.Long, SledModules.BunkId))
                {
                    var candidate = ZDOMan.instance.GetZDO(uid);
                    if (candidate == null || candidate.GetLong(SledModules.BunkId) != id) continue;
                    data = candidate;
                    break;
                }
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(sender, Result, id, data?.m_uid ?? ZDOID.None, data?.GetPosition() ?? Vector3.zero);
        }

        private static void Receive(long sender, long id, ZDOID uid, Vector3 position)
        {
            if (id == 0 || id != selected || loaded || sender != (ZNet.instance.IsServer() ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid)) return;
            lastView = uid;
            if (uid == ZDOID.None) Profile.ClearCustomSpawnPoint();
            else Pin(position);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(Game), "FindSpawnPoint")]
        private static bool Respawn(Game __instance, ref Vector3 point, ref bool usedLogoutPoint, float dt,
            ref float ___m_respawnWait, bool ___m_respawnAfterDeath, ref bool __result)
        {
            if (selected == 0 || !Profile.HaveCustomSpawnPoint() || (!___m_respawnAfterDeath && Profile.HaveLogoutPoint())) return true;
            usedLogoutPoint = false;
            point = Vector3.zero;
            __result = false;
            ___m_respawnWait += dt;
            if (!loaded || !loaded!.View.IsValid())
            {
                if (Time.time >= nextQuery)
                {
                    nextQuery = Time.time + 3;
                    ZRoutedRpc.instance.InvokeRoutedRPC(Locate, selected, lastView);
                }
                ZNet.instance.SetReferencePosition(Profile.GetCustomSpawnPoint());
                if (___m_respawnWait > 30) Profile.ClearCustomSpawnPoint();
                return false;
            }
            var root = loaded.transform;
            ZNet.instance.SetReferencePosition(root.position);
            if (___m_respawnWait < __instance.m_respawnLoadDuration || !ZNetScene.instance.IsAreaReady(root.position)) return false;
            foreach (float side in new[] { 1.8f, -1.8f, 2.6f, -2.6f })
            {
                var candidate = root.TransformPoint(side, 1, -1);
                if (!ZoneSystem.instance.FindFloor(candidate, out float floor)) continue;
                candidate.y = floor + .3f;
                if (Physics.CheckCapsule(candidate + Vector3.up * .4f, candidate + Vector3.up * 1.6f, .38f,
                    LayerMask.GetMask("Default", "static_solid", "piece", "vehicle", "terrain"), QueryTriggerInteraction.Ignore)) continue;
                point = candidate;
                __result = true;
                return false;
            }
            point = root.position + Vector3.up * 2.5f;
            __result = true;
            return false;
        }
    }
}
