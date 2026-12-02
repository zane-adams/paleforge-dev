// PuzzleKit — PuzzleBridge.cs: The link to Asylum Zero's systems: items go in the game's Inventory, locks open
//   the inventory RE-style, messages use HintToast, notes use DocumentView, panels freeze the player like
//   GameMenu. Used by the Puzzle Test Room.

using System;
using System.Collections.Generic;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Connects PuzzleKit to Asylum Zero's own systems, so puzzles behave like the rest of the game:
    ///  - items go in the game's Inventory (Tab) and are used RE-style: press E on a lock or slot and the
    ///    inventory opens with only the items that fit usable;
    ///  - messages use HintToast, notes use DocumentView and are kept in the Files tab;
    ///  - on-screen panels freeze the player the same way GameMenu does (InputManager.onFoot + PlayerInteract);
    ///  - the game's PlayerInteract (E, the Interactable layer) uses PuzzleKit objects directly.
    /// If there's no game Inventory in the scene (PuzzleKit's own test player), it falls back to
    /// PuzzleKit's single held item + key ring.
    /// </summary>
    public static class PuzzleBridge
    {
        /// <summary>True when the game's player (with its Inventory) is in the scene.</summary>
        public static bool GameMode => global::Inventory.Instance != null;

        static PlayerInteractor kitPlayer;
        /// <summary>PuzzleKit's own test player, if the scene uses one (null in the game).</summary>
        public static PlayerInteractor KitPlayer
        {
            get
            {
                if (!kitPlayer) kitPlayer = UnityEngine.Object.FindAnyObjectByType<PlayerInteractor>();
                return kitPlayer;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            kitPlayer = null;
            registry.Clear();
            frozen.Clear();
            freezeDepth = 0;
            input = null;
        }

        // ------------------------------------------------------------------ messages + notes

        public static void Message(string text, float seconds = 3.5f)
        {
            if (string.IsNullOrEmpty(text)) return;
            global::HintToast.Show(text, seconds);
        }

        /// <summary>Opens the game's reading screen and files the note in the inventory's Files tab.</summary>
        public static void ShowNote(string title, string body, GameObject source)
        {
            var note = new global::NoteData { id = title, title = title, text = body };
            if (global::Inventory.Instance) global::Inventory.Instance.AddNote(note, source);
            global::DocumentView.Open(note, null);
        }

        // ------------------------------------------------------------------ freezing the player

        static readonly List<Behaviour> frozen = new List<Behaviour>();
        static global::InputManager input;
        static int freezeDepth;

        /// <summary>
        /// Stops the player moving, looking, interacting and switching weapons (like GameMenu, but without
        /// pausing time, so the Inventory's "stuck pause" safety net leaves PuzzleKit panels alone).
        /// Calls must be paired: Freeze(true) ... Freeze(false).
        /// </summary>
        public static void Freeze(bool on)
        {
            if (on)
            {
                if (freezeDepth++ > 0) return;
                PuzzleKitDemoPlayer.Freeze(99999f);
                var p = GameObject.FindGameObjectWithTag("Player");
                if (!p) return;
                input = p.GetComponentInChildren<global::InputManager>();
                if (input) input.onFoot.Disable();
                var ui = p.GetComponentInChildren<global::PlayerUI>();
                if (ui) ui.UpdateText(string.Empty);   // don't leave the old prompt on screen behind the panel
                foreach (var mb in p.GetComponentsInChildren<MonoBehaviour>())
                {
                    if (!mb.enabled) continue;
                    string n = mb.GetType().Name;
                    if (n == "PlayerInteract" || n == "WeaponSwitcher") { mb.enabled = false; frozen.Add(mb); }
                }
                // with the InputManager off, GameMenu.PlayerCanOpen() is false, so Tab / the map can't open over a panel
                if (input && input.enabled) { input.enabled = false; frozen.Add(input); }
            }
            else
            {
                if (freezeDepth == 0 || --freezeDepth > 0) return;
                PuzzleKitDemoPlayer.Unfreeze();
                foreach (var b in frozen) if (b) b.enabled = true;
                frozen.Clear();
                if (input && input.enabled) input.onFoot.Enable();
            }
        }

        // ------------------------------------------------------------------ items

        // Every PuzzleItem registers here by its display name (the game's inventory keys items by name).
        static readonly Dictionary<string, List<PuzzleItem>> registry = new Dictionary<string, List<PuzzleItem>>(StringComparer.OrdinalIgnoreCase);

        internal static void Register(PuzzleItem item)
        {
            if (!registry.TryGetValue(item.displayName, out var list)) registry[item.displayName] = list = new List<PuzzleItem>();
            if (!list.Contains(item)) list.Add(item);
        }

        static PuzzleItem WorldItem(string inventoryId)
        {
            if (inventoryId != null && registry.TryGetValue(inventoryId, out var list))
                foreach (var it in list) if (it && !it.gameObject.activeSelf) return it;   // the one that's "in the bag"
            return null;
        }

        /// <summary>PuzzleKit id for an inventory entry (or the game item's own name for game items).</summary>
        static string KitId(global::InventoryItem i)
        {
            if (i == null) return null;
            if (registry.TryGetValue(i.id, out var list) && list.Count > 0 && list[0]) return list[0].itemId;
            return i.id;
        }

        /// <summary>Does this inventory entry count as 'required'? Matches PuzzleKit ids and game item names, any case.</summary>
        static bool Fits(global::InventoryItem i, string required)
        {
            if (i == null || string.IsNullOrEmpty(required)) return false;
            return Eq(i.id, required) || Eq(i.displayName, required) || Eq(KitId(i), required);
        }

        static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Is the player carrying something that counts as 'required'?</summary>
        public static bool HasItem(string required)
        {
            var inv = global::Inventory.Instance;
            if (inv)
            {
                if (inv.Find(required) != null) return true;
                foreach (var kv in registry)
                    foreach (var it in kv.Value)
                        if (it && Eq(it.itemId, required) && inv.Find(kv.Key) != null) return true;
                return false;
            }
            var p = KitPlayer;
            return p && ((p.HeldItem && Eq(p.HeldItem.itemId, required)) || p.HasKey(required));
        }

        /// <summary>Does the player carry any PuzzleKit item that 'accept' allows (used by item slots)?</summary>
        public static bool HasAnyKitItem(Func<string, bool> accept)
        {
            var inv = global::Inventory.Instance;
            if (inv)
            {
                foreach (var kv in registry)
                    foreach (var it in kv.Value)
                        if (it && !it.gameObject.activeSelf && accept(it.itemId) && inv.Find(kv.Key) != null) return true;
                return false;
            }
            var p = KitPlayer;
            return p && p.HeldItem && accept(p.HeldItem.itemId);
        }

        public static string NameOf(string required)
        {
            foreach (var kv in registry) foreach (var it in kv.Value) if (it && Eq(it.itemId, required)) return it.displayName;
            return required;
        }

        /// <summary>Puts a PuzzleItem in the player's possession. Returns false if there's no room.</summary>
        public static bool Give(PuzzleItem item)
        {
            var inv = global::Inventory.Instance;
            if (inv)
            {
                Register(item);
                var entry = new global::InventoryItem
                {
                    id = item.displayName,
                    displayName = item.displayName,
                    description = string.IsNullOrEmpty(item.description) ? item.displayName + "." : item.description,
                    kind = item.grantsFlashlight ? global::InventoryItem.Kind.Flashlight : global::InventoryItem.Kind.Item,
                };
                if (!inv.CanTake(entry.kind) || !inv.Add(entry, item.gameObject))
                {
                    Message("You don't have room for that.");
                    return false;
                }
                item.gameObject.SetActive(false);
                return true;
            }
            var p = KitPlayer;
            if (!p) return false;
            if (item.grantsFlashlight) item.gameObject.SetActive(false);
            else if (item.goesToKeyring) { p.AddKey(item.itemId, item.displayName); item.gameObject.SetActive(false); }
            else p.Hold(item);
            return true;
        }

        /// <summary>The item the player chose to use. Call Consume() to take it out of their possession.</summary>
        public class UseResult
        {
            public string itemId;
            public string displayName;
            /// <summary>The PuzzleItem object for it, if it's a PuzzleKit item (needed to place it on a slot).</summary>
            public PuzzleItem worldItem;
            internal global::InventoryItem inventoryEntry;
            internal bool fromKeyring;

            public void Consume()
            {
                if (inventoryEntry != null && global::Inventory.Instance) global::Inventory.Instance.Remove(inventoryEntry);
                var p = KitPlayer;
                if (p && inventoryEntry == null)
                {
                    if (fromKeyring) p.RemoveKey(itemId);
                    else if (p.HeldItem == worldItem) p.TakeHeld();
                }
            }
        }

        /// <summary>
        /// Asks the player to pick an item to use. In the game this opens the inventory with only fitting items
        /// usable (like the game's locked doors); with PuzzleKit's test player it uses the held item / key ring.
        /// 'done' gets the choice, or null if they backed out or had nothing.
        /// </summary>
        public static void UseItem(Func<string, bool> fits, Action<UseResult> done)
        {
            var inv = global::Inventory.Instance;
            if (inv)
            {
                inv.OpenForUse(i => fits(KitId(i)) || fits(i.id), picked =>
                {
                    if (picked == null) { done(null); return; }
                    done(new UseResult { itemId = KitId(picked), displayName = picked.displayName, worldItem = WorldItem(picked.id), inventoryEntry = picked });
                });
                return;
            }
            var p = KitPlayer;
            if (p && p.HeldItem && fits(p.HeldItem.itemId))
            {
                done(new UseResult { itemId = p.HeldItem.itemId, displayName = p.HeldItem.displayName, worldItem = p.HeldItem });
                return;
            }
            if (p)
                foreach (var name in p.KeyNames)
                    foreach (var kv in registry)
                        foreach (var it in kv.Value)
                            if (it && it.displayName == name && fits(it.itemId))
                            {
                                done(new UseResult { itemId = it.itemId, displayName = name, worldItem = it, fromKeyring = true });
                                return;
                            }
            done(null);
        }

        /// <summary>Convenience: use the one specific item 'required'.</summary>
        public static void UseItem(string required, Action<UseResult> done) => UseItem(id => Eq(id, required), done);
    }
}
