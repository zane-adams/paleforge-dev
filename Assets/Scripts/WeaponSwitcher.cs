using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Put on the Player alongside the weapons (Pistol, Shotgun...).
// Only one weapon is active at a time: 1 / 2 / ... pick a slot, the mouse wheel or
// gamepad Y cycles. The old weapon is put away and the new one is drawn.
public class WeaponSwitcher : MonoBehaviour
{
    [Tooltip("Weapon order. Left empty, it finds the Pistol and Shotgun on this object.")]
    public List<MonoBehaviour> weapons = new List<MonoBehaviour>();
    public int startWeapon = 0;
    [Tooltip("Seconds before you can switch again.")]
    public float switchCooldown = 0.35f;

    public InputAction nextAction = Bind("NextWeapon", "<Mouse>/scroll/up", "<Gamepad>/buttonNorth");
    public InputAction previousAction = Bind("PreviousWeapon", "<Mouse>/scroll/down");
    public InputAction slot1 = Bind("Slot1", "<Keyboard>/1");
    public InputAction slot2 = Bind("Slot2", "<Keyboard>/2");
    public InputAction slot3 = Bind("Slot3", "<Keyboard>/3");

    public int Current { get; private set; } = -1;

    private PlayerKnockdown knockdown;
    private PlayerHealth health;
    private float nextSwitchTime;

    static InputAction Bind(string name, params string[] paths)
    {
        var action = new InputAction(name, InputActionType.Button);
        foreach (string p in paths) action.AddBinding(p);
        return action;
    }

    void Awake()
    {
        knockdown = GetComponent<PlayerKnockdown>();
        health = GetComponent<PlayerHealth>();

        if (weapons.Count == 0)
        {
            Pistol pistol = GetComponent<Pistol>();
            Shotgun shotgun = GetComponent<Shotgun>();
            if (pistol) weapons.Add(pistol);
            if (shotgun) weapons.Add(shotgun);
        }
        weapons.RemoveAll(w => !w);

        // runs before the weapons' Start, so only the starting weapon ever builds and shows up
        int start = Mathf.Clamp(startWeapon, 0, Mathf.Max(0, weapons.Count - 1));
        for (int i = 0; i < weapons.Count; i++) weapons[i].enabled = i == start;
        Current = weapons.Count > 0 ? start : -1;
    }

    void OnEnable()
    {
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
        if (weapons.Count < 2) return;
        if ((knockdown && knockdown.IsKnockedDown) || (health && health.IsDead)) return;
        if (Time.time < nextSwitchTime) return;

        if (slot1.WasPressedThisFrame()) Select(0);
        else if (slot2.WasPressedThisFrame()) Select(1);
        else if (slot3.WasPressedThisFrame()) Select(2);
        else if (nextAction.WasPressedThisFrame()) Select((Current + 1) % weapons.Count);
        else if (previousAction.WasPressedThisFrame()) Select((Current - 1 + weapons.Count) % weapons.Count);
    }

    public void Select(int index)
    {
        if (index < 0 || index >= weapons.Count || index == Current) return;

        if (Current >= 0 && weapons[Current]) weapons[Current].enabled = false; // puts it away
        Current = index;
        weapons[Current].enabled = true;                                        // draws it
        nextSwitchTime = Time.time + switchCooldown;
    }
}
