using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;

// Stops "ghost" controller input when a controller dies or drops out.
// When a PlayStation controller's battery dies over Bluetooth, Windows often never says it's gone,
// so Unity keeps the last stick and button values and the player keeps moving or turning by itself.
// This clears a controller's input when:
//   - the game starts (clears anything stuck from the last play),
//   - the controller disconnects or reconnects,
//   - a PlayStation controller goes silent (they send updates constantly, so silence means it died).
// Works on its own, nothing to set up.
public class GamepadWatchdog : MonoBehaviour
{
    // seconds of silence from a PlayStation controller before its input is cleared
    const double SilentSeconds = 0.75;

    static GamepadWatchdog instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        foreach (Gamepad pad in Gamepad.all) if (!Neutral(pad)) Clear(pad, "was stuck from the last play");
        InputSystem.onDeviceChange -= OnDeviceChange;
        InputSystem.onDeviceChange += OnDeviceChange;
        if (!instance)
        {
            var go = new GameObject("Gamepad Watchdog");
            go.hideFlags = HideFlags.HideInHierarchy;
            DontDestroyOnLoad(go);
            instance = go.AddComponent<GamepadWatchdog>();
        }
    }

    static void OnDeviceChange(InputDevice device, InputDeviceChange change)
    {
        if (device is Gamepad && (change == InputDeviceChange.Disconnected || change == InputDeviceChange.Reconnected))
            Clear(device, change.ToString().ToLowerInvariant());
    }

    void Update()
    {
        double now = InputState.currentTime;
        foreach (Gamepad pad in Gamepad.all)
        {
            // only PlayStation controllers: they stream updates all the time, others may only send when something changes
            if (!(pad is DualShockGamepad)) continue;
            if (now - pad.lastUpdateTime > SilentSeconds && !Neutral(pad))
                Clear(pad, "stopped responding (battery dead or out of range?)");
        }
    }

    void OnDestroy()
    {
        InputSystem.onDeviceChange -= OnDeviceChange;
        if (instance == this) instance = null;
    }

    // Nothing pushed or held?
    static bool Neutral(Gamepad pad)
    {
        if (pad.leftStick.ReadValue().sqrMagnitude > 0.0025f || pad.rightStick.ReadValue().sqrMagnitude > 0.0025f) return false;
        foreach (InputControl c in pad.allControls)
            if (c is ButtonControl b && !c.synthetic && b.isPressed) return false;
        return true;
    }

    static void Clear(InputDevice device, string why)
    {
        try
        {
            InputSystem.ResetDevice(device);
            Debug.Log($"Controller input cleared: '{device.displayName}' {why}.");
        }
        catch (Exception e)
        {
            Debug.LogWarning("Couldn't clear controller input: " + e.Message);
        }
    }
}
