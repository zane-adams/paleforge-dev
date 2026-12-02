using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The title screen. While it's up, a camera drifts through the asylum's corridors in a loop and the player
// waits, frozen and invisible to danger. Pages: New Game, Load Game (premade saves), Settings, Controls, Quit.
// Keyboard (W/S or arrows, Enter/E, Esc), mouse, or controller.
//
// Setup:
//   1. Put this on an empty object in the game scene.
//   2. Camera Path: an empty object with waypoint children, in order (the loop is drawn in the Scene view).
//   3. New Game Spawn: where the player starts (their cell).
//   4. Saves: the Boss Arena save is filled in; drag its Spawn Point in (just outside the boss room).
//   5. Untick Use Main Menu to skip it and play straight away (normal testing).
[DefaultExecutionOrder(2000)]   // after everything else, so nothing re-locks the mouse while the menu is up
public class MainMenu : MonoBehaviour
{
    [Serializable]
    public class StartItem
    {
        public string itemName = "Item";
        public InventoryItem.Kind kind = InventoryItem.Kind.Item;
        [Tooltip("Ammo: how many rounds. Health spray: how much it heals.")]
        public int amount = 0;
        [TextArea(2, 4)] public string description = "";
        [Tooltip("Optional. How it looks in the inventory. Empty = copied from a pickup of the same name in the scene.")]
        public GameObject model;
        [Tooltip("Remove the matching pickup from the world (so there aren't two).")]
        public bool takeFromWorld = true;
    }

    [Serializable]
    public class Save
    {
        public string name = "Save";
        public Transform spawnPoint;
        public List<StartItem> items = new List<StartItem>();
        [Tooltip("Start holding the pistol.")]
        public bool equipPistol = true;
        [Tooltip("Rounds in the pistol.")]
        public int pistolLoaded = 12;
    }

    [Header("Main Menu")]
    [Tooltip("Off: no title screen, you play straight away (normal Unity testing).")]
    public bool useMainMenu = true;
    public string gameTitle = "ASYLUM ZERO";
    [Tooltip("The menu's font. Empty = the game's default font.")]
    public Font font;
    public Color textColor = new Color(0.78f, 0.76f, 0.7f);
    public Color highlightColor = new Color(0.85f, 0.12f, 0.08f);
    [Tooltip("Optional music while the menu is up.")]
    public AudioClip menuMusic;
    [Range(0f, 1f)] public float musicVolume = 0.6f;
    public AudioClip moveSound, selectSound;

    [Header("Pause")]
    [Tooltip("Esc (or Options on a controller) pauses the game with Resume, Load Game, Settings, Controls and Quit.")]
    public bool pauseMenu = true;

    [Header("Camera")]
    [Tooltip("An object whose children are the waypoints the camera loops through, in order.")]
    public Transform cameraPath;
    [Tooltip("Metres per second.")]
    public float cameraSpeed = 1.2f;
    [Tooltip("How far ahead along the path it looks (0-1 of a waypoint gap).")]
    public float lookAhead = 0.6f;
    public float cameraFov = 60f;

    [Header("New Game")]
    [Tooltip("Where the player starts (their cell). Empty = where the player is placed.")]
    public Transform newGameSpawn;
    [Tooltip("Wake-up scene played on New Game. Empty = uses the one in the scene, if any.")]
    public WakeUpIntro wakeUpIntro;

    [Header("Load Game")]
    public List<Save> saves = new List<Save> { BossArenaSave() };

    public static bool IsOpen { get; private set; }

    // ---------------- settings (kept between plays) ----------------
    const string VolumeKey = "AZ_Volume", SensKey = "AZ_Sensitivity", FullKey = "AZ_Fullscreen";
    float volume = 1f, sensitivity = 1f, brightness = 1f, stickSpeed = 1f;
    bool fullscreen = true, invertMouse, invertStick, headBob = true, holdCrouch, vsync = true;
    float baseStickSpeed = -1f;
    Color baseAmbient;
    float baseAmbientIntensity = -1f;
    InputManager inputMgr;

    // ---------------- runtime ----------------
    enum Page { Main, Load, Settings, Controls }
    enum Mode { Title, Pause }
    Page page;
    Mode mode;
    Image band, dim;
    bool menuWasOpen;   // another menu (inventory etc.) was up last frame: its Esc mustn't open the pause menu
    int selected;
    readonly List<Text> rows = new List<Text>();
    readonly List<Action<int>> actions = new List<Action<int>>();   // -1 left, +1 right / choose

