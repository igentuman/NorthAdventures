using System;
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("com.igentuman.snowlab", "SnowLab", "1.0.0")]
[BepInDependency("com.igentuman.north_adventures")]
[HarmonyPatch]
public class SnowLab : BaseUnityPlugin
{
    static readonly (string name, int x, int z, float height, float distance)[] Sites = {
        ("Dolmen01", 128, 64, 2, 12),
        ("Crypt2", -128, -64, 3, 17),
        ("StoneTowerRuins04", 64, -64, 5, 23),
        ("StoneTowerRuins07", 0, -64, 5, 22),
        ("SunkenCrypt4", 128, -64, 3, 18),
        ("StoneTower1", -64, -64, 6, 24),
        ("GoblinCamp2", -64, 0, 4, 45),
        ("WoodVillage1", 64, 0, 4, 44),
        ("Mistlands_DvergrTownEntrance1", -64, 64, 7, 36),
        ("Mistlands_DvergrTownEntrance2", 0, 64, 14, 53),
        ("Mistlands_GuardTower1_new", 64, 64, 7, 33)
    };
    static readonly string[] Trees = { "Beech1", "Beech_small1", "FirTree", "Pinetree_01", "SnowFirTree", "Pinetree_Snow" };
    static string output = "";
    static readonly bool Mountains = Environment.GetEnvironmentVariable("SNOWLAB_MOUNTAINS") == "1";
    static readonly bool Snowfall = Environment.GetEnvironmentVariable("SNOWLAB_SNOWFALL") == "1";
    static Vector3 Point(float x, float z) => new Vector3(x, 42, z);

    void Awake()
    {
        output = Environment.GetEnvironmentVariable("SNOWLAB_OUTPUT");
        if (string.IsNullOrEmpty(output)) return;
        new Harmony("com.igentuman.snowlab").PatchAll(typeof(SnowLab).Assembly);
        StartCoroutine(Run());
    }

    // A roaming frost troll can demolish the village during a capture.
    [HarmonyPrefix, HarmonyPatch(typeof(SpawnSystem), "UpdateSpawning")]
    static bool SkipGroups() => false;

    static CreatureSpawner? testSpawner;

