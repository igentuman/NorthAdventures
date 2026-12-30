using System.Collections.Generic;
using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class Snow
    {
        private static readonly Dictionary<Material, Material> Variants = new Dictionary<Material, Material>();
        private static readonly Dictionary<(Texture, bool), RenderTexture> Foliage = new Dictionary<(Texture, bool), RenderTexture>();
        private static readonly Dictionary<Texture, Texture> MountainTextures = new Dictionary<Texture, Texture>();
        private static readonly string[] TerrainMaps =
            { "_DiffuseArrayTex", "_NormalArrayTex", "_CliffNormal", "_SnowNormal", "_RockNormal" };
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Vector3> Normals = new List<Vector3>();
        private static Material? leaves;
        private static Shader? surface;

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static void Load()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            surface = WinterAssets.Load<Shader>("NorthSnow");
            var shader = WinterAssets.Load<Shader>("NorthLeaves");
            if (shader && shader!.isSupported) leaves = new Material(shader);
            if (!surface || !surface!.isSupported || !leaves)
                Plugin.Log.LogWarning("Missing or unsupported snow shaders. Rebuild northadventures_winter.");
        }

        // Wait for both ClutterSystem and the snow shaders to finish Awake.
        [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "Start")]
        private static void Reeds()
        {
            var clutter = ClutterSystem.instance;
            if (!clutter || !leaves || WorldGenerator.instance?.m_world.m_menu != false) return;
            var reeds = clutter.m_clutter.Find(c => c.m_instanced && c.m_prefab && c.m_prefab.name == "instanced_vass");
            if (reeds == null || !reeds.m_prefab.TryGetComponent<InstanceRenderer>(out var source) ||
                !source.m_material || !source.m_material.mainTexture) return;

            // Keep the template inactive while allowing the grass system's copies to spawn active.
            var root = new GameObject("NA_Reeds");
            root.SetActive(false);
            root.transform.SetParent(clutter.transform, false);
            var prefab = Object.Instantiate(source, root.transform);
            var material = new Material(source.m_material) { mainTexture = Frost(source.m_material.mainTexture) };
            material.color = new Color(1.35f, 1.55f, 1.7f);
            material.SetFloat("_SwayDistance", .02f);
            Variants.Add(source.m_material, material);
            prefab.m_material = material;
            clutter.m_clutter.Add(new ClutterSystem.Clutter
            {
                m_name = root.name, m_biome = Heightmap.Biome.DeepNorth,
                m_prefab = prefab.gameObject, m_instanced = true,
                m_minAlt = -.35f, m_maxAlt = .7f, m_maxTilt = 23,
                m_scaleMin = .9f, m_scaleMax = 1.35f, m_amount = 24,
                m_fractalScale = 4, m_fractalTresholdMin = 1.1f, m_fractalTresholdMax = 3
            });
        }

        // The branch belongs to the scene, so none of the prefab patches reach it. Its own shader
        // fades it into the sky at a distance of several kilometres and has to stay.
        [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "Start")]
        private static void SkyBranch()
        {
            if (!leaves || WorldGenerator.instance?.m_world.m_menu != false) return;
            var branch = GameObject.Find("YggdrasilBranch/branch");
            if (!branch || !branch.TryGetComponent<MeshRenderer>(out var mesh))
            {
                Plugin.Log.LogWarning("Cannot find the branch in the sky. It keeps its summer colors.");
                return;
            }
            var materials = mesh.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                if (!source || source.shader.name != "Custom/Yggdrasil" || !source.mainTexture) continue;
                var copy = new Material(source);
                if (source.name == "yggdrasil_branch_leafs")
                {
                    copy.mainTexture = Frost(source.mainTexture);
                    copy.color = new Color(1.3f, 1.55f, 1.8f);
                }
                else
                {
                    // Brown bark has almost no blue. The tint evens the channels out into rime.
                    // On bark this bright the green glowing veins no longer show.
                    copy.color = new Color(2.2f, 3.5f, 6f);
                    if (source.GetTexture("_MossTex") is Texture moss) copy.SetTexture("_MossTex", Frost(moss));
                }
                Variants[source] = copy;
                materials[i] = copy;
            }
            mesh.sharedMaterials = materials;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetScene), "OnDestroy")]
        private static void Clear()
        {
            foreach (var m in Variants.Values) Object.Destroy(m);
            foreach (var t in Foliage.Values) Object.Destroy(t);
            foreach (var t in MountainTextures.Values) Object.Destroy(t);
            MountainTextures.Clear();
            Variants.Clear();
            Foliage.Clear();
            Object.Destroy(leaves);
            leaves = null;
            surface = null;
        }

        // The terrain shader uses render normals for its rock/snow blend. Keep positions,
        // ground physics, paths and the gameplay snow depth mask under Heightmap's control.
        [HarmonyPostfix, HarmonyPatch(typeof(Heightmap), "RebuildRenderMesh")]
        private static void CoverSlopes(Heightmap __instance, Mesh ___m_renderMesh, Material ___m_materialInstance)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null ||
                WorldGenerator.instance?.m_world.m_menu != false || !___m_materialInstance.HasProperty("_UVScale")) return;
            Vector3 origin = __instance.transform.position;
            bool distant = __instance.IsDistantLod;
            // Distant tiles are reused as the camera moves. Always derive the scale
            // from the unmodified source material, even on a return to the valley.
            float top = origin.y + ___m_renderMesh.bounds.max.y;
            float scale = __instance.m_material.GetFloat("_UVScale");
            ___m_materialInstance.SetFloat("_UVScale", Mathf.SmoothStep(scale,
                distant ? .075f : .26f, (top - 95) / 65));
            if (!distant) FilterCliffs(__instance.m_material, ___m_materialInstance, top > 95);
            if (top < 55) return;

            ___m_renderMesh.GetNormals(Normals);
            ___m_renderMesh.GetVertices(Vertices);
            bool changed = false;
            for (int i = 0; i < Normals.Count; i++)
            {
                Vector3 n = Normals[i];
                Vector3 p = Vertices[i] + origin;
                if (n.y >= .93f || p.y <= 55) continue;
                Normals[i] = SlopeNormal(p, n, distant);
                changed = true;
            }
            if (!changed) return;
            ___m_renderMesh.SetNormals(Normals);
            ___m_renderMesh.RecalculateTangents();
        }

        // Filtering the shared game textures directly would also soften the valley floor.
        private static void FilterCliffs(Material source, Material tile, bool mountain)
        {
            foreach (string key in TerrainMaps)
            {
                if (!source.HasProperty(key)) continue;
                var texture = source.GetTexture(key);
                if (!texture || texture.filterMode != FilterMode.Point) continue;
                if (!MountainTextures.TryGetValue(texture, out var filtered))
                {
                    if (!mountain) continue;
                    if (texture is Texture2DArray array)
                    {
                        var copy = new Texture2DArray(array.width, array.height, array.depth,
                            array.format, array.mipmapCount, !array.isDataSRGB);
                        copy.Apply(false, true);
                        filtered = copy;
                    }
                    else if (texture is Texture2D map)
                    {
                        var copy = new Texture2D(map.width, map.height, map.format, map.mipmapCount, !map.isDataSRGB);
                        copy.Apply(false, true);
                        filtered = copy;
                    }
                    else continue;
                    // These maps can be GPU-only. Apply after the copy would discard their pixels.
                    Graphics.CopyTexture(texture, filtered);
                    filtered.wrapMode = texture.wrapMode;
                    filtered.filterMode = FilterMode.Trilinear;
                    MountainTextures.Add(texture, filtered);
                }
                if (mountain) tile.SetTexture(key, filtered);
                else if (tile.GetTexture(key) == filtered) tile.SetTexture(key, texture);
            }
        }

        private static Vector3 SlopeNormal(Vector3 p, Vector3 n, bool distant)
        {
            float weight = Mathf.SmoothStep(0, 1, (p.y - 55) / 40) *
                Mathf.SmoothStep(0, 1, (.93f - n.y) / .16f);
            // Keep the drifts anchored to the mountain as terrain tiles stream in.
            float warp = Mathf.PerlinNoise(p.x * .022f, p.z * .022f) - .5f;
            float x = p.x + 14 * warp;
            float z = p.z + 9 * warp;
            float gully = Mathf.PerlinNoise(x * .046f, z * .046f) - .5f;
            float snow = .75f + .86f * warp + 1.72f * gully;
            // Fine bands would alias on the much coarser distant grid.
            if (!distant)
            {
                float ledge = Mathf.PerlinNoise((p.x + .7f * p.z) * .075f,
                    (p.y + .27f * p.x - .17f * p.z) * .15f) - .5f;
                float grain = Mathf.PerlinNoise(p.x * .21f, p.z * .21f) - .5f;
                snow += .86f * ledge + 1.07f * grain;
                n.x += weight * (.36f * ledge + .17f * grain);
                n.z += weight * (.38f * gully - .25f * grain);
            }
            n.y += weight * Mathf.Clamp(snow, 0, 1.25f);
            return n.normalized;
        }

        // SpawnLocation writes preSnow after Awake. Calling AddPreSnow here would also
        // bypass the grace period for structural support checks on the first frame.
        [HarmonyPrefix, HarmonyPatch(typeof(WearNTear), nameof(WearNTear.UpdateSnowVisual))]
        private static void ShowInitialSnow(WearNTear __instance, ZNetView ___m_nview, out float __state)
        {
            __state = __instance.m_snowBuildup;
            // Weather can start accumulating before the owner consumes preSnow.
            // The native mesh is invisible up to 0.25 and only reaches full depth at 1.
            if (!surface || !__instance.m_snow || __state >= 1 || !___m_nview || !___m_nview.IsValid()) return;
            if (___m_nview.GetZDO().GetBool(ZDOVars.s_preSnow) && !Character.InInterior(__instance.transform) &&
                __instance.CanHaveSnow(forceCover: true))
                __instance.m_snowBuildup = 1;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(WearNTear), nameof(WearNTear.UpdateSnowVisual))]
        private static void RestoreBuildup(WearNTear __instance, float __state) =>
            __instance.m_snowBuildup = __state;

        [HarmonyPostfix, HarmonyPatch(typeof(WearNTear), "Start")]
        private static void Structure(WearNTear __instance, ZNetView ___m_nview)
        {
            if (!surface || !___m_nview || !___m_nview.IsValid() || Character.InInterior(__instance.transform)) return;
            if (__instance.m_snow)
            {
                // SpawnLocation sets preSnow after Instantiate has already run Awake.
                if (___m_nview.GetZDO().GetBool(ZDOVars.s_preSnow)) __instance.UpdateSnowVisual();
                return;
            }
            if (__instance.GetComponent<Fireplace>()) return;
            var piece = __instance.GetComponent<Piece>();
            if (piece && piece.IsPlacedByPlayer()) return;
            if (!WearNTear.RoofCheck(__instance.transform, __instance.transform.position, out _, __instance.m_roofCheckOffset))
                Apply(__instance.gameObject, true);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZoneSystem), "SpawnLocation")]
        private static void Exterior(GameObject __result)
        {
            // The client proxy contains the non-networked parts of the exterior.
            if (surface && __result) Apply(__result, false, proxy: true);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ZNetView), "Awake")]
        private static void Nature(ZNetView __instance, bool ___m_ghost)
        {
            if (!surface || ___m_ghost || !__instance.IsValid() || Character.InInterior(__instance.transform))
                return;
            if (__instance.GetComponent<WearNTear>() || __instance.GetComponent<Character>() ||
                __instance.GetComponent<ItemDrop>() || __instance.GetComponent<Pickable>()) return;
            if (__instance.GetComponent<TreeBase>() || __instance.GetComponent<Destructible>() ||
                __instance.GetComponent<MineRock5>() || __instance.GetComponent<StaticPhysics>() ||
                __instance.GetComponent<BossStone>() || __instance.GetComponent<ResourceRoot>() ||
                __instance.name.StartsWith("SwampTree2"))
                Apply(__instance.gameObject, false);
        }

        private static void Apply(GameObject root, bool structure, bool proxy = false)
        {
            foreach (var mesh in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (Character.InInterior(mesh.transform) || mesh.GetComponentInParent<Vegvisir>(true)) continue;
                // Disabled network templates in the proxy have separate live instances.
                if (proxy && mesh.GetComponentInParent<ZNetView>(true)) continue;
                var materials = mesh.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var variant = Variant(materials[i], structure);
                    if (!variant) continue;
                    materials[i] = variant!;
                    changed = true;
                }
                if (changed) mesh.sharedMaterials = materials;
            }
        }

        private static Material? Variant(Material mat, bool structure)
        {
            if (!mat || !mat.shader) return null;
            string shader = mat.shader.name;
            // Keep the vegetation sway and the root's sap-dependent emissive color.
            bool bark = shader == "Custom/Yggdrasil_root" ||
                (shader == "Custom/Vegetation" && mat.name == "Shoot_Trunk_mat");
            // Bare swamp trees use the vegetation shader even for the solid trunk.
            bool bare = shader == "Custom/Vegetation" && (mat.name.StartsWith("swamptree1_") ||
                mat.name.StartsWith("swamptree2_") || mat.name == "olive_treebark2_darkland");
            bool tree = bark || (!bare && shader == "Custom/Vegetation" && mat.GetFloat("_SwayDistance") > 0 &&
                mat.GetFloat("_Cull") == 0 && !mat.name.Contains("Snow"));
            bool building = structure && (shader == "Custom/Piece" || mat.name == "GoblinVillage_Cloth");
            bool mud = shader == "Custom/Trilinearmap" && mat.name == "mudpile";
            if (!tree && !bare && !building && !mud && shader != "Custom/StaticRock") return null;
            if (tree ? !leaves : !surface!.isSupported) return null;
            if (Variants.TryGetValue(mat, out var copy)) return copy;
            if (!mat.mainTexture) return null;
            if (mat.HasProperty("_EmissionColor") && mat.GetColor("_EmissionColor").maxColorComponent > 0 &&
                !(shader == "Custom/StaticRock" && mat.HasProperty("_EmissiveTex") && mat.GetTexture("_EmissiveTex"))) return null;

            copy = new Material(mat);
            if (tree) copy.mainTexture = Frost(mat.mainTexture, bark);
            else
            {
                copy.shader = surface;
                if (bare) copy.SetFloat("_SnowBias", mat.name.EndsWith("_branch") ? .5f : .26f);
                // Rock alpha can encode surface data rather than transparency.
                if (mud || shader == "Custom/StaticRock") copy.SetFloat("_Cutoff", 0);
            }
            Variants.Add(mat, copy);
            return copy;
        }

        private static RenderTexture Frost(Texture source, bool bark = false)
        {
            if (Foliage.TryGetValue((source, bark), out var result)) return result;
            result = new RenderTexture(source.width, source.height, 0)
            {
                useMipMap = true, filterMode = source.filterMode, wrapMode = source.wrapMode
            };
            var previous = RenderTexture.active;
            leaves!.SetFloat("_Bark", bark ? 1 : 0);
            try { Graphics.Blit(source, result, leaves); }
            finally { RenderTexture.active = previous; }
            Foliage.Add((source, bark), result);
            return result;
        }
    }
}