    Canvas canvas;
    RectTransform listRoot, controlsRoot;
    Text title, hint;
    Image fade;
    Camera menuCam, playerCam;
    AudioListener playerEar, menuEar;
    AudioSource music, sfx;
    GameObject playerObj;
    CharacterController cc;
    PlayerLook look;
    PlayerHealth health;
    readonly List<Behaviour> frozen = new List<Behaviour>();
    Func<float, float> savedFilter;
    float baseSensX = -1f, baseSensY = -1f;
    float pathT;
    Vector3 camLook;
    bool busy;
    Vector2 lastMouse;

    static Save BossArenaSave() => new Save
    {
        name = "Boss Arena (test)",
        equipPistol = true,
        pistolLoaded = 12,
        items = new List<StartItem>
        {
            new StartItem { itemName = "Pistol", kind = InventoryItem.Kind.Pistol, description = "A standard issue 9mm pistol.", takeFromWorld = true },
            new StartItem { itemName = "Flashlight", kind = InventoryItem.Kind.Flashlight, description = "A heavy rubber flashlight.", takeFromWorld = true },
            new StartItem { itemName = "Valve", kind = InventoryItem.Kind.Item, description = "A rusted valve handle.", takeFromWorld = true },
            new StartItem { itemName = "Pistol Ammo", kind = InventoryItem.Kind.PistolAmmo, amount = 36, takeFromWorld = false },
        }
    };

    void Reset() => saves = new List<Save> { BossArenaSave() };

    // ======================================================================
    // Setup
    // ======================================================================

    void Start()
    {
        LoadSettings();
        baseAmbient = RenderSettings.ambientLight;
        baseAmbientIntensity = RenderSettings.ambientIntensity;
        playerObj = GameObject.FindGameObjectWithTag("Player");
        if (playerObj)
        {
            cc = playerObj.GetComponentInChildren<CharacterController>();
            look = playerObj.GetComponentInChildren<PlayerLook>();
            health = playerObj.GetComponentInChildren<PlayerHealth>();
            playerCam = look && look.cam ? look.cam : Camera.main;
            if (look) { baseSensX = look.sensitivityX; baseSensY = look.sensitivityY; }
            inputMgr = playerObj.GetComponentInChildren<InputManager>();
            if (inputMgr) baseStickSpeed = inputMgr.stickLookSpeed;
        }
        ApplySettings();
        if (useMainMenu) StartCoroutine(OpenAfterSetup());
    }

    IEnumerator OpenAfterSetup()
    {
        yield return null;   // everything else sets itself up first
        Open();
    }

    void Open()
    {
        IsOpen = true;
        mode = Mode.Title;
        BuildCamera();
        if (!canvas) BuildUI();
        SetMenuVisible(true);
        FreezePlayer(true);
        if (menuMusic)
        {
            music = gameObject.AddComponent<AudioSource>();
            music.clip = menuMusic;
            music.loop = true;
            music.spatialBlend = 0f;
            music.volume = musicVolume;
            music.ignoreListenerPause = true;
            music.Play();
        }
        EnsureSfx();
        ShowPage(Page.Main);
        StartCoroutine(Fade(1f, 0f, 0.6f));
    }

    void EnsureSfx()
    {
        if (sfx) return;
        sfx = gameObject.AddComponent<AudioSource>();
        sfx.spatialBlend = 0f;
        sfx.ignoreListenerPause = true;   // heard while the game is paused
    }

    // ---------------- pause menu (Esc in game) ----------------

    void OpenPause()
    {
        IsOpen = true;
        mode = Mode.Pause;
        GameMenu.Push(true);   // stops time, sounds and the player
        LockView(true);
        if (!canvas) BuildUI();
        EnsureSfx();
        SetFade(0f);
        SetMenuVisible(true);
        ShowPage(Page.Main);
        Play(selectSound);
    }

    void ClosePause()
    {
        SetMenuVisible(false);
        IsOpen = false;
        LockView(false);
        GameMenu.Pop();
    }

    // Holds the view still while paused, no matter what else reads the mouse.
    bool viewLocked, lookWasLocked, inputWasOn;
    Quaternion heldBody, heldCam;
    Transform heldCamT;
    readonly List<Behaviour> pausedLookers = new List<Behaviour>();

    void LockView(bool on)
    {
        if (on == viewLocked) return;
        viewLocked = on;
        heldCamT = look && look.cam ? look.cam.transform : (playerCam ? playerCam.transform : null);
        if (on)
        {
            if (look) { lookWasLocked = look.lookLocked; look.lookLocked = true; }
            inputWasOn = inputMgr && inputMgr.enabled;
            if (inputMgr) inputMgr.enabled = false;
            pausedLookers.Clear();
            foreach (MouseLook m in FindObjectsByType<MouseLook>(FindObjectsSortMode.None))
                if (m.enabled) { m.enabled = false; pausedLookers.Add(m); }
            if (playerObj) heldBody = playerObj.transform.rotation;
            if (heldCamT) heldCam = heldCamT.localRotation;
        }
        else
        {
            if (look) look.lookLocked = lookWasLocked;
            if (inputMgr && inputWasOn) inputMgr.enabled = true;
            foreach (Behaviour b in pausedLookers) if (b) b.enabled = true;
            pausedLookers.Clear();
        }
    }