    [HarmonyPrefix, HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
    static bool SkipResidents(CreatureSpawner __instance) => __instance == testSpawner;

    [HarmonyPrefix, HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
    static bool SkipReinforcements() => false;

    [HarmonyPostfix, HarmonyPatch(typeof(WorldGenerator), nameof(WorldGenerator.GetBiomeHeight))]
    static void Level(WorldGenerator __instance, ref float __result, ref Color mask)
    {
        if (Mountains || __instance.m_world.m_name != "SnowLab") return;
        __result = 42;
        mask = Color.black;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "ClearNonPlacedLocations"), HarmonyPriority(Priority.Last)]
    static void Arrange(ZoneSystem __instance)
    {
        var zones = __instance;
        zones.m_vegetation.Clear();
        foreach (var location in zones.m_locations) location.m_quantity = 0;
        if (Mountains) return;
        var register = AccessTools.Method(typeof(ZoneSystem), "RegisterLocation");
        foreach (var site in Sites)
        {
            var location = zones.m_locations.First(l => l.m_prefabName == site.name && l.m_enable);
            location.m_randomRotation = false;
            register.Invoke(zones, new object[] { location, Point(site.x, site.z), false });
        }
    }

    IEnumerator Run()
    {
        Application.runInBackground = true;
        while (!FejdStartup.instance) yield return null;
        yield return new WaitForSecondsRealtime(3);
        var local = FileHelpers.FileSource.Local;
        var saves = Path.GetFullPath("saves");
        Utils.SetSaveDataPath(saves);
        var profile = new PlayerProfile("snowlab", local) { m_firstSpawn = false };
        profile.SetName("SnowLab");
        profile.Save();
        Game.SetProfile("snowlab", local);
        var world = new World("SnowLab", "SnowLab");
        SaveSystem.SetSaveNumber(0);
        world.SaveWorldFWLData(DateTime.Now);
        ZNet.SetServer(true, false, false, world.m_name, "", world);
        ZNet.ResetServerHost();
        AccessTools.Method(typeof(FejdStartup), "LoadMainScene").Invoke(FejdStartup.instance, null);
        while (!Player.m_localPlayer) yield return null;
        Player.m_localPlayer.SetGodMode(true);
        Player.m_localPlayer.SetGhostMode(true);
        EnvMan.instance.m_debugTimeOfDay = true;
        EnvMan.instance.m_debugTime = .39f;
        EnvMan.instance.SetForceEnvironment(Snowfall && !Mountains ? "Twilight_Snow" : "Twilight_Clear");
        bool walk = Environment.GetEnvironmentVariable("SNOWLAB_WALK") == "1";
        if (Environment.GetEnvironmentVariable("SNOWLAB_STORM") == "1") yield return StormCheck();
        else yield return Mountains ? MountainShots(walk) : SiteShots(walk);
        if (walk) yield break;
        File.WriteAllText(Path.Combine(output, "complete"), "OK");
        Application.Quit();
    }

    static IEnumerator StormCheck()
    {
        const string severe = "NA_SevereSnowStorm";
        var player = Player.m_localPlayer;
        var env = EnvMan.instance;
        var effects = player.GetSEMan();
        var mead = ObjectDB.instance.GetItemPrefab("MeadFrostResist").GetComponent<ItemDrop>()
            .m_itemData.m_shared.m_consumeStatusEffect;
        var cape = player.GetInventory().AddItem("CapeWolf", 1, 1, 0, 0, "", false);
        var run = AccessTools.Field(typeof(Character), "m_run");
        var checkRun = AccessTools.Method(typeof(Player), "CheckRun");
        string report = Path.Combine(output, "storm.txt");
        File.WriteAllText(report, string.Join(", ", env.GetAvailableEnvironments(player.GetCurrentBiomeData())) + "\n");
        bool passed = true;
        void Check(string name, bool ok)
        {
            File.AppendAllText(report, name + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        bool CanRun()
        {
            run.SetValue(player, true);
            bool result = (bool)checkRun.Invoke(player, new object[] { Vector3.forward, .02f });
            run.SetValue(player, false);
            return result;
        }

        Hud.instance.m_userHidden = true;
        yield return new WaitForSeconds(6);
        Check("Outdoor control", !player.InShelter() && CanRun());
        var scene = ZNetScene.instance;
        var firePoint = Point(13, 14);
        var pit = Instantiate(scene.GetPrefab("fire_pit"), firePoint, Quaternion.identity).GetComponent<Fireplace>();
        var fireZdo = pit.GetComponent<ZNetView>().GetZDO();
        Check("Outdoor fire initially lit", pit.IsBurning());
        float fuel = fireZdo.GetFloat(ZDOVars.s_fuel);
        var deer = scene.GetPrefab("Deer");
        var old = Instantiate(deer, player.transform.position + Vector3.right * 8, Quaternion.identity);
        env.SetForceEnvironment(severe);
        yield return new WaitForSeconds(3);
        Check("Severe storm", env.GetCurrentEnvironment().m_name == severe && EnvMan.IsFreezing());
        Check("No protection", effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        Check("No sprint", !CanRun());
        Check("Outdoor fire out", !pit.IsBurning() && !pit.m_enabledObject.activeSelf);
        Check("Fuel saved", fireZdo.GetFloat(ZDOVars.s_fuel) == fuel);
        var roof = Instantiate(scene.GetPrefab("wood_roof"), firePoint + 3 * Vector3.up, Quaternion.identity);
        yield return new WaitForFixedUpdate();
        Check("Roof protects fire", pit.IsBurning());
        ZNetScene.instance.Destroy(roof);
        Check("Whirls visible", GameObject.Find("NA_SnowWhirl"));
        var source = scene.m_prefabs.First(g => g && g.TryGetComponent<CreatureSpawner>(out var spawner)
            && spawner.m_spawnGroupID == 0);
        testSpawner = Instantiate(source, player.transform.position + Vector3.left * 8, Quaternion.identity)
            .GetComponent<CreatureSpawner>();
        testSpawner.CancelInvoke();
        testSpawner.m_creaturePrefab = deer;
        testSpawner.m_spawnAtNight = testSpawner.m_spawnAtDay = testSpawner.m_spawnInPlayerBase = true;
        testSpawner.m_requiredGlobalKey = testSpawner.m_blockingGlobalKey = "";
        testSpawner.m_triggerNoise = 0;
        testSpawner.m_triggerDistance = 60;
        var tick = AccessTools.Method(typeof(CreatureSpawner), "UpdateSpawner");
        var zdo = testSpawner.GetComponent<ZNetView>().GetZDO();
        tick.Invoke(testSpawner, null);
        Check("Spawn blocked", zdo.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned).IsNone());
        Check("Existing deer survived", old && !old.GetComponent<Character>().IsDead());
        yield return Shot("storm", player.transform.position + Vector3.up * 1.5f, 5, 12);
        Check("Equip wolf cape", player.EquipItem(cape, false));
        yield return new WaitForSeconds(2);
        Check("Cape only", effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        var chest = player.GetInventory().AddItem("ArmorWolfChest", 1, 1, 0, 0, "", false);
        Check("Equip wolf chest", player.EquipItem(chest, false));
        yield return new WaitForSeconds(2);
        Check("Two warm items", effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        player.UnequipItem(chest, false);
        effects.AddStatusEffect(mead);
        yield return new WaitForSeconds(2);
        Check("Both", !effects.HaveStatusEffect(SEMan.s_statusEffectFreezing) && !CanRun());
        player.UnequipItem(cape, false);
        yield return new WaitForSeconds(2);
        Check("Mead only", effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        player.EquipItem(cape, false);
        yield return new WaitForSeconds(2);
        effects.RemoveStatusEffect(mead);
        yield return new WaitForSeconds(2);
        Check("Mead wore off", effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        env.SetForceEnvironment("Twilight_SnowStorm");
        yield return new WaitForSeconds(3);
        Check("Ordinary storm", !effects.HaveStatusEffect(SEMan.s_statusEffectFreezing) && CanRun());
        Check("Whirls removed", !GameObject.Find("NA_SnowWhirl"));
        Check("Fire resumed", pit.IsBurning() && pit.m_enabledObject.activeSelf);
        tick.Invoke(testSpawner, null);
        Check("Spawn resumed", !zdo.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned).IsNone());
        yield return Shot("ordinary", player.transform.position + Vector3.up * 1.5f, 5, 12);
        // Exercise the scheduled weather draw without advancing world time or waiting for days.
        env.SetForceEnvironment("");
        var update = AccessTools.Method(typeof(EnvMan), "UpdateEnvironment");
        var transition = AccessTools.Method(typeof(EnvMan), "InterpolateEnvironment", new[] { typeof(float) });
        int storms = 0, severeStorms = 0;
        for (long period = 1; period <= 512; period++)
        {
            update.Invoke(env, new object[] { period * env.m_environmentDuration, player.GetCurrentBiomeData() });
            transition.Invoke(env, new object[] { env.m_transitionDuration });
            string name = env.GetCurrentEnvironment().m_name;
            if (name == severe) severeStorms++;
            else if (name == "Twilight_SnowStorm") storms++;
        }
        Check($"512 periods, {storms} ordinary and {severeStorms} severe storms", storms > 0 && severeStorms > 0);
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check storm.txt");
    }

    static IEnumerator SiteShots(bool walk)
    {
        while (Sites.Any(s => !ZoneSystem.instance.IsZoneLoaded(Point(s.x, s.z)))) yield return null;
        for (int i = 0; i < Trees.Length; i++)
            Instantiate(ZNetScene.instance.GetPrefab(Trees[i]), Point(-25 + 10 * i, -122), Quaternion.identity);
        if (Snowfall)
        {
            Instantiate(ZNetScene.instance.GetPrefab("SwampTree1"), Point(-55, -116), Quaternion.identity);
            Instantiate(ZNetScene.instance.GetPrefab("SwampTree2"), Point(-75, -116), Quaternion.identity);
            Instantiate(ZNetScene.instance.GetPrefab("Rock_4"), Point(51, -116), Quaternion.identity);
        }
        if (walk) yield break;
        Hud.instance.m_userHidden = true;
        // Freshly generated buildings get their first ordinary wear update after 30 seconds.
        yield return new WaitForSecondsRealtime(Snowfall ? 45 : 9);
        var materials = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
            .Where(r => r.transform.position.y < 150)
            .SelectMany(r => r.sharedMaterials.Where(m => m).Select(m =>
            {
                var view = r.GetComponentInParent<ZNetView>(true);
                var wear = r.GetComponentInParent<WearNTear>(true);
                return $"{(view ? view.name : r.transform.root.name)} {m.shader.name} {m.name} {(wear && wear.m_snow ? "native" : "-")}";
            }));
        File.WriteAllLines(Path.Combine(output, "materials.txt"), materials.Distinct().OrderBy(x => x));
        File.WriteAllLines(Path.Combine(output, "snow.txt"),
            FindObjectsByType<WearNTear>(FindObjectsSortMode.None)
                .Where(w => w.transform.position.y < 150 && w.m_snow)
                .Select(w => $"{w.transform.position} {w.name} {w.m_snowBuildup} {w.m_snow.gameObject.activeSelf}"));
        if (Snowfall)
        {
            var roofs = FindObjectsByType<WearNTear>(FindObjectsSortMode.None)
                .Where(w => w.name.StartsWith("wood_roof") && w.m_snow && w.m_snowBuildup > 0 &&
                    w.m_snowBuildup <= .25f && w.GetComponent<ZNetView>().GetZDO().GetBool(ZDOVars.s_preSnow) &&
                    w.CanHaveSnow(forceCover: true)).ToArray();
            int visible = roofs.Count(w => w.m_snow.gameObject.activeInHierarchy ||
                w.m_snowWorn && w.m_snowWorn.gameObject.activeInHierarchy ||
                w.m_snowBroken && w.m_snowBroken.gameObject.activeInHierarchy);
            File.WriteAllText(Path.Combine(output, "roofs.txt"), $"Visible roofs with partial buildup: {visible}/{roofs.Length}");
            yield return Shot("Wood", Point(64, 0) + Vector3.up * 4, 27, 38);
            yield return Shot("Start", Point(0, 0) + Vector3.up * 2, 19, 38);
            yield return Shot("Swamp", Point(-63, -116) + Vector3.up * 10, 32, 12);
            yield return Shot("Stone", Point(51, -116) + Vector3.up * .23f, 1.5f, 33);
            yield break;
        }
        yield return Shot("Trees", Point(0, -122) + Vector3.up * 13, 50, 5);
        yield return Shot("Beech", Point(-25, -122) + Vector3.up * 12, 31, 8);
        yield return Shot("Pines", Point(15, -122) + Vector3.up * 19, 47, 7);
        foreach (var site in Sites)
            yield return Shot(site.name, Point(site.x, site.z) + Vector3.up * site.height, site.distance, 32);
        yield return Shot("GoblinRoofs", Point(-76, -10) + Vector3.up * 4, 21, 28);
    }

    static IEnumerator MountainShots(bool walk)
    {
        var gen = WorldGenerator.instance;
        var peak = new Vector3(1184, gen.GetHeight(1184, -3200), -3200);
        var start = peak - Vector3.forward * 100;
        start.y = gen.GetHeight(start) + 2;
        while (!Player.m_localPlayer.TeleportTo(start, Quaternion.identity, true)) yield return null;
        while (Player.m_localPlayer.IsTeleporting()) yield return null;
        if (walk) yield break;
        Hud.instance.m_userHidden = true;
        yield return new WaitForSecondsRealtime(9);
        yield return Shot("Peak", peak - Vector3.up * 58, 280, 5);
        yield return Shot("Ridge", peak - Vector3.up * 25, 115, 14);
        var slope = peak - Vector3.forward * 46;
        slope.y = gen.GetHeight(slope);
        yield return Shot("Slope", slope, 32, 8);
        yield return Shot("Close", slope, 6, 8);
        yield return Shot("Far", peak - Vector3.up * 78, 550, 12);
    }

    static IEnumerator Shot(string name, Vector3 target, float distance, float pitch)
    {
        var camera = Utils.GetMainCamera();
        GameCamera.instance.enabled = false;
        var rotation = Quaternion.Euler(pitch, name.EndsWith("Entrance2") ? 180 : 0, 0);
        camera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
        camera.fieldOfView = 54;
        yield return new WaitForSecondsRealtime(1);
        var rt = RenderTexture.GetTemporary(1440, 900, 24);
        var old = RenderTexture.active;
        camera.targetTexture = rt;
        camera.Render();
        RenderTexture.active = rt;
        var texture = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        File.WriteAllBytes(Path.Combine(output, name + ".png"), texture.EncodeToPNG());
        Destroy(texture);
        camera.targetTexture = null;
        RenderTexture.active = old;
        RenderTexture.ReleaseTemporary(rt);
    }
}
