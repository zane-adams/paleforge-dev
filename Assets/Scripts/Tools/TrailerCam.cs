using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A smooth free-flying camera for recording trailer footage. Works in any scene with no setup
// (it adds itself), using the real game camera, so the PS1 look and lighting are exactly the same.
// Add it to an object yourself only if you want to change its settings.
//
// F8 (or click both sticks) toggles it. The player stands still while it's on; the world keeps going.
//
//   Move           WASD / left stick           Up / down     E, Space / Q, Ctrl   (RT / LT)
//   Look           mouse / right stick         Speed         scroll wheel         (d-pad up / down)
//   Fast / slow    hold Shift / hold Alt       Zoom (FOV)    [ and ]              (d-pad left / right)
//   Tilt (roll)    Z / X, R levels it          Pause world   P                    (Start)
//   Hide HUD       H                           Hide weapon   G
//   Camera path    K adds a point here, L plays a smooth glide through them, J clears   (A / Y / B)
//   Help           F1
[DefaultExecutionOrder(3000)]   // after everything else has moved the camera
public class TrailerCam : MonoBehaviour
{
    [Header("Availability")]
    [Tooltip("Untick to turn the free camera off completely (F8 does nothing).")]
    public bool freeCamEnabled = true;
    [Tooltip("Off: only works in the Unity editor, not in built games. Turn off before release.")]
    public bool availableInBuilds = true;

    [Header("Movement")]
    public float speed = 2.5f;
    public float fastMultiplier = 3f;
    public float slowMultiplier = 0.25f;
    [Tooltip("How gently it speeds up and slows down (higher = floatier).")]
    [Range(0.01f, 2f)] public float moveSmoothing = 0.35f;

    [Header("Looking")]
    public float mouseSensitivity = 0.08f;
    public float stickLookSpeed = 90f;
    [Tooltip("How gently the view turns (higher = smoother, more drift).")]
    [Range(0.01f, 1f)] public float lookSmoothing = 0.18f;
    public float rollSpeed = 25f;

    [Header("Zoom")]
    public float fovStep = 20f;   // degrees per second while held
    [Range(0.01f, 1f)] public float fovSmoothing = 0.25f;
    public float minFov = 15f, maxFov = 100f;

    [Header("Camera Path")]
    [Tooltip("Metres per second when gliding along the path. 0 = uses the current flying speed.")]
    public float pathSpeed = 0f;

    public static bool Active { get; private set; }

    // ---------------------------------------------------------------------------------

    Camera cam;
    Transform camT, oldParent;
    Vector3 oldLocalPos;
    Quaternion oldLocalRot;
    float oldFov;
    readonly List<Behaviour> paused = new List<Behaviour>();
    readonly List<InputAction> mutedActions = new List<InputAction>();

    Vector3 velocity;
    float yaw, pitch, roll;          // where the view is heading
    float yawS, pitchS, rollS;       // where it is (smoothed)
    float fov, fovS;
    bool worldPaused;
    float oldTimeScale = 1f;
    bool hudHidden, weaponHidden;
    readonly List<Behaviour> hiddenCanvases = new List<Behaviour>();
    readonly List<Renderer> hiddenWeapon = new List<Renderer>();

    struct Key { public Vector3 pos; public Quaternion rot; public float fov; }
    readonly List<Key> keys = new List<Key>();
    bool playing;
    float playT, playLength;

    Canvas helpCanvas;
    Text helpText;
    float helpUntil;
    bool helpPinned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AddSelf()
    {
        if (FindFirstObjectByType<TrailerCam>()) return;
        var go = new GameObject("Trailer Cam");
        DontDestroyOnLoad(go);
        go.AddComponent<TrailerCam>();
    }

    void OnDisable()
    {
        if (Active) Exit();
    }

