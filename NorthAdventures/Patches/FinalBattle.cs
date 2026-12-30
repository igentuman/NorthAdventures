using HarmonyLib;
using NorthAdventures.Content;
using UnityEngine;

namespace NorthAdventures.Patches
{
    [HarmonyPatch]
    internal static class FinalBattle
    {
        [HarmonyPrefix, HarmonyPatch(typeof(Humanoid), nameof(Humanoid.OnAttackTrigger))]
        private static bool SwordImpact(Humanoid __instance) => IceGate.OnHit(__instance);

        private const string Invasion = "jotun_invasion";

        [HarmonyPrefix, HarmonyPatch(typeof(PersistentEventSystem), "RPC_RequestStartEvent")]
        private static bool AllowEvent(PersistentEventSystem __instance, int sourceEventId) =>
            (uint)sourceEventId < __instance.m_possibleEvents.Count &&
            __instance.m_possibleEvents[sourceEventId].internalName != Invasion;

        [HarmonyPostfix, HarmonyPatch(typeof(PersistentEventSystem), nameof(PersistentEventSystem.Load))]
        private static void ClearInvasions(PersistentEventSystem __instance) =>
            __instance.m_activePersistentEvents.list.RemoveAll(e => e.internalName == Invasion);

        // Reuse the crystal's persistent ZDO so revisiting a room cannot duplicate Reto.
        [HarmonyPostfix, HarmonyPatch(typeof(ZNetView), "Awake")]
        private static void ReplaceCrystal(ZNetView __instance)
        {
            if (!__instance.IsValid() || !__instance.TryGetComponent<TriggerPersistentEventOnDestroy>(out _) ||
                Utils.GetPrefabName(__instance.gameObject) != "BlackIce_Start") return;

            var reto = ZNetScene.instance.GetPrefab(Creatures.Reto);
            if (!reto) return;
            foreach (Transform child in __instance.transform) child.gameObject.SetActive(false);
            __instance.GetComponent<StaticPhysics>().enabled = false;
            var spawner = __instance.gameObject.AddComponent<CreatureSpawner>();
            spawner.m_creaturePrefab = reto;
            spawner.m_respawnTimeMinuts = 0;
            spawner.m_setPatrolSpawnPoint = true;
        }

        // The first Frozen King is placed with the dungeon. The indoor altar only resummons him.
        [HarmonyPrefix, HarmonyPatch(typeof(OfferingBowl), "Awake")]
        private static bool RemoveAltars(OfferingBowl __instance)
        {
            if (__instance.m_setGlobalKey != Bosses.GateOpen &&
                (!__instance.m_bossPrefab || __instance.m_bossPrefab.name != "FrozenKing")) return true;
            __instance.gameObject.SetActive(false);
            return false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(ConditionalObject), "Awake")]
        private static void Seal(ConditionalObject __instance)
        {
            if (__instance.m_globalKeyCondition != Bosses.GateOpen || !__instance.m_disableOnCondition ||
                !__instance.TryGetComponent<ZNetView>(out var view)) return;
            var ice = __instance.m_enableObject.GetComponentInChildren<BoxCollider>(true);
            if (ice) ice.gameObject.AddComponent<IceGate>().Bind(view, ice);
        }
    }
}
