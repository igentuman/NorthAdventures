using System;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class CreatureWinter
    {
        private static Material? frost;
        private static GameObject? hat;

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static void Load()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            hat = WinterAssets.Load<GameObject>("NA_SantaHat");
            var shader = WinterAssets.Load<Shader>("NorthFrost");
            if (shader && shader!.isSupported) frost = new Material(shader);
            else Plugin.Log.LogWarning("Missing or unsupported NorthFrost shader. Rebuild northadventures_winter.");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "OnDestroy")]
        private static void Clear()
        {
            Object.Destroy(frost);
            frost = null;
            hat = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Character), "Awake")]
        private static void Dress(Character __instance, ZNetView ___m_nview)
        {
            if ((!frost && !hat) || __instance.IsPlayer() || !___m_nview.IsValid()) return;
            var name = Utils.GetPrefabName(__instance.gameObject);
            var visual = __instance.GetVisual();
            if (hat && name.StartsWith("Greydwarf", StringComparison.Ordinal)) AddHat(visual, hat!);
            if (!frost || SkipFrost(__instance.m_faction, name)) return;
            foreach (var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                AddFrost(skin, frost!);
        }

        private static void AddHat(GameObject visual, GameObject prefab)
        {
            var head = Utils.FindChild(visual.transform, "head");
            if (!head) return;
            // The five rigs share head-local axes and scale the bones with the body.
            var cap = Object.Instantiate(prefab, head, false);
            cap.transform.localScale = Vector3.one * .026f;
            cap.transform.localRotation = Quaternion.Euler(118, 0, 0);
            cap.transform.localPosition = new Vector3(0, .002f, .0021f);
            cap.SetActive(true);
            JoinLod(cap.GetComponent<MeshRenderer>());
        }

        private static void AddFrost(SkinnedMeshRenderer skin, Material material)
        {
            var materials = skin.sharedMaterials;
            if (!skin.sharedMesh || materials.Length == 0 || !materials[0] ||
                materials[0].name.StartsWith("eye_", StringComparison.Ordinal)) return;
            if (skin.sharedMesh.subMeshCount == 1)
            {
                // LevelEffects replaces the first material when stars change.
                Array.Resize(ref materials, materials.Length + 1);
                materials[materials.Length - 1] = material;
                skin.sharedMaterials = materials;
                return;
            }

            // An extra material redraws only the last submesh (often eyes or gear).
            // Draw the body in slot zero with the same mesh and skeleton instead.
            var layer = new GameObject("NA_Frost") { layer = skin.gameObject.layer };
            layer.transform.SetParent(skin.transform, false);
            var overlay = layer.AddComponent<SkinnedMeshRenderer>();
            overlay.sharedMesh = skin.sharedMesh;
            overlay.rootBone = skin.rootBone;
            overlay.bones = skin.bones;
            overlay.localBounds = skin.localBounds;
            overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlay.sharedMaterial = material;
            JoinLod(overlay, skin);
        }

        // Character.SetVisible hides the LOD group without disabling its children.
        private static void JoinLod(Renderer extra, Renderer? body = null)
        {
            var group = extra.GetComponentInParent<LODGroup>(true);
            if (!group) return;
            var levels = group.GetLODs();
            for (int i = 0; i < levels.Length; i++)
            {
                var renderers = levels[i].renderers;
                if (body ? Array.IndexOf(renderers, body) < 0 : i != 0) continue;
                Array.Resize(ref renderers, renderers.Length + 1);
                renderers[renderers.Length - 1] = extra;
                levels[i].renderers = renderers;
            }
            group.SetLODs(levels);
        }

        private static bool SkipFrost(Character.Faction faction, string name)
        {
            // The whole map reports DeepNorth. Some natives belong to other factions.
            if (faction == Character.Faction.MountainMonsters || faction == Character.Faction.DeepNorth ||
                faction == Character.Faction.TrainingDummy) return true;
            switch (name)
            {
                case "StoneGolem": case "Skeleton_Mountains": case "Skeleton_Mountains_noarcher":
                case "Dragon": case "Aspect_Moder": case "Wolf_spiritcaller":
                case "DvergerDeepNorth": case "GoblinDeepNorth": case "Moose_spiritcaller":
                case "FrozenKing": case "FrozenKing_p2": case "FrozenKing_p3":
                case "Tendril": case "Tendril_back": case "TrainingDummy": return true;
                default: return false;
            }
        }
    }
}
