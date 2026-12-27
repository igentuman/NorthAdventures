using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class CreatureWinter
    {
        private static readonly Dictionary<(Texture?, float, float, Texture?, Color, bool), Material> Layers =
            new Dictionary<(Texture?, float, float, Texture?, Color, bool), Material>();
        private static readonly HashSet<string> Ragdolls = new HashSet<string>();
        private static Shader? frost;
        private static GameObject? hat;

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static void Load(ZNetScene __instance)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            hat = WinterAssets.Load<GameObject>("NA_SantaHat");
            var shader = WinterAssets.Load<Shader>("NorthFrost");
            if (shader && shader!.isSupported) frost = shader;
            else Plugin.Log.LogWarning("Missing or unsupported NorthFrost shader. Rebuild northadventures_winter.");

            // A ragdoll does not know whose body it is, so remember them by prefab.
            foreach (var prefab in __instance.m_prefabs)
            {
                if (!prefab || !prefab.TryGetComponent<Character>(out var mob) || !NeedsFrost(mob)) continue;
                foreach (var effect in mob.m_deathEffects.m_effectPrefabs)
                    if (effect.m_prefab && effect.m_prefab.GetComponent<Ragdoll>()) Ragdolls.Add(effect.m_prefab.name);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "OnDestroy")]
        private static void Clear()
        {
            AshlandsGlow.Clear();
            foreach (var layer in Layers.Values) Object.Destroy(layer);
            Layers.Clear();
            Ragdolls.Clear();
            frost = null;
            hat = null;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Character), "Awake")]
        private static void Dress(Character __instance, ZNetView ___m_nview)
        {
            if ((!frost && !hat) || __instance.IsPlayer() || !___m_nview.IsValid()) return;
            var name = Utils.GetPrefabName(__instance.gameObject);
            var visual = __instance.GetVisual();
            if (NeedsFrost(__instance)) Cover(visual);
            AshlandsGlow.Apply(__instance.gameObject, name);
            if (hat && name.StartsWith("Dverger", StringComparison.Ordinal)) AddHat(visual, hat!);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Ragdoll), "Awake")]
        private static void DressBody(Ragdoll __instance)
        {
            if (Ragdolls.Contains(Utils.GetPrefabName(__instance.gameObject))) Cover(__instance.gameObject);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(VisEquipment), "AttachItem")]
        private static void DressItem(VisEquipment __instance, GameObject? __result)
        {
            if (__result && WearsFrost(__instance)) Cover(__result!);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(VisEquipment), "AttachArmor")]
        private static void DressArmor(VisEquipment __instance, List<GameObject>? __result)
        {
            if (__result == null || !WearsFrost(__instance)) return;
            foreach (var part in __result) Cover(part);
        }

        // Players, armor stands and their ragdolls use the same component.
        private static bool WearsFrost(VisEquipment wearer) =>
            wearer.TryGetComponent<Character>(out var mob) ? NeedsFrost(mob)
                : Ragdolls.Contains(Utils.GetPrefabName(wearer.gameObject));

        private static void Cover(GameObject root)
        {
            if (!frost) return;
            foreach (var part in root.GetComponentsInChildren<Renderer>(true))
                if (part is SkinnedMeshRenderer || part is MeshRenderer) AddFrost(part);
        }

        private static void AddHat(GameObject visual, GameObject prefab)
        {
            var head = Utils.FindChild(visual.transform, "head");
            if (!head) return;
            // The imported bones are scaled by 100, so .01 is one metre.
            var cap = Object.Instantiate(prefab, head, false);
            cap.transform.localScale = Vector3.one * .0132f;
            cap.transform.localRotation = Quaternion.Euler(-8, 0, 0);
            cap.transform.localPosition = new Vector3(0, .0023f, .0002f);
            cap.SetActive(true);
            JoinLod(cap.GetComponent<MeshRenderer>());

            // The suit's pointed hood follows its own bone chain, so shrinking the first
            // bone folds the point under the hat and leaves the rest of the hood alone.
            var point = Utils.FindChild(head, "hat1");
            if (point) point.localScale = Vector3.one * .01f;
        }

        private static void AddFrost(Renderer body)
        {
            var materials = body.sharedMaterials;
            var skin = body as SkinnedMeshRenderer;
            var mesh = skin ? skin!.sharedMesh : body.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            if (!mesh || materials.Any(m => m && m.shader == frost)) return;
            var layers = materials.Take(mesh!.subMeshCount).Select(Layer).TakeWhile(m => m).ToArray();
            if (layers.Length == 0) return;
            if (mesh.subMeshCount == 1)
            {
                // LevelEffects replaces the first material when stars change.
                Array.Resize(ref materials, materials.Length + 1);
                materials[materials.Length - 1] = layers[0]!;
                body.sharedMaterials = materials;
                return;
            }
            if (!skin) return;

            // An extra material redraws only the last submesh (often eyes or gear).
            // Draw all of them again with the same mesh and skeleton instead.
            var layer = new GameObject("NA_Frost") { layer = body.gameObject.layer };
            layer.transform.SetParent(body.transform, false);
            var overlay = layer.AddComponent<SkinnedMeshRenderer>();
            overlay.sharedMesh = mesh;
            overlay.rootBone = skin!.rootBone;
            overlay.bones = skin.bones;
            overlay.localBounds = skin.localBounds;
            overlay.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            overlay.sharedMaterials = layers!;
            JoinLod(overlay, skin);
        }

        private static Material? Layer(Material skin)
        {
            if (!skin || skin.name.IndexOf("eye", StringComparison.OrdinalIgnoreCase) >= 0) return null;
            // Spirits and ice blobs are drawn after the G-buffer, so their frost has to follow them.
            bool clear = skin.renderQueue > 2500;
            // Standard has a cutoff even on opaque materials, where alpha means something else.
            bool cutout = skin.shader.name == "Custom/Creature" || skin.IsKeywordEnabled("_ALPHATEST_ON");
            var glow = skin.HasProperty("_EmissionMap") ? skin.GetTexture("_EmissionMap") : null;
            var key = (skin.HasProperty("_MainTex") ? skin.mainTexture : null,
                cutout && skin.HasProperty("_Cutoff") ? skin.GetFloat("_Cutoff") : 0,
                skin.HasProperty("_Cull") ? skin.GetFloat("_Cull") : 2, glow,
                glow ? skin.GetColor("_EmissionColor") : Color.clear, clear);
            if (Layers.TryGetValue(key, out var layer)) return layer;
            layer = new Material(frost!) { name = "NA_Frost" };
            if (key.Item1) layer.mainTexture = key.Item1;
            layer.SetFloat("_Cutoff", key.Item2);
            layer.SetFloat("_Cull", key.Item3);
            if (glow) layer.SetTexture("_GlowMap", glow);
            layer.SetColor("_GlowColor", key.Item5);
            if (clear)
            {
                layer.renderQueue = skin.renderQueue + 1;
                layer.SetFloat("_Strength", .4f);
            }
            Layers.Add(key, layer);
            return layer;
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

        private static bool NeedsFrost(Character mob)
        {
            // The whole map reports DeepNorth. Some natives belong to other factions.
            if (mob.IsPlayer() || mob.m_faction == Character.Faction.DeepNorth ||
                mob.m_faction == Character.Faction.TrainingDummy) return false;
            var name = Utils.GetPrefabName(mob.gameObject);
            // Transparent copies of the bosses and their escort. Frost would make them solid.
            if (name.IndexOf("aspect", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            switch (name)
            {
                case "DvergerDeepNorth": case "GoblinDeepNorth": case "Moose_spiritcaller":
                case "FrozenKing": case "FrozenKing_p2": case "FrozenKing_p3":
                case "Tendril": case "Tendril_back": case "TrainingDummy": return false;
                default: return true;
            }
        }
    }
}
