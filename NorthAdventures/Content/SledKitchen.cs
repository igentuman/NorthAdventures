using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NorthAdventures.Content
{
    internal sealed class SledKitchen
    {
        private const string End = "NA_FireEnd", Supplied = "NA_Supplied", Brew = "NA_Brew", Ready = "NA_BrewReady";
        private const string Add = "NA_SledAdd", Take = "NA_SledTake", Receipt = "NA_SledReceipt";
        private static readonly string[] Slots = { "NA_Grill0", "NA_Grill1" };
        private readonly SledModules sled;
        private readonly List<Recipe> menu = new List<Recipe>();
        private readonly Dictionary<Recipe, ItemDrop> roasts = new Dictionary<Recipe, ItemDrop>();
        private readonly GameObject?[] food = new GameObject?[2];
        private GameObject? heat;
        private int upgrades = -1;
        private float nextUse;
        private int sequence;
        private readonly Dictionary<int, (long owner, ItemDrop.ItemData item)> pending =
            new Dictionary<int, (long, ItemDrop.ItemData)>();
        private ZDO Data => sled.Data;
        private static long Now => ZNet.instance.GetTime().Ticks;
        private static GameObject Prefab(string name) => ZNetScene.instance.GetPrefab(name);
        private static Fireplace Fire => Prefab("fire_pit").GetComponent<Fireplace>();
        private static Fermenter Barrel => Prefab("fermenter").GetComponent<Fermenter>();
        private static long Interval => TimeSpan.FromSeconds(Fire.m_secPerFuel).Ticks;
        private int Wood => SledFire.Wood(Now, Data.GetLong(End), Interval);
        private long Burned => SledFire.Burned(Now, Data.GetLong(End), Data.GetLong(Supplied));
        internal bool Lit => sled.stove.activeSelf && Data.GetLong(End) > Now;
        private CookingStation.ItemConversion[]? grill;
        private CookingStation.ItemConversion[] Grill => grill ??=
            Prefab("piece_cookingstation_iron").GetComponent<CookingStation>().m_conversion
                .Concat(Prefab("piece_cookingstation").GetComponent<CookingStation>().m_conversion)
                .GroupBy(c => c.m_from.name).Select(g => g.First()).ToArray();
        private static Fermenter.ItemConversion? Batch(string name) => Barrel.m_conversion.Find(c => c.m_from.name == name);

        internal SledKitchen(SledModules modules)
        {
            sled = modules;
            sled.View.Register<int, string, string, bool>(Add, OnAdd);
            sled.View.Register<int, bool>(Receipt, OnReceipt);
            sled.View.Register<bool>(Take, OnTake);
        }

        internal void Refresh()
        {
            bool lit = Lit;
            if (lit != sled.embers.activeSelf)
            {
                sled.embers.SetActive(lit);
                if (lit)
                {
                    var source = Fire.GetComponentsInChildren<EffectArea>(true)
                        .First(area => (area.m_type & EffectArea.Type.Heat) != 0);
                    heat = new GameObject("Stove heat") { layer = source.gameObject.layer };
                    heat.SetActive(false);
                    heat.transform.SetParent(sled.transform, false);
                    heat.transform.localPosition = new Vector3(-.51f, 1.8f, -2.55f);
                    heat.AddComponent<SphereCollider>().radius = source.GetComponent<SphereCollider>().radius;
                    heat.AddComponent<EffectArea>().m_type = EffectArea.Type.Heat | EffectArea.Type.Fire;
                    heat.SetActive(true);
                }
                else Object.Destroy(heat);
            }
            for (int i = 0; i < Slots.Length; ++i)
            {
                var item = Result(Slots[i], out _);
                if (food[i] && food[i]!.name == item?.name) continue;
                if (food[i]) Object.Destroy(food[i]);
                if (!item) continue;
                var model = item!.transform.Find("attach_cook") ?? item.transform.Find("attach");
                if (!model) continue;
                var display = Object.Instantiate(model.gameObject, sled.transform, false);
                display.name = item.name;
                display.transform.localPosition = new Vector3(-.62f + i * .22f, 2.06f, -2.66f);
                display.transform.localScale *= .46f;
                food[i] = display;
            }
        }

        // Recipes live only in this stove's inventory window. The ObjectDB and home stations stay unchanged.
        internal void Recipes(List<Recipe> available)
        {
            int flags = (sled.pot.activeSelf ? 1 : 0) | (sled.mead.activeSelf ? 2 : 0);
            if (flags != upgrades)
            {
                Dispose();
                upgrades = flags;
                foreach (var conversion in Grill)
                {
                    var recipe = ScriptableObject.CreateInstance<Recipe>();
                    recipe.name = "NA_Roast_" + conversion.m_from.name;
                    recipe.m_item = conversion.m_to;
                    recipe.m_craftingStation = sled.stoveStation;
                    recipe.m_resources = new[] { new Piece.Requirement { m_resItem = conversion.m_from, m_amount = 1 } };
                    menu.Add(recipe);
                    roasts.Add(recipe, conversion.m_from);
                }
                foreach (var source in ObjectDB.instance.m_recipes)
                {
                    if (!source.m_enabled || !source.m_item || !source.m_craftingStation) continue;
                    string station = source.m_craftingStation.name;
                    if (!(sled.pot.activeSelf && station == "piece_cauldron" ||
                          sled.mead.activeSelf && station == "piece_MeadCauldron")) continue;
                    var recipe = Object.Instantiate(source);
                    recipe.m_craftingStation = sled.stoveStation;
                    recipe.m_minStationLevel = 1;
                    menu.Add(recipe);
                }
            }
            available.Clear();
            available.AddRange(menu);
        }

        internal void Dispose()
        {
            foreach (var recipe in menu) Object.Destroy(recipe);
            menu.Clear();
            roasts.Clear();
        }

        internal bool Craft(Player player, Recipe recipe)
        {
            if (!Lit || !menu.Contains(recipe) || !sled.stoveStation.InUseDistance(player) ||
                !PrivateArea.CheckAccess(sled.transform.position)) return false;
            if (!roasts.TryGetValue(recipe, out var raw)) return true;
            Put(player, SledModules.Stove, raw, false);
            return false;
        }

        private ItemDrop? Result(string slot, out bool done)
        {
            done = false;
            string name = Data.GetString(slot);
            if (name.Length == 0) return null;
            var conversion = Grill.FirstOrDefault(c => c.m_from.name == name);
            if (conversion == null) return null;
            int stage = SledFire.Roast(Burned - Data.GetLong(slot + "Start"), TimeSpan.FromSeconds(conversion.m_cookTime).Ticks);
            done = stage != 0;
            return stage == 2 ? Prefab("Coal").GetComponent<ItemDrop>() : done ? conversion.m_to : conversion.m_from;
        }

        private string? FreeSlot() => Array.Find(Slots, slot => Data.GetString(slot).Length == 0);
        private bool Done()
        {
            foreach (string slot in Slots)
            {
                Result(slot, out bool done);
                if (done) return true;
            }
            return false;
        }

        internal string Hint(string area)
        {
            if (area == "Fuel") return $"$piece_fire_fuel {Wood}/{SledFire.Capacity}\n[<color=yellow>$KEY_Use</color>] $piece_use $item_wood";
            if (area == SledModules.Mead)
            {
                var batch = Batch(Data.GetString(Brew));
                if (batch == null) return "$na_fermenter\n[<color=yellow>$KEY_Use</color>] $piece_fermenter_add";
                return batch.m_from.m_itemData.m_shared.m_name + (Now < Data.GetLong(Ready) ?
                    " ($piece_fermenter_fermenting)" : "\n[<color=yellow>$KEY_Use</color>] $piece_fermenter_tap");
            }
            return "$na_stove\n[<color=yellow>$KEY_Use</color>] " + (Done() ? "$na_take_food" : "$na_cook") +
                "\n[<color=yellow>$KEY_HotbarUse</color>] $piece_cstand_cook";
        }

        internal bool Use(Player player, string area, bool hold, ItemDrop.ItemData? item = null)
        {
            if (hold && (area != "Fuel" || Time.time < nextUse)) return false;
            if (!PrivateArea.CheckAccess(sled.transform.position)) return false;
            if (area == "Fuel")
                return (item == null || item.m_dropPrefab.name == "Wood") && Put(player, area, Fire.m_fuelItem, hold);
            if (area == SledModules.Mead)
            {
                if (Data.GetString(Brew).Length > 0)
                {
                    if (Now >= Data.GetLong(Ready)) sled.View.InvokeRPC(Take, true);
                    return true;
                }
                var batch = Barrel.m_conversion.Find(c => item != null ? item.m_dropPrefab.name == c.m_from.name :
                    player.GetInventory().HaveItem(c.m_from.m_itemData.m_shared.m_name));
                if (batch != null) return Put(player, area, batch.m_from, false);
                player.Message(MessageHud.MessageType.Center, "$msg_noprocessableitems");
                return false;
            }
            if (item == null && Done())
            {
                sled.View.InvokeRPC(Take, false);
                return true;
            }
            if (!Lit)
            {
                player.Message(MessageHud.MessageType.Center, "$msg_needfire");
                return false;
            }
            if (item == null) return sled.stoveStation.Interact(player, false, false);
            var raw = Grill.FirstOrDefault(c => c.m_from.name == item.m_dropPrefab.name);
            return raw != null && Put(player, area, raw.m_from, false);
        }

        private bool Put(Player player, string area, ItemDrop raw, bool hold)
        {
            nextUse = Time.time + .2f;
            var inventory = player.GetInventory();
            string name = raw.m_itemData.m_shared.m_name;
            if (area == "Fuel" && Wood >= SledFire.Capacity)
            {
                if (!hold) player.Message(MessageHud.MessageType.Center, Localization.instance.Localize("$msg_cantaddmore", name));
                return false;
            }
            if (area == SledModules.Stove && FreeSlot() == null)
            {
                player.Message(MessageHud.MessageType.Center, "$msg_nocookroom");
                return false;
            }
            var input = inventory.GetItem(raw.name, -1, true);
            if (input == null)
            {
                if (!hold) player.Message(MessageHud.MessageType.Center, "$msg_outof " + name);
                return false;
            }
            if (!sled.View.HasOwner()) sled.View.ClaimOwnership();
            if (!inventory.RemoveOneItem(input)) return false;
            // The owner arbitrates the last fuel or grill slot when two clients use it together.
            var reserved = input.Clone();
            reserved.m_stack = 1;
            pending[++sequence] = (Data.GetOwner(), reserved);
            sled.View.InvokeRPC(Add, sequence, area, raw.name, input.m_cheated);
            return true;
        }

        private void OnReceipt(long sender, int request, bool accepted)
        {
            if (!pending.TryGetValue(request, out var saved) || saved.owner != sender) return;
            pending.Remove(request);
            if (accepted) return;
            if (!Player.m_localPlayer || !Player.m_localPlayer.GetInventory().AddItem(saved.item))
                ItemDrop.DropItem(saved.item, 1, sled.transform.position + Vector3.up * 2, Quaternion.identity);
        }

        private bool CanUse(long sender)
        {
            if (!sled.View.IsOwner() || !Data.GetBool(SledModules.Stove)) return false;
            foreach (var player in Player.GetAllPlayers())
                if (player.GetOwner() == sender && (player.transform.position - sled.oven.position).sqrMagnitude < 64)
                    return true;
            return false;
        }

        private void OnAdd(long sender, int request, string area, string name, bool cheated)
        {
            bool accepted = CanUse(sender) && TryAdd(area, name, cheated);
            sled.View.InvokeRPC(sender, Receipt, request, accepted);
            if (accepted) Refresh();
        }

        private bool TryAdd(string area, string name, bool cheated)
        {
            if (area == "Fuel" && name == "Wood" && Wood < SledFire.Capacity)
            {
                Data.Set(End, Math.Max(Now, Data.GetLong(End)) + Interval);
                Data.Set(Supplied, Data.GetLong(Supplied) + Interval);
            }
            else if (area == SledModules.Mead && Data.GetBool(SledModules.Mead) && Batch(name) != null && Data.GetString(Brew) == "")
            {
                Data.Set(Brew, name);
                Data.Set(Brew + "Cheated", cheated);
                Data.Set(Ready, Now + TimeSpan.FromSeconds(Barrel.m_fermentationDuration).Ticks);
            }
            else if (area == SledModules.Stove && Lit && FreeSlot() is string slot && Grill.Any(c => c.m_from.name == name))
            {
                Data.Set(slot, name);
                Data.Set(slot + "Cheated", cheated);
                Data.Set(slot + "Start", Burned);
            }
            else return false;
            return true;
        }

        private void OnTake(long sender, bool barrel)
        {
            if (!CanUse(sender)) return;
            if (barrel)
            {
                var batch = Batch(Data.GetString(Brew));
                if (batch == null || Now < Data.GetLong(Ready)) return;
                Data.Set(Brew, "");
                sled.Drop(batch.m_to, batch.m_producedItems, Data.GetBool(Brew + "Cheated"));
                return;
            }
            foreach (string slot in Slots)
            {
                var result = Result(slot, out bool done);
                if (!result || !done) continue;
                Data.Set(slot, "");
                sled.Drop(result!, 1, Data.GetBool(slot + "Cheated"));
            }
            Refresh();
        }

        internal void DropContents()
        {
            if (!sled.stove.activeSelf) return;
            foreach (string slot in Slots)
                if (Result(slot, out _) is ItemDrop item) sled.Drop(item, 1, Data.GetBool(slot + "Cheated"));
            var batch = Batch(Data.GetString(Brew));
            if (batch != null)
            {
                if (Now >= Data.GetLong(Ready)) sled.Drop(batch.m_to, batch.m_producedItems, Data.GetBool(Brew + "Cheated"));
                else sled.Drop(batch.m_from, 1, Data.GetBool(Brew + "Cheated"));
            }
        }
    }
}