    void Update()
    {
        if (!freeCamEnabled || (!availableInBuilds && !Application.isEditor))
        {
            if (Active) Exit();
            return;
        }
        if (Active && !camT)
        {
            // the scene was reloaded under it (camera gone): just tidy up
            Active = false;
            playing = false;
            if (worldPaused) { worldPaused = false; Time.timeScale = oldTimeScale > 0f ? oldTimeScale : 1f; }
            hiddenCanvases.Clear(); hiddenWeapon.Clear(); paused.Clear();
            hudHidden = weaponHidden = false;
            foreach (InputAction ia in mutedActions) if (ia != null && !ia.enabled) ia.Enable();
            mutedActions.Clear();
            if (helpCanvas) helpCanvas.gameObject.SetActive(false);
        }
        if (TogglePressed())
        {
            if (Active) Exit();
            else if (CanEnter()) Enter();
        }
        if (!Active) return;

        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        if (kb != null)
        {
            if (kb.hKey.wasPressedThisFrame) HideHud(!hudHidden);
            if (kb.gKey.wasPressedThisFrame) HideWeapon(!weaponHidden);
            if (kb.pKey.wasPressedThisFrame) PauseWorld(!worldPaused);
            if (kb.f1Key.wasPressedThisFrame) { helpPinned = !helpPinned; helpUntil = 0f; }
            if (kb.kKey.wasPressedThisFrame) AddKey();
            if (kb.lKey.wasPressedThisFrame) PlayPath();
            if (kb.jKey.wasPressedThisFrame) ClearKeys();
            if (kb.rKey.wasPressedThisFrame) roll = 0f;
        }
        if (pad != null)
        {
            if (pad.startButton.wasPressedThisFrame) PauseWorld(!worldPaused);
            if (pad.buttonSouth.wasPressedThisFrame) AddKey();
            if (pad.buttonNorth.wasPressedThisFrame) PlayPath();
            if (pad.buttonEast.wasPressedThisFrame) ClearKeys();
        }
        UpdateHelp();
    }

    void LateUpdate()
    {
        if (!Active || !camT) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);   // keeps flying while the world is paused
        if (playing) { Glide(dt); return; }

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        Gamepad pad = Gamepad.current;

