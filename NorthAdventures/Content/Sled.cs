using System.Collections.Generic;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal static class Sled
    {
        internal const string Name = "NA_Sled";

        // The game contains an unfinished, disabled sled. It already has the networking, the tow
        // rope, the storage and the snow impact effects, so only the body has to be replaced.
        internal static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            var model = WinterAssets.Load<GameObject>(Name);
            var prefab = model ? PrefabManager.Instance.CreateClonedPrefab(Name, "Sled") : null;
            if (!prefab)
            {
                Plugin.Log.LogWarning("Sled unavailable. Its model or the game's own sled prefab is missing.");
                return;
            }
            var keep = new HashSet<string> { "AttachPoint", "LineAttach0", "LineAttach1", "Container" };
            for (int i = prefab!.transform.childCount - 1; i >= 0; i--)
            {
                var child = prefab.transform.GetChild(i);
                if (!keep.Contains(child.name)) Object.DestroyImmediate(child.gameObject);
            }
            if (prefab.TryGetComponent<LODGroup>(out var lod)) Object.DestroyImmediate(lod);

            var visual = Object.Instantiate(model!, prefab.transform, false);
            visual.name = "visual";
            var cart = PrefabManager.Instance.GetPrefab("Cart");
            if (cart)
            {
                foreach (var renderer in cart.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var material = renderer.sharedMaterial;
                    if (!material || material.name != "Cart_mat") continue;
                    UseWood(visual, material);
                    break;
                }
            }

            var vagon = prefab.GetComponent<Vagon>();
            vagon.m_name = "Sled";
            vagon.m_detachDistance = 2;
            vagon.m_baseMass = 15;
            // Thirty stacks of iron bring the mass to 145, which a player can still pull uphill.
            vagon.m_itemWeightMassFactor = .012f;
            AddCargo(vagon, visual.transform);
            // SledBody controls the friction and treads the snow instead.
            prefab.AddComponent<SledBody>().shoulder = vagon.m_deepSnowWalkObj;
            // Keep the cart's impact effects without adding its blunt damage to each ram.
            prefab.GetComponent<ImpactEffect>().m_damages = default;
            vagon.m_slipperyCollider = null;
            vagon.m_deepSnowWalkObj = null;
            // SledBody lets the player move vertically relative to this hitch on slopes.
            var hitch = new Vector3(0, .65f, 3.1f);
            vagon.m_lineAttachPoints0.localPosition = new Vector3(-.8f, .86f, 2.24f);
            vagon.m_lineAttachPoints1.localPosition = new Vector3(.8f, .86f, 2.24f);
            // Lengthen both diagonal ropes by 50% while keeping the hitch height and bow anchors fixed.
            var hand = hitch - vagon.m_attachOffset + vagon.m_lineAttachOffset;
            var rope = hand - vagon.m_lineAttachPoints0.localPosition;
            float length = rope.magnitude * 1.5f;
            hitch.z += Mathf.Sqrt(length * length - rope.x * rope.x - rope.y * rope.y) - rope.z;
            vagon.m_attachPoint.localPosition = hitch;
            prefab.GetComponent<LineRenderer>().enabled = false;
            prefab.GetComponent<DisableInPlacementGhost>().m_objects.Clear();

            var body = prefab.GetComponent<Rigidbody>();
            body.linearDamping = 0;
            body.angularDamping = 1;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var wear = prefab.GetComponent<WearNTear>();
            wear.m_new = wear.m_worn = wear.m_broken = null;
            wear.m_autoCreateFragments = false;
            wear.m_health = 1000;

            var piece = prefab.GetComponent<Piece>();
            piece.m_primaryTarget = piece.m_randomTarget = false;
            piece.m_canBeRemoved = true;
            // The outline would be hidden under a metre of snow, so a spot has to be cleared first.
            piece.m_allowedInDeepSnow = false;

            AddColliders(prefab.transform);
            var storage = vagon.m_container;
            Object.DestroyImmediate(storage.GetComponent<Collider>());
            storage.m_width = 6;
            storage.m_height = 5;
            storage.m_discoverStat = PlayerStatType.None;
            // Three action areas split the sled along its length. The front one has no component
            // of its own, so it leads to Vagon on the root, which handles pulling.
            ActionArea(storage.transform, -3.04f, -.24f, 1.46f);
            ActionArea(new GameObject("pull").transform, 1.56f, 2.6f, 1.5f, prefab.transform);
            var seat = new GameObject("seat");
            ActionArea(seat.transform, -.24f, 1.56f, 1.96f, prefab.transform);
            seat.AddComponent<SledSeat>();
            var rider = new GameObject(SledBody.RiderPoint);
            rider.transform.SetParent(prefab.transform, false);
            // The feet rest on the foot board, and the knees bend over the front edge of the seat.
            rider.transform.localPosition = new Vector3(0, .79f, .42f);

            SledModules.Configure(prefab, visual.transform);
            PieceManager.Instance.AddPiece(new CustomPiece(prefab, false, new PieceConfig
            {
                Name = "Sled",
                Description = "Carries baggage. Pull it uphill and ride it down.",
                PieceTable = PieceTables.Hammer,
                Category = PieceCategories.Misc,
                CraftingStation = CraftingStations.Workbench,
                Icon = RenderManager.Instance.Render(prefab, RenderManager.IsometricRotation),
                Requirements = new[]
                {
                    new RequirementConfig("FineWood", 10), new RequirementConfig("Bronze", 2),
                    new RequirementConfig("BronzeNails", 10)
                }
            }));
        }

        // The fitted modules contain wood too, next to parts made of stone, metal and hide.
        private static void UseWood(GameObject visual, Material wood)
        {
            foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i] && slots[i].name == "NA_SledWood") slots[i] = wood;
                renderer.sharedMaterials = slots;
            }
        }

        private static void AddCargo(Vagon vagon, Transform visual)
        {
            vagon.m_loadVis = new List<Vagon.LoadData>();
            // Use the same crate the container drops on destruction, without its physics,
            // inventory or network identity. All four loads share the sled's storage.
            var crate = vagon.m_container.m_destroyedLootPrefab;
            var mesh = crate ? crate.GetComponentInChildren<MeshFilter>(true) : null;
            if (!mesh || !mesh!.TryGetComponent<MeshRenderer>(out var renderer)) return;
            void Load(int percent, float x, float z, float yaw)
            {
                var box = new GameObject("Cargo");
                box.SetActive(false);
                box.transform.SetParent(visual, false);
                box.transform.localPosition = new Vector3(x, .78f, z);
                // All four crates still fit underneath the shelf and the stove supports.
                box.transform.localScale = Vector3.one * Mathf.Min(1, .57f / mesh.sharedMesh.bounds.size.y);
                box.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                box.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                box.AddComponent<MeshRenderer>().sharedMaterial = renderer.sharedMaterial;
                vagon.m_loadVis.Add(new Vagon.LoadData { m_gameobject = box, m_minPercentage = percent });
            }
            Load(1, -.405f, -.93f, -3);
            Load(25, .405f, -.97f, 2);
            Load(50, .405f, -2.19f, -4);
            Load(75, -.405f, -2.24f, 1);
        }

        private static void AddColliders(Transform root)
        {
            foreach (float side in new[] { -.8f, .8f })
            {
                Runner(root, new Vector3(side, .12f, -.72f), 0, 4.48f);
                Runner(root, new Vector3(side, .46f, 1.86f), -45, 1.4f);
            }
            Box(root, "deck", new Vector3(0, .72f, -.64f), new Vector3(1.92f, .2f, 4.68f));
            Box(root, "rails", new Vector3(0, 1.14f, -1.54f), new Vector3(1.96f, .64f, 2.68f));
        }

        private static void Runner(Transform root, Vector3 center, float pitch, float length)
        {
            var part = Part(root, "runner", "vehicle", center);
            part.localRotation = Quaternion.Euler(pitch, 0, 0);
            var shape = part.gameObject.AddComponent<CapsuleCollider>();
            shape.direction = 2;
            shape.radius = .12f;
            shape.height = length;
        }

        private static void Box(Transform root, string name, Vector3 center, Vector3 size) =>
            Part(root, name, "vehicle", center).gameObject.AddComponent<BoxCollider>().size = size;

        private static Transform Part(Transform root, string name, string layer, Vector3 position)
        {
            var part = new GameObject(name) { layer = LayerMask.NameToLayer(layer) }.transform;
            part.SetParent(root, false);
            part.localPosition = position;
            return part;
        }

        // Nothing collides with this layer, but the player's crosshair and the hammer still find it.
        private static void ActionArea(Transform area, float back, float front, float height, Transform? parent = null)
        {
            if (parent) area.SetParent(parent, false);
            area.gameObject.layer = LayerMask.NameToLayer("piece_nonsolid");
            area.localPosition = new Vector3(0, height / 2, (back + front) / 2);
            area.localRotation = Quaternion.identity;
            area.localScale = Vector3.one;
            var box = area.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(2.24f, height, front - back);
        }
    }

    internal sealed class SledSeat : MonoBehaviour, Hoverable, Interactable
    {
        public string GetHoverName() => "Sled";
        public string GetHoverText() => Localization.instance.Localize("Sled\n[<color=yellow><b>$KEY_Use</b></color>] Sit");
        public float GetHoverOffset() => 0;
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

        public bool Interact(Humanoid human, bool hold, bool alt)
        {
            if (!hold && human is Player player) GetComponentInParent<SledBody>().RequestRide(player);
            return false;
        }
    }
}
