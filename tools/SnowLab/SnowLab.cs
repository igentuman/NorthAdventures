using System;
using System.Collections;
using System.Collections.Generic;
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
    static readonly bool Hats = Environment.GetEnvironmentVariable("SNOWLAB_HATS") == "1";
    static readonly bool Frost = Environment.GetEnvironmentVariable("SNOWLAB_FROST") == "1";
    static readonly bool Lantern = Environment.GetEnvironmentVariable("SNOWLAB_LANTERN") == "1";
    static readonly bool Impacts = Environment.GetEnvironmentVariable("SNOWLAB_SLED") == "impact";
    static readonly bool Grapple = Environment.GetEnvironmentVariable("SNOWLAB_SLED") == "grapple";
    static readonly bool Sleds = Impacts || Grapple || Environment.GetEnvironmentVariable("SNOWLAB_SLED") == "1";
    static readonly bool Crystals = Environment.GetEnvironmentVariable("SNOWLAB_CRYSTALS") == "1";
    static readonly bool Scrap = Environment.GetEnvironmentVariable("SNOWLAB_SCRAP") == "1";
    static readonly bool Yggdrasil = Environment.GetEnvironmentVariable("SNOWLAB_YGGDRASIL") == "1";
    static readonly bool Horde = Environment.GetEnvironmentVariable("SNOWLAB_HORDE") == "1";
    static readonly bool Undead = Environment.GetEnvironmentVariable("SNOWLAB_UNDEAD") == "1";
    static readonly bool Sky = Environment.GetEnvironmentVariable("SNOWLAB_SKY") == "1";
    static readonly bool Buried = Environment.GetEnvironmentVariable("SNOWLAB_DRIFTS") == "sites";
    static readonly bool Drifts = Buried || Environment.GetEnvironmentVariable("SNOWLAB_DRIFTS") == "1";
    // Placed on natural terrain in rings where the snow is deepest.
    static readonly (string name, int x, int z)[] DeepSites = {
        ("Crypt2", 0, 1536), ("SunkenCrypt4", 0, 3008), ("WoodVillage1", 192, 1536), ("StoneTowerRuins04", 384, 1536),
        ("GoblinCamp2", 192, 5504), ("Mistlands_DvergrTownEntrance1", 0, 6528)
    };
    static readonly bool Vanilla = Drifts && Environment.GetEnvironmentVariable("SNOWLAB_VANILLA") == "1";
    static readonly string[] Wearers = { "Dverger", "DvergerMage", "DvergerMageFire", "DvergerMageIce",
        "DvergerMageSupport", "DvergerAshlands", "DvergerDeepNorth", "Greydwarf" };
    // Deep North creatures outside its faction.
    static readonly string[] Natives = { "DvergerDeepNorth", "GoblinDeepNorth", "Moose_spiritcaller", "FrozenKing",
        "FrozenKing_p2", "FrozenKing_p3", "Tendril", "Tendril_back", "TrainingDummy" };
    static readonly bool Muted = Environment.GetEnvironmentVariable("SNOWLAB_SOUND") != "1";
    static Vector3 Point(float x, float z) => new Vector3(x, 42, z);

    void Awake()
    {
        output = Environment.GetEnvironmentVariable("SNOWLAB_OUTPUT");
        if (string.IsNullOrEmpty(output)) return;
        LateUpdate();
        // The reference series needs the game's own Deep North, so drop every mod patch.
        if (Vanilla) Harmony.UnpatchID("com.igentuman.north_adventures");
        var harmony = new Harmony("com.igentuman.snowlab");
        harmony.PatchAll(typeof(SnowLab).Assembly);
        // Builds before 1.0.3 have no hordes.
        var hordes = AccessTools.TypeByName("NorthAdventures.Content.Hordes");
        if (!Horde && hordes != null)
            harmony.Patch(AccessTools.Method(hordes, "TrySpawn"), new HarmonyMethod(typeof(SnowLab), nameof(SkipGroups)));
        StartCoroutine(Run());
    }

    // The bench starts with fresh settings at full volume, and the game keeps turning it back up.
    void LateUpdate()
    {
        if (Muted && !string.IsNullOrEmpty(output)) AudioListener.volume = 0;
    }

    // A roaming frost troll can demolish the village during a capture.
    [HarmonyPrefix, HarmonyPatch(typeof(SpawnSystem), "UpdateSpawning")]
    static bool SkipGroups() => Horde;

    static CreatureSpawner? testSpawner;

    [HarmonyPrefix, HarmonyPatch(typeof(CreatureSpawner), "UpdateSpawner")]
    static bool SkipResidents(CreatureSpawner __instance) => __instance == testSpawner;

    [HarmonyPrefix, HarmonyPatch(typeof(SpawnArea), "UpdateSpawn")]
    static bool SkipReinforcements() => false;

    [HarmonyPostfix, HarmonyPatch(typeof(WorldGenerator), nameof(WorldGenerator.GetBiomeHeight))]
    static void Level(WorldGenerator __instance, float wy, ref float __result, ref Color mask)
    {
        if (Mountains || Drifts || Crystals || Scrap || Yggdrasil || Horde || __instance.m_world.m_name != "SnowLab") return;
        if (Sleds)
        {
            // Keeps the natural deep snow and replaces only the ground under it.
            __result = SledHill(wy);
            return;
        }
        __result = 42;
        mask = Color.black;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "ClearNonPlacedLocations"), HarmonyPriority(Priority.Last)]
    static void Arrange(ZoneSystem __instance)
    {
        if (Yggdrasil) return;
        var zones = __instance;
        if (!Drifts && !Crystals && !Scrap && !Horde) zones.m_vegetation.Clear();
        foreach (var location in zones.m_locations) location.m_quantity = 0;
        var register = AccessTools.Method(typeof(ZoneSystem), "RegisterLocation");
        // Without the mod nothing reserves the start, and the first spawn waits for it forever.
        if (Vanilla) register.Invoke(zones, new object[] { zones.m_locations.First(l => l.m_prefabName == "StartTemple"),
            new Vector3(0, WorldGenerator.instance.GetHeight(0, 0), 0), false });
        if (Buried)
            foreach (var site in DeepSites)
                register.Invoke(zones, new object[] { zones.m_locations.First(l => l.m_prefabName == site.name && l.m_enable),
                    new Vector3(site.x, WorldGenerator.instance.GetHeight(site.x, site.z), site.z), false });
        if (Mountains || Drifts || Crystals || Scrap || Horde || Sleds) return;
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
        else if (Environment.GetEnvironmentVariable("SNOWLAB_AGGRO") == "1") yield return AggroCheck();
        else if (Environment.GetEnvironmentVariable("SNOWLAB_STEALTH") == "1") yield return StealthCheck();
        else if (Hats) yield return HatShots(walk);
        else if (Frost) yield return FrostShots();
        else if (Lantern) yield return LanternCheck(walk);
        else if (Grapple) yield return GrappleCheck(walk);
        else if (Sleds) yield return SledCheck(walk);
        else if (Crystals) yield return CrystalCheck(walk);
        else if (Scrap) yield return ScrapCheck(walk);
        else if (Yggdrasil) yield return YggdrasilCheck(walk);
        else if (Horde) yield return HordeCheck(walk);
        else if (Undead) yield return UndeadCheck(walk);
        else if (Sky) yield return SkyShots(walk);
        else if (Buried) yield return BuriedShots();
        else if (Drifts) yield return DriftShots(walk);
        else yield return Mountains ? MountainShots(walk) : SiteShots(walk);
        if (walk) yield break;
        File.WriteAllText(Path.Combine(output, "complete"), "OK");
        Application.Quit();
    }

    static IEnumerator AggroCheck()
    {
        var player = Player.m_localPlayer;
        var stand = Point(32, -32);
        while (!player.TeleportTo(stand + Vector3.up, Quaternion.identity, true)) yield return null;
        while (player.IsTeleporting() || !ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
        yield return new WaitForSeconds(2);
        using var report = new StreamWriter(Path.Combine(output, "aggro.txt")) { AutoFlush = true };
        void Check(string what, bool ok)
        {
            report.WriteLine(what + (ok ? " OK" : " FAILED"));
            if (!ok) File.WriteAllText(Path.Combine(output, "failed"), "Check aggro.txt");
        }
        Humanoid Place(string name, float z, float height = .5f) => Instantiate(ZNetScene.instance.GetPrefab(name),
            stand + new Vector3(0, height, z), Quaternion.Euler(0, 180, 0)).GetComponent<Humanoid>();
        var troll = Place("Troll", 8);
        var asksvin = Place("Asksvin", 11);
        var victim = troll.GetComponent<MonsterAI>();
        var attacker = asksvin.GetComponent<MonsterAI>();
        yield return new WaitForFixedUpdate();
        Check("Opposing factions", BaseAI.IsEnemy(troll, asksvin) && BaseAI.IsEnemy(asksvin, troll));
        Check("Wild pair", !victim.IsEnemy(asksvin) && !attacker.IsEnemy(troll));
        attacker.SetEventCreature(true);
        Check("Raid", !victim.IsEnemy(asksvin) && !attacker.IsEnemy(troll));
        attacker.SetEventCreature(false);
        Check("Closest enemy", BaseAI.FindClosestEnemy(asksvin, asksvin.transform.position, 20) == player);
        Check("Random enemy", !BaseAI.FindRandomEnemy(asksvin, troll.transform.position, 2));
        BaseAI.DoProjectileHitNoise(troll.transform.position, 2, asksvin);
        Check("Near miss", !victim.GetTargetCreature());

        var weapon = asksvin.GetInventory().GetAllItems().First(i => i.m_dropPrefab.name == "Asksvin_Headbutt");
        var attack = weapon.m_shared.m_attack.Clone();
        float hp = troll.GetHealth();
        Check("Start attack", attack.Start(asksvin, asksvin.GetComponent<Rigidbody>(), asksvin.GetComponent<ZSyncAnimation>(),
            asksvin.GetComponentInChildren<CharacterAnimEvent>(), asksvin.GetComponent<VisEquipment>(), weapon, null, 10, 1));
        attack.OnAttackTrigger();
        Check($"Collateral hit {hp} -> {troll.GetHealth()}", troll.GetHealth() > 0 && troll.GetHealth() < hp);
        Check("No retaliation", !victim.GetTargetCreature());
        player.SetGhostMode(false);
        attacker.SetHuntPlayer(true);
        victim.SetHuntPlayer(true);
        yield return new WaitForSeconds(4);
        Check("Both target player", victim.GetTargetCreature() == player && attacker.GetTargetCreature() == player);
        var faction = asksvin.m_faction;
        asksvin.m_faction = Character.Faction.PlayerSpawned;
        Check("Player summon faction", victim.IsEnemy(asksvin) && attacker.IsEnemy(troll));
        asksvin.m_faction = faction;
        asksvin.SetTamed(true);
        Check("Tamed opponent", victim.IsEnemy(asksvin) && attacker.IsEnemy(troll));

        // Valheim identifies interiors by altitude.
        var dvergr = Place("Dverger", 8, 4000);
        var draugr = Place("Draugr", 11, 4000);
        Check("Dungeon", dvergr.InInterior() && draugr.InInterior() && BaseAI.IsEnemy(dvergr, draugr) &&
            dvergr.GetBaseAI().IsEnemy(draugr) && !draugr.GetBaseAI().IsEnemy(dvergr));
        Check("Dvergr find draugr", BaseAI.FindClosestEnemy(dvergr, dvergr.transform.position, 10) == draugr);
        foreach (var name in new[] { "Deer", "Deer_White", "Hare", "Seal", "DvergerMage", "Boar", "Eikthyr" })
        {
            var mob = Place(name, 12, 4000);
            bool enemy = name == "Boar" || name == "Eikthyr";
            Check($"Dvergr vs {name}", dvergr.GetBaseAI().IsEnemy(mob) == enemy &&
                BaseAI.IsEnemy(dvergr, mob) == enemy);
        }
        Check("Neutral Dvergr", !dvergr.GetBaseAI().IsEnemy(player));
    }

    static IEnumerator StealthCheck()
    {
        var player = Player.m_localPlayer;
        var stand = Point(32, -32);
        while (!player.TeleportTo(stand + Vector3.up, Quaternion.identity, true)) yield return null;
        while (player.IsTeleporting() || !ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
        yield return new WaitForSeconds(5);
        player.SetGhostMode(false);
        using var report = new StreamWriter(Path.Combine(output, "stealth.txt")) { AutoFlush = true };
        void Check(string what, bool ok)
        {
            report.WriteLine(what + (ok ? " OK" : " FAILED"));
            if (!ok) File.WriteAllText(Path.Combine(output, "failed"), "Check stealth.txt");
        }
        Character Place(string name)
        {
            var mob = Instantiate(ZNetScene.instance.GetPrefab(name), stand + new Vector3(0, .5f, 8), Quaternion.identity)
                .GetComponent<Character>();
            // Keep the distance and viewing angle fixed during the weather changes.
            mob.GetBaseAI().enabled = false;
            mob.GetComponent<Rigidbody>().isKinematic = true;
            return mob;
        }
        bool Sees(Character mob, float range, float angle, float turn, bool alerted = false)
        {
            var to = player.transform.position - mob.transform.position;
            to.y = 0;
            mob.transform.rotation = Quaternion.LookRotation(to) * Quaternion.Euler(0, turn, 0);
            return BaseAI.CanSeeTarget(mob.transform, mob.m_eye.position, range, angle, alerted, true, player);
        }
        float Far(Character mob) => Vector3.Distance(player.transform.position, mob.transform.position);

        var troll = Place("Troll");
        foreach (var (weather, range, angle) in new[] { ("Twilight_Clear", .8f, .85f), ("Twilight_Snow", .65f, .7f),
                     ("Twilight_SnowStorm", .45f, .6f), ("NA_SevereSnowStorm", .3f, .5f) })
        {
            EnvMan.instance.SetForceEnvironment(weather);
            float limit = Time.time + 30;
            while (EnvMan.instance.GetCurrentEnvironment().m_name != weather && Time.time < limit) yield return null;
            Check(weather, EnvMan.instance.GetCurrentEnvironment().m_name == weather);
            float edge = Far(troll) / range;
            Check($"Range {range}", Sees(troll, edge * 1.05f, 90, 0) && !Sees(troll, edge * .95f, 90, 0));
            Check($"Angle {angle}", Sees(troll, 100, 90, 90 * angle - 5) && !Sees(troll, 100, 90, 90 * angle + 5));
            Check("Alerted", Sees(troll, Far(troll) * 1.05f, 90, 150, true));
        }
        Destroy(troll.gameObject);
        yield return null;
        var boss = Place("Eikthyr");
        Check("Boss", Sees(boss, Far(boss) * 1.05f, 90, 85));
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
        var tick = AccessTools.Method(typeof(CreatureSpawner), "UpdateSpawner");
        void CheckSpawn(string name, bool expected)
        {
            // A successful spawn occupies the spawner, so each species needs its own.
            testSpawner = Instantiate(source, player.transform.position + Vector3.left * 8, Quaternion.identity)
                .GetComponent<CreatureSpawner>();
            testSpawner.CancelInvoke();
            testSpawner.m_creaturePrefab = scene.GetPrefab(name);
            Check($"Prefab {name}", testSpawner.m_creaturePrefab);
            if (!testSpawner.m_creaturePrefab) return;
            testSpawner.m_spawnAtNight = testSpawner.m_spawnAtDay = testSpawner.m_spawnInPlayerBase = true;
            testSpawner.m_requiredGlobalKey = testSpawner.m_blockingGlobalKey = "";
            testSpawner.m_triggerNoise = 0;
            testSpawner.m_triggerDistance = 60;
            var zdo = testSpawner.GetComponent<ZNetView>().GetZDO();
            tick.Invoke(testSpawner, null);
            bool spawned = !zdo.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned).IsNone();
            Check($"{env.GetCurrentEnvironment().m_name} {name} spawned={spawned}", spawned == expected);
            scene.Destroy(testSpawner.gameObject);
        }
        CheckSpawn("Hare", false);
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
        foreach (var name in new[] { "Leech", "Leech_cave", "Neck", "Greyling" }) CheckSpawn(name, false);
        foreach (var name in new[] { "Hare", "Deer", "Deer_White", "Boar", "Boar_piggy" }) CheckSpawn(name, true);
        yield return Shot("ordinary", player.transform.position + Vector3.up * 1.5f, 5, 12);

        var torch = player.GetInventory().GetItem("Torch", -1, true);
        var equipment = AccessTools.Method(typeof(Humanoid), "UpdateEquipment");
        float Burn()
        {
            float before = torch.m_durability;
            equipment.Invoke(player, new object[] { 1f });
            return before - torch.m_durability;
        }
        float Freeze()
        {
            if (!(effects.GetStatusEffect(SEMan.s_statusEffectFreezing) is SE_Stats freezing)) return 0f;
            player.SetHealth(player.GetMaxHealth());
            freezing.UpdateStatusEffect(freezing.m_tickInterval);
            return player.GetMaxHealth() - player.GetHealth();
        }

        player.UnequipItem(cape, false);
        env.SetForceEnvironment("Twilight_Clear");
        Check("Torch in right hand", player.EquipItem(torch, false) && player.RightItem == torch);
        yield return new WaitForSeconds(1);
        Check("Clear with torch", !effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        float normal = Burn();
        env.SetForceEnvironment("Twilight_Snow");
        yield return new WaitForSeconds(1);
        Check("Snow with torch", !effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
        Check("Normal burn", normal > 0 && Mathf.Abs(Burn() - normal) < .001f);
        player.HideHandItems();
        yield return new WaitForSeconds(1);
        Check("Stowed torch", effects.HaveStatusEffect(SEMan.s_statusEffectFreezing) && Burn() == 0);
        player.EquipItem(player.GetInventory().AddItem("Club", 1, 1, 0, 0, "", false), false);
        foreach (var weather in new[] { "Twilight_SnowStorm", severe })
        {
            env.SetForceEnvironment(weather);
            yield return new WaitForSeconds(1);
            float full = Freeze();
            Check("Torch in left hand", player.EquipItem(torch, false) && player.LeftItem == torch);
            yield return new WaitForSeconds(1);
            float half = Freeze();
            Check($"{weather} damage {full} -> {half}", full > 0 && Mathf.Approximately(half, full / 2));
            float fast = Burn();
            Check($"{weather} burn {normal} -> {fast}", Mathf.Abs(fast - 2 * normal) < .001f);
            player.EquipItem(cape, false);
            yield return new WaitForSeconds(1);
            Check($"{weather} cape and torch", !effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
            if (weather == severe)
            {
                torch.m_durability = .001f;
                Burn();
                yield return new WaitForSeconds(1);
                Check("Burnt-out torch", player.LeftItem != torch && effects.HaveStatusEffect(SEMan.s_statusEffectFreezing));
            }
            else player.UnequipItem(torch, false);
            player.UnequipItem(cape, false);
        }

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

    static IEnumerator HatShots(bool walk)
    {
        while (!ZoneSystem.instance.IsZoneLoaded(Point(0, -20))) yield return null;
        var wearers = Wearers.Select((name, i) =>
        {
            var mob = Instantiate(ZNetScene.instance.GetPrefab(name), Point(-14 + 4 * i, -20),
                Quaternion.Euler(0, 180, 0)).GetComponent<Character>();
            mob.GetComponent<BaseAI>().enabled = false;
            return mob;
        }).ToArray();
        if (walk) yield break;
        Hud.instance.m_userHidden = true;
        // Depth of field focuses on the distant backdrop and blurs the close portraits.
        var effects = Utils.GetMainCamera().GetComponent<CameraEffects>();
        effects.enabled = false;
        ((Behaviour)AccessTools.Field(typeof(CameraEffects), "m_dof").GetValue(effects)).enabled = false;
        yield return new WaitForSecondsRealtime(9);
        var hats = wearers.Select(mob => (name: mob.name.Replace("(Clone)", ""),
            count: mob.GetComponentsInChildren<Transform>().Count(t => t.name == "NA_SantaHat(Clone)"))).ToArray();
        File.WriteAllLines(Path.Combine(output, "hats.txt"), hats.Select(h => $"{h.name} {h.count}"));
        if (hats.Any(h => h.count != (h.name.StartsWith("Dverger") ? 1 : 0)))
            File.WriteAllText(Path.Combine(output, "failed"), "Check hats.txt");
        yield return Shot("Hats", Point(0, -20) + Vector3.up, 22, 8);
        foreach (var mob in wearers)
        {
            var name = mob.name.Replace("(Clone)", "");
            foreach (var (view, yaw) in new[] { ("front", 180f), ("side", 90f), ("back", 0f) })
                yield return Shot($"{name}-{view}", Utils.FindChild(mob.GetVisual().transform, "head").position + Vector3.up * .15f, 1.6f, 8, yaw);
        }
    }

    // Every creature in the game in turn, eight to a sheet, front and back.
    static IEnumerator FrostShots()
    {
        // The aspect of the game window. Any other makes the motion blur smear the frame.
        const int width = 640, height = 400, columns = 4, rows = 4;
        var point = Point(32, -32);
        EnvMan.instance.m_debugTime = .5f;
        while (!ZoneSystem.instance.IsZoneLoaded(point)) yield return null;
        Hud.instance.m_userHidden = true;
        var camera = Utils.GetMainCamera();
        GameCamera.instance.enabled = false;
        var effects = camera.GetComponent<CameraEffects>();
        effects.enabled = false;
        ((Behaviour)AccessTools.Field(typeof(CameraEffects), "m_dof").GetValue(effects)).enabled = false;
        yield return new WaitForSecondsRealtime(9);

        var only = Environment.GetEnvironmentVariable("SNOWLAB_MOBS")?.Split(',');
        var prefabs = ZNetScene.instance.m_prefabs.Where(p => p && p.GetComponent<Character>() && !p.GetComponent<Player>() &&
            (only == null || only.Contains(p.name))).OrderBy(p => p.GetComponent<Character>().m_faction).ThenBy(p => p.name).ToArray();
        var rt = new RenderTexture(width, height, 24);
        var sheet = new Texture2D(width * columns, height * rows, TextureFormat.RGB24, false);
        using var report = new StreamWriter(Path.Combine(output, "frost.txt"));
        var problems = new System.Collections.Generic.List<string>();
        for (int i = 0; i < prefabs.Length; i++)
        {
            var mob = Instantiate(prefabs[i], point, Quaternion.Euler(0, 180, 0));
            foreach (var ai in mob.GetComponentsInChildren<BaseAI>()) ai.enabled = false;
            foreach (var body in mob.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
            yield return new WaitForSecondsRealtime(.7f);
            if (!mob) { report.WriteLine($"{prefabs[i].name} vanished"); continue; }

            var character = mob.GetComponent<Character>();
            report.WriteLine($"{i / 8:00}.{i % 8} {prefabs[i].name} {character.m_faction}{(character.m_boss ? " boss" : "")}");
            var bounds = new Bounds(point + Vector3.up, Vector3.zero);
            bool first = true;
            foreach (var part in character.GetVisual().GetComponentsInChildren<Renderer>(true))
            {
                if (!(part is MeshRenderer) && !(part is SkinnedMeshRenderer)) continue;
                var mesh = part is SkinnedMeshRenderer skin ? skin.sharedMesh : part.GetComponent<MeshFilter>()?.sharedMesh;
                var slots = part.sharedMaterials.Select(m => m ? $"{m.name}<{m.shader.name}>q{m.renderQueue}" : "none");
                report.WriteLine($"    {part.GetType().Name} {part.name} on={part.enabled && part.gameObject.activeInHierarchy} sub={(mesh ? mesh!.subMeshCount : 0)} {string.Join(" | ", slots)}");
                if (!part.enabled || !part.gameObject.activeInHierarchy) continue;
                if (first) bounds = part.bounds; else bounds.Encapsulate(part.bounds);
                first = false;
            }
            bool bare = Bare(character);
            int frost = Layers(mob);
            // The Mistile consists of particles alone.
            if (frost > 0 == bare && prefabs[i].name != "Mistile") problems.Add($"{prefabs[i].name} has {frost} frost layers");
            foreach (var effect in character.m_deathEffects.m_effectPrefabs)
            {
                if (!effect.m_prefab || !effect.m_prefab.GetComponent<Ragdoll>()) continue;
                var body = Instantiate(effect.m_prefab, point + Vector3.up * 40, Quaternion.identity);
                // The northern Dvergr shares its ragdoll with the others, so bare mobs prove nothing here.
                if (Layers(body) == 0 && !bare) problems.Add($"{effect.m_prefab.name} of {prefabs[i].name} has no frost");
                ZNetScene.instance.Destroy(body);
            }
            for (int view = 0; view < 2; view++)
            {
                var rotation = Quaternion.Euler(18, view == 0 ? 25 : 205, 0);
                float distance = Mathf.Max(1.2f, bounds.extents.magnitude * 1.75f);
                camera.transform.SetPositionAndRotation(bounds.center - rotation * Vector3.forward * distance, rotation);
                camera.fieldOfView = 54;
                for (int frame = 0; frame < 6; frame++) yield return null;
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                int cell = i % 8 * 2 + view;
                sheet.ReadPixels(new Rect(0, 0, width, height), cell % columns * width, (rows - 1 - cell / columns) * height);
                camera.targetTexture = null;
                RenderTexture.active = null;
            }
            // Stars replace the body material.
            character.SetLevel(3);
            yield return null;
            if (Layers(mob) != frost) problems.Add($"{prefabs[i].name} went from {frost} to {Layers(mob)} frost layers with stars");
            ZNetScene.instance.Destroy(mob);
            if (i % 8 != 7 && i != prefabs.Length - 1) continue;
            File.WriteAllBytes(Path.Combine(output, $"frost-{i / 8:00}.png"), sheet.EncodeToPNG());
            sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
        }
        Destroy(sheet);
        Destroy(rt);
        foreach (var problem in problems) report.WriteLine("PROBLEM " + problem);
        if (problems.Count > 0) File.WriteAllText(Path.Combine(output, "failed"), "Check frost.txt");
    }

    static int Layers(GameObject root) => root.GetComponentsInChildren<Renderer>(true)
        .Sum(r => r.sharedMaterials.Count(m => m && m.shader.name == "NorthAdventures/Frost"));

    static bool Bare(Character mob)
    {
        var name = mob.name.Replace("(Clone)", "");
        return mob.m_faction == Character.Faction.DeepNorth || mob.m_faction == Character.Faction.TrainingDummy ||
            name.IndexOf("aspect", StringComparison.OrdinalIgnoreCase) >= 0 || Natives.Contains(name);
    }

    static IEnumerator LanternCheck(bool walk)
    {
        const string name = "NA_BossLantern";
        var player = Player.m_localPlayer;
        var zones = ZoneSystem.instance;
        string report = Path.Combine(output, "lantern.txt");
        File.WriteAllText(report, "");
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        Light? Beam() => player.GetComponentsInChildren<Light>().FirstOrDefault(l => l.name == "NA_BossBeam");
        IEnumerator Aims(string what, string location)
        {
            // The beam turns after the lantern has swung, at the end of the frame.
            yield return new WaitForEndOfFrame();
            var beam = Beam();
            float error = 180;
            if (beam && beam!.enabled && zones.FindClosestLocation(location, Vector3.zero, out var place))
            {
                Vector3 way = place.m_position - beam.transform.position, ahead = beam.transform.forward;
                way.y = ahead.y = 0;
                error = Vector3.Angle(way, ahead);
            }
            Check($"{what}, {location}, error {error:0.0} degrees", error < 1);
        }

        var lantern = player.GetInventory().GetAllItems().FirstOrDefault(i => i.m_dropPrefab && i.m_dropPrefab.name == name);
        Check("Starter kit", lantern != null);
        var recipe = ObjectDB.instance.m_recipes.FirstOrDefault(r => r && r.m_item && r.m_item.name == name);
        Check("Recipe without a station", recipe && !recipe!.m_craftingStation && recipe.m_resources.Length == 2);
        // The game's own Update tries to bring the minimap back on every frame.
        yield return new WaitForSeconds(3);
        var map = Minimap.instance;
        Check("Map hidden", zones.GetGlobalKey(GlobalKeys.NoMap) && map.m_mode == Minimap.MapMode.None);
        map.SetMapMode(Minimap.MapMode.Large);
        Check("Map cannot be opened", !map.m_largeRoot.activeInHierarchy && !map.m_smallRoot.activeInHierarchy);

        player.EquipItem(lantern, false);
        if (walk) yield break;
        // Away from the starting stones, which block the view from the side.
        while (!player.TeleportTo(Point(32, -32) + Vector3.up, Quaternion.identity, true)) yield return null;
        while (player.IsTeleporting()) yield return null;
        yield return new WaitForSeconds(3);
        yield return Aims("First boss", "Eikthyrnir");
        zones.FindClosestLocation("Eikthyrnir", Vector3.zero, out var first);
        float yaw = Quaternion.LookRotation(first.m_position - player.transform.position).eulerAngles.y;
        Hud.instance.m_userHidden = true;
        foreach (var (time, hour) in new[] { ("night", 0f), ("day", .39f) })
        {
            EnvMan.instance.m_debugTime = hour;
            // The camera exposure adapts slowly to the new light.
            yield return new WaitForSeconds(12);
            var eyes = player.transform.position + Vector3.up * 1.5f;
            yield return Shot("Lantern-" + time, eyes, 6, 14, yaw + 25);
            yield return Shot("Lantern-side-" + time, eyes, 9, 14, yaw + 90);
            yield return Shot("Lantern-front-" + time, eyes, 9, 14, yaw + 205);
        }
        Check("Beam casts shadows", Beam() is Light lit && lit.shadows != LightShadows.None);

        EnvMan.instance.m_debugTime = 0;
        var visual = player.GetComponent<VisEquipment>();
        foreach (var (pose, extra, run) in new[] { ("Standing", "", false), ("Running", "", true),
            ("Shield", "ShieldWood", true), ("Sword", "SwordBronze", true) })
        {
            while (!player.TeleportTo(Point(10, -60) + Vector3.up, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting()) yield return null;
            player.UnequipAllItems();
            player.EquipItem(lantern, false);
            if (extra != "")
            {
                player.GetInventory().AddItem(ObjectDB.instance.GetItemPrefab(extra), 1);
                player.EquipItem(player.GetInventory().GetAllItems().First(i => i.m_dropPrefab.name == extra), false);
            }
            player.SetLookDir(Vector3.right);
            steering = run ? Vector3.forward : Vector3.zero;
            sprinting = run;
            var hand = extra == "SwordBronze" ? visual.m_leftHand : visual.m_rightHand;
            float lowest = float.MaxValue, tilt = 0, start = Time.time;
            while (Time.time < start + 4)
            {
                // The game stops animating a player who is out of the picture.
                Aim(player.transform.position + Vector3.up * 1.1f, 3.2f, 6, 60);
                yield return new WaitForEndOfFrame();
                if (Time.time < start + 2) continue;
                lowest = Mathf.Min(lowest, hand.position.y - player.transform.position.y);
                tilt = Mathf.Max(tilt, Vector3.Angle(Beam()!.transform.parent.forward, Vector3.up));
            }
            Check($"{pose}, lowest hand {lowest:0.00} m, largest tilt {tilt:0} degrees",
                Beam()!.transform.IsChildOf(hand) && lowest > 1.4f && tilt < 45);
            yield return Shot("Lantern-hand-" + pose, Vector3.up * 1.1f, 3.2f, 6, 60, player.transform);
        }
        steering = null;
        player.UnequipAllItems();
        player.EquipItem(lantern, false);
        GameCamera.instance.enabled = true;
        player.SetLookDir(-player.GetLookDir());
        player.transform.rotation *= Quaternion.Euler(0, 180, 0);
        yield return new WaitForSeconds(1);
        yield return Aims("After turning around", "Eikthyrnir");
        AccessTools.Method(typeof(Humanoid), "HideHandItems").Invoke(player, new object[] { false, true });
        yield return new WaitForSeconds(2);
        yield return Aims("On the back", "Eikthyrnir");
        yield return Shot("Lantern-hand-Back", player.transform.position + Vector3.up * 1.1f, 3.2f, 6, player.transform.eulerAngles.y + 40);

        string[] keys = { "defeated_eikthyr", "defeated_gdking", "defeated_bonemass", "defeated_dragon",
            "defeated_goblinking", "defeated_queen", "defeated_fader", "defeated_frozenking_p3" };
        string[] next = { "GDKing", "Bonemass", "Dragonqueen", "GoblinKing", "Mistlands_DvergrBossEntrance1",
            "FaderLocation", "DN_Bossroom" };
        for (int i = 0; i < keys.Length; i++)
        {
            zones.SetGlobalKey(keys[i]);
            yield return new WaitForSeconds(3);
            if (i < next.Length) yield return Aims("After " + keys[i], next[i]);
            else Check("No beam after the last boss", Beam() is Light off && !off.enabled);
        }
        yield return Shot("Lantern-off-day", player.transform.position + Vector3.up * 1.5f, 6, 14, yaw + 25);
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check lantern.txt");
    }

    // Level ground, a 25 degree climb of 100 m, a flat top, the same slope down and a level run-out.
    static float SledHill(float z) => 42 + 46.63f * Mathf.Clamp01((z - 60) / 100) - 46.63f * Mathf.Clamp01((z - 185) / 100);

    static Vector3? steering;
    static bool sprinting, shooting;

    // The game reads the keyboard on every physics step, so test input has to replace it here.
    [HarmonyPrefix, HarmonyPatch(typeof(Player), nameof(Player.SetControls)), HarmonyPriority(Priority.First)]
    static void Drive(Player __instance, ref Vector3 movedir, ref bool run, ref bool attack)
    {
        if (steering == null || __instance != Player.m_localPlayer) return;
        movedir = steering.Value;
        run = sprinting;
        attack |= shooting;
        // Otherwise the speeds would show when the stamina ran out.
        __instance.AddStamina(100);
    }

    static IEnumerator SledCheck(bool walk)
    {
        const string name = "NA_Sled";
        var player = Player.m_localPlayer;
        string report = Path.Combine(output, "sled.txt");
        Raven.m_tutorialsEnabled = false;
        File.WriteAllText(report, "");
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        Vector3 Ground(float x, float z) => new Vector3(x, SledHill(z), z);
        IEnumerator MoveTo(Vector3 point)
        {
            while (!player.TeleportTo(point + Vector3.up * .5f, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting()) yield return null;
            while (!ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
            player.SetLookDir(Vector3.forward);
            yield return new WaitForSeconds(1);
        }
        GameObject Build(Vector3 point)
        {
            var made = Instantiate(ZNetScene.instance.GetPrefab(name), point, Quaternion.identity);
            made.GetComponent<Piece>().SetCreator(player.GetPlayerID(), default);
            return made;
        }

        if (Impacts)
        {
            yield return MoveTo(Ground(0, 10));
            var scene = ZNetScene.instance;
            var parked = Build(Ground(5, 16) + Vector3.up * .2f).GetComponent<Rigidbody>();
            yield return new WaitForSeconds(2);
            var origin = parked.position;
            var hit = new HitData { m_point = origin + Vector3.up, m_dir = Vector3.forward, m_pushForce = 50 };
            hit.m_damage.m_blunt = 40;
            var wear = parked.GetComponent<WearNTear>();
            wear.Damage(hit);
            yield return new WaitForSeconds(.5f);
            float hp = parked.GetComponent<ZNetView>().GetZDO().GetFloat(ZDOVars.s_health, wear.m_health);
            Check($"Parked sled took a hit, {hp:0} HP left", hp > 0 && hp < wear.m_health &&
                Vector3.Distance(origin, parked.position) < .1f);
            // A velocity change from another script can bypass the increased mass.
            parked.linearVelocity = Vector3.forward * 12;
            yield return new WaitForSeconds(1);
            Check("A kick cannot launch a parked sled", Vector3.Distance(origin, parked.position) < .1f &&
                parked.linearVelocity.magnitude < .1f);
            foreach (var (obstacle, x, speed) in new[] {
                ("Bush01_deepnorth", -50, 7), ("Beech_small1", -40, 7), ("SnowFirTree_small", -30, 11),
                ("LingonberryBush", -20, 7), ("SnowFirTree", -10, 20), ("rock1_mountain", 0, 22),
                ("Troll", 20, 16), ("Beech1", 30, 10), ("rock1_mountain_frac", 40, 22) })
            {
                bool rock = obstacle.StartsWith("rock");
                var at = Ground(x, rock ? 43 : 28);
                // The young fir's short trunk can pass between the runners under the deck.
                // Line it up with the right runner to test an actual collision.
                if (obstacle == "SnowFirTree_small") at.x += .8f;
                var target = Instantiate(scene.GetPrefab(obstacle), at, Quaternion.identity);
                if (target.TryGetComponent<BaseAI>(out var ai)) ai.enabled = false;
                yield return new WaitForSeconds(.45f);
                var mob = target.GetComponent<Character>();
                float health = mob ? mob.GetHealth() : 0;
                // Launch before the first physics step. A resting sled resists kicks.
                var ram = Build(Ground(x, 20) + Vector3.up * .1f).GetComponent<Rigidbody>();
                ram.linearVelocity = Vector3.forward * speed;
                yield return new WaitForSeconds((rock ? 24f : 8f) / speed + .35f);
                string label = $"{obstacle} launched at {speed} m/s";
                if (rock)
                {
                    int total = scene.GetPrefab("rock1_mountain_frac").GetComponentsInChildren<Collider>().Length;
                    var split = FindObjectsByType<MineRock5>(FindObjectsSortMode.None)
                        .FirstOrDefault(r => Vector3.Distance(r.transform.position, at) < 1);
                    int left = split ? split!.GetComponentsInChildren<Collider>().Length : 0;
                    Check($"{label}, {left}/{total} sections left", left > 0 && left < total);
                }
                else if (obstacle == "Troll")
                {
                    // Both runners touch the troll. Its blunt resistance halves a single hit.
                    float loss = mob ? health - mob.GetHealth() : health;
                    Check($"{label}, lost {loss:0} HP", loss > 40 && loss < 70);
                }
                else if (obstacle == "Beech1")
                {
                    float left = target ? target.GetComponent<ZNetView>().GetZDO().GetFloat(ZDOVars.s_health) : 0;
                    Check($"{label}, {left:0} HP left", left > 0 && left < 80);
                }
                else Check(label, !target && (obstacle == "SnowFirTree" || ram.position.z > at.z));
            }
            if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check sled.txt");
            yield break;
        }

        void Place(Rigidbody target, Vector3 point, float pitch)
        {
            // A sled that was left behind has no owner, and its old position would win.
            target.GetComponent<ZNetView>().ClaimOwnership();
            target.GetComponent<ZSyncTransform>().SyncNow();
            var rotation = Quaternion.Euler(pitch, 0, 0);
            target.transform.SetPositionAndRotation(point, rotation);
            target.position = point;
            target.rotation = rotation;
            target.linearVelocity = target.angularVelocity = Vector3.zero;
        }

        var table = ObjectDB.instance.GetItemPrefab("Hammer").GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces;
        var piece = table.m_pieces.FirstOrDefault(p => p.name == name)?.GetComponent<Piece>();
        Check("Recipe " + (piece ? string.Join(", ", piece!.m_resources.Select(q => $"{q.m_amount} {q.m_resItem.name}")) : "missing"),
            piece && piece!.m_enabled && piece.m_icon && piece.m_resources.Length == 3);
        if (piece == null || !piece.m_icon)
        {
            File.WriteAllText(Path.Combine(output, "failed"), "Missing sled recipe or icon");
            yield break;
        }
        if (walk)
        {
            yield return MoveTo(Ground(0, 172));
            Build(Ground(0, 176) + Vector3.up * .2f);
            yield break;
        }

        // Builds with the hammer, the way a player would. The game allows it only on a cleared spot.
        AccessTools.Field(typeof(Player), "m_noPlacementCost").SetValue(player, true);
        player.EquipItem(player.GetInventory().AddItem("Hammer", 1, 1, 0, 0, "", false), false);
        yield return new WaitForSeconds(1);
        // The recipe is unknown to a new character, so refresh the list with free building on.
        AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList").Invoke(player, null);
        if (Environment.GetEnvironmentVariable("SNOWLAB_KITCHEN") == "1")
        {
            yield return MoveTo(Ground(0, 415));
            var trailer = Build(Ground(0, 413) + Vector3.up * .1f);
            var hitch = trailer.GetComponent<Vagon>();
            var chassis = trailer.GetComponent<Rigidbody>();
            yield return new WaitForSeconds(1);
            hitch.Interact(player, false, false);
            yield return new WaitForSeconds(.5f);
            chassis.AddForceAtPosition(Vector3.right * 90, chassis.worldCenterOfMass + Vector3.forward, ForceMode.Impulse);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Check($"Towed side impact {chassis.linearVelocity.x:0.00} m/s", Mathf.Abs(chassis.linearVelocity.x) < 2 && hitch.IsAttached(player));
            hitch.Interact(player, false, false);
            yield return new WaitForSeconds(.5f);
            ZNetScene.instance.Destroy(trailer);
            var rig = Build(Ground(0, 420) + Vector3.up * .15f);
            var view = rig.GetComponent<ZNetView>();
            var data = view.GetZDO();
            yield return new WaitForSeconds(2);
            var camera = GameCamera.instance;
            camera.enabled = false;
            camera.transform.position = Ground(0, 413) + Vector3.up * 3;
            camera.transform.LookAt(rig.transform.TransformPoint(0, 1, -2));
            bool Install(string module)
            {
                var upgrade = table.m_pieces.First(p => p.name == name + module).GetComponent<Piece>();
                var meshes = upgrade.GetComponentsInChildren<MeshFilter>(true);
                var actual = rig.transform.Find("visual/" + upgrade.name).GetComponent<MeshFilter>();
                Check(module + " preview contains only the module mesh",
                    meshes.Length == 1 && meshes[0].sharedMesh == actual.sharedMesh && !upgrade.GetComponent<Collider>());
                if (!player.InPlaceMode())
                {
                    player.EquipItem(player.GetInventory().GetItem("Hammer", -1, true), false);
                    AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList").Invoke(player, null);
                }
                player.SetSelectedPiece(upgrade);
                AccessTools.Method(typeof(Player), "UpdatePlacementGhost").Invoke(player, new object[] { false });
                var preview = (GameObject)AccessTools.Field(typeof(Player), "m_placementGhost").GetValue(player);
                if (preview && preview.activeSelf)
                    Check(module + " follows sled", Vector3.Distance(preview.transform.position, rig.transform.position) < .05f);
                return player.TryPlacePiece(upgrade);
            }
            Check("Cauldron requires stove", !Install("Pot"));
            Check("Workbench fits once without a stove", Install("Workbench") && !Install("Workbench"));
            Check("Stove attaches only once", Install("Stove") && !Install("Stove"));
            Check("Shelf attaches independently", Install("Bunk"));
            if (!data.GetBool("NA_SledStove") || data.GetLong("NA_SledBunk") == 0)
            {
                File.WriteAllText(Path.Combine(output, "failed"), "Check sled.txt");
                yield break;
            }
            var station = rig.GetComponents<CraftingStation>().Single(s => s.m_craftingSkill == Skills.SkillType.Cooking);
            var recipes = new List<Recipe>();
            int Menu()
            {
                player.SetCraftingStation(station);
                player.GetAvailableRecipes(ref recipes);
                player.SetCraftingStation(null);
                return recipes.Count;
            }
            int baseCount = Menu();
            Check($"Grill has {baseCount} dishes", baseCount >= 15 && recipes.All(r=>r.name.StartsWith("NA_Roast")));
            bool potAdded = Install("Pot");
            int potCount = Menu();
            Check($"Food cauldron expands list to {potCount}", potAdded && potCount > baseCount);
            bool meadAdded = Install("Mead");
            int all = Menu();
            Check($"Mead ketill expands list to {all}", meadAdded && all > potCount);
            var planks = rig.transform.Find("visual/NA_SledWood").GetComponent<MeshRenderer>().sharedMaterial.mainTexture;
            foreach (string module in new[] { "Stove", "Bunk", "Mead", "Workbench" })
            {
                var used = rig.transform.Find("visual/" + name + module).GetComponent<MeshRenderer>().sharedMaterials;
                Check(module + " wood matches the sled", used.Length == 2 && planks.name == "Cart_d" && used.Any(m => m.mainTexture == planks));
            }
            player.UnequipItem(player.GetInventory().GetAllItems().First(i => i.m_dropPrefab.name == "Hammer"), false);
            AccessTools.Field(typeof(Player), "m_noPlacementCost").SetValue(player, false);
            var cargo = rig.GetComponent<Vagon>().m_container.GetInventory();
            for (int i = 0; i < 30; i++) cargo.AddItem("Iron", 30, 1, 0, 0, "", false);
            Interactable Action(string part) => rig.transform.Find(part).GetComponent<Interactable>();
            var oven = Action("NA_SledStove");
            var fuel = Action("Fuel");
            var shelf = Action("NA_SledBunk");
            var barrel = Action("NA_SledMead");
            var inventory = player.GetInventory();
            // Use the player's own targeting so the camera can look past the player at the rear rail.
            var findHover = AccessTools.Method(typeof(Player), "FindHoverObject");
            Interactable? AimAt(Vector3 from, Vector3 to)
            {
                camera.transform.position = rig.transform.TransformPoint(from);
                camera.transform.LookAt(rig.transform.TransformPoint(to));
                var hits = new object[2];
                findHover.Invoke(player, hits);
                return (hits[0] as GameObject)?.GetComponentInParent<Interactable>();
            }
            var rear = new Vector3(.65f, 2.2f, -5);
            var tabletop = AimAt(rear, new Vector3(0, 1.1f, -3.2f));
            Check("Rear aim reaches tabletop", tabletop == Action("NA_SledWorkbench"));
            Check("Rear aim reaches firebox above workbench", AimAt(rear, new Vector3(-.51f, 1.77f, -2.8f)) == fuel);
            foreach (int side in new[] { -1, 1 })
                Check($"Cargo accessible on side {side}", AimAt(new Vector3(3 * side, 1.7f, -2),
                    new Vector3(side, 1, -2)) is Container);
            var bow = ObjectDB.instance.m_recipes.First(r => r.m_enabled && r.m_item && r.m_item.name == "Bow");
            foreach (var cost in bow.m_resources) inventory.AddItem(cost.m_resItem.name, cost.m_amount, 1, 0, 0, "", false);
            AccessTools.Method(typeof(Player), "AddKnownRecipe").Invoke(player, new object[] { bow });
            tabletop?.Interact(player, false, false);
            yield return new WaitForSeconds(.5f);
            var bench = player.GetCurrentCraftingStation();
            Check("Rear workbench opens outdoors", bench && bench != station && InventoryGui.IsVisible() &&
                CraftingStation.HaveBuildStationInRange(bow.m_craftingStation.m_name, player.transform.position) == bench);
            var benchRecipes = new List<Recipe>();
            player.GetAvailableRecipes(ref benchRecipes);
            Check("Workbench menu includes bow and excludes grill", benchRecipes.Contains(bow) &&
                !benchRecipes.Any(r => r.name.StartsWith("NA_Roast")));
            AccessTools.Field(typeof(InventoryGui), "m_craftRecipe").SetValue(InventoryGui.instance, bow);
            AccessTools.Method(typeof(InventoryGui), "DoCrafting").Invoke(InventoryGui.instance, new object[] { player });
            var crafted = inventory.GetItem("Bow", -1, true);
            Check("Crafted a bow at the workbench", crafted != null);
            if (crafted != null)
            {
                crafted.m_durability = 1;
                AccessTools.Method(typeof(InventoryGui), "RepairOneItem").Invoke(InventoryGui.instance, null);
                Check("Workbench repaired the bow", crafted.m_durability == crafted.GetMaxDurability());
            }
            InventoryGui.instance.Hide();
            player.SetCraftingStation(null);
            int beforeWood = inventory.CountItems("$item_wood");
            inventory.AddItem("Wood", 21, 1, 0, 0, "", false);
            for (int i = 0; i < 21; i++) fuel.Interact(player, false, false);
            yield return new WaitForSeconds(1);
            Check("20 wood capacity", inventory.CountItems("$item_wood") == beforeWood + 1 && ((Hoverable)fuel).GetHoverText().Contains("20/20"));
            Check("Heat reaches the shelf", EffectArea.IsPointInsideArea(rig.transform.Find("NA_SledBunk").position, EffectArea.Type.Heat));
            const string flamePath = "visual/NA_SledEmbers/Stove flame";
            var flame = rig.transform.Find(flamePath);
            Check("Lit firebox has an animated flame", flame && flame.gameObject.activeInHierarchy &&
                flame.GetComponent<MeshRenderer>().sharedMaterial.shader.isSupported && !flame.GetComponent<Collider>());
            player.transform.position = rig.transform.TransformPoint(-1.6f, .1f, -3.8f);
            yield return Shot("Workbench", rig.transform.TransformPoint(0, 1.42f, -2.95f), 2.7f, 28, -26);
            yield return Shot("Firebox", rig.transform.TransformPoint(-.51f, 1.96f, -2.68f), 1.15f, 3);
            yield return new WaitForSeconds(.3f);
            Save("Firebox-later");
            yield return Shot("Firebox-side", rig.transform.TransformPoint(-.51f, 2.03f, -2.68f), 1.55f, 10, 28);
            var raw = inventory.AddItem("RawMeat", 2, 1, 0, 0, "", false);
            Check("Grill accepts raw meat", oven.UseItem(player, raw) && data.GetString("NA_Grill0") == "RawMeat");
            var conversion = ZNetScene.instance.GetPrefab("fermenter").GetComponent<Fermenter>().m_conversion.First();
            var mash = inventory.AddItem(conversion.m_from.name, 1, 1, 0, 0, "", false);
            Check("Barrel starts fermenting", barrel.UseItem(player, mash) && data.GetString("NA_Brew") == conversion.m_from.name);
            data.Set("NA_BrewReady", ZNet.instance.GetTime().Ticks - 1);
            barrel.Interact(player, false, false);
            Check("Barrel dispenses batch", data.GetString("NA_Brew") == "");
            camera.enabled = true;
            yield return new WaitForSeconds(3);
            oven.Interact(player, false, false);
            yield return new WaitForSeconds(1);
            Check("Vanilla crafting window", player.GetCurrentCraftingStation() == station && InventoryGui.IsVisible());
            yield return new WaitForEndOfFrame();
            var menuShot = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            menuShot.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            File.WriteAllBytes(Path.Combine(output, "StoveMenu.png"), menuShot.EncodeToPNG());
            Destroy(menuShot);
            var roast = recipes.First(r=>r.name == "NA_Roast_RawMeat");
            AccessTools.Field(typeof(InventoryGui), "m_craftRecipe").SetValue(InventoryGui.instance, roast);
            AccessTools.Method(typeof(InventoryGui), "DoCrafting").Invoke(InventoryGui.instance, new object[]{player});
            Check("Craft button fills second slot", data.GetString("NA_Grill1") == "RawMeat" && inventory.GetItem("RawMeat", -1, true) == null);
            foreach (string source in new[] { "piece_cauldron", "piece_MeadCauldron" })
            {
                var sample = ObjectDB.instance.m_recipes.First(r => r.m_enabled && r.m_craftingStation && r.m_craftingStation.name == source &&
                    r.m_item && r.m_resources.Length > 0 && !r.m_requireOnlyOneIngredient);
                var dish = recipes.First(r => r.m_item == sample.m_item && !r.name.StartsWith("NA_Roast"));
                foreach (var cost in dish.m_resources) inventory.AddItem(cost.m_resItem.name, cost.m_amount, 1, 0, 0, "", false);
                int prior = inventory.CountItems(dish.m_item.m_itemData.m_shared.m_name);
                AccessTools.Field(typeof(InventoryGui), "m_craftRecipe").SetValue(InventoryGui.instance, dish);
                AccessTools.Method(typeof(InventoryGui), "DoCrafting").Invoke(InventoryGui.instance, new object[]{player});
                Check("Vanilla crafting produced " + dish.m_item.name, inventory.CountItems(dish.m_item.m_itemData.m_shared.m_name) > prior);
            }
            InventoryGui.instance.Hide();
            player.SetCraftingStation(null);
            yield return Shot("Kitchen", rig.transform.position + Vector3.up * 1.4f, 6, 25, 32);
            yield return Shot("Shelf", rig.transform.position + Vector3.up * 1.4f, 6, 32, -40);
            camera.enabled = true;
            var grillTime = ZNetScene.instance.GetPrefab("piece_cookingstation_iron").GetComponent<CookingStation>()
                .m_conversion.First(c => c.m_from.name == "RawMeat").m_cookTime;
            data.Set("NA_Grill0Start", -TimeSpan.FromSeconds(grillTime + 1).Ticks);
            oven.Interact(player, false, false);
            Check("Collect cooked meat", data.GetString("NA_Grill0") == "");
            shelf.Interact(player, false, false);
            var profile = Game.instance.GetPlayerProfile();
            var original = profile.GetCustomSpawnPoint();
            Check("Shelf sets spawn", profile.HaveCustomSpawnPoint() && Vector3.Distance(original, rig.transform.position) < 3);
            player.m_wakeupTime = -100;
            EnvMan.instance.m_debugTime = .9f;
            yield return new WaitForSeconds(1);
            shelf.Interact(player, false, false);
            Check($"Sleep on shelf, bedtime {EnvMan.CanSleep()}", player.InBed() && player.IsAttached() && rig.GetComponent<Vagon>().InUse());
            player.AttachStop();
            EnvMan.instance.m_debugTime = .39f;
            yield return new WaitForSeconds(1);
            Place(rig.GetComponent<Rigidbody>(), Ground(15, 421) + Vector3.up * .1f, 0);
            yield return new WaitForSeconds(2);
            Check("Spawn moves with sled", Vector3.Distance(profile.GetCustomSpawnPoint(), original) > 10);
            yield return MoveTo(Ground(0, 30));
            Check("Sled unloaded", !rig);
            // Simulate another player taking the sled to a different sector after it left our scene.
            data.SetPosition(Ground(145, 421));
            Game.instance.RequestRespawn(0, true);
            yield return new WaitForSeconds(1);
            while (!Player.m_localPlayer || Game.instance.WaitingForRespawn()) yield return null;
            var at = Player.m_localPlayer.transform.position;
            Check($"Respawn by unloaded sled {at}", Vector3.Distance(at, Ground(145, 421)) < 5);
            var returned = FindObjectsByType<Vagon>(FindObjectsSortMode.None).FirstOrDefault(v => v.name.StartsWith(name));
            if (returned)
            {
                var restored = returned!.GetComponent<ZNetView>().GetZDO();
                Check("Modules and fuel survived unloading", restored.GetBool("NA_SledPot") && restored.GetBool("NA_SledMead") &&
                    restored.GetBool("NA_SledWorkbench") && returned.transform.Find("NA_SledWorkbench").gameObject.activeInHierarchy &&
                    restored.GetLong("NA_FireEnd") > ZNet.instance.GetTime().Ticks && returned.m_container.GetInventory().CountItems("$item_iron") == 900);
                restored.Set("NA_FireEnd", ZNet.instance.GetTime().Ticks - 1);
                yield return new WaitForSeconds(1);
                Check("No heat when empty", !EffectArea.IsPointInsideArea(returned.transform.position, EffectArea.Type.Heat));
                Check("Empty stove extinguishes flame", !returned.transform.Find(flamePath).gameObject.activeInHierarchy);
                returned.Interact(Player.m_localPlayer, false, true);
                yield return new WaitForSeconds(1);
                Check("Dismantling clears checkpoint", !returned && !profile.HaveCustomSpawnPoint());
            }
            if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check sled.txt");
            yield break;
        }
        AccessTools.Field(typeof(Player), "m_lookPitch").SetValue(player, 35);
        yield return MoveTo(Ground(0, 420));
        player.SetSelectedPiece(piece);
        yield return new WaitForSeconds(1);
        string Spot()
        {
            AccessTools.Method(typeof(Player), "UpdatePlacementGhost").Invoke(player, new object[] { false });
            var ghost = (GameObject)AccessTools.Field(typeof(Player), "m_placementGhost").GetValue(player);
            var at = ghost ? ghost.transform.position : Vector3.zero;
            return $"{AccessTools.Field(typeof(Player), "m_placementStatus").GetValue(player)}, ghost {Vector3.Distance(at, player.transform.position):0.0} m away, " +
                $"snow mask {Heightmap.FindHeightmap(at)?.GetCultivationMask(at) ?? -1:0.00}";
        }
        Check($"Hammer refuses deep snow ({Spot()})", !player.TryPlacePiece(piece));
        // Treading only packs the snow, so look for a natural gap between the drifts.
        float Snow(Vector3 p) => Heightmap.FindHeightmap(p)?.GetCultivationMask(p) ?? 1;
        var gap = Enumerable.Range(0, 6000).Select(i => Ground(i % 100 - 50, 380 + i / 100))
            .FirstOrDefault(p => Enumerable.Range(0, 25).All(i => Snow(p + new Vector3(i % 5 - 2, 0, i / 5 - 2)) < .05f));
        yield return MoveTo(gap - Vector3.forward * 3);
        string clear = Spot();
        bool placed = player.TryPlacePiece(piece);
        yield return new WaitForSeconds(1);
        var hammered = FindObjectsByType<Vagon>(FindObjectsSortMode.None)
            .FirstOrDefault(v => v.name.StartsWith(name) && v.TryGetComponent<ZNetView>(out var net) && net.IsValid());
        Check($"Hammer builds on a clear spot ({clear})", placed && hammered);
        if (hammered)
        {
            yield return Shot("Placed", hammered!.transform.position + Vector3.up * .9f, 8, 24, 215);
            GameCamera.instance.enabled = true;
            ZNetScene.instance.Destroy(hammered.gameObject);
        }
        player.UnequipItem(player.GetInventory().GetAllItems().First(i => i.m_dropPrefab.name == "Hammer"), false);
        AccessTools.Field(typeof(Player), "m_noPlacementCost").SetValue(player, false);
        var icon = piece.m_icon.texture;
        File.WriteAllBytes(Path.Combine(output, "Icon.png"), icon.EncodeToPNG());

        // The clear spot can be too far away, and the game unloads whatever is out of range.
        yield return MoveTo(Ground(0, 14));
        var sled = Build(Ground(0, 24) + Vector3.up * .2f);
        var body = sled.GetComponent<Rigidbody>();
        var vagon = sled.GetComponent<Vagon>();
        yield return new WaitForSeconds(3);
        Check($"Holds {vagon.m_container.m_width} x {vagon.m_container.m_height} stacks and has {sled.GetComponent<WearNTear>().m_health:0} health",
            vagon.m_container.GetInventory().GetEmptySlots() == 30 && sled.GetComponent<WearNTear>().m_health == 1000);
        Check($"Rests on the ground at {sled.transform.position.y - 42:0.00} m", Mathf.Abs(sled.transform.position.y - 42) < .1f);
        var targetPiece = sled.GetComponent<Piece>();
        Check("Mobs ignore the sled as a building", !targetPiece.IsPriorityTarget() && !targetPiece.IsRandomTarget());
        // The snow shader can replace the material on a live piece but keeps its wood texture.
        var wood = sled.transform.Find("visual/NA_SledWood")?.GetComponent<MeshRenderer>().sharedMaterial;
        var cart = ZNetScene.instance.GetPrefab("Cart").GetComponentsInChildren<MeshRenderer>(true)
            .Select(r => r.sharedMaterial).FirstOrDefault(m => m && m.name == "Cart_mat");
        Check($"Cart wood ({wood?.name}, {wood?.mainTexture?.name})",
            cart && cart.mainTexture && wood && wood!.mainTexture == cart.mainTexture);
        int VisibleCrates() => vagon.m_loadVis.Count(load => load.m_gameobject.activeSelf);
        Check("Empty cargo bed", vagon.m_loadVis.Count == 4 && VisibleCrates() == 0);
        var parkedAt = body.position;
        body.AddForceAtPosition(Vector3.forward * 300, body.worldCenterOfMass + Vector3.right, ForceMode.Impulse);
        yield return new WaitForSeconds(1);
        float shift = Vector3.Distance(body.position, parkedAt);
        Check($"Parked sled moved {shift:0.000} m after a push", shift < .1f && body.linearVelocity.magnitude < .1f);

        int mask = (int)AccessTools.Field(typeof(Player), "m_interactMask").GetValue(player);
        foreach (var (part, z, wanted) in new[] { ("bow", 2f, typeof(Vagon)), ("seat", .6f, typeof(Component)), ("cargo", -1.4f, typeof(Container)) })
        {
            Physics.Raycast(sled.transform.TransformPoint(4, 1.9f, z), sled.transform.TransformDirection(-3, -.8f, 0), out var hit, 10, mask);
            var target = hit.collider ? hit.collider.GetComponentInParent<Interactable>() : null;
            string text = (target as Hoverable)?.GetHoverText().Replace("\n", " | ") ?? "nothing";
            Check($"Aim at the {part}: {text}", target != null && wanted.IsInstanceOfType(target) &&
                (part != "seat" || target.GetType().Name == "SledSeat"));
        }
        Hud.instance.m_userHidden = true;
        // Depth of field focuses on the distant backdrop and blurs the sled.
        var effects = Utils.GetMainCamera().GetComponent<CameraEffects>();
        effects.enabled = false;
        ((Behaviour)AccessTools.Field(typeof(CameraEffects), "m_dof").GetValue(effects)).enabled = false;
        foreach (var (view, yaw) in new[] { ("front", 215f), ("side", 270f), ("back", 35f) })
            yield return Shot("Sled-" + view, sled.transform.position + Vector3.up * .9f, 5.3f, 23, yaw);
        GameCamera.instance.enabled = true;

        float[] tow = new float[2], climb = new float[2];
        sprinting = true;
        yield return MoveTo(Ground(8, 80));
        steering = Vector3.forward;
        yield return new WaitForSeconds(1.5f);
        float start = player.transform.position.z;
        yield return new WaitForSeconds(3);
        File.AppendAllText(report, $"The player alone climbs at {(player.transform.position.z - start) / 3:0.0} m/s\n");
        for (int load = 0; load < 2; load++)
        {
            if (load == 1)
            {
                var storage = vagon.m_container.GetInventory();
                storage.AddItem("Iron", 30, 1, 0, 0, "", false);
                yield return new WaitForSeconds(3.2f);
                Check("One stack shows one crate", VisibleCrates() == 1);
                for (int i = 1; i < 30; i++) storage.AddItem("Iron", 30, 1, 0, 0, "", false);
                yield return new WaitForSeconds(6);
                Check("Full load shows four crates and one inventory",
                    VisibleCrates() == 4 && sled.GetComponentsInChildren<Container>(true).Length == 1);
                yield return Shot("Cargo", sled.transform.position + Vector3.up * .9f, 5.5f, 36, 40);
                GameCamera.instance.enabled = true;
                yield return MoveTo(sled.transform.position + sled.transform.right * 2.2f);
                vagon.m_container.Interact(player, false, false);
                yield return new WaitForSeconds(2);
                yield return new WaitForEndOfFrame();
                // The other shots render only the camera, which leaves out the interface.
                var screen = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                screen.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                File.WriteAllBytes(Path.Combine(output, "Storage.png"), screen.EncodeToPNG());
                Destroy(screen);
                Check("Storage stays open beside the sled", InventoryGui.IsVisible() && InventoryGui.instance.IsContainerOpen());
                InventoryGui.instance.Hide();
                yield return new WaitForSeconds(1);
            }
            steering = Vector3.zero;
            yield return MoveTo(Ground(0, 26));
            Place(body, Ground(0, 24) + Vector3.up * .1f, 0);
            yield return new WaitForSeconds(1);
            vagon.Interact(player, false, false);
            yield return new WaitForSeconds(.5f);
            Check("Attached to the player", vagon.IsAttached(player));
            steering = Vector3.forward;
            yield return new WaitForSeconds(2);
            float from = player.transform.position.z;
            yield return new WaitForSeconds(2);
            tow[load] = (player.transform.position.z - from) / 2;
            for (float t = 0; t < 20 && player.transform.position.z < 85; t += Time.deltaTime) yield return null;
            from = player.transform.position.z;
            yield return new WaitForSeconds(3);
            climb[load] = (player.transform.position.z - from) / 3;
            if (load == 1) yield return Shot("Tow", player.transform.position + new Vector3(0, .8f, -2), 10, 12, 300);
            GameCamera.instance.enabled = true;
            Check($"Mass {body.mass:0} pulled at {tow[load]:0.0} m/s on the level and {climb[load]:0.0} m/s uphill",
                vagon.IsAttached(player) && tow[load] > 2 && climb[load] > 1.5f);
            steering = Vector3.zero;
            vagon.Interact(player, false, false);
            yield return new WaitForSeconds(2);
            float height = sled.transform.position.y;
            yield return new WaitForSeconds(2);
            Check("Stays on the slope when let go", !vagon.IsAttached() && Mathf.Abs(sled.transform.position.y - height) < .1f);
        }

        yield return MoveTo(Ground(0, 176));
        Place(body, Ground(0, 184) + Vector3.up * .2f, 14);
        player.transform.position = Ground(-1.8f, 183);
        yield return new WaitForSeconds(1);
        var seat = (Interactable)sled.GetComponentsInChildren<MonoBehaviour>().First(c => c.GetType().Name == "SledSeat");
        seat.Interact(player, false, false);
        yield return new WaitForSeconds(.5f);
        Check("Rider seated", player.IsAttached() && player.GetDoodadController() != null && vagon.InUse());
        // A nudge over the edge of the flat top.
        body.linearVelocity = sled.transform.forward * 2;
        var track = new System.Collections.Generic.List<string>();
        float top = 0, bottomSpeed = 0, clock = 0, offGround = 0;
        bool shot = false;
        while (clock < 60 && (clock < 3 || body.linearVelocity.magnitude > .3f))
        {
            yield return new WaitForFixedUpdate();
            clock += Time.fixedDeltaTime;
            var p = sled.transform.position;
            float speed = body.linearVelocity.magnitude;
            top = Mathf.Max(top, speed);
            offGround = Mathf.Max(offGround, p.y - SledHill(p.z));
            if (p.z < 287) bottomSpeed = speed;
            if (Mathf.Repeat(clock, .5f) < Time.fixedDeltaTime)
                track.Add($"{clock:0.0} s, x {p.x:0.0}, z {p.z:0.0}, {speed:0.0} m/s, height over ground {p.y - SledHill(p.z):0.00}, tilt {Vector3.Angle(sled.transform.up, Vector3.up):0}");
            if (!shot && p.z > 240)
            {
                shot = true;
                yield return Shot("Ride", Vector3.up * 1.4f, 8, 20, 25, sled.transform);
                GameCamera.instance.enabled = true;
            }
        }
        float coast = sled.transform.position.z - 285;
        File.WriteAllLines(Path.Combine(output, "ride.txt"), track);
        Check($"Ride: top speed {top:0.0} m/s, {bottomSpeed:0.0} m/s at the foot, then coasted {coast:0} m, highest hop {offGround:0.0} m",
            top > 10 && top < 25 && coast > 40 && coast < 200);
        Check("Rider still seated", player.IsAttached());
        foreach (var (view, yaw) in new[] { ("side", 270f), ("front", 205f), ("back", 10f) })
            yield return Shot("Rider-" + view, sled.transform.position + Vector3.up * 1.4f, 7.5f, 22, yaw);
        GameCamera.instance.enabled = true;

        // Steering on the level at a steady speed.
        body.linearVelocity = sled.transform.forward * 12;
        float heading = sled.transform.eulerAngles.y;
        steering = Vector3.right;
        var turn = new System.Collections.Generic.List<string>();
        float[] rate = new float[4];
        for (int i = 0; i < 4; i++)
        {
            if (i == 2) steering = Vector3.zero;
            yield return new WaitForSeconds(i % 2 == 0 ? .25f : 1.25f);
            rate[i] = body.angularVelocity.y * Mathf.Rad2Deg;
        }
        float turned = Mathf.DeltaAngle(heading, sled.transform.eulerAngles.y);
        float drift = Vector3.Angle(sled.transform.forward, body.linearVelocity);
        Check($"Turn rate {rate[0]:0} deg/s after 0.25 s, {rate[1]:0} after 1.5 s, {rate[2]:0} at 0.25 s after release, {rate[3]:0} after 1.5 s; " +
            $"turned {turned:0} degrees, slip {drift:0} degrees, {body.linearVelocity.magnitude:0.0} m/s left",
            rate[0] > .4f * rate[1] && rate[1] > 30 && rate[2] < .5f * rate[1] && Mathf.Abs(rate[3]) < 5 && turned > 45 && drift < 15);

        var wall = Instantiate(ZNetScene.instance.GetPrefab("stone_wall_4x2"),
            sled.transform.position + sled.transform.forward * 12 + Vector3.up, sled.transform.rotation);
        wall.GetComponent<WearNTear>().m_noSupportWear = false;
        body.linearVelocity = sled.transform.forward * 14;
        yield return new WaitForSeconds(2);
        Vector3 past = wall.transform.InverseTransformPoint(sled.transform.position);
        Check($"Stopped by a wall {-past.z:0.0} m in front of it, tilted {Vector3.Angle(sled.transform.up, Vector3.up):0} degrees",
            wall && past.z < 0 && sled.transform.up.y > .9f && player.IsAttached());
        ZNetScene.instance.Destroy(wall);
        body.linearVelocity = sled.transform.right * 1.5f - sled.transform.forward * 6;

        player.StopDoodadControl();
        yield return new WaitForSeconds(.2f);
        Check($"Rider up while the sled glides on at {body.linearVelocity.magnitude:0.0} m/s",
            !player.IsAttached() && !vagon.InUse() && body.linearVelocity.magnitude > 4);
        for (float t = 0; t < 30 && body.linearVelocity.magnitude > .1f; t += Time.deltaTime) yield return null;
        Check("Empty sled stops by itself", body.linearVelocity.magnitude <= .1f);

        yield return MoveTo(sled.transform.position + sled.transform.right * 3);
        var spot = sled.transform.position;
        // Loose materials next to the player would go straight into the inventory.
        player.m_autoPickupRange = 0;
        vagon.Interact(player, false, true);
        yield return new WaitForSeconds(1);
        var dropped = FindObjectsByType<ItemDrop>(FindObjectsSortMode.None).Where(d => Vector3.Distance(d.transform.position, spot) < 6)
            .GroupBy(d => d.name.Replace("(Clone)", "")).ToDictionary(g => g.Key, g => g.Sum(d => d.m_itemData.m_stack));
        int Dropped(string item) => dropped.TryGetValue(item, out int count) ? count : 0;
        int iron = FindObjectsByType<Container>(FindObjectsSortMode.None).Where(c => c.name.StartsWith("CargoCrate"))
            .Sum(c => c.GetInventory().CountItems("$item_iron"));
        Check($"Dismantled into {string.Join(", ", dropped.Select(d => d.Value + " " + d.Key))} and {iron} iron in crates",
            !sled && Dropped("FineWood") == 10 && Dropped("Bronze") == 2 && Dropped("BronzeNails") == 10 && iron == 900);
        steering = null;
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check sled.txt");
    }

    static IEnumerator GrappleCheck(bool walk)
    {
        var player = Player.m_localPlayer;
        Raven.m_tutorialsEnabled = false;
        string report = Path.Combine(output, "grapple.txt");
        File.WriteAllText(report, "");
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        Vector3 Ground(float x, float z) => new Vector3(x, SledHill(z), z);
        while (!player.TeleportTo(Ground(-3, 5) + Vector3.up, Quaternion.identity, true)) yield return null;
        while (player.IsTeleporting() || !ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
        yield return new WaitForSeconds(1);
        var scene = ZNetScene.instance;
        var gun = player.PickupPrefab(ObjectDB.instance.GetItemPrefab("GrapplingHook"));
        player.UnequipItem(gun, false);
        if (walk) yield return new WaitForSeconds(1);
        var sled = Instantiate(scene.GetPrefab("NA_Sled"), Ground(0, 5) + Vector3.up * .2f, Quaternion.identity);
        var body = sled.GetComponent<Rigidbody>();
        if (walk) yield break;
        var seat = (Interactable)sled.GetComponentsInChildren<MonoBehaviour>().First(c => c.GetType().Name == "SledSeat");
        yield return new WaitForSeconds(1);
        seat.Interact(player, false, false);
        yield return new WaitForSeconds(.5f);
        player.UseItem(null, gun, false);
        yield return new WaitForSeconds(4);
        Check("Hook in hand and loaded while seated", player.IsAttached() && player.GetCurrentWeapon() == gun && player.IsWeaponLoaded());

        // The first target stands aside, so the nose has to turn. The second shot goes up the hill.
        foreach (var (label, target, minimum) in new[] {
            ("Level", Ground(10, 36), 10f), ("Hill", Ground(0, 92), 6f) })
        {
            if (label == "Hill")
            {
                sled.transform.SetPositionAndRotation(Ground(0, 63) + Vector3.up * .3f, Quaternion.Euler(-25, 0, 0));
                body.position = sled.transform.position;
                body.rotation = sled.transform.rotation;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                for (float t = 0; t < 6 && !player.IsWeaponLoaded(); t += Time.deltaTime) yield return null;
            }
            var rock = Instantiate(scene.GetPrefab("rock1_mountain"), target, Quaternion.identity);
            yield return new WaitForSeconds(.5f);
            steering = Vector3.zero;
            shooting = true;
            player.SetLookDir((target + Vector3.up * 2 - player.GetEyePoint()).normalized);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            shooting = false;
            for (float t = 0; t < 1.5f && !GrapplingPoint.m_localGrappler; t += Time.deltaTime) yield return null;
            Check(label + ": hook caught", GrapplingPoint.m_localGrappler);
            Vector3 point = GrapplingPoint.m_localGrappler ? GrapplingPoint.m_localGrappler.transform.position : target;
            float reach = Vector3.Distance(sled.transform.position, point);
            float top = 0, hop = 0, turned = 0, clock = 0;
            bool seated = true, shot = false;
            while (GrapplingPoint.m_localGrappler && clock < 8)
            {
                yield return new WaitForFixedUpdate();
                clock += Time.fixedDeltaTime;
                var p = sled.transform.position;
                top = Mathf.Max(top, body.linearVelocity.magnitude);
                hop = Mathf.Max(hop, p.y - SledHill(p.z));
                turned = Mathf.Max(turned, Mathf.Abs(Mathf.DeltaAngle(0, sled.transform.eulerAngles.y)));
                seated &= player.IsAttached();
                if (shot) continue;
                shot = true;
                // Runs alongside, because the screenshot takes a second and would hide most of the pull.
                player.StartCoroutine(Shot("Grapple-" + label, Vector3.up * 1.4f, 7, 12, 60, sled.transform));
            }
            GameCamera.instance.enabled = true;
            float left = Vector3.Distance(sled.transform.position, point);
            Check($"{label}: {top:0.0} m/s, turned {turned:0} degrees, highest hop {hop:0.0} m, rope of {reach:0} m dropped {left:0.0} m short after {clock:0.0} s",
                top > minimum && left < 9 && hop < 1.5f && clock < 8 && seated && (label == "Hill" || turned > 5));
            steering = null;
            ZNetScene.instance.Destroy(rock);
        }
        for (float t = 0; t < 6 && !player.IsWeaponLoaded(); t += Time.deltaTime) yield return null;
        Check("Loads again after the rope drops", player.IsWeaponLoaded());
        steering = null;
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check grapple.txt");
    }

    static IEnumerator YggdrasilCheck(bool walk)
    {
        var player = Player.m_localPlayer;
        EnvMan.instance.m_debugTime = .5f;
        Hud.instance.m_userHidden = !walk;
        Raven.m_tutorialsEnabled = false;
        var tower = ZoneSystem.instance.GetLocationList().First(l => l.m_location.m_prefabName == "Mistlands_GuardTower1_new");
        var report = Path.Combine(output, "yggdrasil.txt");
        File.WriteAllText(report, "");
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        foreach (var point in new[] { Vector3.forward * 6250, Vector3.forward * 7500, tower.m_position })
        {
            var landing = point;
            landing.y = WorldGenerator.instance.GetHeight(point.x, point.z) + 2;
            while (!player.TeleportTo(landing, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting() || !ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
            yield return new WaitForSecondsRealtime(2);
        }
        if (walk) yield break;
        foreach (var name in new[] { "YggaShoot1", "YggaShoot2", "YggaShoot3", "YggaShoot_small1", "YggdrasilRoot" })
        {
            var objects = new List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(name, objects, ref index)) { }
            Check($"{objects.Count} {name} in ring 6", objects.Count > 0 &&
                objects.Select(o => Utils.LengthXZ(o.GetPosition())).All(r => r >= 6250 && r < 7500));
            var live = FindObjectsByType<ZNetView>(FindObjectsSortMode.None)
                .Where(v => Utils.GetPrefabName(v.gameObject) == name)
                .OrderBy(v => Utils.DistanceXZ(v.transform.position, tower.m_position)).FirstOrDefault();
            Check(name + " loaded", live);
            if (!live) continue;
            bool root = name == "YggdrasilRoot";
            var materials = live.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).ToList();
            Check($"{name} frost on {materials.Count} materials", materials.Count > 0 &&
                materials.All(m => m.mainTexture is RenderTexture && m.shader.name ==
                    (root ? "Custom/Yggdrasil_root" : "Custom/Vegetation")));
            var pos = live.transform.position;
            if (root) Check("Root by tower", Mathf.Abs(Utils.DistanceXZ(pos, tower.m_position) - 24) < .1f);
            if (root)
                yield return Shot(name, pos + Vector3.up * 2, 13, 25, live.transform.eulerAngles.y + 180);
            else if (name == "YggaShoot1")
                yield return Shot(name, pos + Vector3.up * 8, 18, 8);
        }
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check yggdrasil.txt");
    }

    static IEnumerator ScrapCheck(bool walk)
    {
        var player = Player.m_localPlayer;
        string report = Path.Combine(output, "scrap.txt");
        File.WriteAllText(report, "");
        Raven.m_tutorialsEnabled = false;
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        int Count(string name)
        {
            var objects = new System.Collections.Generic.List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(name, objects, ref index)) { }
            return objects.Distinct().Count();
        }
        var type = AccessTools.TypeByName("NorthAdventures.Content.ScrapPiles");
        string pile = (string)AccessTools.Field(type, "Prefab").GetValue(null);
        var sites = ((System.Collections.Generic.List<Vector3>)AccessTools.Method(type, "Sites")
            .Invoke(null, new object[] { ZoneSystem.instance })).ToArray();
        Check($"{sites.Length} sites", sites.Length == 20);
        float gap = sites.Min(a => sites.Where(b => b != a).Min(b => Utils.DistanceXZ(a, b)));
        Check($"Nearest neighbours {gap:F0} m apart", gap > 600);
        Hud.instance.m_userHidden = !walk;
        for (int i = 0; i < sites.Length; i++)
        {
            var point = sites[i] + new Vector3(0, 0, -12);
            point.y = WorldGenerator.instance.GetHeight(point.x, point.z) + 2;
            while (!player.TeleportTo(point, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting() || !ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
            if (walk) yield break;
            yield return new WaitForSecondsRealtime(2);
            var found = FindObjectsByType<Destructible>(FindObjectsSortMode.None)
                .Where(d => d.name.StartsWith(pile + "(") && Utils.DistanceXZ(d.transform.position, sites[i]) < 1).ToArray();
            Check($"Site {i} at {sites[i].magnitude:F0} m", found.Length == 1);
            if (found.Length != 1 || i > 3) continue;
            var middle = found[0].transform.position + Vector3.up;
            yield return Shot($"Scrap-{i}", middle, 9, 20);
            yield return Shot($"Scrap-{i}-far", middle, 25, 15, 90);
            GameCamera.instance.enabled = true;
            if (i > 0) continue;

            HitData Swing(string name, Collider part)
            {
                var shared = ZNetScene.instance.GetPrefab(name).GetComponent<ItemDrop>().m_itemData.m_shared;
                var hit = new HitData { m_toolTier = (short)shared.m_toolTier, m_hitType = HitData.HitType.PlayerHit,
                    m_hitCollider = part, m_point = part.bounds.center, m_damage = shared.m_damages };
                hit.SetAttacker(player);
                return hit;
            }
            for (int n = 0; n < 20 && found[0]; n++)
            {
                found[0].Damage(Swing("PickaxeBronze", found[0].GetComponentInChildren<Collider>()));
                yield return null;
            }
            yield return new WaitForSeconds(1);
            var mined = FindObjectsByType<MineRock5>(FindObjectsSortMode.None)
                .FirstOrDefault(r => Utils.DistanceXZ(r.transform.position, sites[i]) < 1);
            Check("Pile breaks into pieces", mined);
            if (!mined) continue;
            yield return Shot("Scrap-mined", middle, 9, 20);
            GameCamera.instance.enabled = true;
            int hits = 0;
            for (; hits < 1000 && mined; hits++)
            {
                var part = mined!.GetComponentsInChildren<Collider>().FirstOrDefault(c => c.enabled && c.gameObject.activeSelf);
                if (part) mined.Damage(Swing("PickaxeBronze", part!));
                if (hits % 5 == 0) yield return null;
            }
            yield return new WaitForSeconds(2);
            var drops = FindObjectsByType<ItemDrop>(FindObjectsSortMode.None).Where(d => Utils.DistanceXZ(d.transform.position, sites[i]) < 15)
                .GroupBy(d => d.name.Split('(')[0]).ToDictionary(g => g.Key, g => g.Sum(d => d.m_itemData.m_stack));
            Check($"Mined out in {hits} hits for {string.Join(", ", drops.Select(d => d.Value + " " + d.Key))}",
                !mined && drops.ContainsKey("IronScrap"));
        }
        // The first pile was mined out above.
        Check($"{Count(pile)} piles left in the world", Count(pile) == 19);
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check scrap.txt");
    }

    static IEnumerator CrystalCheck(bool walk)
    {
        var player = Player.m_localPlayer;
        var gen = WorldGenerator.instance;
        string report = Path.Combine(output, "crystals.txt");
        Raven.m_tutorialsEnabled = false;
        File.WriteAllText(report, "");
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        int Standing(MineRock5 rock) => rock ? rock.GetComponentsInChildren<MeshCollider>().Length : 0;
        int Ice() => FindObjectsByType<ItemDrop>(FindObjectsSortMode.None)
            .Where(d => d.name.StartsWith("Ice(")).Sum(d => d.m_itemData.m_stack);
        IEnumerator MoveTo(Vector3 point)
        {
            while (!player.TeleportTo(point, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting()) yield return null;
            while (!ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
            yield return new WaitForSecondsRealtime(3);
        }

        Hud.instance.m_userHidden = !walk;
        var generated = (System.Collections.Generic.HashSet<Vector2s>)AccessTools.Field(typeof(ZoneSystem), "m_generatedZones")
            .GetValue(ZoneSystem.instance);
        // Reads the saved data, because the outer zones are generated before their objects appear.
        int Count(string name)
        {
            var objects = new System.Collections.Generic.List<ZDO>();
            int index = 0;
            while (!ZDOMan.instance.GetAllZDOsWithPrefabIterative(name, objects, ref index)) { }
            return objects.Distinct().Count();
        }
        var kinds = new[] { "NA_IceCrystal_Spire", "NA_IceCrystal_Fork", "NA_IceCrystal_Fan" };
        int crystals = kinds.Sum(Count), zones = generated.Count;
        foreach (float distance in new[] { 200f, 900f, 1900f, 3100f, 4400f, 5600f, 6900f, 8100f, 9400f })
        {
            var site = Quaternion.Euler(0, distance * .1f, 0) * Vector3.forward * distance;
            site.y = gen.GetHeight(site.x, site.z) + 2;
            yield return MoveTo(site);
            File.AppendAllText(report, $"{distance} m: {kinds.Sum(Count) - crystals} crystals in {generated.Count - zones} zones\n");
            crystals = kinds.Sum(Count);
            zones = generated.Count;
            // MineRock5 renames its object, so the prefab name is gone here.
            var near = FindObjectsByType<MineRock5>(FindObjectsSortMode.None).Where(r => r.m_name == "$na_crystal").OrderBy(r => Utils.DistanceXZ(r.transform.position, site)).FirstOrDefault();
            if (!near) continue;
            if (walk) yield break;
            var middle = near!.transform.position + Vector3.up * 4;
            float yaw = Enumerable.Range(0, 24).Select(i => i * 15f).FirstOrDefault(a =>
                !Physics.CheckCapsule(middle - Quaternion.Euler(12, a, 0) * Vector3.forward * 6,
                    middle - Quaternion.Euler(12, a, 0) * Vector3.forward * 26, 1.5f));
            yield return Shot($"Crystal-{distance}", middle, 24, 12, yaw);
        }
        File.AppendAllText(report, $"{crystals} crystals in {zones} zones\n");
        Check("All three kinds generated", kinds.All(k => Count(k) > 0));

        var open = Quaternion.Euler(0, 20, 0) * Vector3.forward * 60;
        open.y = gen.GetHeight(open.x, open.z) + 1;
        yield return MoveTo(open);
        foreach (var tree in FindObjectsByType<ZNetView>(FindObjectsSortMode.None).Where(v => v.IsValid() &&
            (v.GetComponent<TreeBase>() || v.GetComponent<TreeLog>() || v.GetComponent<Destructible>()) &&
            Utils.DistanceXZ(v.transform.position, open) < 45).ToArray())
            ZNetScene.instance.Destroy(tree.gameObject);
        GameObject Place(string name, float x)
        {
            var point = open + new Vector3(x, 0, 12);
            point.y = ZoneSystem.instance.GetGroundHeight(point);
            return Instantiate(ZNetScene.instance.GetPrefab(name), point, Quaternion.identity);
        }
        var spire = Place("NA_IceCrystal_Spire", -11).GetComponent<MineRock5>();
        var fork = Place("NA_IceCrystal_Fork", 0).GetComponent<MineRock5>();
        var fan = Place("NA_IceCrystal_Fan", 11).GetComponent<MineRock5>();
        yield return new WaitForSecondsRealtime(2);
        yield return Shot("Crystals", open + new Vector3(0, 4, 12), 27, 10);
        GameCamera.instance.enabled = true;
        File.AppendAllText(report, $"hover: {fork.GetHoverText()}\n");

        HitData Tool(string name)
        {
            var shared = ZNetScene.instance.GetPrefab(name).GetComponent<ItemDrop>().m_itemData.m_shared;
            var hit = new HitData { m_toolTier = (short)shared.m_toolTier, m_hitType = HitData.HitType.PlayerHit };
            hit.m_damage = shared.m_damages;
            hit.SetAttacker(player);
            return hit;
        }
        int Strike(MineRock5 rock, string tool, int limit)
        {
            var part = rock.GetComponentsInChildren<MeshCollider>().First();
            int hits = 0;
            while (hits < limit && part && part.gameObject.activeSelf)
            {
                var hit = Tool(tool);
                hit.m_hitCollider = part;
                hit.m_point = part.bounds.center;
                rock.Damage(hit);
                hits++;
            }
            return hits;
        }
        int whole = Standing(fork);
        Strike(fork, "SwordIron", 20);
        Strike(fork, "AxeIron", 20);
        Check("Sword and axe do nothing", Standing(fork) == whole);
        int ice = Ice(), blows = Strike(fork, "PickaxeStone", 20);
        yield return new WaitForSeconds(.5f);
        File.AppendAllText(report, $"stone pickaxe: {blows} blows, {Ice() - ice} ice\n");
        Check("Pickaxe breaks one shard", Standing(fork) == whole - 1 && Ice() > ice);
        while (fork && Standing(fork) > 0) Strike(fork, "PickaxeStone", 20);
        yield return new WaitForSeconds(1);
        Check("Mined crystal disappears", !fork);

        // Every explosive in the game deals its damage through the object its projectile leaves on impact.
        foreach (var bomb in ZNetScene.instance.m_prefabs.Where(p => p && p.name.StartsWith("Bomb") && p.GetComponent<ItemDrop>()))
        {
            var shot = bomb.GetComponent<ItemDrop>().m_itemData.m_shared.m_attack.m_attackProjectile;
            var projectile = shot ? shot.GetComponent<Projectile>() : null;
            var blast = projectile && projectile!.m_spawnOnHit ? projectile.m_spawnOnHit.GetComponentInChildren<Aoe>(true) : null;
            File.AppendAllText(report, $"{bomb.name}: {(blast ? $"tier {blast!.m_toolTier} radius {blast.m_radius} {blast.m_damage}" : "no blast")}\n");
        }
        ice = Ice();
        whole = Standing(spire);
        var dynamite = ZNetScene.instance.GetPrefab("BombDynamite").GetComponent<ItemDrop>().m_itemData.Clone();
        for (int i = 0; i < 6 && spire; i++)
        {
            // Throws from alternating sides, as a player walking around the crystal would.
            var from = spire.transform.position + Quaternion.Euler(0, 180 + 180 * i, 0) * Vector3.forward * 7 + Vector3.up * 2.5f;
            var aim = spire.transform.position + Vector3.up * 2 - from;
            var thrown = Instantiate(dynamite.m_shared.m_attack.m_attackProjectile, from, Quaternion.LookRotation(aim));
            var hit = new HitData { m_toolTier = (short)dynamite.m_shared.m_toolTier };
            hit.SetAttacker(player);
            thrown.GetComponent<Projectile>().Setup(player, aim.normalized * 18, 1, hit, dynamite, null);
            yield return new WaitForSeconds(6);
            File.AppendAllText(report, $"dynamite {i + 1}: {(spire ? Standing(spire) : 0)} of {whole} shards left, {Ice() - ice} ice\n");
        }
        Check("Dynamite destroys the crystal", !spire && Ice() > ice);
        Check("Distant crystal untouched", Standing(fan) == fan.transform.childCount);
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check crystals.txt");
    }

    static readonly System.Collections.Generic.List<HitData> PlayerHits = new System.Collections.Generic.List<HitData>();

    // The player is invulnerable here, so collect the blows before the game discards them.
    [HarmonyPrefix, HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    static void Record(Character __instance, HitData hit)
    {
        // The cold and the wind also reach this method, but nobody stands behind them.
        if (Undead && __instance == Player.m_localPlayer && hit.GetAttacker()) PlayerHits.Add(hit.Clone());
    }

    static IEnumerator HordeCheck(bool walk)
    {
        var player = Player.m_localPlayer;
        string report = Path.Combine(output, "horde.txt");
        File.WriteAllText(report, "");
        Raven.m_tutorialsEnabled = false;
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        Humanoid[] Members() => Character.GetAllCharacters().OfType<Humanoid>().Where(m => m && m.name.StartsWith("NA_Horde")).ToArray();
        string[] Worn(Humanoid mob) => mob.GetInventory().GetAllItems().Where(i => i.m_equipped && !i.IsWeapon()).Select(i => i.m_dropPrefab.name).ToArray();
        IEnumerator MoveTo(Vector3 point)
        {
            point.y = WorldGenerator.instance.GetHeight(point.x, point.z) + 3;
            while (!player.TeleportTo(point, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting() || !ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
        }

        if (!walk)
        {
            // The ground by the starting stones is level and has no deep snow to hide the legs.
            Hud.instance.m_userHidden = true;
            EnvMan.instance.SetForceEnvironment("Clear");
            EnvMan.instance.m_debugTime = .5f;
            yield return MoveTo(new Vector3(0, 0, -20));
            foreach (string name in new[] { "NA_HordeSkeleton", "NA_HordeDraugr", "NA_HordeDraugrFem" })
            {
                var row = new System.Collections.Generic.List<GameObject>();
                for (int i = 0; i < 16; i++)
                {
                    var point = new Vector3(i % 8 * 1.7f - 6, 0, -32 - i / 8 * 6);
                    ZoneSystem.instance.GetGroundData(ref point, out _, out _, out _, out _);
                    var mob = Instantiate(ZNetScene.instance.GetPrefab(name), point, Quaternion.Euler(0, 180, 0));
                    mob.GetComponent<BaseAI>().enabled = false;
                    row.Add(mob);
                }
                yield return new WaitForSeconds(3);
                foreach (var mob in row) File.AppendAllText(report, $"  {name}: {string.Join(" ", Worn(mob.GetComponent<Humanoid>()))}\n");
                for (int line = 0; line < 2; line++)
                for (int half = 0; half < 2; half++)
                {
                    var middle = (row[line * 8 + half * 4 + 1].transform.position + row[line * 8 + half * 4 + 2].transform.position) / 2 + Vector3.up;
                    yield return Shot($"{name}-{line}{half}", middle, 4.6f, 10, 180);
                    if (half == 0) yield return Shot($"{name}-{line}{half}-back", middle, 4.6f, 12, 20);
                }
                if (name == "NA_HordeDraugr")
                {
                    foreach (var mob in row.Take(8))
                    {
                        var hit = new HitData { m_point = mob.transform.position + Vector3.up };
                        hit.m_damage.m_damage = 1e5f;
                        mob.GetComponent<Character>().Damage(hit);
                    }
                    yield return Shot("Draugr-dead", row[12].transform.position + new Vector3(0, .5f, 6), 7, 25, 0);
                }
                foreach (var mob in row) if (mob) ZNetScene.instance.Destroy(mob);
            }
            GameCamera.instance.enabled = true;
            EnvMan.instance.SetForceEnvironment("Twilight_Clear");
        }

        var type = AccessTools.TypeByName("NorthAdventures.Content.Hordes");
        int week = (int)AccessTools.Method(type, "CurrentWeek").Invoke(null, null);
        var places = new System.Collections.Generic.List<Vector3>();
        for (int x = -10; x < 10; x++)
        for (int z = -10; z < 10; z++)
            if (AccessTools.Method(type, "Place").Invoke(null, new object[] { x, z, week }) is Vector3 found) places.Add(found);
        places = places.OrderBy(p => p.magnitude).ToList();
        Check($"{places.Count} places, the nearest at {places[0].magnitude:0} m", places.Count > 100 && places[0].magnitude > 600);
        var next = places.Count(p => AccessTools.Method(type, "Place").Invoke(null, new object[] {
            Mathf.FloorToInt(p.x / 1000), Mathf.FloorToInt(p.z / 1000), week + 1 }) is Vector3 later && Vector3.Distance(p, later) < 50);
        Check($"{next} places stay for the next week", next < places.Count / 10);

        int bows = 0, total = 0;
        // The velocity of the rigid body also contains pushes from the neighbours.
        var stride = AccessTools.FieldRefAccess<Character, Vector3>("m_currentVel");
        foreach (float distance in new[] { 700f, 2500, 4500, 7000, 9300 })
        {
            var place = places.OrderBy(p => Mathf.Abs(p.magnitude - distance)).First();
            // The game hands a sector to the player from the next one on, 64 to 96 m from the place here.
            yield return MoveTo(place + Vector3.back * (place.z < ZoneSystem.GetZonePos(ZoneSystem.GetZone(place)).z ? -1 : 1) *
                (64 + Mathf.Abs(place.z - ZoneSystem.GetZonePos(ZoneSystem.GetZone(place)).z)));
            float start = Time.time, nearest = 1000;
            int last = -1;
            while (Time.time < start + 40 && (last <= 0 || Members().Length != last))
            {
                last = Members().Length;
                yield return new WaitForSeconds(2);
            }
            var mobs = Members();
            foreach (var mob in mobs) nearest = Mathf.Min(nearest, Utils.DistanceXZ(mob.transform.position, player.transform.position));
            string where = $"Horde at {place.magnitude:0} m";
            Check($"{where}, {mobs.Length} members, nearest {nearest:0} m from the player", mobs.Length >= 30 && mobs.Length <= 50 && nearest > 40);
            if (mobs.Length == 0)
            {
                File.AppendAllText(report, $"  sector loaded {ZoneSystem.instance.IsZoneLoaded(place)}, base {(bool)EffectArea.IsPointInsideArea(place, EffectArea.Type.PlayerBase, 40)}, " +
                    $"player {Utils.DistanceXZ(player.transform.position, place):0} m away, weather {EnvMan.instance.GetCurrentEnvironment().m_name}\n");
                continue;
            }
            int trees = FindObjectsByType<TreeBase>(FindObjectsSortMode.None).Count(t => Utils.DistanceXZ(t.transform.position, place) < 40);
            Check($"{where}, {trees} trees within 40 m", trees >= 5);
            var dress = mobs.Select(Worn).ToArray();
            Check($"{where}, {dress.Select(d => d.FirstOrDefault(n => n.Contains("Helmet"))).Distinct().Count()} kinds of helmets, " +
                $"{dress.Select(d => string.Join(" ", d)).Distinct().Count()} different outfits",
                dress.All(d => d.Any(n => n.Contains("Helmet")) && d.Any(n => n.StartsWith("Armor"))));
            File.AppendAllText(report, "  " + string.Join(", ", mobs.GroupBy(m => m.name).Select(g => $"{g.Key} {g.Count()}")) +
                $", stars {string.Join("/", Enumerable.Range(1, 3).Select(l => mobs.Count(m => m.GetLevel() == l)))}\n");
            bows += mobs.Count(m => m.GetInventory().GetAllItems().Any(i => i.m_dropPrefab.name.Contains("bow")));
            total += mobs.Length;
            if (walk) yield break;

            var origins = mobs.Select(m => m.transform.position).ToArray();
            yield return new WaitForSeconds(20);
            int moved = mobs.Where((m, i) => m && Utils.DistanceXZ(m.transform.position, origins[i]) > 1).Count();
            Check($"{where}, {moved} walked in 20 s", moved > mobs.Length / 2);
            var center = mobs.Aggregate(Vector3.zero, (sum, m) => sum + m.transform.position) / mobs.Length;
            yield return Shot($"Horde-{distance:0}", center + Vector3.up, 26, 22, 0);
            GameCamera.instance.enabled = true;

            player.SetGhostMode(false);
            foreach (var mob in mobs) mob.GetBaseAI().SetHuntPlayer(true);
            yield return new WaitForSeconds(3);
            float fastest = 0, gap = mobs.Average(m => Utils.DistanceXZ(m.transform.position, player.transform.position));
            int frames = Time.frameCount;
            float began = Time.realtimeSinceStartup;
            for (float end = Time.time + 12; Time.time < end;)
            {
                foreach (var mob in mobs)
                    if (mob && mob.IsOnGround()) fastest = Mathf.Max(fastest, Vector3.ProjectOnPlane(stride(mob), Vector3.up).magnitude);
                yield return null;
            }
            float fps = (Time.frameCount - frames) / (Time.realtimeSinceStartup - began);
            float closer = gap - mobs.Where(m => m).Average(m => Utils.DistanceXZ(m.transform.position, player.transform.position));
            Check($"{where}, came {closer:0.0} m closer in 12 s, top speed {fastest:0.00} m/s, {fps:0} fps", closer > 3 && fastest < 2.2f);
            player.SetGhostMode(true);

            // Members beyond the loaded sectors come back into view on their own, so clear the place twice.
            for (int i = 0; i < 2; i++)
            {
                foreach (var mob in Members())
                {
                    mob.GetComponent<ZNetView>().ClaimOwnership();
                    ZNetScene.instance.Destroy(mob.gameObject);
                }
                yield return new WaitForSeconds(5);
            }
            Check($"{where} does not come back at once, {Members().Length} left", Members().Length < 10);
        }
        Check($"{bows} archers among {total}", bows * 10 < total);
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check horde.txt");
    }

    static IEnumerator UndeadCheck(bool walk)
    {
        var player = Player.m_localPlayer;
        var scene = ZNetScene.instance;
        string report = Path.Combine(output, "undead.txt");
        File.WriteAllText(report, "");
        bool passed = true;
        void Check(string what, bool ok)
        {
            File.AppendAllText(report, what + (ok ? " OK" : " FAILED") + "\n");
            passed &= ok;
        }
        var stand = Point(32, -32);
        while (!player.TeleportTo(stand + Vector3.up, Quaternion.identity, true)) yield return null;
        while (player.IsTeleporting()) yield return null;
        while (!ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
        yield return new WaitForSeconds(4);
        player.SetGhostMode(false);
        Humanoid Place(string name, float ahead, float side = 0) => Instantiate(scene.GetPrefab(name),
            stand + new Vector3(side, .5f, ahead), Quaternion.Euler(0, 180, 0)).GetComponent<Humanoid>();

        if (walk)
        {
            Place("NA_Abbys", 20);
            Place("NA_DraugrFem", 20, 8);
            yield break;
        }
        Hud.instance.m_userHidden = true;
        var abbys = Place("NA_Abbys", 11);
        abbys.GetComponent<BaseAI>().SetHuntPlayer(true);
        int bursts = 0, casts = 0, novas = 0;
        bool shot = false, close = false, casting = false, flash = false;
        Aim(stand + new Vector3(0, 1.2f, 5), 13, 10, 60);
        var bolts = new System.Collections.Generic.HashSet<Projectile>();
        var blasts = new System.Collections.Generic.HashSet<Aoe>();
        for (float t = 0; t < 60 && (bolts.Count < 6 || blasts.Count < 1 || PlayerHits.Count < 3); t += Time.deltaTime)
        {
            if (abbys.InAttack() && !casting) casts++;
            casting = abbys.InAttack();
            foreach (var bolt in FindObjectsByType<Projectile>(FindObjectsSortMode.None))
                if (bolt.name.StartsWith("DvergerStaffIce") && bolts.Add(bolt)) bursts++;
            foreach (var blast in FindObjectsByType<Aoe>(FindObjectsSortMode.None))
                if (blast.name.StartsWith("NA_Abbys_nova") && blasts.Add(blast)) novas++;
            if (bursts > 1 && !shot)
            {
                shot = true;
                Save("Abbys-bolts");
            }
            if (novas > 0 && !flash)
            {
                flash = true;
                Save("Abbys-nova");
            }
            // The nova is only cast at close range.
            if (bolts.Count >= 6 && !close)
            {
                close = true;
                abbys.transform.position = stand + new Vector3(0, .3f, 2.5f);
            }
            yield return null;
        }
        File.AppendAllText(report, $"{casts} casts, {bursts} bolts, {novas} novas, hits: " +
            string.Join(" ", PlayerHits.Select(h => $"{h.m_damage.m_frost:0.#}")) + "\n");
        Check("Bolts come in threes", bursts >= 6 && bursts % 3 == 0);
        Check("Nova cast", novas > 0);
        Check("Only frost damage", PlayerHits.Count > 0 && PlayerHits.All(h => h.m_damage.m_frost > 0 && h.m_damage.m_slash == 0));
        Check("Unhurt by its own magic", abbys.GetHealth() == abbys.GetMaxHealth());
        abbys.GetComponent<BaseAI>().enabled = false;
        abbys.SetMoveDir(Vector3.zero);
        yield return new WaitForSeconds(3);
        yield return Shot("Abbys-front", abbys.transform.position + Vector3.up * 1.2f, 4, 6, abbys.transform.eulerAngles.y + 180);
        yield return Shot("Abbys-side", abbys.transform.position + Vector3.up * 1.2f, 5, 6, abbys.transform.eulerAngles.y + 90);

        int Dropped(string name) => FindObjectsByType<ItemDrop>(FindObjectsSortMode.None)
            .Where(d => d.name.StartsWith(name + "(")).Sum(d => d.m_itemData.m_stack);
        void Kill(Character mob)
        {
            var hit = new HitData { m_point = mob.GetCenterPoint() };
            hit.m_damage.m_damage = 1e5f;
            mob.Damage(hit);
        }
        Kill(abbys);
        yield return new WaitForSeconds(2);
        File.AppendAllText(report, $"Abbys left {Dropped("Ectoplasm")} ectoplasm, {Dropped("Voidplasm")} voidplasm\n");
        Check("Abbys dies and drops ectoplasm", !abbys && Dropped("Ectoplasm") >= 2 && Dropped("KnifeVoid") == 0);

        PlayerHits.Clear();
        var draugr = Enumerable.Range(0, 8).Select(i => Place("NA_DraugrFem", 6, 2 * i - 7)).ToArray();
        foreach (var mob in draugr) mob.GetComponent<BaseAI>().enabled = false;
        yield return new WaitForSeconds(2);
        File.AppendAllText(report, "Weapons: " + string.Join(" ", draugr.Select(d =>
            string.Join("+", d.GetInventory().GetAllItems().Select(i => i.m_dropPrefab.name)))) + "\n");
        foreach (var mob in draugr.Take(4)) mob.SetLevel(2);
        yield return Shot("DraugrFem", stand + new Vector3(0, 1, 6), 13, 8, 180);
        foreach (var mob in draugr)
        {
            mob.GetComponent<BaseAI>().enabled = true;
            mob.GetComponent<BaseAI>().SetHuntPlayer(true);
        }
        for (float t = 0; t < 20 && PlayerHits.Count < 6; t += Time.deltaTime) yield return null;
        Check($"Female draugr hit the player {PlayerHits.Count} times", PlayerHits.Any(h => h.m_damage.m_slash > 0));
        yield return Shot("DraugrFem-attack", stand + Vector3.up, 7, 12, 60);
        var trophies = scene.GetPrefab("NA_DraugrFem").GetComponent<CharacterDrop>().m_drops.Select(d => d.m_prefab.name).ToArray();
        Check("Drops " + string.Join(", ", trophies), trophies.Contains("TrophyDraugrFem") && !trophies.Contains("TrophyDraugr"));
        foreach (var mob in draugr) if (mob) Kill(mob);
        yield return new WaitForSeconds(1);

        // Draws species the way the mod does, on loaded ground and without waiting for the 20-second timer.
        var encounters = AccessTools.TypeByName("NorthAdventures.Content.Encounters");
        var choose = AccessTools.Method(encounters, "Choose");
        var origin = AccessTools.Method(AccessTools.TypeByName("NorthAdventures.Content.Rules"), "Origin");
        var spawner = FindObjectsByType<SpawnSystem>(FindObjectsSortMode.None).First();
        player.SetGhostMode(true);
        for (int zone = 1; zone <= 8; zone++)
        {
            const int draws = 3000;
            var species = new System.Collections.Generic.Dictionary<string, int>();
            for (int i = 0; i < draws; i++)
            {
                var center = stand + Quaternion.Euler(0, 360f * i / draws, 0) * Vector3.forward * 60;
                var home = origin.Invoke(null, new object[] { zone, UnityEngine.Random.Range(0, 100) });
                var rule = (SpawnSystem.SpawnData?)choose.Invoke(null, new object[] { spawner, center, zone, home, 60f });
                string name = rule == null ? "nothing" : rule.m_prefab.name;
                species[name] = species.TryGetValue(name, out int n) ? n + 1 : 1;
            }
            float Share(string name) => species.TryGetValue(name, out int n) ? 100f * n / draws : 0;
            File.AppendAllText(report, $"Zone {zone}: " + string.Join(" ", species.OrderByDescending(p => p.Value)
                .Select(p => $"{p.Key} {100f * p.Value / draws:0.0}%")) + "\n");
            Check($"Zone {zone}, Abbys {Share("NA_Abbys"):0.0}%, female draugr {Share("NA_DraugrFem"):0.0}%",
                zone < 3 ? Share("NA_Abbys") + Share("NA_DraugrFem") == 0 : Share("NA_Abbys") > 0 && Share("NA_DraugrFem") > 0);
            yield return null;
        }
        if (!passed) File.WriteAllText(Path.Combine(output, "failed"), "Check undead.txt");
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

    static IEnumerator SkyShots(bool walk)
    {
        while (!Player.m_localPlayer.TeleportTo(Point(32, -32), Quaternion.identity, true)) yield return null;
        while (Player.m_localPlayer.IsTeleporting()) yield return null;
        if (walk) yield break;
        Hud.instance.m_userHidden = true;
        yield return new WaitForSecondsRealtime(9);
        using var report = new StreamWriter(Path.Combine(output, "sky.txt")) { AutoFlush = true };
        foreach (var mesh in FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            foreach (var mat in mesh.sharedMaterials)
            {
                if (!mat || !(mat.name + mat.shader.name + mesh.name).ToLower().Contains("ygg")) continue;
                string path = mesh.name;
                for (var t = mesh.transform.parent; t; t = t.parent) path = t.name + "/" + path;
                report.WriteLine($"{path} active={mesh.gameObject.activeInHierarchy} layer={mesh.gameObject.layer} {mesh.bounds} rot={mesh.transform.eulerAngles} scale={mesh.transform.lossyScale}");
                report.WriteLine($"  {mat.name} | {mat.shader.name} queue={mat.renderQueue} keywords={string.Join(",", mat.shaderKeywords)}");
                for (int i = 0; i < mat.shader.GetPropertyCount(); i++)
                {
                    string key = mat.shader.GetPropertyName(i);
                    var type = mat.shader.GetPropertyType(i);
                    object value = type == UnityEngine.Rendering.ShaderPropertyType.Texture ? (object)mat.GetTexture(key) :
                        type == UnityEngine.Rendering.ShaderPropertyType.Color ? (object)mat.GetColor(key) :
                        type == UnityEngine.Rendering.ShaderPropertyType.Vector ? (object)mat.GetVector(key) : mat.GetFloat(key);
                    report.WriteLine($"    {key} = {value}" + (value is Texture map && map ? $" {map.width}x{map.height}" : ""));
                    if (!(value is Texture2D flat) || !flat) continue;
                    var rt = RenderTexture.GetTemporary(flat.width, flat.height);
                    Graphics.Blit(flat, rt);
                    var copy = new Texture2D(flat.width, flat.height, TextureFormat.RGBA32, false);
                    copy.ReadPixels(new Rect(0, 0, flat.width, flat.height), 0, 0);
                    RenderTexture.active = null;
                    File.WriteAllBytes(Path.Combine(output, "map-" + flat.name + ".png"), copy.EncodeToPNG());
                    RenderTexture.ReleaseTemporary(rt);
                    Destroy(copy);
                }
            }
        var eye = Point(32, -32) + Vector3.up * 3;
        for (int yaw = 0; yaw < 360; yaw += 60) yield return Shot("Sky-" + yaw, eye, 0, -32, yaw);
        EnvMan.instance.m_debugTime = 0;
        yield return new WaitForSecondsRealtime(5);
        yield return Shot("Sky-night", eye, 0, -32, 60);
        EnvMan.instance.m_debugTime = .39f;
        EnvMan.instance.SetForceEnvironment("Twilight_Snow");
        yield return new WaitForSecondsRealtime(15);
        yield return Shot("Sky-snowfall", eye, 0, -32, 60);
    }

    static IEnumerator BuriedShots()
    {
        var names = DeepSites.Select(s => s.name).Concat(new[] { "WoodHouse1", "WoodHouse2", "Eikthyrnir", "GDKing",
            "Bonemass", "Dragonqueen", "GoblinKing", "Mistlands_DvergrBossEntrance1", "FaderLocation", "DN_Bossroom" });
        var player = Player.m_localPlayer;
        Hud.instance.m_userHidden = true;
        string report = Path.Combine(output, "buried.txt");
        File.WriteAllText(report, "");
        foreach (string name in names)
        {
            if (!ZoneSystem.instance.FindClosestLocation(name, Vector3.zero, out var place)) continue;
            var site = place.m_position;
            while (!player.TeleportTo(site + new Vector3(0, 2, -14), Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting()) yield return null;
            while (!ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
            yield return new WaitForSecondsRealtime(3);
            var hidden = FindObjectsByType<Collider>(FindObjectsSortMode.None)
                .Where(c => c.enabled && !c.isTrigger && c.GetComponentInParent<Interactable>() is Component && c.transform.position.y < 1000 &&
                    !c.GetComponentInParent<Character>() && Utils.DistanceXZ(c.transform.position, site) < 45)
                .Select(c =>
                {
                    var land = Heightmap.FindHeightmap(c.transform.position);
                    float snow = land ? land.GetCultivationMask(c.transform.position) : 0;
                    ZoneSystem.instance.GetGroundHeight(c.transform.position, out float ground);
                    return (name: ((Component)c.GetComponentInParent<Interactable>()).name.Replace("(Clone)", ""), snow,
                        above: c.bounds.max.y - ground - 2.1f * snow);
                }).ToArray();
            File.AppendAllText(report, $"{name} {site} hidden {hidden.Count(h => h.above < 0)}/{hidden.Length}: " +
                string.Join(" ", hidden.Where(h => h.above < .3f).Select(h => $"{h.name}:{h.snow:0.00}:{h.above:0.0}").Distinct()) + "\n");
            yield return Shot("Site-" + name, site + Vector3.up * 2, 26, 24);
        }
    }

    static IEnumerator DriftShots(bool walk)
    {
        var gen = WorldGenerator.instance;
        var player = Player.m_localPlayer;
        var report = new System.Collections.Generic.List<string>();
        var stops = Vanilla ? new[] { ("Reference", 9000f) }
            : new[] { ("Near", 130f), ("Meadow", 450f), ("Forest", 1500f), ("Far", 5000f), ("Border", 8000f), ("Polar", 9000f) };
        foreach (var (name, distance) in stops)
        {
            // Take the first gentle, dry site on this radius so that every build shows the same place.
            var site = Vector3.zero;
            for (int i = 0; i < 720 && site == Vector3.zero; i++)
            {
                var p = Quaternion.Euler(0, i * (Vanilla ? .05f : .5f), 0) * Vector3.forward * distance;
                p.y = gen.GetHeight(p.x, p.z);
                gen.GetTerrainDelta(p, 12, out float delta, out _);
                if (name == "Border" || p.y > 36 && delta < 5) site = p;
            }
            while (!player.TeleportTo(site + Vector3.up * 2, Quaternion.identity, true)) yield return null;
            while (player.IsTeleporting()) yield return null;
            if (walk) yield break;
            Hud.instance.m_userHidden = true;
            while (!ZoneSystem.instance.IsActiveAreaLoaded()) yield return null;
            yield return new WaitForSecondsRealtime(3);
            var depths = Enumerable.Range(0, 1681)
                .Select(i => site + new Vector3(i % 41 * 1.5f - 30, 0, i / 41 * 1.5f - 30))
                .Select(p => Heightmap.FindHeightmap(p)?.GetCultivationMask(p) ?? 0).OrderBy(d => d).ToArray();
            report.Add($"{name} {site} mask min {depths[0]:0.00} median {depths[840]:0.00} max {depths[1680]:0.00} " +
                $"buildable {depths.Count(d => d <= player.m_deepSnowBuildHeight) / 1681f:P0}");
            yield return Shot(name + "-wide", site + Vector3.up, 34, 16);
            yield return Shot(name + "-low", site + Vector3.up, 9, 9);
            if (name == "Border") yield return Shot(name + "-side", site + Vector3.up, 14, 14, 90);
            // The same terrain operation the character leaves while walking through deep snow.
            for (int i = 0; i < 9; i++)
            {
                var step = site + new Vector3(i - 4, 0, 2);
                step.y = ZoneSystem.instance.GetGroundHeight(step);
                if (player.m_deepSnowWalkObj) Instantiate(player.m_deepSnowWalkObj, step, Quaternion.identity);
                yield return new WaitForSeconds(.1f);
            }
            yield return new WaitForSecondsRealtime(1);
            yield return Shot(name + "-trail", site + Vector3.up, 9, 28);
            if (name != "Forest") continue;

            float Snow(Vector3 p) => Heightmap.FindHeightmap(p).GetCultivationMask(p);
            var creating = AccessTools.Field(AccessTools.TypeByName("NorthAdventures.Patches.Containers"), "CreatingGift");
            var place = site + new Vector3(-3, 0, 6);
            place.y = ZoneSystem.instance.GetGroundHeight(place);
            float before = Snow(place);
            creating.SetValue(null, true);
            Instantiate(ZNetScene.instance.GetPrefab("TreasureChest_meadows"), place, Quaternion.identity);
            creating.SetValue(null, false);
            var path = site + new Vector3(1, .5f, 6);
            path.y = ZoneSystem.instance.GetGroundHeight(path) + .5f;
            var boar = Instantiate(ZNetScene.instance.GetPrefab("Boar"), path, Quaternion.Euler(0, 90, 0)).GetComponent<Character>();
            boar.GetComponent<BaseAI>().enabled = false;
            for (float t = 0; t < 3; t += Time.deltaTime)
            {
                boar.SetMoveDir(Vector3.right);
                yield return null;
            }
            boar.SetMoveDir(Vector3.zero);
            yield return new WaitForSecondsRealtime(1);
            report.Add($"gift snow {before:0.00} -> {Snow(place):0.00}");
            report.Add($"boar moved {Utils.DistanceXZ(path, boar.transform.position):0.0} m, snow under it {Snow(boar.transform.position):0.00}");
            if (before < .3f || Snow(place) > player.m_deepSnowBuildHeight || Snow(boar.transform.position) > .3f)
                File.WriteAllText(Path.Combine(output, "failed"), "Check drifts.txt");
            yield return Shot("Forest-tracks", site + new Vector3(1, 1, 6), 11, 24);
        }
        File.WriteAllLines(Path.Combine(output, "drifts.txt"), report);
    }

    static IEnumerator Shot(string name, Vector3 target, float distance, float pitch, float yaw = 0, Transform? follow = null)
    {
        var camera = Aim(target, distance, pitch, name.EndsWith("Entrance2") ? 180 : yaw);
        var offset = camera.transform.position;
        // A camera that jumps to a moving target would only photograph motion blur.
        for (float end = Time.realtimeSinceStartup + 1; Time.realtimeSinceStartup < end;)
        {
            if (follow) camera.transform.position = offset + follow!.position;
            yield return null;
        }
        Save(name);
    }

    static Camera Aim(Vector3 target, float distance, float pitch, float yaw)
    {
        var camera = Utils.GetMainCamera();
        GameCamera.instance.enabled = false;
        var rotation = Quaternion.Euler(pitch, yaw, 0);
        camera.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
        camera.fieldOfView = 54;
        return camera;
    }

    static void Save(string name)
    {
        var camera = Utils.GetMainCamera();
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
