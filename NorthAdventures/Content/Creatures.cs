using System.Collections.Generic;
using System.Linq;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace NorthAdventures.Content
{
    // Two roaming creatures the game contains but never lets loose: the unfinished Void and a female
    // draugr whose trophy nobody drops.
    internal static class Creatures
    {
        internal const string Abbys = "NA_Abbys", DraugrFem = "NA_DraugrFem";
        internal const string Bolts = "NA_Abbys_icebolt", Nova = "NA_Abbys_nova";

        // Filled once at startup. Encounters adds these rules to the game's own.
        internal static readonly List<SpawnSystem.SpawnData> Spawns = new List<SpawnSystem.SpawnData>();

        internal static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            RegisterReto();
            Allow(CreateAbbys(), 1, 60);
            Allow(CreateDraugr(), 4, 10);
        }

        internal const string Reto = "NA_MorkhallaReto";
        internal const string Sword = "SwordDyrnwyn";

        private static void RegisterReto()
        {
            // Keep the Ashlands encounter and its hilt fragment unchanged.
            var reto = PrefabManager.Instance.CreateClonedPrefab(Reto, "Charred_Melee_Dyrnwyn");
            var sword = Find(Sword);
            if (!reto || !sword)
            {
                Plugin.Log.LogError("Cannot register Lord Reto in Morkhalla.");
                return;
            }
            reto.GetComponent<Character>().m_defeatSetGlobalKey = Bosses.RetoDefeated;
            reto.GetComponent<CharacterDrop>().m_drops = new List<CharacterDrop.Drop>
            {
                new CharacterDrop.Drop { m_prefab = sword, m_dontScale = true, m_levelMultiplier = false }
            };
            PrefabManager.Instance.AddPrefab(reto);
        }

        private static void Allow(GameObject? prefab, int limit, float distance)
        {
            if (!prefab) return;
            PrefabManager.Instance.AddPrefab(prefab!);
            Spawns.Add(new SpawnSystem.SpawnData
            {
                m_name = prefab!.name,
                m_prefab = prefab,
                m_biome = Heightmap.Biome.DeepNorth,
                m_maxSpawned = limit,
                m_spawnDistance = distance,
                m_minAltitude = 1,
                m_maxLevel = 3
            });
        }

        // The game's Ghost_Void has a body without an animator controller, so it glides in a
        // T-pose and its attacks never reach the frame that deals damage. The ordinary ghost has
        // the same skeleton, so its animations fit.
        private static GameObject? CreateAbbys()
        {
            var ghost = Find("Ghost");
            var bolts = CloneAttack(Bolts, "DvergerStaffIce_icebolt", 45, "sfx_dverger_ice_projectile_start");
            var nova = CloneAttack(Nova, "DvergerStaffNova", 60, "sfx_dverger_ice_aoe_start");
            var blast = PrefabManager.Instance.CreateClonedPrefab(Nova + "_aoe", "DvergerStaffNova_aoe");
            var prefab = PrefabManager.Instance.CreateClonedPrefab(Abbys, "Ghost_Void");
            if (!ghost || bolts == null || nova == null || !blast || !prefab)
            {
                Plugin.Log.LogWarning("Abbys unavailable. Some of the game's own prefabs are missing.");
                return null;
            }

            var body = prefab.transform.Find("Ghost");
            body.GetComponent<Animator>().runtimeAnimatorController =
                ghost!.transform.Find("Visual").GetComponent<Animator>().runtimeAnimatorController;
            body.gameObject.AddComponent<CharacterAnimEvent>();
            prefab.GetComponent<FootStep>().m_effects = ghost.GetComponent<FootStep>().m_effects;

            // The smoke and the LOD group still belong to the hidden skeleton this body replaced.
            var visual = prefab.transform.Find("Visual");
            var skeleton = visual.Find("_skeleton_base");
            float scale = skeleton.Find("Skeleton").lossyScale.x;
            var skin = body.Find("Body").GetComponent<SkinnedMeshRenderer>();
            foreach (Transform child in visual)
            {
                if (!child.TryGetComponent<ParticleSystem>(out var smoke)) continue;
                var shape = smoke.shape;
                if (shape.shapeType != ParticleSystemShapeType.SkinnedMeshRenderer) continue;
                shape.skinnedMeshRenderer = skin;
                // The sizes are in units of the old skeleton. The new body does not scale particles.
                var main = smoke.main;
                main.scalingMode = ParticleSystemScalingMode.Local;
                main.startSize = new ParticleSystem.MinMaxCurve(main.startSize.constantMin * scale,
                    main.startSize.constantMax * scale);
            }
            skeleton.gameObject.SetActive(false);
            // The skirt still glows green like the ordinary ghost.
            var cloth = body.Find("LowerCloth").GetComponent<Renderer>();
            var dark = new Material(cloth.sharedMaterial) { name = "NA_AbbysCloth", color = Color.black };
            dark.SetColor("_EmissionColor", Color.black);
            cloth.sharedMaterial = dark;
            var lod = visual.GetComponent<LODGroup>();
            var levels = lod.GetLODs();
            levels[0].renderers = levels[0].renderers.Where(r => r is ParticleSystemRenderer)
                .Concat(body.GetComponentsInChildren<Renderer>(true)).ToArray();
            lod.SetLODs(levels);

            // The ghost animator has a single attack trigger with one hit, so the attack itself
            // repeats the bolts at the pace of the Dvergr mage's animation.
            bolts.m_attack.m_projectileBursts = 3;
            bolts.m_attack.m_burstInterval = .45f;
            bolts.m_attack.m_attackHeight = 1.3f;
            // The mage's nova has a fixed damage of 150. Let the weapon and the stars set it.
            blast.GetComponent<Aoe>().m_useAttackSettings = true;
            PrefabManager.Instance.AddPrefab(blast);
            nova.m_attack.m_attackProjectile = blast;
            nova.m_aiAttackRange = 4.5f;
            nova.m_aiAttackInterval = 10;

            var mob = prefab.GetComponent<Humanoid>();
            mob.m_name = "$na_abbys";
            // It takes half damage from weapons.
            mob.m_health = 300;
            mob.m_damageModifiers.m_frost = HitData.DamageModifier.Resistant;
            mob.m_randomWeapon = new GameObject[0];
            mob.m_defaultItems = new[] { Find(Bolts)!, Find(Nova)! };
            prefab.GetComponent<MonsterAI>().m_circulateWhileCharging = true;

            // The Void drops a finished Voidcaller. Only the material for it is given here.
            prefab.GetComponent<CharacterDrop>().m_drops = new List<CharacterDrop.Drop>
            {
                new CharacterDrop.Drop { m_prefab = Find("Ectoplasm"), m_amountMin = 2, m_amountMax = 4 },
                new CharacterDrop.Drop { m_prefab = Find("Voidplasm"), m_chance = .2f, m_levelMultiplier = false }
            };
            return prefab;
        }

        private static ItemDrop.ItemData.SharedData? CloneAttack(string name, string source, float frost, string sound)
        {
            var prefab = PrefabManager.Instance.CreateClonedPrefab(name, source);
            var start = Find(sound);
            if (!prefab || !start) return null;
            var shared = prefab.GetComponent<ItemDrop>().m_itemData.m_shared;
            shared.m_damages.m_frost = frost;
            shared.m_attack.m_attackAnimation = "attack";
            shared.m_startEffect.m_effectPrefabs = shared.m_startEffect.m_effectPrefabs
                .Where(e => e.m_prefab && e.m_prefab.name != "sfx_club_swing")
                .Append(new EffectList.EffectData { m_prefab = start }).ToArray();
            // The character finds its equipped attack in the ObjectDB by name.
            ItemManager.Instance.AddItem(new CustomItem(prefab, false));
            return shared;
        }

        // The female body is used only by the archers in villages, crypts and draugr piles.
        private static GameObject? CreateDraugr()
        {
            var male = Find("Draugr");
            var trophy = Find("TrophyDraugrFem");
            var prefab = PrefabManager.Instance.CreateClonedPrefab(DraugrFem, "Draugr_Ranged");
            if (!male || !trophy || !prefab)
            {
                Plugin.Log.LogWarning("Female draugr unavailable. Some of the game's own prefabs are missing.");
                return null;
            }
            var armed = male!.GetComponent<Humanoid>();
            var mob = prefab.GetComponent<Humanoid>();
            mob.m_randomWeapon = armed.m_randomWeapon;
            mob.m_randomShield = armed.m_randomShield;
            foreach (var drop in prefab.GetComponent<CharacterDrop>().m_drops)
                if (drop.m_prefab.name == "TrophyDraugr") drop.m_prefab = trophy;
            // The game puts both draugr trophies in the same cell of the trophy panel.
            trophy!.GetComponent<ItemDrop>().m_itemData.m_shared.m_trophyPos = new Vector2Int(3, 10);
            return prefab;
        }

        private static GameObject? Find(string name) => PrefabManager.Instance.GetPrefab(name);
    }
}
