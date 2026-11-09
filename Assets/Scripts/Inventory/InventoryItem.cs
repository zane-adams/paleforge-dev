using System;
using UnityEngine;
using UnityEngine.InputSystem;

// One thing the player is carrying. Made by ItemPickup when it's picked up.
[Serializable]
public class InventoryItem
{
    // new kinds go on the end (the Inspector saves kinds as numbers)
    public enum Kind { Item, Flashlight, Pistol, Shotgun, PistolAmmo, ShotgunAmmo, Knife, Map, Document, HealthSpray }

    public string id;
    public string displayName;
    [TextArea] public string description;
    public Kind kind;
    [Tooltip("How it's first turned when shown in the inventory and the examine screen.")]
    public Vector3 viewRotation = new Vector3(15f, -35f, 0f);

    [Tooltip("For ammo: how many rounds/shells.")]
    public int count;
    [Tooltip("For things that wear out (the knife): current and full condition.")]
    public float durability, maxDurability;
    public bool HasDurability => maxDurability > 0f;
    [Tooltip("For healing items: how much health it gives back.")]
    public float healAmount;
    public bool IsHealing => kind == Kind.HealthSpray;
    public float Condition => HasDurability ? Mathf.Clamp01(durability / maxDurability) : 1f;

    [NonSerialized] public GameObject model;   // a hidden copy of how it looks
    [NonSerialized] public Texture icon;

    public bool CanEquip => kind == Kind.Flashlight || kind == Kind.Pistol || kind == Kind.Shotgun || kind == Kind.Knife;
    public bool IsAmmo => kind == Kind.PistolAmmo || kind == Kind.ShotgunAmmo;

    // "Rounds" for the pistol, "Shells" for the shotgun.
    public static string AmmoWord(Kind k) => k == Kind.ShotgunAmmo ? "shells" : "rounds";
}

// What equipping means for each kind of item, in one place.
public static class ItemActions
{
    // The key that takes it out (and puts it away), as shown to the player.
    public static string EquipKey(InventoryItem.Kind kind)
    {
        // on a controller this is a button token like {DpadUp}, drawn as an icon by a HintLine
        switch (kind)
        {
            case InventoryItem.Kind.Flashlight: return InputHints.K("F", InputHints.Btn.DpadUp);
            case InventoryItem.Kind.Pistol: return InputHints.K("1", InputHints.Btn.DpadLeft);
            case InventoryItem.Kind.Shotgun: return InputHints.K("2", InputHints.Btn.DpadRight);
            case InventoryItem.Kind.Knife: return InputHints.K("3", InputHints.Btn.DpadDown);
            default: return null;
        }
    }

    public static bool EquipKeyPressed(InventoryItem.Kind kind)
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        switch (kind)
        {
            case InventoryItem.Kind.Flashlight:
                return (kb != null && kb.fKey.wasPressedThisFrame) || (pad != null && pad.dpad.up.wasPressedThisFrame);
            case InventoryItem.Kind.Pistol:
                return (kb != null && (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)) || (pad != null && pad.dpad.left.wasPressedThisFrame);
            case InventoryItem.Kind.Shotgun:
                return (kb != null && (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)) || (pad != null && pad.dpad.right.wasPressedThisFrame);
            case InventoryItem.Kind.Knife:
                return (kb != null && (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)) || (pad != null && pad.dpad.down.wasPressedThisFrame);
            default: return false;
        }
    }

    public static bool IsEquipped(InventoryItem.Kind kind, GameObject player)
    {
        if (kind == InventoryItem.Kind.Flashlight)
        {
            PlayerFlashlight fl = PlayerFlashlight.Current;
            return fl && fl.Equipped;
        }
        WeaponSwitcher ws = WeaponSwitcher.Instance;
        return ws && ws.IsEquipped(kind);
    }

    public static void SetEquipped(InventoryItem.Kind kind, GameObject player, bool equip)
    {
        if (kind == InventoryItem.Kind.Flashlight)
        {
            if (player) PlayerFlashlight.Get(player).SetEquipped(equip, true);
            return;
        }
        WeaponSwitcher ws = WeaponSwitcher.Instance;
        if (!ws) return;
        if (equip) ws.Equip(kind);
        else if (ws.IsEquipped(kind)) ws.PutAway();
    }

    // The little line shown after picking it up.
    public static string PickupHint(InventoryItem item, bool equipped)
    {
        string key = EquipKey(item.kind);
        string name = item.displayName.ToLowerInvariant();
        if (item.IsAmmo) return "Picked up " + item.displayName + " (" + item.count + " " + InventoryItem.AmmoWord(item.kind) + ")";
        if (item.IsHealing) return item.displayName + " added. Use it from your items (" + InputHints.K("Tab", InputHints.Btn.Create) + ") when you're hurt.";
        if (key == null) return item.displayName + " added. Press " + InputHints.K("Tab", InputHints.Btn.Create) + " to see your items.";
        if (item.kind == InventoryItem.Kind.Flashlight)
            return equipped ? "Press " + key + " to turn the flashlight on and off" : "Press " + key + " to take out the flashlight";
        return equipped ? "Press " + key + " to put the " + name + " away" : "Press " + key + " to equip the " + name;
    }
}
