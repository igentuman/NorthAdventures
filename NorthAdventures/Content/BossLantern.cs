using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace NorthAdventures.Content
{
    internal static class BossLantern
    {
        internal const string Name = "NA_BossLantern";
        private const float Size = .5f;
        private static int boss;
        private static Vector3? altar;
        private static float nextCheck;

        internal static void Register()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
            var item = new CustomItem(Name, "Lantern", new ItemConfig
            {
                Name = "$na_lantern",
                Description = "$na_lantern_desc",
                // The world has no map, so a lost lantern must be replaceable without a workbench.
                Requirements = new[] { new RequirementConfig("Wood", 5), new RequirementConfig("Flint", 2) }
            });
            var shared = item.ItemDrop.m_itemData.m_shared;
            shared.m_useDurability = false;
            shared.m_maxQuality = 1;
            // The game shows "attach" in the hand and "attach_back" when the lantern is put away.
            var held = item.ItemPrefab.transform.Find("attach/equiped");
            var stowed = item.ItemPrefab.transform.Find("attach_back/default");
            Shrink(item.ItemPrefab.transform.Find("default"));
            Shrink(held);
            Shrink(stowed);
            // Keeps the lantern hanging from the hand, where its joint is attached.
            held.localPosition *= Size;
            // The original drag tilts the lantern back by about 30 degrees at running speed.
            var body = held.GetComponent<Rigidbody>();
            body.linearDamping = .1f;
            body.angularDamping = 4;
            // The model stands on its pivot, but on the belt it hangs from the top.
            float height = stowed.GetComponent<MeshFilter>().sharedMesh.bounds.max.y;
            stowed.localPosition += stowed.localRotation * Vector3.up * (height * stowed.localScale.y);
            AddBeam(held);
            AddBeam(stowed);
            ItemManager.Instance.AddItem(item);
        }

        private static void Shrink(Transform part)
        {
            part.localScale *= Size;
            // Neither the light nor the glow follows the scale of the model.
            part.Find("Point Light").GetComponent<Light>().intensity = .8f;
            var glow = part.Find("flare").GetComponent<ParticleSystem>().main;
            glow.startSizeMultiplier *= Size;
        }

        private static void AddBeam(Transform parent)
        {
            var beam = new GameObject("NA_BossBeam");
            beam.transform.SetParent(parent, false);
            beam.transform.localPosition = parent.Find("Point Light").localPosition;
            var light = beam.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1, .72f, .3f);
            light.intensity = 1.3f;
            light.range = 45;
            light.spotAngle = 60;
            light.shadows = LightShadows.Soft;
            // Without this gap the player's body would block the beam to an altar behind them.
            light.shadowNearPlane = 1.2f;
            // Turns off the shadows of distant lanterns, as the game does for its own lights.
            beam.AddComponent<LightLod>().m_lightLod = false;
            beam.AddComponent<BossBeam>();
        }

        internal static void Reset()
        {
            boss = 0;
            altar = null;
            nextCheck = 0;
        }

        internal static Vector3? Altar()
        {
            // The character preview in the main menu also shows equipped items.
            if (!Game.instance || !ZoneSystem.instance) return null;
            if (Time.time < nextCheck) return altar;
            nextCheck = Time.time + 2;
            int next = Bosses.Destination(ZoneSystem.instance.GetGlobalKey);
            if (next != boss) altar = null;
            boss = next;
            // The server echoes the destination ID as the pin type.
            if (boss == Bosses.Morkhalla && altar == null && Player.m_localPlayer)
                Game.instance.DiscoverClosestLocation("MorkBorg", Player.m_localPlayer.transform.position, Name, boss, false);
            else if (boss > 0 && boss != Bosses.Morkhalla && altar == null)
                Game.instance.DiscoverClosestLocation(Locations.Required[boss], Vector3.zero, Name, boss, false);
            return altar;
        }

        internal static void Found(int number, Vector3 position)
        {
            if (number == boss) altar = position;
        }
    }

    internal sealed class BossBeam : MonoBehaviour
    {
        // How far the arm has moved from the game's own pose (0) to the raised one (1).
        internal float Raised;
        // How far the arm has stretched from the standing pose (0) to the running one (1).
        internal float Reach;
        private Light beam = null!;

        private void Awake() => beam = GetComponent<Light>();

        // Runs after the animation, so the beam holds its direction while the lantern swings.
        private void LateUpdate()
        {
            var altar = BossLantern.Altar();
            beam.enabled = altar.HasValue;
            if (altar == null) return;
            Vector3 way = altar.Value - transform.position;
            way.y = 0;
            // A slight tilt puts the light on the ground ahead instead of the sky.
            way.y = -.15f * way.magnitude;
            transform.rotation = Quaternion.LookRotation(way);
        }
    }
}
