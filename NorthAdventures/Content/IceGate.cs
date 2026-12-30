using System.Collections;
using UnityEngine;

namespace NorthAdventures.Content
{
    internal sealed class IceGate : MonoBehaviour, Hoverable, Interactable
    {
        private const string Request = "NA_RequestThrust", Accept = "NA_BeginThrust";
        private ZNetView view = null!;
        private BoxCollider ice = null!;
        private float reservedUntil;
        private float requestedUntil;
        private bool striking;
        private static IceGate? activeThrust;
        private bool hitIce;

        internal static bool OnHit(Humanoid attacker)
        {
            if (!activeThrust || attacker != Player.m_localPlayer) return true;
            activeThrust!.hitIce = true;
            return false;
        }

        private void OnDisable()
        {
            if (activeThrust == this) activeThrust = null;
            striking = false;
        }

        internal void Bind(ZNetView wall, BoxCollider collider)
        {
            view = wall;
            ice = collider;
            view.Register<long>(Request, Reserve);
            view.Register(Accept, Begin);
            view.Register<Vector3>("NA_ChargeBlade", ChargeBlade);
            view.Register<Vector3>("NA_ShatterBlade", ShatterBlade);
        }

        public string GetHoverName() => "$na_seal";
        public string GetHoverText() => Localization.instance.Localize(GetHoverName() +
            "\n[<color=yellow><b>$KEY_Use</b></color>] " +
            "$na_plunge");
        public float GetHoverOffset() => 0;
        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

        private static ItemDrop.ItemData? Sword(Player player)
        {
            var held = player.GetCurrentWeapon();
            if (held?.m_dropPrefab && held.m_dropPrefab.name == Creatures.Sword) return held;
            return player.GetInventory().GetItem(Creatures.Sword, isPrefabName: true);
        }

