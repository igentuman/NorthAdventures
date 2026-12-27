using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Patches
{
    // The terrain shader raises deep snow only inside the original Deep North, whose border is
    // hard-coded in world coordinates. Elsewhere it leaves the ground flat and tints the same
    // mask as tilled soil. Raise the visible mesh for the rest of the map and feed the shader
    // a cleaned copy of the mask. Collisions and the gameplay mask stay untouched.
    [HarmonyPatch]
    internal static class DeepSnow
    {
        private const float WaterLevel = 30;
        // Constants of Custom/Heightmap: snow height at a full mask and the fade above the water.
        private const float FullHeight = 2.1f, Shore = 2.2f;
        private static readonly int MaskTexture = Shader.PropertyToID("_ClearedMaskTex");
        private static readonly Dictionary<Heightmap, Texture2D> Masks = new Dictionary<Heightmap, Texture2D>();
        private static readonly List<Vector3> Vertices = new List<Vector3>();

        // The shader's own test. WorldGenerator.IsDeepnorth covers the whole map in this mod.
        private static bool RaisedByShader(float x, float z)
        {
            float edge = 12000 + 100 * Mathf.Sin(20 * Mathf.Atan2(x, z));
            z += 4000;
            return x * x + z * z > edge * edge;
        }

        // Digging and footsteps only refresh the mask, so RebuildRenderMesh is not enough here.
        [HarmonyPostfix, HarmonyPatch(typeof(Heightmap), nameof(Heightmap.Regenerate))]
        private static void Raise(Heightmap __instance, Mesh ___m_renderMesh, Material ___m_materialInstance,
            Texture2D ___m_paintMask, List<float> ___m_heights, HeightmapBuilder.HMBuildData ___m_buildData)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                WorldGenerator.instance?.m_world.m_menu != false || !___m_renderMesh ||
                ___m_renderMesh.vertexCount != ___m_heights.Count) return;

            int size = __instance.m_width + 1;
            float scale = __instance.m_scale;
            Vector3 origin = __instance.transform.position;
            float half = __instance.m_width * scale * .5f;
            Vector3 corner = origin - new Vector3(half, 0, half);
            int raised = 0;
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
                if (RaisedByShader(origin.x + x * half, origin.z + z * half)) raised++;
            if (raised == 9) return;
            // Testing every vertex is slow, and footsteps refresh the tile many times a second.
            bool border = raised > 0 || __instance.IsDistantLod;

            if (!Masks.TryGetValue(__instance, out var visible))
            {
                visible = new Texture2D(size, size) { name = "NA_SnowMask", wrapMode = ___m_paintMask.wrapMode };
                Masks.Add(__instance, visible);
            }
            var source = ___m_paintMask.GetPixelData<Color32>(0);
            var target = visible.GetPixelData<Color32>(0);
            ___m_renderMesh.GetVertices(Vertices);
            for (int i = 0; i < Vertices.Count; i++)
            {
                Color mask = source[i];
                Vector3 vertex = Vertices[i];
                vertex.y = ___m_heights[i];
                if (!border || !RaisedByShader(corner.x + i % size * scale, corner.z + i / size * scale))
                {
                    // Tilling fills the same channel to the top. Natural snow stays below .72.
                    float soil = Mathf.InverseLerp(.75f, .95f, mask.g);
                    float cleared = Mathf.Clamp01(mask.r + 10 * mask.b);
                    vertex.y += FullHeight * mask.g * (1 - soil) * (1 - cleared) *
                        Mathf.SmoothStep(0, 1, (origin.y + ___m_heights[i] - WaterLevel) / Shore);
                    // Bare ground shows at the bottom of a trench, but not between natural drifts.
                    mask.r = Mathf.Max(mask.r, Mathf.Clamp01(.8f - 3 * mask.g) *
                        Mathf.Clamp01(4 * ___m_buildData.m_baseMask[i].g - 1));
                    mask.g *= soil;
                }
                Vertices[i] = vertex;
                target[i] = mask;
            }
            visible.Apply();
            ___m_materialInstance.SetTexture(MaskTexture, visible);
            // The shader lights its own snow with the ground normals too.
            ___m_renderMesh.SetVertices(Vertices);
            ___m_renderMesh.RecalculateBounds();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Heightmap), "OnDestroy")]
        private static void Release(Heightmap __instance)
        {
            if (!Masks.TryGetValue(__instance, out var mask)) return;
            Masks.Remove(__instance);
            Object.Destroy(mask);
        }

        // Buildings from the other biomes were never meant to stand in a metre of snow.
        // Keep their chests, doors and altars reachable. Nothing is saved, so this also
        // covers sites generated before the update.
        [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "SpawnLocation")]
        private static void ClearSite(GameObject __result)
        {
            if (!__result) return;
            var cleared = new List<Vector3>();
            foreach (var target in __result.GetComponentsInChildren<Interactable>(true))
            {
                if (target is ItemDrop || !(target is Component part) || Character.InInterior(part.transform)) continue;
                Vector3 point = part.transform.position;
                if (cleared.Exists(p => Utils.DistanceXZ(p, point) < 2)) continue;
                cleared.Add(point);
                // The modifier applies its settings in Awake, so fill them in while it is inactive.
                var spot = new GameObject("NA_ClearedSnow");
                spot.SetActive(false);
                spot.transform.SetParent(__result.transform);
                spot.transform.position = point;
                var modifier = spot.AddComponent<TerrainModifier>();
                modifier.m_paintType = TerrainModifier.PaintType.Reset;
                modifier.m_paintRadius = 3.2f;
                // Run before the site's own paint, or its paths and fields would disappear.
                modifier.m_sortOrder = -100;
                spot.SetActive(true);
            }
        }

        // Only a few creatures in the game tread snow down. A boar or a neck would move
        // around completely hidden, so let everything shorter than the player leave a trail.
        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static void TreadSnow(ZNetScene __instance)
        {
            var player = __instance.GetPrefab("Player")?.GetComponent<Character>();
            if (!player) return;
            foreach (var prefab in __instance.m_prefabs)
            {
                if (!prefab || !prefab.TryGetComponent<Character>(out var mob) || mob.m_flying || mob.m_deepSnowWalkObj ||
                    !prefab.TryGetComponent<CapsuleCollider>(out var body) || body.height > 1.6f) continue;
                mob.m_deepSnowWalkObj = player!.m_deepSnowWalkObj;
                mob.m_deepSnowSlowMax = player.m_deepSnowSlowMax;
                mob.m_deepSnowWalkObjDist = .5f;
            }
        }
    }
}