        // ---- speed ----
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f) speed = Mathf.Clamp(speed * (scroll > 0f ? 1.2f : 1f / 1.2f), 0.05f, 50f);
        }
        if (pad != null)
        {
            if (pad.dpad.up.wasPressedThisFrame) speed = Mathf.Min(50f, speed * 1.25f);
            if (pad.dpad.down.wasPressedThisFrame) speed = Mathf.Max(0.05f, speed / 1.25f);
        }
        float mult = 1f;
        if (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)) mult = fastMultiplier;
        if (kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed)) mult = slowMultiplier;
        if (pad != null && pad.leftStickButton.isPressed) mult = fastMultiplier;

        // ---- looking ----
        Vector2 look = Vector2.zero;
        if (mouse != null) look += mouse.delta.ReadValue() * mouseSensitivity;
        if (pad != null) look += pad.rightStick.ReadValue() * stickLookSpeed * dt;
        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, -89f, 89f);
        if (kb != null)
        {
            if (kb.zKey.isPressed) roll += rollSpeed * dt;
            if (kb.xKey.isPressed) roll -= rollSpeed * dt;
        }
        if (pad != null)
        {
            if (pad.leftShoulder.isPressed) roll += rollSpeed * dt;
            if (pad.rightShoulder.isPressed) roll -= rollSpeed * dt;
        }
        float lk = 1f - Mathf.Exp(-dt / Mathf.Max(0.005f, lookSmoothing * 0.25f));
        yawS = Mathf.Lerp(yawS, yaw, lk);
        pitchS = Mathf.Lerp(pitchS, pitch, lk);
        rollS = Mathf.Lerp(rollS, roll, lk);
        Quaternion rot = Quaternion.Euler(pitchS, yawS, rollS);

        // ---- moving ----
        Vector3 wish = Vector3.zero;
        if (kb != null)
        {
            if (kb.wKey.isPressed) wish.z += 1f;
            if (kb.sKey.isPressed) wish.z -= 1f;
            if (kb.dKey.isPressed) wish.x += 1f;
            if (kb.aKey.isPressed) wish.x -= 1f;
            if (kb.eKey.isPressed || kb.spaceKey.isPressed) wish.y += 1f;
            if (kb.qKey.isPressed || kb.leftCtrlKey.isPressed) wish.y -= 1f;
        }
        if (pad != null)
        {
            Vector2 m = pad.leftStick.ReadValue();
            wish.x += m.x; wish.z += m.y;
            wish.y += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
        }
        if (wish.sqrMagnitude > 1f) wish.Normalize();
        Quaternion flat = Quaternion.Euler(pitchS, yawS, 0f);   // forward follows the view, up stays up
        Vector3 target = (flat * new Vector3(wish.x, 0f, wish.z) + Vector3.up * wish.y) * speed * mult;
        float mk = 1f - Mathf.Exp(-dt / Mathf.Max(0.005f, moveSmoothing * 0.3f));
        velocity = Vector3.Lerp(velocity, target, mk);

        // ---- zoom ----
        float fovDir = 0f;
        if (kb != null) { if (kb.leftBracketKey.isPressed) fovDir -= 1f; if (kb.rightBracketKey.isPressed) fovDir += 1f; }
        if (pad != null) { if (pad.dpad.left.isPressed) fovDir -= 1f; if (pad.dpad.right.isPressed) fovDir += 1f; }
        fov = Mathf.Clamp(fov + fovDir * fovStep * dt, minFov, maxFov);
        fovS = Mathf.Lerp(fovS, fov, 1f - Mathf.Exp(-dt / Mathf.Max(0.005f, fovSmoothing * 0.3f)));

        camT.SetPositionAndRotation(camT.position + velocity * dt, rot);
        cam.fieldOfView = fovS;
    }

    // ======================================================================

    bool TogglePressed()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        if (kb != null && kb.f8Key.wasPressedThisFrame) return true;
        if (pad != null && pad.leftStickButton.isPressed && pad.rightStickButton.isPressed
            && (pad.leftStickButton.wasPressedThisFrame || pad.rightStickButton.wasPressedThisFrame)) return true;
        return false;
    }

    bool CanEnter()
    {
        if (MainMenu.IsOpen || GameMenu.Open) return false;
        PlayerLook look = FindLook();
        cam = look && look.cam ? look.cam : Camera.main;
        return cam;
    }

    static PlayerLook FindLook()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        return p ? p.GetComponentInChildren<PlayerLook>() : FindFirstObjectByType<PlayerLook>();
    }

    void Enter()
    {
        camT = cam.transform;
        oldParent = camT.parent;
        oldLocalPos = camT.localPosition;
        oldLocalRot = camT.localRotation;
        oldFov = cam.fieldOfView;

        // the player stands still and stops looking around
        paused.Clear();
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
            foreach (MonoBehaviour mb in p.GetComponentsInChildren<MonoBehaviour>())
                if (mb.enabled && (mb is PlayerLook || mb is InputManager || mb is PlayerInteract || mb is WeaponSwitcher))
                {
                    mb.enabled = false;
                    paused.Add(mb);
                }

        // every game control goes quiet (guns, flashlight, inventory...); this camera reads the devices directly
        mutedActions.Clear();
        foreach (InputAction a in InputSystem.ListEnabledActions()) mutedActions.Add(a);
        foreach (InputAction a in mutedActions) a.Disable();

        camT.SetParent(null, true);   // free of the player's head
        Vector3 e = camT.eulerAngles;
        yaw = yawS = e.y;
        pitch = pitchS = e.x > 180f ? e.x - 360f : e.x;
        roll = rollS = 0f;
        fov = fovS = cam.fieldOfView;
        velocity = Vector3.zero;
        playing = false;
        Active = true;
        helpUntil = Time.unscaledTime + 4f;
    }

    void Exit()
    {
        playing = false;
        if (worldPaused) PauseWorld(false);
        if (hudHidden) HideHud(false);
        if (weaponHidden) HideWeapon(false);
        if (camT)
        {
            camT.SetParent(oldParent, false);
            camT.localPosition = oldLocalPos;
            camT.localRotation = oldLocalRot;
        }
        if (cam) cam.fieldOfView = oldFov;
        foreach (Behaviour b in paused) if (b) b.enabled = true;
        paused.Clear();
        foreach (InputAction a in mutedActions) if (a != null && !a.enabled) a.Enable();
        mutedActions.Clear();
        Active = false;
        if (helpCanvas) helpCanvas.gameObject.SetActive(false);
    }

    void PauseWorld(bool on)
    {
        if (on == worldPaused) return;
        worldPaused = on;
        if (on) { oldTimeScale = Time.timeScale; Time.timeScale = 0f; }
        else Time.timeScale = oldTimeScale > 0f ? oldTimeScale : 1f;
        Flash(on ? "World paused" : "World running");
    }

    void HideHud(bool on)
    {
        hudHidden = on;
        if (on)
        {
            hiddenCanvases.Clear();
            foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.enabled && c.isRootCanvas && c != helpCanvas) { c.enabled = false; hiddenCanvases.Add(c); }
        }
        else
        {
            foreach (Behaviour c in hiddenCanvases) if (c) c.enabled = true;
            hiddenCanvases.Clear();
        }
    }

    void HideWeapon(bool on)
    {
        weaponHidden = on;
        if (on)
        {
            hiddenWeapon.Clear();
            if (camT)
                foreach (Renderer r in camT.GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; hiddenWeapon.Add(r); }
        }
        else
        {
            foreach (Renderer r in hiddenWeapon) if (r) r.enabled = true;
            hiddenWeapon.Clear();
        }
        Flash(on ? "Weapon hidden" : "Weapon shown");
    }

    // ======================================================================
    // Camera path: a smooth glide through the points you set
    // ======================================================================

    void AddKey()
    {
        if (playing) return;
        keys.Add(new Key { pos = camT.position, rot = camT.rotation, fov = cam.fieldOfView });
        Flash($"Path point {keys.Count} added");
    }

    void ClearKeys()
    {
        playing = false;
        keys.Clear();
        Flash("Path cleared");
    }

    void PlayPath()
    {
        if (playing) { playing = false; Flash("Path stopped"); return; }
        if (keys.Count < 2) { Flash("Add at least 2 path points (K)"); return; }
        playLength = 0f;
        for (int i = 1; i < keys.Count; i++) playLength += Vector3.Distance(keys[i - 1].pos, keys[i].pos);
        playT = 0f;
        playing = true;
        HideHelp();
    }

    void Glide(float dt)
    {
        float v = pathSpeed > 0f ? pathSpeed : speed;
        float duration = Mathf.Max(1f, playLength / Mathf.Max(0.05f, v));
        playT += dt / duration;
        if (playT >= 1f)
        {
            playT = 1f;
            playing = false;
        }
        float t = playT * playT * (3f - 2f * playT);   // eases in and out
        int n = keys.Count;
        float f = t * (n - 1);
        int i = Mathf.Min((int)f, n - 2);
        float u = f - i;
        Key k0 = keys[Mathf.Max(0, i - 1)], k1 = keys[i], k2 = keys[i + 1], k3 = keys[Mathf.Min(n - 1, i + 2)];

        Vector3 pos = CatmullRom(k0.pos, k1.pos, k2.pos, k3.pos, u);
        Vector3 fwd = CatmullRom(k0.rot * Vector3.forward, k1.rot * Vector3.forward, k2.rot * Vector3.forward, k3.rot * Vector3.forward, u);
        Vector3 up = CatmullRom(k0.rot * Vector3.up, k1.rot * Vector3.up, k2.rot * Vector3.up, k3.rot * Vector3.up, u);
        Quaternion rot = fwd.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(fwd.normalized, up.sqrMagnitude > 0.0001f ? up.normalized : Vector3.up) : k1.rot;
        camT.SetPositionAndRotation(pos, rot);
        cam.fieldOfView = Mathf.Lerp(k1.fov, k2.fov, u * u * (3f - 2f * u));

        if (!playing)
        {
            // carry on flying from where it stopped
            Vector3 e = camT.eulerAngles;
            yaw = yawS = e.y;
            pitch = pitchS = e.x > 180f ? e.x - 360f : e.x;
            roll = rollS = e.z > 180f ? e.z - 360f : e.z;
            fov = fovS = cam.fieldOfView;
            velocity = Vector3.zero;
        }
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }

    // ======================================================================
    // On-screen help (never shows in a path glide, and goes away on its own)
    // ======================================================================

    const string Help =
        "FREE CAMERA  (F8 to exit)\n" +
        "WASD move   E/Q up/down   mouse look\n" +
        "Scroll speed   Shift fast   Alt slow\n" +
        "[ ] zoom   Z/X tilt   R level\n" +
        "P pause world   H hide HUD   G hide weapon\n" +
        "K add path point   L play path   J clear\n" +
        "F1 keep this help on screen";

    void UpdateHelp()
    {
        bool show = Active && !playing && (helpPinned || Time.unscaledTime < helpUntil);
        if (show && !helpCanvas) BuildHelp();
        if (!helpCanvas) return;
        helpCanvas.gameObject.SetActive(show);
        if (show && !helpPinned && flashUntil <= Time.unscaledTime) helpText.text = Help;
        if (show && flashUntil > Time.unscaledTime) helpText.text = flash;
    }

    string flash;
    float flashUntil;

    void Flash(string message)
    {
        flash = message;
        flashUntil = Time.unscaledTime + 1.2f;
        if (!helpPinned) helpUntil = Mathf.Max(helpUntil, flashUntil);
        UpdateHelp();
        if (helpText && helpPinned) helpText.text = Help + "\n\n" + message;
    }

    void HideHelp()
    {
        helpUntil = 0f;
        flashUntil = 0f;
        if (helpCanvas) helpCanvas.gameObject.SetActive(false);
    }

    void BuildHelp()
    {
        helpCanvas = UIUtil.NewCanvas("Trailer Cam Help", 5000);
        helpCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        helpCanvas.gameObject.AddComponent<KeepUICrisp>();
        helpText = UIUtil.Text("Help", helpCanvas.transform, UIUtil.DefaultFont(), 26, new Color(1f, 1f, 1f, 0.85f), TextAnchor.UpperLeft);
        UIUtil.Place(helpText.rectTransform, 40f, 40f, 900f, 400f);
        Shadow s = helpText.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.8f);
        s.effectDistance = new Vector2(2f, -2f);
    }
}
