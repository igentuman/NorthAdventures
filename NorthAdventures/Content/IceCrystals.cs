using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal static class IceCrystals
    {
        // The game's own ice shards. The first three are about 11 m tall, the last two about 5 m.
        private static readonly string[] Shards = { "IceShard_01", "IceShard_02", "IceShard_03", "IceShard_05", "IceShard_06" };

        internal static readonly string[] Names = { "NA_IceCrystal_Spire", "NA_IceCrystal_Fork", "NA_IceCrystal_Fan" };

        // Each shard stands on a circle around the middle and leans outwards.
        private static readonly (int shard, float heading, float distance, float lean, float scale)[][] Clusters =
        {
            new[]
            {
                (1, 0f, 0f, 4f, 1f), (4, 35f, 1.7f, 22f, 1.25f), (3, 150f, 1.6f, 28f, 1.05f),
                (4, 215f, 1.9f, 17f, 1.4f), (3, 290f, 1.8f, 36f, .9f)
            },
            new[]
            {
                (0, 80f, .9f, 13f, .85f), (2, 255f, 1.2f, 27f, .65f), (4, 0f, 1.6f, 24f, 1.1f),
                (3, 165f, 1.7f, 33f, 1.15f)
            },
            new[]
            {
                (2, 0f, 0f, 6f, .6f), (4, 20f, 1.3f, 38f, 1.2f), (3, 95f, 1.2f, 25f, 1.35f),
                (4, 170f, 1.4f, 44f, 1f), (3, 240f, 1.3f, 31f, 1.25f), (4, 310f, 1.2f, 20f, 1.4f)
            }
        };

        internal static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            for (int i = 0; i < Names.Length; i++) Create(Names[i], Clusters[i]);
        }

        // The game's frozen pond already breaks piece by piece, takes only pickaxe damage and
        // drops ice, so only its shape has to be replaced.
        private static void Create(string name, (int shard, float heading, float distance, float lean, float scale)[] cluster)
        {
            var prefab = PrefabManager.Instance.CreateClonedPrefab(name, "IcePond_rock_frac");
            if (!prefab) return;
            for (int i = prefab.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(prefab.transform.GetChild(i).gameObject);

            var renderers = new Renderer[cluster.Length];
            for (int i = 0; i < cluster.Length; i++)
            {
                var (shard, heading, distance, lean, scale) = cluster[i];
                var source = PrefabManager.Instance.GetPrefab(Shards[shard]);
                if (!source)
                {
                    Plugin.Log.LogWarning($"{name} unavailable. The game's {Shards[shard]} prefab is missing.");
                    Object.DestroyImmediate(prefab);
                    return;
                }
                var mesh = source.GetComponentInChildren<MeshFilter>(true).sharedMesh;
                // MineRock5 needs the collider, the mesh and the renderer on the same direct child.
                var part = new GameObject("shard" + i) { layer = prefab.layer };
                var place = part.transform;
                place.SetParent(prefab.transform, false);
                var around = Quaternion.Euler(0, heading, 0);
                place.localRotation = around * Quaternion.Euler(lean, 0, 0);
                place.localScale = Vector3.one * scale;
                // The foot stays 1.5 m deep, so that no edge hangs in the air on a slope.
                var foot = new Vector3(mesh.bounds.center.x, mesh.bounds.min.y, mesh.bounds.center.z);
                place.localPosition = around * Vector3.forward * distance + Vector3.down * 1.5f -
                    place.localRotation * foot * scale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshCollider>().sharedMesh = mesh;
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = source.GetComponentInChildren<MeshRenderer>(true).sharedMaterials;
                renderers[i] = renderer;
            }

            var rock = prefab.GetComponent<MineRock5>();
            rock.m_name = "$na_crystal";
            rock.m_health = 40;
            rock.m_dropItems.m_dropMin = 2;
            rock.m_dropItems.m_dropMax = 4;

            // Like the big boulders, the crystals stay visible beyond the active area.
            prefab.GetComponent<ZNetView>().m_distant = true;
            var lod = prefab.GetComponent<LODGroup>();
            lod.SetLODs(new[] { new LOD(.05f, renderers) });
            lod.localReferencePoint = new Vector3(0, 4, 0);
            lod.size = 12;
            PrefabManager.Instance.AddPrefab(prefab);
        }
    }
}
