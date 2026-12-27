using System;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal sealed class SledModules : MonoBehaviour
    {
        internal const string Stove = "NA_SledStove", Bunk = "NA_SledBunk", Pot = "NA_SledPot", Mead = "NA_SledMead";
        internal static readonly int BunkId = Bunk.GetStableHashCode();
        public GameObject stove = null!, bunk = null!, pot = null!, mead = null!, embers = null!;
        public Transform pillow = null!, fuelArea = null!, oven = null!, barrelArea = null!;
        internal CraftingStation station = null!;
        internal ZNetView View { get; private set; } = null!;
        internal ZDO Data => View.GetZDO();
        internal long Checkpoint => Data.GetLong(BunkId);
        internal bool Occupied => bunk.activeSelf && Player.GetClosestPlayer(pillow.position, .45f) is Player sleeper && sleeper.InBed();
        internal SledKitchen Kitchen { get; private set; } = null!;

        internal static void Configure(GameObject sled, Transform visual)
        {
            var modules = sled.AddComponent<SledModules>();
            GameObject Module(string name, string title, string description, params RequirementConfig[] cost)
            {
                var mesh = visual.Find(name).gameObject;
                // Jötunn's CreateEmptyPrefab includes a cube that would also appear in the hammer icon.
                var ghost = new GameObject(name);
                ghost.transform.SetParent(sled.transform.parent, false);
                ghost.AddComponent<ZNetView>().m_persistent = true;
                var piece = ghost.AddComponent<Piece>();
                piece.m_placeEffect = sled.GetComponent<Piece>().m_placeEffect;
                Object.Instantiate(mesh, ghost.transform, false);
                PieceManager.Instance.AddPiece(new CustomPiece(ghost, false, new PieceConfig
                {
                    Name = title, Description = description, PieceTable = PieceTables.Hammer,
                    Category = PieceCategories.Misc, Requirements = cost,
                    Icon = RenderManager.Instance.Render(ghost, RenderManager.IsometricRotation)
                }));
                mesh.SetActive(false);
                return mesh;
            }

            modules.stove = Module(Stove, "Sled stove", "Fit to a sled. Burns wood in any weather. Roast food in the upper opening.",
                new RequirementConfig("Stone", 12), new RequirementConfig("Bronze", 2));
            modules.bunk = Module(Bunk, "Sled sleeping shelf", "Fit to a sled. Sleep on hides and respawn beside the sled.",
                new RequirementConfig("FineWood", 6), new RequirementConfig("DeerHide", 4));
            modules.pot = Module(Pot, "Sled cauldron", "Fit to a sled stove to cook cauldron recipes.",
                new RequirementConfig("Tin", 10));
            modules.mead = Module(Mead, "Sled mead ketill", "Fit to a sled stove. Includes a small fermenter.",
                new RequirementConfig("Tin", 5), new RequirementConfig("FineWood", 5), new RequirementConfig("Bronze", 2));
            modules.embers = visual.Find("NA_SledEmbers").gameObject;
            modules.embers.SetActive(false);
            var renderer = modules.embers.GetComponent<MeshRenderer>();
            var coal = new Material(renderer.sharedMaterial);
            coal.DisableKeyword("_METALLICGLOSSMAP");
            coal.SetFloat("_Metallic", 0);
            coal.SetFloat("_Glossiness", .05f);
            coal.color = new Color(.26f, .12f, .05f);
            coal.EnableKeyword("_EMISSION");
            coal.SetColor("_EmissionColor", new Color(.22f, .015f, .002f));
            renderer.sharedMaterial = coal;
            SledFlame.Configure(modules.embers);

            Transform Area(string name, Vector3 pos, Vector3 size)
            {
                var go = new GameObject(name) { layer = LayerMask.NameToLayer("piece_nonsolid") };
                go.SetActive(false);
                go.transform.SetParent(sled.transform, false);
                go.transform.localPosition = pos;
                var shape = go.AddComponent<BoxCollider>();
                shape.isTrigger = true;
                shape.size = size;
                go.AddComponent<SledUse>();
                return go.transform;
            }
            modules.pillow = Area(Bunk, new Vector3(.45f, 1.87f, -1.78f), new Vector3(1.13f, .64f, 2.4f));
            modules.oven = Area(Stove, new Vector3(-.51f, 2.23f, -2.47f), new Vector3(.95f, .54f, 1.04f));
            modules.fuelArea = Area("Fuel", new Vector3(-.51f, 1.72f, -2.47f), new Vector3(.95f, .48f, 1.04f));
            modules.barrelArea = Area(Mead, new Vector3(-.54f, 1.92f, -1.43f), new Vector3(.98f, .9f, .9f));
        }

        private void AddStation()
        {
            // InventoryGui.DoCrafting reads the ZDO directly from the station object.
            // Keep the clickable opening on the stove and the station on the networked sled.
            station = gameObject.AddComponent<CraftingStation>();
            station.m_name = "Sled stove";
            station.m_icon = ZNetScene.instance.GetPrefab("piece_cauldron").GetComponent<CraftingStation>().m_icon;
            station.m_useDistance = 7;
            station.m_discoverRange = 0;
            station.m_craftingSkill = Skills.SkillType.Cooking;
            station.m_canRepair = station.m_craftRequireFire = station.m_craftRequireRoof = false;
        }

        internal static bool IsModule(string name) => name == Stove || name == Bunk || name == Pot || name == Mead;

        internal bool CanInstall(string name, bool flash) =>
            View && View.IsValid() && !GetComponent<Vagon>().InUse() &&
            (name == Bunk ? Checkpoint == 0 : !Data.GetBool(name)) &&
            (name == Bunk || name == Stove || Data.GetBool(Stove)) &&
            !Location.IsInsideNoBuildLocation(transform.position) && PrivateArea.CheckAccess(transform.position, 0, flash);

        internal void Install(Piece piece)
        {
            View.ClaimOwnership();
            string name = piece.name;
            if (name == Bunk) Data.Set(BunkId, BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0));
            else Data.Set(name, true);
            Refresh();
            piece.m_placeEffect.Create(transform.position, transform.rotation);
        }

        private void Awake()
        {
            View = GetComponent<ZNetView>();
            if (View.GetZDO() == null) return;
            Kitchen = new SledKitchen(this);
            GetComponent<WearNTear>().m_onDestroyed += OnRemoved;
            InvokeRepeating(nameof(Refresh), 0, .5f);
        }

        private void Refresh()
        {
            if (!View.IsValid()) return;
            bool installed = Data.GetBool(Stove);
            stove.SetActive(installed);
            if (installed && !station) AddStation();
            oven.gameObject.SetActive(installed);
            fuelArea.gameObject.SetActive(installed);
            pot.SetActive(installed && Data.GetBool(Pot));
            mead.SetActive(installed && Data.GetBool(Mead));
            barrelArea.gameObject.SetActive(mead.activeSelf);
            bunk.SetActive(Checkpoint != 0);
            pillow.gameObject.SetActive(bunk.activeSelf);
            if (installed) Kitchen.Refresh();
            if (bunk.activeSelf) SledSpawn.Track(this);
        }

        private void OnRemoved()
        {
            if (bunk.activeSelf && SledSpawn.Current(this)) Game.instance.GetPlayerProfile().ClearCustomSpawnPoint();
            if (!View.IsOwner()) return;
            Kitchen.DropContents();
            foreach (var module in new[] { stove, bunk, pot, mead })
            {
                if (!module.activeSelf) continue;
                var recipe = ZNetScene.instance.GetPrefab(module.name).GetComponent<Piece>();
                if (ZoneSystem.instance.GetGlobalKey(recipe.FreeBuildKey())) continue;
                foreach (var cost in recipe.m_resources)
                    if (cost.m_recover) Drop(cost.m_resItem, cost.m_amount);
            }
        }

        internal void Drop(ItemDrop item, int count, bool cheated = false)
        {
            var data = item.m_itemData.Clone();
            data.m_dropPrefab = item.gameObject;
            data.m_cheated = (cheated || Data.GetInt(ZDOVars.s_cheated) == 2) && !PlayerProfile.s_bypassCheatChecks;
            ItemDrop.DropItem(data, count, transform.TransformPoint(0, 1.5f, -3.32f), Quaternion.identity);
        }

        private void OnDestroy() => Kitchen?.Dispose();
    }

    internal sealed class SledFlame : MonoBehaviour
    {
        private Light glow = null!;

        internal static void Configure(GameObject embers)
        {
            var shader = WinterAssets.Load<Shader>("NorthFlame");
            if (!shader || !shader!.isSupported)
            {
                Plugin.Log.LogWarning("Missing or unsupported NorthFlame shader. Rebuild the winter assets.");
                return;
            }
            // This volume fits between the sill and the grate. Its parent switches off with the fuel.
            var volume = GameObject.CreatePrimitive(PrimitiveType.Cube);
            volume.name = "Stove flame";
            volume.transform.SetParent(embers.transform, false);
            volume.transform.localPosition = new Vector3(-.51f, 1.808f, -2.66f);
            volume.transform.localScale = new Vector3(.426f, .19f, .134f);
            Object.DestroyImmediate(volume.GetComponent<Collider>());
            var mesh = volume.GetComponent<MeshRenderer>();
            mesh.sharedMaterial = new Material(shader);
            mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mesh.receiveShadows = false;
            volume.AddComponent<SledFlame>();
        }

        private void Awake()
        {
            var source = new GameObject("Firelight");
            source.transform.SetParent(transform, false);
            source.transform.localPosition = new Vector3(0, 0, -1.45f);
            glow = source.AddComponent<Light>();
            glow.color = new Color(1, .41f, .105f);
            glow.range = 3;
        }

        private void Update() => glow.intensity = .85f + .55f * Mathf.PerlinNoise(Time.time * 6, 1.7f);
    }
}