        private bool CanStrike(Player player) => player && !player.IsDead() && !player.IsTeleporting() &&
            view.IsValid() && !ZoneSystem.instance.GetGlobalKey(Bosses.GateOpen) &&
            Vector3.Distance(ice.ClosestPoint(player.transform.position), player.transform.position) <= 3f;

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || striking || Time.time < requestedUntil || !(user is Player player) ||
                player != Player.m_localPlayer || !CanStrike(player)) return false;
            if (!ZoneSystem.instance.GetGlobalKey(Bosses.RetoDefeated) || Sword(player) == null)
            {
                player.Message(MessageHud.MessageType.Center, "$na_need_dyrnwyn");
                return false;
            }
            requestedUntil = Time.time + 3;
            view.InvokeRPC(Request, player.GetPlayerID());
            // Player.Interact would otherwise override the thrust with the pickup animation.
            return false;
        }

        // Only one client may spend a sword. A disconnected player cannot lock the gate forever.
        private void Reserve(long sender, long playerId)
        {
            var player = Player.GetPlayer(playerId);
            if (!view.IsOwner() || Time.time < reservedUntil || !CanStrike(player) ||
                player.GetOwner() != sender || !ZoneSystem.instance.GetGlobalKey(Bosses.RetoDefeated)) return;
            reservedUntil = Time.time + 5;
            view.InvokeRPC(sender, Accept);
        }

        private void Begin(long sender)
        {
            var player = Player.m_localPlayer;
            if (!isActiveAndEnabled || Time.time >= requestedUntil || !CanStrike(player) ||
                sender != view.GetZDO().GetOwner()) return;
            requestedUntil = 0;
            var sword = Sword(player);
            if (sword == null || (player.GetCurrentWeapon() != sword && !player.EquipItem(sword))) return;
            StartCoroutine(Thrust(player, sword));
        }

        private IEnumerator Thrust(Player player, ItemDrop.ItemData sword)
        {
            striking = true;
            Vector3 chest = player.transform.position + Vector3.up * 1.3f;
            Vector3 hit = ice.ClosestPoint(chest);
            Vector3 direction = (hit - chest).normalized;
            player.SetLookDir(direction);
            player.FaceLookDirection();
            Effect("sfx_prespawnLastBossGate", hit);
            yield return new WaitForSeconds(.35f);
            if (CanStrike(player) && player.GetCurrentWeapon() == sword && !player.InAttack() &&
                !player.IsStaggering() && !player.InDodge())
            {
                view.InvokeRPC(ZNetView.Everybody, "NA_ChargeBlade", hit);
                hitIce = false;
                activeThrust = this;
                player.GetComponent<ZSyncAnimation>().SetTrigger(sword.m_shared.m_secondaryAttack.m_attackAnimation);
                // Interruptions may end the clip without an attack event. Never spend the sword on timeout.
                float deadline = Time.time + 2.5f;
                while (!hitIce && Time.time < deadline && CanStrike(player) && !player.IsStaggering() &&
                       !player.InDodge() && player.GetCurrentWeapon() == sword) yield return null;
                activeThrust = null;
                if (hitIce && CanStrike(player) && player.GetCurrentWeapon() == sword)
                    BreakSeal(player, sword, hit);
            }
            striking = false;
        }

        private void BreakSeal(Player player, ItemDrop.ItemData sword, Vector3 hit)
        {
            player.UnequipItem(sword, false);
            if (!player.GetInventory().RemoveItem(sword)) return;
            ZoneSystem.instance.SetGlobalKey(Bosses.GateOpen);
            view.InvokeRPC(ZNetView.Everybody, "NA_ShatterBlade", hit);
            Effect("vfx_LastBossGate_destroyed", view.transform.position);
            Effect("sfx_frozenking_attackmelee_single_impact", hit);
            Effect("sfx_ice_destroyed", hit);
            Effect("sfx_metalbars_break", hit);
            Effect("vfx_FireballHit", hit - Outward(hit) * 1.6f);
            Effect("vfx_ice_destroyed", hit);
        }

        private void ChargeBlade(long sender, Vector3 hit)
        {
            if (isActiveAndEnabled && Vector3.Distance(hit, ice.ClosestPoint(hit)) <= .5f)
                DyrnwynFlash.Play(hit, Outward(hit), false);
        }

        private Vector3 Outward(Vector3 hit)
        {
            Vector3 normal = view.transform.forward;
            return Vector3.Dot(hit - view.transform.position, normal) < 0 ? -normal : normal;
        }

        private void ShatterBlade(long sender, Vector3 hit)
        {
            if (!ice.enabled || Vector3.Distance(hit, ice.ClosestPoint(hit)) > .5f) return;
            // Reuse only the fragment meshes. Spawning their item prefabs would give the sword back.
            Vector3 outward = Outward(hit);
            DyrnwynFlash.Play(hit, outward, true);
            for (int i = 0; i < 3; i++)
            {
                string part = i == 0 ? "Tip" : i == 1 ? "Blade" : "Hilt";
                var source = ZNetScene.instance.GetPrefab("Dyrnwyn" + part + "Fragment");
                var mesh = source ? source.GetComponentInChildren<MeshFilter>(true) : null;
                if (!mesh) continue;
                var shard = new GameObject("Broken Dyrnwyn");
                shard.transform.SetPositionAndRotation(hit + outward * (.1f + .38f * i),
                    Quaternion.FromToRotation(Vector3.up, -outward));
                shard.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                shard.AddComponent<MeshRenderer>().sharedMaterials = mesh.GetComponent<MeshRenderer>().sharedMaterials;
                var body = shard.AddComponent<Rigidbody>();
                body.linearVelocity = outward * 2.2f + Vector3.up * (4 - i) + view.transform.right * ((i - 1) * 3f);
                body.angularVelocity = view.transform.right * (i == 1 ? -7 : 5);
                Destroy(shard, 1.5f);
            }
        }

        private void Effect(string name, Vector3 position)
        {
            var prefab = ZNetScene.instance.GetPrefab(name);
            if (prefab) Instantiate(prefab, position, view.transform.rotation);
        }
    }
}
