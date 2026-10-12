using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Put on the Player alongside the weapons (Pistol, Shotgun...).
// Only one weapon is out at a time: 1 / 2 / ... take out that weapon (press again to put it away),
// the mouse wheel or Triangle cycles. On a controller the d-pad takes out each weapon. The old weapon is put away and the new one is drawn.
// With 'Require Pickup' on, a weapon can only be used once it's in the inventory
// (pick it up with an Item Pickup set to Pistol or Shotgun). Until then you're empty-handed.
public class WeaponSwitcher : MonoBehaviour
{
    public static WeaponSwitcher Instance { get; private set; }

    [Tooltip("Weapon order. Left empty, it finds the Pistol and Shotgun on this object.")]
    public List<MonoBehaviour> weapons = new List<MonoBehaviour>();
    [Tooltip("Only lets you use weapons you've picked up (they're in the inventory).")]
    public bool requirePickup = true;
    [Tooltip("Weapon you start holding (only used when Require Pickup is off).")]
    public int startWeapon = 0;
    [Tooltip("Seconds before you can switch again.")]
    public float switchCooldown = 0.35f;

    public InputAction nextAction = Bind("NextWeapon", "<Mouse>/scroll/up", "<Gamepad>/buttonNorth");
    public InputAction previousAction = Bind("PreviousWeapon", "<Mouse>/scroll/down");
    public InputAction slot1 = Bind("Slot1", "<Keyboard>/1", "<Gamepad>/dpad/left");
    public InputAction slot2 = Bind("Slot2", "<Keyboard>/2", "<Gamepad>/dpad/right");
    public InputAction slot3 = Bind("Slot3", "<Keyboard>/3", "<Gamepad>/dpad/down");

    // -1 = nothing in hand
    public int Current { get; private set; } = -1;

    private PlayerKnockdown knockdown;
    private PlayerHealth health;
    private float nextSwitchTime;
    private bool switching;   // waiting for the old weapon to finish lowering
    private MonoBehaviour lowering;

    static InputAction Bind(string name, params string[] paths)
    {
        var action = new InputAction(name, InputActionType.Button);
        foreach (string p in paths) action.AddBinding(p);
        return action;
    }