    void HoldView()
    {
        if (!viewLocked) return;
        if (playerObj) playerObj.transform.rotation = heldBody;
        if (heldCamT) heldCamT.localRotation = heldCam;
    }

    bool PausePressed()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
    }

    bool CanPause()
    {
        if (!pauseMenu || busy || IsOpen || GameMenu.Open || menuWasOpen) return false;
        if (health && health.IsDead) return false;
        return GameMenu.PlayerCanOpen();
    }

    void BuildCamera()
    {
        GameObject go = new GameObject("Main Menu Camera");
        menuCam = go.AddComponent<Camera>();
        if (playerCam)
        {
            menuCam.CopyFrom(playerCam);
            playerCam.enabled = false;
            playerEar = playerCam.GetComponent<AudioListener>();
            if (playerEar) playerEar.enabled = false;
        }
        menuCam.fieldOfView = cameraFov;
        menuCam.nearClipPlane = 0.05f;
        menuCam.depth = 10f;
        menuEar = go.AddComponent<AudioListener>();

        if (Waypoints(out List<Vector3> pts))
        {
            go.transform.position = PathPoint(pts, 0f);
            camLook = PathPoint(pts, lookAhead);
            go.transform.rotation = Quaternion.LookRotation(camLook - go.transform.position);
        }
        else if (playerCam) go.transform.SetPositionAndRotation(playerCam.transform.position, playerCam.transform.rotation);
    }

    // ======================================================================
    // Every frame
    // ======================================================================

    void Update()
    {
        if (!IsOpen)
        {
            if (PausePressed() && CanPause()) OpenPause();
            return;
        }
        FreeCursor();
        MoveCamera(Time.unscaledDeltaTime);
        if (controlsRoot && InputHints.UsingGamepad != controlsForPad) { BuildControls(InputHints.UsingGamepad); controlsRoot.gameObject.SetActive(page == Page.Controls); Refresh(); }
        if (busy) return;
        HandleInput();
    }

    // other scripts lock the mouse to the middle of the screen; the menu needs it free
    void LateUpdate()
    {
        if (IsOpen) FreeCursor();
        HoldView();
        menuWasOpen = GameMenu.Open && !(IsOpen && mode == Mode.Pause);
    }

    static void FreeCursor()
    {
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    void MoveCamera(float dt)
    {
        if (!menuCam || !Waypoints(out List<Vector3> pts)) return;
        int n = pts.Count;
        int seg = Mathf.FloorToInt(pathT) % n;
        float segLen = Mathf.Max(0.1f, Vector3.Distance(pts[seg], pts[(seg + 1) % n]));
        pathT = (pathT + dt * cameraSpeed / segLen) % n;

        Transform ct = menuCam.transform;
        ct.position = PathPoint(pts, pathT);
        camLook = Vector3.Lerp(camLook, PathPoint(pts, pathT + lookAhead), 1f - Mathf.Exp(-2f * dt));
        Vector3 dir = camLook - ct.position;
        if (dir.sqrMagnitude > 0.0001f)
        {
            Quaternion want = Quaternion.LookRotation(dir) * Quaternion.Euler(Mathf.Sin(Time.unscaledTime * 0.3f) * 1.5f, 0f, Mathf.Sin(Time.unscaledTime * 0.21f) * 1f);
            ct.rotation = Quaternion.Slerp(ct.rotation, want, 1f - Mathf.Exp(-3f * dt));
        }
    }

    bool Waypoints(out List<Vector3> pts)
    {
        pts = new List<Vector3>();
        if (!cameraPath) return false;
        foreach (Transform c in cameraPath) pts.Add(c.position);
        return pts.Count >= 2;
    }

    // A smooth loop through the waypoints (Catmull-Rom).
    static Vector3 PathPoint(List<Vector3> p, float t)
    {
        int n = p.Count;
        t = ((t % n) + n) % n;
        int i = Mathf.FloorToInt(t);
        float u = t - i;
        Vector3 p0 = p[(i - 1 + n) % n], p1 = p[i], p2 = p[(i + 1) % n], p3 = p[(i + 2) % n];
        return 0.5f * (2f * p1 + (-p0 + p2) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * u * u + (-p0 + 3f * p1 - 3f * p2 + p3) * u * u * u);
    }

    void HandleInput()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        Mouse mouse = Mouse.current;

        int move = 0, side = 0;
        bool choose = false, back = false;
        if (kb != null)
        {
            if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) move = -1;
            if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) move = 1;
            if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) side = -1;
            if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) side = 1;
            choose |= kb.enterKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame;
            back |= kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame;
        }
        if (pad != null)
        {
            if (pad.dpad.up.wasPressedThisFrame || pad.leftStick.up.wasPressedThisFrame) move = -1;
            if (pad.dpad.down.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame) move = 1;
            if (pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame) side = -1;
            if (pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame) side = 1;
            choose |= pad.buttonSouth.wasPressedThisFrame;
            back |= pad.buttonEast.wasPressedThisFrame;
        }
        if (mouse != null)
        {
            Vector2 m = mouse.position.ReadValue();
            bool moved = (m - lastMouse).sqrMagnitude > 1f;
            lastMouse = m;
            for (int i = 0; i < rows.Count; i++)
            {
                if (!MouseOver(rows[i].rectTransform)) continue;
                if (moved && selected != i) { selected = i; Play(moveSound); Refresh(); }
                if (mouse.leftButton.wasPressedThisFrame) { selected = i; choose = true; }
                if (mouse.rightButton.wasPressedThisFrame) { selected = i; side = -1; }
            }
            if (mouse.rightButton.wasPressedThisFrame && !AnyRowHovered()) back = true;
        }

        if (rows.Count == 0) return;
        if (move != 0)
        {
            selected = (selected + move + rows.Count) % rows.Count;
            Play(moveSound);
            Refresh();
        }
        if (side != 0 && page == Page.Settings && selected < actions.Count) { actions[selected](side); Play(moveSound); Refresh(); }
        else if (choose && selected < actions.Count)
        {
            Play(selectSound);
            Page before = page;
            actions[selected](1);
            if (page == before && IsOpen) Refresh();   // show the new value
        }
        else if (back && page != Page.Main) { Play(selectSound); ShowPage(Page.Main); }
        else if ((back || (mode == Mode.Pause && PausePressed())) && page == Page.Main && mode == Mode.Pause) { Play(selectSound); ClosePause(); }
    }

    bool AnyRowHovered()
    {
        foreach (Text t in rows) if (MouseOver(t.rectTransform)) return true;
        return false;
    }

    bool MouseOver(RectTransform r)
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || !r) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(r, mouse.position.ReadValue(), null);   // the menu is drawn straight on the screen
    }

    // ======================================================================
    // Pages
    // ======================================================================

    void ShowPage(Page p)
    {
        page = p;
        selected = 0;
        foreach (Text t in rows) if (t) Destroy(t.gameObject);
        rows.Clear();
        actions.Clear();
        if (controlsRoot) controlsRoot.gameObject.SetActive(p == Page.Controls);
        if (title) title.text = mode == Mode.Pause ? "PAUSED" : gameTitle;

        switch (p)
        {
            case Page.Main:
                if (mode == Mode.Pause) AddRow("Resume", _ => ClosePause());
                else AddRow("New Game", _ => StartCoroutine(Begin(null)));
                AddRow("Load Game", _ => ShowPage(Page.Load));
                AddRow("Settings", _ => ShowPage(Page.Settings));
                AddRow("Controls", _ => ShowPage(Page.Controls));
                if (mode == Mode.Pause && useMainMenu) AddRow("Quit to Title", _ => QuitToTitle());
                AddRow(mode == Mode.Pause ? "Quit Game" : "Quit", _ => Quit());
                break;
            case Page.Load:
                foreach (Save s in saves)
                {
                    Save save = s;
                    AddRow(save.name, _ => StartCoroutine(Begin(save)));
                }
                AddRow("Back", _ => ShowPage(Page.Main));
                break;
            case Page.Settings:
                AddRow("", d => { volume = Step(volume, d, 0.1f, 0f, 1f); ApplySettings(); });
                AddRow("", d => { brightness = Step(brightness, d, 0.1f, 0.5f, 2f); ApplySettings(); });
                AddRow("", d => { sensitivity = Step(sensitivity, d, 0.1f, 0.2f, 3f); ApplySettings(); });
                AddRow("", d => { invertMouse = !invertMouse; ApplySettings(); });
                AddRow("", d => { stickSpeed = Step(stickSpeed, d, 0.1f, 0.3f, 2.5f); ApplySettings(); });
                AddRow("", d => { invertStick = !invertStick; ApplySettings(); });
                AddRow("", d => { headBob = !headBob; ApplySettings(); });
                AddRow("", d => { holdCrouch = !holdCrouch; ApplySettings(); });
                AddRow("", d => { vsync = !vsync; ApplySettings(); });
                AddRow("", d => { fullscreen = !fullscreen; ApplySettings(); });
                AddRow("Back", _ => { SaveSettings(); ShowPage(Page.Main); });
                break;
            case Page.Controls:
                AddRow("Back", _ => ShowPage(Page.Main));
                break;
        }
        Refresh();
    }

    // a value stepped up or down, wrapping round at the ends (so clicking keeps going round)
    static float Step(float v, int d, float step, float min, float max)
    {
        float n = Mathf.Round((v + d * step) / step) * step;
        if (n > max + 0.001f) n = min;
        if (n < min - 0.001f) n = max;
        return Mathf.Clamp(n, min, max);
    }

    void AddRow(string label, Action<int> act)
    {
        bool small = page == Page.Settings;
        float y = page == Page.Controls ? 860f : small ? 320f + rows.Count * 48f : 420f + rows.Count * 60f;
        Text t = UIUtil.Text("Row", listRoot, MenuFont, small ? 32 : 38, textColor, TextAnchor.MiddleLeft);
        RectTransform r = t.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(140f, -y);
        r.sizeDelta = new Vector2(small ? 1000f : 760f, small ? 46f : 54f);
        t.text = label;
        rows.Add(t);
        actions.Add(act);
    }

    void Refresh()
    {
        if (page == Page.Settings && rows.Count >= 10)
        {
            rows[0].text = Setting("Master Volume", Mathf.RoundToInt(volume * 100f) + "%");
            rows[1].text = Setting("Brightness", Mathf.RoundToInt(brightness * 100f) + "%");
            rows[2].text = Setting("Mouse Sensitivity", sensitivity.ToString("0.0"));
            rows[3].text = Setting("Invert Mouse Up/Down", invertMouse ? "On" : "Off");
            rows[4].text = Setting("Controller Look Speed", stickSpeed.ToString("0.0"));
            rows[5].text = Setting("Invert Controller Up/Down", invertStick ? "On" : "Off");
            rows[6].text = Setting("Head Bob", headBob ? "On" : "Off");
            rows[7].text = Setting("Crouch", holdCrouch ? "Hold" : "Toggle");
            rows[8].text = Setting("V-Sync", vsync ? "On" : "Off");
            rows[9].text = Setting("Fullscreen", fullscreen ? "On" : "Off");
        }
        for (int i = 0; i < rows.Count; i++)
        {
            bool sel = i == selected;
            rows[i].color = sel ? highlightColor : textColor;
            string label = rows[i].text.TrimStart('>', ' ');
            rows[i].text = (sel ? "> " : "  ") + label;
        }
        bool pad = Gamepad.current != null && InputHints.UsingGamepad;
        string adjust = page == Page.Settings ? (pad ? "     Left/Right  Change" : "     A/D  Change") : "";
        string backWord = page != Page.Main ? "Back" : (mode == Mode.Pause ? "Resume" : "");
        hint.text = pad ? "Up/Down  Select     Cross  Choose" + adjust + (backWord != "" ? "     Circle  " + backWord : "")
                        : "W/S  Select     Enter  Choose" + adjust + (backWord != "" ? "     Esc  " + backWord : "");
    }

    static string Setting(string name, string value) => name.PadRight(28) + "<  " + value + "  >";

    // ======================================================================
    // Starting
    // ======================================================================

    IEnumerator Begin(Save save)
    {
        busy = true;
        yield return Fade(0f, 1f, 0.8f);   // to black
        SetMenuVisible(false);              // everything else goes while it's black

        Transform spawn = save != null ? save.spawnPoint : newGameSpawn;
        if (save != null && !spawn) Debug.LogWarning($"MainMenu: the save '{save.name}' has no Spawn Point.", this);
        if (mode == Mode.Pause) { IsOpen = false; LockView(false); GameMenu.Pop(); }
        else Close();
        if (save != null) ClearInventory();
        if (spawn) PlacePlayer(spawn);
        if (save != null) { GiveItems(save); if (health) health.Heal(health.maxHealth); }
        if (save == null)
        {
            WakeUpIntro intro = wakeUpIntro ? wakeUpIntro : FindFirstObjectByType<WakeUpIntro>();
            if (intro && intro.isActiveAndEnabled) intro.Play();
        }
        yield return null;
        yield return new WaitForSecondsRealtime(0.3f);
        yield return Fade(1f, 0f, 1f);      // and back in
        busy = false;
    }

    void SetMenuVisible(bool on)
    {
        bool title_ = mode == Mode.Title;
        if (band) band.gameObject.SetActive(on && title_);
        if (dim) dim.gameObject.SetActive(on && !title_);
        if (title) title.gameObject.SetActive(on);
        if (listRoot) listRoot.gameObject.SetActive(on);
        if (hint) hint.gameObject.SetActive(on);
        if (controlsRoot) controlsRoot.gameObject.SetActive(on && page == Page.Controls);
    }

    void SetFade(float a)
    {
        if (!fade) return;
        Color c = fade.color;
        c.a = a;
        fade.color = c;
    }

    // Loading a save starts you with exactly its items.
    void ClearInventory()
    {
        Inventory inv = Inventory.Instance;
        if (!inv) return;
        foreach (InventoryItem i in inv.items.ToArray())
        {
            if (i.CanEquip && ItemActions.IsEquipped(i.kind, playerObj)) ItemActions.SetEquipped(i.kind, playerObj, false);
            inv.Remove(i);
        }
    }

    void QuitToTitle()
    {
        IsOpen = false;
        LockView(false);
        GameMenu.Pop();
        UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
    }

    void Close()
    {
        IsOpen = false;
        if (music) music.Stop();
        if (menuCam) Destroy(menuCam.gameObject);
        if (playerCam) playerCam.enabled = true;
        if (playerEar) playerEar.enabled = true;
        FreezePlayer(false);
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        SaveSettings();
    }

    void PlacePlayer(Transform at)
    {
        if (!playerObj) return;
        Transform root = cc ? cc.transform : playerObj.transform;
        if (cc) cc.enabled = false;
        root.position = at.position;
        if (cc) cc.enabled = true;
        if (look) look.SnapRotation(at.eulerAngles.y, 0f);
        else root.rotation = Quaternion.Euler(0f, at.eulerAngles.y, 0f);
        PlayerDeath death = playerObj.GetComponentInChildren<PlayerDeath>();
        if (death) death.respawnPoint = at;   // dying puts you back here (the wake-up scene moves it to beside the bed)
    }

    void GiveItems(Save save)
    {
        Inventory inv = Inventory.Instance;
        if (!inv) { Debug.LogWarning("MainMenu: no Inventory on the player, so the save's items weren't given.", this); return; }
        foreach (StartItem s in save.items)
        {
            if (s == null) continue;
            if (s.kind == InventoryItem.Kind.PistolAmmo || s.kind == InventoryItem.Kind.ShotgunAmmo)
            {
                inv.SetAmmoCount(s.kind, inv.AmmoCount(s.kind) + Mathf.Max(1, s.amount));
                continue;
            }
            ItemPickup inWorld = FindPickup(s);
            var item = new InventoryItem
            {
                id = s.itemName,
                displayName = s.itemName,
                description = !string.IsNullOrEmpty(s.description) ? s.description : (inWorld ? inWorld.description : ""),
                kind = s.kind,
                viewRotation = inWorld ? inWorld.viewRotation : new Vector3(15f, -35f, 0f),
                healAmount = s.kind == InventoryItem.Kind.HealthSpray ? Mathf.Max(1, s.amount > 0 ? s.amount : 100) : 0f,
                maxDurability = s.kind == InventoryItem.Kind.Knife ? 100f : 0f,
                durability = s.kind == InventoryItem.Kind.Knife ? 100f : 0f,
            };
            GameObject source = s.model ? s.model : (inWorld ? inWorld.gameObject : ModelFor(s.kind));
            inv.Add(item, source);
            if (inWorld && s.takeFromWorld) Destroy(inWorld.gameObject);
        }
        if (save.equipPistol && playerObj)
        {
            Pistol pistol = playerObj.GetComponentInChildren<Pistol>(true);
            if (pistol) pistol.SetLoaded(save.pistolLoaded);
            ItemActions.SetEquipped(InventoryItem.Kind.Pistol, playerObj, true);
        }
    }

    ItemPickup FindPickup(StartItem s)
    {
        ItemPickup sameKind = null;
        foreach (ItemPickup p in FindObjectsByType<ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!p) continue;
            if (p.itemName == s.itemName) return p;
            if (!sameKind && p.kind == s.kind && s.kind != InventoryItem.Kind.Item) sameKind = p;
        }
        return sameKind;
    }

    // Something to show a weapon with when there's no pickup of it in the scene.
    GameObject ModelFor(InventoryItem.Kind kind)
    {
        if (!playerObj) return null;
        if (kind == InventoryItem.Kind.Pistol)
        {
            Pistol p = playerObj.GetComponentInChildren<Pistol>(true);
            if (p && p.modelPrefab) return p.modelPrefab;
        }
        return null;
    }

    void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ======================================================================
    // The player, held still while the menu is up
    // ======================================================================

    void FreezePlayer(bool freeze)
    {
        if (!playerObj) return;
        if (freeze)
        {
            frozen.Clear();
            foreach (MonoBehaviour mb in playerObj.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!mb.enabled) continue;
                string n = mb.GetType().Name;
                if (n == "InputManager" || n == "PlayerInteract" || n == "WeaponSwitcher")
                {
                    mb.enabled = false;
                    frozen.Add(mb);
                }
            }
            if (health) { savedFilter = health.DamageFilter; health.DamageFilter = _ => 0f; }   // nothing can hurt you on the title screen
        }
        else
        {
            foreach (Behaviour b in frozen) if (b) b.enabled = true;
            frozen.Clear();
            if (health) health.DamageFilter = savedFilter;
        }
    }

    // ======================================================================
    // Settings
    // ======================================================================

    void LoadSettings()
    {
        volume = PlayerPrefs.GetFloat(VolumeKey, 1f);
        sensitivity = PlayerPrefs.GetFloat(SensKey, 1f);
        fullscreen = PlayerPrefs.GetInt(FullKey, Screen.fullScreen ? 1 : 0) == 1;
        brightness = PlayerPrefs.GetFloat("AZ_Brightness", 1f);
        stickSpeed = PlayerPrefs.GetFloat("AZ_StickSpeed", 1f);
        invertMouse = PlayerPrefs.GetInt("AZ_InvertMouse", 0) == 1;
        invertStick = PlayerPrefs.GetInt("AZ_InvertStick", 0) == 1;
        headBob = PlayerPrefs.GetInt("AZ_HeadBob", 1) == 1;
        holdCrouch = PlayerPrefs.GetInt("AZ_HoldCrouch", 0) == 1;
        vsync = PlayerPrefs.GetInt("AZ_VSync", QualitySettings.vSyncCount > 0 ? 1 : 0) == 1;   // starts as the project has it
    }

    void SaveSettings()
    {
        PlayerPrefs.SetFloat(VolumeKey, volume);
        PlayerPrefs.SetFloat(SensKey, sensitivity);
        PlayerPrefs.SetInt(FullKey, fullscreen ? 1 : 0);
        PlayerPrefs.SetFloat("AZ_Brightness", brightness);
        PlayerPrefs.SetFloat("AZ_StickSpeed", stickSpeed);
        PlayerPrefs.SetInt("AZ_InvertMouse", invertMouse ? 1 : 0);
        PlayerPrefs.SetInt("AZ_InvertStick", invertStick ? 1 : 0);
        PlayerPrefs.SetInt("AZ_HeadBob", headBob ? 1 : 0);
        PlayerPrefs.SetInt("AZ_HoldCrouch", holdCrouch ? 1 : 0);
        PlayerPrefs.SetInt("AZ_VSync", vsync ? 1 : 0);
        PlayerPrefs.Save();
    }

    void ApplySettings()
    {
        AudioListener.volume = volume;
        if (look && baseSensX >= 0f)
        {
            look.sensitivityX = baseSensX * sensitivity;
            look.sensitivityY = baseSensY * sensitivity;
            look.bobEnabled = headBob;
        }
        if (inputMgr)
        {
            if (baseStickSpeed >= 0f) inputMgr.stickLookSpeed = baseStickSpeed * stickSpeed;
            inputMgr.invertStickY = invertStick;
            inputMgr.invertMouseY = invertMouse;
            inputMgr.toggleCrouch = !holdCrouch;
        }
        if (baseAmbientIntensity >= 0f)
        {
            RenderSettings.ambientLight = baseAmbient * brightness;
            RenderSettings.ambientIntensity = baseAmbientIntensity * brightness;
        }
        QualitySettings.vSyncCount = vsync ? 1 : 0;
#if !UNITY_EDITOR
        if (Screen.fullScreen != fullscreen) Screen.fullScreen = fullscreen;
#endif
    }

    // ======================================================================
    // UI
    // ======================================================================

    Font MenuFont => font ? font : UIUtil.DefaultFont();

    void BuildUI()
    {
        canvas = UIUtil.NewCanvas("Main Menu", 400);
        // drawn straight on the screen, after the PS1 effect, so the text stays sharp
        canvas.gameObject.AddComponent<KeepUICrisp>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;

        // paused: the whole game darkened behind the menu
        dim = UIUtil.Image("Dim", canvas.transform, new Color(0f, 0f, 0f, 0.7f));
        UIUtil.Stretch(dim.rectTransform);
        dim.gameObject.SetActive(false);

        // title screen: a dark band down the left, so the text reads over the corridors
        band = UIUtil.Image("Band", canvas.transform, new Color(0f, 0f, 0f, 0.55f));
        RectTransform b = band.rectTransform;
        b.anchorMin = new Vector2(0f, 0f);
        b.anchorMax = new Vector2(0f, 1f);
        b.pivot = new Vector2(0f, 0.5f);
        b.anchoredPosition = Vector2.zero;
        b.sizeDelta = new Vector2(820f, 0f);

        title = UIUtil.Text("Title", canvas.transform, MenuFont, 84, textColor, TextAnchor.MiddleLeft);
        RectTransform tr = title.rectTransform;
        tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0f, 1f);
        tr.anchoredPosition = new Vector2(130f, -170f);
        tr.sizeDelta = new Vector2(1200f, 120f);
        title.text = gameTitle;

        listRoot = UIUtil.Rect("Rows", canvas.transform);
        UIUtil.Stretch(listRoot);

        // controls page (filled in for whichever device you're using)
        controlsRoot = UIUtil.Rect("Controls", canvas.transform);
        UIUtil.Stretch(controlsRoot);
        BuildControls(InputHints.UsingGamepad);
        controlsRoot.gameObject.SetActive(false);

        hint = UIUtil.Text("Hint", canvas.transform, MenuFont, 22, new Color(0.6f, 0.58f, 0.54f), TextAnchor.MiddleLeft);
        RectTransform hr = hint.rectTransform;
        hr.anchorMin = hr.anchorMax = hr.pivot = new Vector2(0f, 0f);
        hr.anchoredPosition = new Vector2(140f, 60f);
        hr.sizeDelta = new Vector2(1400f, 40f);

        fade = UIUtil.Image("Fade", canvas.transform, Color.black);
        UIUtil.Stretch(fade.rectTransform);
        fade.raycastTarget = false;
    }

    bool controlsForPad;

    // The controls list for keyboard and mouse, or for a controller (with button pictures).
    void BuildControls(bool pad)
    {
        controlsForPad = pad;
        for (int i = controlsRoot.childCount - 1; i >= 0; i--) Destroy(controlsRoot.GetChild(i).gameObject);

        string[,] lines =
        {
            { "Move", "W A S D", "{LStick}" },
            { "Look", "Mouse", "{RStick}" },
            { "Sprint", "Shift", "{LStick}  press" },
            { "Crouch", "Ctrl", "{Circle}" },
            { "Jump", "Space", "{Cross}" },
            { "Interact", "E", "{Square}" },
            { "Aim  /  Fire", "Right  /  Left mouse", "{L2}  /  {R2}" },
            { "Reload", "R", "{R1}" },
            { "Pistol  /  Shotgun  /  Knife", "1  /  2  /  3", "{DpadLeft}  /  {DpadRight}  /  {DpadDown}" },
            { "Flashlight", "F", "{DpadUp}" },
            { "Inventory", "Tab", "{Create}" },
            { "Map", "M", "{Touchpad}" },
            { "Pause", "Esc", "{Options}" },
        };
        ColumnText(pad ? "CONTROLLER" : "KEYBOARD & MOUSE", 140f, 290f, 900f, textColor);
        for (int i = 0; i < lines.GetLength(0); i++)
        {
            float y = 340f + i * 38f;
            ColumnText(lines[i, 0], 140f, y, 460f, highlightColor);
            if (pad)
            {
                HintLine h = HintLine.Create("Line", controlsRoot, MenuFont, 26, textColor, TextAnchor.MiddleLeft);
                h.Rect.anchorMin = h.Rect.anchorMax = h.Rect.pivot = new Vector2(0f, 1f);
                h.Rect.anchoredPosition = new Vector2(620f, -y);
                h.Rect.sizeDelta = new Vector2(700f, 38f);
                h.Content = lines[i, 2];
            }
            else ColumnText(lines[i, 1], 620f, y, 700f, textColor);
        }
    }

    void ColumnText(string s, float x, float y, float w, Color c)
    {
        Text t = UIUtil.Text("Line", controlsRoot, MenuFont, 26, c, TextAnchor.MiddleLeft);
        RectTransform r = t.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, 38f);
        t.text = s;
    }

    IEnumerator Fade(float from, float to, float time)
    {
        if (!fade) yield break;
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / Mathf.Max(0.01f, time));
            Color c = fade.color;
            c.a = Mathf.Lerp(from, to, t);
            fade.color = c;
            yield return null;
        }
    }

    void Play(AudioClip c)
    {
        if (c && sfx) sfx.PlayOneShot(c, 0.8f);
    }

    // ======================================================================
    // Scene view: the camera's loop
    // ======================================================================

    void OnDrawGizmosSelected()
    {
        if (!Waypoints(out List<Vector3> pts)) return;
        Gizmos.color = new Color(0.3f, 0.8f, 1f);
        Vector3 last = PathPoint(pts, 0f);
        for (float t = 0.1f; t <= pts.Count + 0.001f; t += 0.1f)
        {
            Vector3 p = PathPoint(pts, t);
            Gizmos.DrawLine(last, p);
            last = p;
        }
        foreach (Vector3 p in pts) Gizmos.DrawWireSphere(p, 0.15f);
        if (newGameSpawn) { Gizmos.color = Color.green; Gizmos.DrawWireSphere(newGameSpawn.position, 0.3f); }
    }
}
