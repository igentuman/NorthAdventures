using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace NorthAdventures.Content
{
    [HarmonyPatch]
    internal static class EikthyrCape
    {
        private const string Hide = "NA_EikthyrHide";
        private const string Cape = "NA_EikthyrCape";
        private static readonly int CapeHash = Cape.GetStableHashCode();
        private static Piece.Requirement? _upgradeHides;

        internal static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            var hide = new CustomItem(Hide, "DeerHide", new ItemConfig
            {
                Name = "$na_hide",
                Description = "$na_hide_desc"
            });
            bool visuals = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (visuals)
            {
                var model = hide.ItemPrefab.transform.Find("model").gameObject;
                var renderer = model.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = new Material(renderer.sharedMaterial) { color = new Color(.65f, .36f, .23f) };
                SetIcon(hide, model);
            }
            ItemManager.Instance.AddItem(hide);
            var boss = PrefabManager.Instance.GetPrefab("Eikthyr").GetComponent<CharacterDrop>();
            boss.m_drops.Add(new CharacterDrop.Drop
            {
                m_prefab = hide.ItemPrefab, m_amountMin = 1, m_amountMax = 1,
                m_chance = 1f, m_levelMultiplier = false, m_dontScale = true
            });

            var cape = new CustomItem(Cape, "CapeLox", new ItemConfig
            {
                Name = "$na_cape",
                Description = "$na_cape_desc",
                CraftingStation = CraftingStations.Workbench,
                MinStationLevel = 1,
                Requirements = new[]
                {
                    new RequirementConfig("HardAntler", 2), new RequirementConfig(Hide, 1),
                    new RequirementConfig("DeerHide", 0, 4)
                }
            });
            var shared = cape.ItemDrop.m_itemData.m_shared;
            shared.m_maxQuality = 4;
            _upgradeHides = cape.Recipe.Recipe.m_resources[2];
            // CapeLox already grants frost resistance. Keep the early-game durability.
            shared.m_maxDurability = 400f;
            cape.ItemDrop.m_itemData.m_durability = shared.m_maxDurability;

            if (visuals) SetModel(cape);
            ItemManager.Instance.AddItem(cape);
        }

        private static void SetModel(CustomItem cape)
        {
            var root = cape.ItemPrefab.transform;
            var skin = root.Find("attach_skin");
            var cloth = skin.GetComponentInChildren<SkinnedMeshRenderer>(true);
            cloth.sharedMaterial = CapeModel.Pelt(cloth.sharedMaterial);
            root.Find("log").GetComponent<MeshRenderer>().sharedMaterial = cloth.sharedMaterial;

            var troll = PrefabManager.Instance.GetPrefab("HelmetTrollLeather")
                .GetComponentInChildren<SkinnedMeshRenderer>(true);
            var trim = CapeModel.Trim(troll.sharedMaterial);
            CapeModel.Hood(skin, troll, trim);
            var mantle = CapeModel.Mantle(trim);
            SetIcon(cape, mantle);
            mantle.SetActive(false);
            mantle.name = "attach_Spine2";
            // AttachArmor preserves world scale when parenting the mantle to Spine2.
            mantle.transform.SetParent(root, false);
        }

        private static void SetIcon(CustomItem item, GameObject model)
        {
            var icon = RenderManager.Instance.Render(model, Quaternion.Euler(18, -25, 0));
            if (icon) item.ItemDrop.m_itemData.m_shared.m_icons = new[] { icon };
        }

        // Vanilla charges 4x the per-level amount for quality 4, which would cost 16 hides instead of 12.
        [HarmonyPatch(typeof(Piece.Requirement), nameof(Piece.Requirement.GetAmount))]
        private static class UpgradeCost
        {
            [HarmonyPostfix]
            private static void ChargeLinearly(Piece.Requirement __instance, int qualityLevel, ref int __result)
            {
                if (__instance == _upgradeHides && qualityLevel > 1)
                    __result = (qualityLevel - 1) * __instance.m_amountPerLevel;
            }
        }

        [HarmonyPatch(typeof(VisEquipment), "GetHairItem")]
        private static class HoodHair
        {
            [HarmonyPrefix]
            private static void HideHair(ref ItemDrop.ItemData.HelmetHairType type, ItemDrop.ItemData.AccessoryType accessory,
                int ___m_currentShoulderItemHash, int ___m_currentHelmetItemHash)
            {
                if (accessory == ItemDrop.ItemData.AccessoryType.Hair && ___m_currentShoulderItemHash == CapeHash &&
                    ___m_currentHelmetItemHash == 0) type = ItemDrop.ItemData.HelmetHairType.Hidden;
            }
        }

        // Both setters run on remote players too, including when only the helmet changes.
        [HarmonyTargetMethods]
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(VisEquipment), "SetShoulderEquipped");
            yield return AccessTools.Method(typeof(VisEquipment), "SetHelmetEquipped");
        }

        [HarmonyPostfix]
        private static void ShowHood(bool __result, int ___m_currentShoulderItemHash,
            int ___m_currentHelmetItemHash, List<GameObject> ___m_shoulderItemInstances)
        {
            if (!__result || ___m_currentShoulderItemHash != CapeHash || ___m_shoulderItemInstances == null) return;
            foreach (var part in ___m_shoulderItemInstances)
            {
                var hood = part.transform.Find(CapeModel.HoodName);
                if (hood) hood.gameObject.SetActive(___m_currentHelmetItemHash == 0);
            }
        }
    }
}