    void Awake()
    {
        Instance = this;
        knockdown = GetComponent<PlayerKnockdown>();
        health = GetComponent<PlayerHealth>();

        if (weapons.Count == 0)
        {
            Pistol pistol = GetComponent<Pistol>();
            Shotgun shotgun = GetComponent<Shotgun>();
            if (pistol) weapons.Add(pistol);
            if (shotgun) weapons.Add(shotgun);
        }
        // the knife: added to the Player automatically if it isn't there (it stays put away until you have one)
        if (!weapons.Exists(w => w is Knife))
        {
            Knife knife = GetComponent<Knife>();
            if (!knife) knife = gameObject.AddComponent<Knife>();
            weapons.Add(knife);
        }
        weapons.RemoveAll(w => !w);

        // runs before the weapons' Start, so only a weapon that's actually drawn ever builds and shows up
        int start = requirePickup ? -1 : Mathf.Clamp(startWeapon, 0, Mathf.Max(0, weapons.Count - 1));
        if (weapons.Count == 0) start = -1;
        for (int i = 0; i < weapons.Count; i++) weapons[i].enabled = i == start;
        Current = start;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void OnEnable()
    {
        // controller: d-pad left / right / down take out the pistol / shotgun / knife
        // (also added to a switcher that was already in the scene before these existed)
        InputHints.EnsureBinding(slot1, "<Gamepad>/dpad/left");
        InputHints.EnsureBinding(slot2, "<Gamepad>/dpad/right");
        InputHints.EnsureBinding(slot3, "<Gamepad>/dpad/down");
        nextAction.Enable();
        previousAction.Enable();
        slot1.Enable();
        slot2.Enable();
        slot3.Enable();
    }

    void OnDisable()
    {
        nextAction.Disable();
        previousAction.Disable();
        slot1.Disable();
        slot2.Disable();
        slot3.Disable();
    }

    void Update()
    {
        if (weapons.Count == 0) return;
        if ((knockdown && knockdown.IsKnockedDown) || (health && health.IsDead)) return;
        if (Time.time < nextSwitchTime || switching) return;

        // 1 pistol, 2 shotgun, 3 knife (whatever order they're listed in)
        if (slot1.WasPressedThisFrame()) Toggle(SlotIndex(0, InventoryItem.Kind.Pistol));
        else if (slot2.WasPressedThisFrame()) Toggle(SlotIndex(1, InventoryItem.Kind.Shotgun));
        else if (slot3.WasPressedThisFrame()) Toggle(SlotIndex(2, InventoryItem.Kind.Knife));
        else if (nextAction.WasPressedThisFrame()) Cycle(1);
        else if (previousAction.WasPressedThisFrame()) Cycle(-1);
    }

    // ---------------- owning weapons ----------------

    // Which inventory item a weapon needs.
    public static InventoryItem.Kind? KindOf(MonoBehaviour weapon)
    {
        if (weapon is Pistol) return InventoryItem.Kind.Pistol;
        if (weapon is Shotgun) return InventoryItem.Kind.Shotgun;
        if (weapon is Knife) return InventoryItem.Kind.Knife;
        return null;
    }

    public bool Owned(int index)
    {
        if (index < 0 || index >= weapons.Count) return false;
        if (!requirePickup) return true;
        InventoryItem.Kind? kind = KindOf(weapons[index]);
        if (kind == null) return true;
        Inventory inv = Inventory.Instance;
        return inv && inv.FindKind(kind.Value) != null;
    }

    public int IndexOf(InventoryItem.Kind kind)
    {
        for (int i = 0; i < weapons.Count; i++)
            if (KindOf(weapons[i]) == kind) return i;
        return -1;
    }

    public bool IsEquipped(InventoryItem.Kind kind) => Current >= 0 && Current == IndexOf(kind);

    // The weapon for a number key: the one of that kind, or (for weapons that aren't pickups) by list position.
    int SlotIndex(int position, InventoryItem.Kind kind)
    {
        int i = IndexOf(kind);
        return i >= 0 ? i : position;
    }

    // ---------------- switching ----------------

    // Number keys: take that weapon out, or put it away if it's already out.
    void Toggle(int index)
    {
        if (!Owned(index)) return;
        if (index == Current) PutAway();
        else Select(index);
    }

    void Cycle(int step)
    {
        if (weapons.Count == 0) return;
        int from = Current < 0 ? (step > 0 ? -1 : 0) : Current;
        for (int k = 1; k <= weapons.Count; k++)
        {
            int i = ((from + step * k) % weapons.Count + weapons.Count) % weapons.Count;
            if (i != Current && Owned(i)) { Select(i); return; }
        }
    }

    public void Select(int index)
    {
        if (index < 0 || index >= weapons.Count || !Owned(index)) return;
        FinishPending();
        if (index == Current)
        {
            // it was waiting for the old weapon to lower: draw it now
            if (!weapons[index].enabled) weapons[index].enabled = true;
            return;
        }

        int old = Current;
        Current = index;
        nextSwitchTime = Time.time + switchCooldown;
        if (old < 0 || !weapons[old]) { weapons[index].enabled = true; return; }   // draws it

        // from a menu (game paused): swap straight away, nothing can animate while paused
        if (GameMenu.Open)
        {
            weapons[old].enabled = false;
            weapons[index].enabled = true;
            return;
        }

        // lower the old one first, then draw the new one
        Holster(weapons[old], () =>
        {
            if (Current == index && weapons[index]) weapons[index].enabled = true;
        });
    }

    public void PutAway()
    {
        FinishPending();
        if (Current < 0) return;
        int old = Current;
        Current = -1;
        nextSwitchTime = Time.time + switchCooldown;
        if (!weapons[old]) return;
        if (GameMenu.Open) { weapons[old].enabled = false; return; }   // paused: put away straight away
        Holster(weapons[old], null);
    }

    // Plays the weapon's put-away (lowering) animation, then switches it off.
    void Holster(MonoBehaviour weapon, System.Action then)
    {
        switching = true;
        lowering = weapon;
        System.Action done = () =>
        {
            if (lowering != weapon) return;   // already finished early
            switching = false;
            lowering = null;
            then?.Invoke();
        };
        if (weapon is Pistol p) p.Holster(done);
        else if (weapon is Shotgun s) s.Holster(done);
        else if (weapon is Knife k) k.Holster(done);
        else { weapon.enabled = false; done(); }
    }

    // A new choice while a weapon is still lowering: finish that right now.
    void FinishPending()
    {
        if (!switching) return;
        MonoBehaviour w = lowering;
        switching = false;
        lowering = null;
        if (w) w.enabled = false;   // switches it off (its own put-away callback is then ignored)
    }

    // For the inventory: take this kind of weapon out, or put it away.
    public bool Equip(InventoryItem.Kind kind)
    {
        int i = IndexOf(kind);
        if (i < 0 || !Owned(i)) return false;
        Select(i);
        return true;
    }

    public void ToggleEquip(InventoryItem.Kind kind)
    {
        if (IsEquipped(kind)) PutAway();
        else Equip(kind);
    }
}
