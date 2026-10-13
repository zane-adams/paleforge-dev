using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

// A wall keypad that only opens its door when the right code is typed in.
// - Walk up to it: an arrow floats over it. Press E (your Interact key): a keypad comes up on screen and the game pauses.
// - Type with the number row or numpad, click the buttons with the mouse, or move with
//   arrows / D-pad and press Enter, Space or (A).
//   Backspace (or (X)) deletes a digit. Escape, right click or (B) steps away.
// - Right code: the light goes green, it chimes, and the door unlocks / opens.
//   Wrong code: red flash, a buzz, and the digits clear.
//
// Setup: put this on the keypad object (any layer; a collider is only needed for the old crosshair raycast).
// Drag the door into 'Door'. Any of these work:
//   - a SlidingDoor               -> slides open when unlocked
//   - a swinging Door             -> starts locked (walking into it just rattles), unlocks with the code
//   - anything with an Animator   -> sets the "isOpen" bool when unlocked
//   - a Safe                      -> swings its door open (a Keypad on the safe itself finds it automatically)
// Select the keypad in the Scene view: a line shows which door it controls.
public class Keypad : Interactable
{
    [Header("Code")]
    [Tooltip("Digits only. Leading zeros count (\"0451\" is four digits).")]
    public string code = "1234";
    [Tooltip("Check the code the moment enough digits are typed (no Enter needed). " +
             "Off: the player must press ENT, and the display doesn't reveal how long the code is.")]
    public bool autoSubmit = true;
    [Tooltip("Show * instead of the digits as they're typed.")]
    public bool hideDigits = false;
    [Tooltip("This many wrong codes in a row locks the keypad for 'Lockout Seconds'. 0 = unlimited tries.")]
    public int maxAttempts = 0;
    public float lockoutSeconds = 10f;

    [Header("Door")]
    [SerializeField]
    [Tooltip("The door this keypad unlocks: a SlidingDoor, a swinging Door, or an object with an Animator.")]
    private GameObject door;
    [Tooltip("Swinging Door only: open it when the right code is entered. Off: it only unlocks and the player pushes it.")]
    public bool popOpenOnUnlock = true;
    [Tooltip("Swinging Door only: when it opens, swing wide and STAY open. Off: it just pops ajar and swings shut " +
             "(still unlocked, so the player can push it).")]
    public bool holdSwingDoorOpen = true;
    [Tooltip("Animator door: the bool parameter that opens it.")]
    public string animatorBool = "isOpen";
    [Tooltip("Once unlocked, using the keypad again opens / closes the door.")]
    public bool toggleAfterUnlock = false;

    [Header("Using It")]
    [Tooltip("How close the player needs to be (metres). An arrow floats over the keypad when you can use it.")]
    public float useDistance = 2f;
    [Tooltip("How directly the player needs to be facing it (degrees).")]
    public float useAngle = 80f;

    [Header("Look")]
    public string title = "SECURITY LOCK";
    [Tooltip("Font for the on-screen keypad (e.g. your Resident Evil font). Empty = Unity's default.")]
    public Font font;
    [Tooltip("Optional: a small LED mesh on the keypad model that turns from red to green.")]
    public Renderer statusLed;
    [Tooltip("Optional: a small Light on the keypad that turns from red to green.")]
    public Light statusLight;
    public Color lockedColor = new Color(0.9f, 0.12f, 0.08f);
    public Color unlockedColor = new Color(0.2f, 0.95f, 0.3f);

    [Header("Sounds (optional: simple beeps are generated if left empty)")]
    public AudioClip pressSound;
    public AudioClip wrongSound;
    public AudioClip correctSound;
    [Range(0f, 1f)] public float volume = 0.7f;

    [Header("Events")]
    [Tooltip("Runs when the right code is entered (lights, alarms, objectives...).")]
    public UnityEvent onUnlocked;
    public UnityEvent onWrongCode;

    public bool IsUnlocked { get; private set; }
    public bool InUse { get; private set; }

    // buttons on the pad, left to right, top to bottom
    public const int ClearButton = 9, OkButton = 11;
    static readonly string[] buttonValues = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLR", "0", "ENT" };
    static readonly Key[] digitKeys = { Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4,
                                        Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
    static readonly Key[] numpadKeys = { Key.Numpad0, Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4,
                                         Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9 };

    private Door swingDoor;
    private SlidingDoor slidingDoor;
    private Animator doorAnimator;
    private Safe safe;
    private bool animatorOpen;

    private KeypadUI ui;
    private AudioSource sfx;
    private string entered = "";
    private int selected = 4;          // start on "5", the middle of the pad
    private bool busy;                 // showing a result, ignore input
    private int wrongInARow;
    private float lockedOutUntil;
    private int closedFrame = -1;
    private int openedFrame = -1;
    private bool stickHeld;
    private int lastInteractFrame = -1;

    private InteractArrow arrow;
    // every keypad in the scene, so only the one you're facing reacts when two are close together
    static readonly List<Keypad> all = new List<Keypad>();
    private Transform player;
    private Camera cam;
    private InputManager inputManager;

    void Awake()
    {
        code = Digits(code);
        if (code.Length == 0) Debug.LogWarning($"Keypad '{name}' has no code set: it can never be unlocked.", this);

        sfx = gameObject.AddComponent<AudioSource>();
        sfx.playOnAwake = false;
        sfx.spatialBlend = 0f;
        sfx.ignoreListenerPause = true; // keeps beeping while the game is paused

        arrow = GetComponent<InteractArrow>();
        if (!arrow) arrow = gameObject.AddComponent<InteractArrow>();

        FindDoor();
        if (swingDoor) swingDoor.locked = true;
        SetLed(false);
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            inputManager = p.GetComponentInChildren<InputManager>();
            PlayerLook look = p.GetComponentInChildren<PlayerLook>();
            if (look) cam = look.cam;
        }
        if (!cam) cam = Camera.main;
        if (arrow) arrow.viewCamera = cam;
        if (!player) Debug.LogWarning($"Keypad '{name}': no object tagged 'Player' in the scene.", this);
    }

    void OnEnable() => all.Add(this);

    void OnDisable()
    {
        all.Remove(this);
        // never leave the game paused if this gets switched off mid-use
        if (InUse) Close();
    }

    void FindDoor()
    {
        if (!door)
        {
            // a keypad sitting on a safe opens that safe without needing the Door slot
            safe = GetComponentInParent<Safe>();
            return;
        }
        safe = door.GetComponentInParent<Safe>();
        if (!safe) safe = door.GetComponentInChildren<Safe>();
        swingDoor = door.GetComponentInChildren<Door>();
        slidingDoor = door.GetComponentInChildren<SlidingDoor>();
        doorAnimator = door.GetComponent<Animator>();
        if (!swingDoor && !slidingDoor && !doorAnimator && !safe)
            Debug.LogWarning($"Keypad '{name}': '{door.name}' has no Door, SlidingDoor, Safe or Animator to open.", this);
    }

    // ======================================================================
    // Using it
    // ======================================================================

    // Also works through the normal interact raycast (PlayerInteract).
    protected override void Interact()
    {
        // both the arrow check and the raycast can fire on the same E press: only act once
        if (InUse || Time.frameCount == closedFrame || Time.frameCount == lastInteractFrame) return;
        lastInteractFrame = Time.frameCount;

        if (IsUnlocked)
        {
            if (toggleAfterUnlock) ToggleDoor();
            else OpenDoor();
            return;
        }

        if (Time.time < lockedOutUntil)
        {
            HintToast.Show("The keypad isn't responding. Try again in a moment.", 3f);
            return;
        }

        if (GameMenu.Open) return;
        if (!ui) ui = KeypadUI.Get();

        InUse = true;
        openedFrame = Time.frameCount;
        busy = false;
        entered = "";
        selected = 4;
        GameMenu.Push(true);
        ui.Show(title, font, buttonValues);
        ui.SetLed(lockedColor);
        ui.SetSelected(selected);
        RefreshDisplay();
    }

    void Close()
    {
        InUse = false;
        busy = false;
        closedFrame = Time.frameCount;
        if (ui) ui.Hide();
        GameMenu.Pop();
    }

    void Update()
    {
        if (!InUse)
        {
            // walk up to it: an arrow appears over it (like the intercom and item pickups), press E
            // an opened safe: get out of the way of the item arrows inside (unless it can be closed again)
            bool done = IsUnlocked && safe && !toggleAfterUnlock;
            bool canUse = !done && CanUse() && IsFacedMost();
            arrow.visible = canUse;
            if (canUse && inputManager && inputManager.enabled && inputManager.onFoot.enabled &&
                inputManager.onFoot.Interact.triggered)
                Interact();
            return;
        }
        arrow.visible = false;

        // skip the frame it opened, or the E / (A) press that opened it would also press a button
        if (busy || Time.frameCount == openedFrame) return;

        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        Gamepad pad = Gamepad.current;

        // leave
        if ((kb != null && kb.escapeKey.wasPressedThisFrame) ||
            (mouse != null && mouse.rightButton.wasPressedThisFrame) ||
            (pad != null && pad.buttonEast.wasPressedThisFrame))
        {
            Close();
            return;
        }

        if (kb != null)
        {
            for (int d = 0; d < 10; d++)
            {
                if (kb[digitKeys[d]].wasPressedThisFrame || kb[numpadKeys[d]].wasPressedThisFrame)
                {
                    PressButton(d == 0 ? 10 : d - 1);
                    if (!InUse || busy) return;
                }
            }
            if (kb.backspaceKey.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame) Backspace();
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { PressButton(OkButton); return; }
            if (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame) { PressButton(selected); return; }

            if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) Move(0, -1);
            if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) Move(0, 1);
            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) Move(-1, 0);
            if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) Move(1, 0);
        }

        if (mouse != null)
        {
            Vector2 pos = mouse.position.ReadValue();
            int over = ui.ButtonAt(pos);
            if (over >= 0 && mouse.delta.ReadValue().sqrMagnitude > 0.01f && over != selected)
            {
                selected = over;
                ui.SetSelected(selected);
            }
            if (mouse.leftButton.wasPressedThisFrame && over >= 0)
            {
                selected = over;
                ui.SetSelected(selected);
                PressButton(over);
                return;
            }
        }

        if (pad != null)
        {
            if (pad.buttonSouth.wasPressedThisFrame) { PressButton(selected); return; }
            if (pad.buttonWest.wasPressedThisFrame) Backspace();
            if (pad.startButton.wasPressedThisFrame) { PressButton(OkButton); return; }
            if (pad.dpad.up.wasPressedThisFrame) Move(0, -1);
            if (pad.dpad.down.wasPressedThisFrame) Move(0, 1);
            if (pad.dpad.left.wasPressedThisFrame) Move(-1, 0);
            if (pad.dpad.right.wasPressedThisFrame) Move(1, 0);

            Vector2 stick = pad.leftStick.ReadValue();
            if (stick.magnitude < 0.3f) stickHeld = false;
            else if (!stickHeld)
            {
                stickHeld = true;
                if (Mathf.Abs(stick.x) > Mathf.Abs(stick.y)) Move(stick.x > 0f ? 1 : -1, 0);
                else Move(0, stick.y > 0f ? -1 : 1);
            }
        }
    }

    // When several keypads are in reach, only the one closest to the centre of the view counts.
    bool IsFacedMost()
    {
        float mine = FacingAngle();
        foreach (Keypad k in all)
        {
            if (!k || k == this || k.InUse) continue;
            if (k.IsUnlocked && k.safe && !k.toggleAfterUnlock) continue;
            if (!k.CanUse()) continue;
            float theirs = k.FacingAngle();
            if (theirs < mine || (theirs == mine && k.GetInstanceID() < GetInstanceID())) return false;
        }
        return true;
    }

    float FacingAngle()
    {
        if (!player || !cam) return 180f;
        Vector3 to = Centre() - cam.transform.position;
        return Vector3.Angle(cam.transform.forward, to);
    }

    bool CanUse()
    {
        if (!player || !cam || GameMenu.Open) return false;
        Vector3 centre = Centre();
        Vector3 to = centre - player.position; to.y = 0f;
        if (to.magnitude > useDistance) return false;
        Vector3 look = cam.transform.forward; look.y = 0f;
        return to.sqrMagnitude < 0.01f || Vector3.Angle(look, to) <= useAngle * 0.5f;
    }

    Vector3 Centre()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b.center;
    }

    // move the highlight around the 3 x 4 grid (wraps at the edges)
    void Move(int dx, int dy)
    {
        int col = selected % 3, row = selected / 3;
        col = (col + dx + 3) % 3;
        row = (row + dy + 4) % 4;
        selected = row * 3 + col;
        ui.SetSelected(selected);
    }

    void PressButton(int index)
    {
        ui.Press(index);

        if (index == ClearButton)
        {
            Play(pressSound, Beeps.Press);
            entered = "";
            RefreshDisplay();
            return;
        }
        if (index == OkButton)
        {
            Play(pressSound, Beeps.Press);
            if (entered.Length > 0) StartCoroutine(Submit());
            return;
        }

        int max = autoSubmit ? code.Length : Mathf.Max(code.Length, 8);
        if (entered.Length >= max) return;

        Play(pressSound, Beeps.Press);
        entered += buttonValues[index];
        RefreshDisplay();

        if (autoSubmit && entered.Length == code.Length) StartCoroutine(Submit());
    }

    void Backspace()
    {
        if (entered.Length == 0) return;
        Play(pressSound, Beeps.Press);
        entered = entered.Substring(0, entered.Length - 1);
        RefreshDisplay();
    }

    IEnumerator Submit()
    {
        busy = true;
        yield return new WaitForSecondsRealtime(0.15f); // let the last beep land

        if (code.Length > 0 && entered == code)
        {
            Play(correctSound, Beeps.Correct);
            ui.SetDisplay("OPEN", unlockedColor);
            ui.SetLed(unlockedColor);
            yield return new WaitForSecondsRealtime(0.9f);
            Close();
            Unlock();
            yield break;
        }

        wrongInARow++;
        Play(wrongSound, Beeps.Wrong);
        onWrongCode?.Invoke();

        bool lockOut = maxAttempts > 0 && wrongInARow >= maxAttempts;
        for (int i = 0; i < 3; i++)
        {
            ui.SetDisplay(lockOut ? "LOCKED" : "ERROR", lockedColor);
            ui.SetLed(lockedColor);
            yield return new WaitForSecondsRealtime(0.14f);
            ui.SetDisplay("", lockedColor);
            ui.SetLed(Color.black);
            yield return new WaitForSecondsRealtime(0.1f);
        }
        ui.SetLed(lockedColor);

        if (lockOut)
        {
            wrongInARow = 0;
            lockedOutUntil = Time.time + lockoutSeconds;
            Close();
            yield break;
        }

        entered = "";
        RefreshDisplay();
        busy = false;
    }

    void RefreshDisplay()
    {
        var sb = new System.Text.StringBuilder();
        int slots = autoSubmit ? code.Length : Mathf.Max(entered.Length, 1);
        for (int i = 0; i < slots; i++)
        {
            if (i > 0) sb.Append(' ');
            if (i < entered.Length) sb.Append(hideDigits ? '*' : entered[i]);
            else sb.Append('_');
        }
        ui.SetDisplay(sb.ToString(), KeypadUI.LcdColor);
    }

    // ======================================================================
    // The door
    // ======================================================================

    /// <summary>Unlock (and open) the door, as if the right code was entered. Can be called from other scripts.</summary>
    public void Unlock()
    {
        if (IsUnlocked) return;
        IsUnlocked = true;
        SetLed(true);

        if (swingDoor)
        {
            swingDoor.Unlock();
            if (popOpenOnUnlock) OpenDoor();
        }
        else OpenDoor();

        onUnlocked?.Invoke();
    }

    void OpenDoor()
    {
        if (safe) safe.Open();
        if (slidingDoor) slidingDoor.Open();
        if (doorAnimator) SetAnimatorOpen(true);
        if (swingDoor && !swingDoor.locked)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            Vector3 from = p ? p.transform.position : transform.position;
            Vector3 away = swingDoor.Center - from;               // swings away from the player
            if (holdSwingDoorOpen) swingDoor.OpenAndHold(away);
            else swingDoor.Open(away, 0.5f);                      // just pops it ajar
        }
    }

    void ToggleDoor()
    {
        if (safe && !safe.IsMoving)
        {
            if (safe.IsOpen) safe.Close();
            else safe.Open();
        }
        if (slidingDoor)
        {
            if (slidingDoor.IsMoving) return;
            if (slidingDoor.IsOpen) slidingDoor.Close();
            else slidingDoor.Open();
        }
        if (doorAnimator) SetAnimatorOpen(!animatorOpen);
        if (swingDoor)
        {
            if (swingDoor.IsHeldOpen) swingDoor.ReleaseHold();
            else OpenDoor();
        }
    }

    void SetAnimatorOpen(bool open)
    {
        animatorOpen = open;
        foreach (AnimatorControllerParameter p in doorAnimator.parameters)
        {
            if (p.name == animatorBool && p.type == AnimatorControllerParameterType.Bool)
            {
                doorAnimator.SetBool(animatorBool, open);
                return;
            }
        }
        Debug.LogWarning($"Keypad '{name}': the door's Animator has no bool called '{animatorBool}'.", this);
    }

    // ======================================================================
    // Light and sound
    // ======================================================================

    void SetLed(bool unlocked)
    {
        Color c = unlocked ? unlockedColor : lockedColor;
        if (statusLight) statusLight.color = c;
        if (statusLed)
        {
            Material m = statusLed.material;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 2f);
            }
        }
    }

    enum Beeps { Press, Wrong, Correct }

    static AudioClip pressBeep, wrongBeep, correctBeep;

    void Play(AudioClip clip, Beeps fallback)
    {
        if (!clip)
        {
            switch (fallback)
            {
                case Beeps.Press: clip = pressBeep ? pressBeep : (pressBeep = Tone("Keypad Press", 0.07f, 1250f)); break;
                case Beeps.Wrong: clip = wrongBeep ? wrongBeep : (wrongBeep = Tone("Keypad Wrong", 0.45f, 190f, 0f, 190f)); break;
                default: clip = correctBeep ? correctBeep : (correctBeep = Tone("Keypad Correct", 0.36f, 880f, 1175f, 1760f)); break;
            }
        }
        sfx.PlayOneShot(clip, volume);
    }

    // A crunchy square-wave beep (PS1-ish). Each frequency gets an equal slice of the time; 0 = silence.
    static AudioClip Tone(string clipName, float seconds, params float[] freqs)
    {
        const int rate = 22050;
        int n = Mathf.Max(1, (int)(rate * seconds));
        int seg = Mathf.Max(1, n / freqs.Length);
        float[] data = new float[n];
        for (int i = 0; i < n; i++)
        {
            int s = Mathf.Min(i / seg, freqs.Length - 1);
            float f = freqs[s];
            if (f <= 0f) continue;
            float t = (float)i / rate;
            float local = (float)(i - s * seg) / seg;
            float env = Mathf.Clamp01(local * 40f) * Mathf.Clamp01((1f - local) * 8f); // tiny fade in/out, no clicks
            data[i] = (Mathf.Sin(2f * Mathf.PI * f * t) >= 0f ? 1f : -1f) * 0.16f * env;
        }
        AudioClip clip = AudioClip.Create(clipName, n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static string Digits(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (char c in s) if (c >= '0' && c <= '9') sb.Append(c);
        return sb.ToString();
    }

    void OnValidate()
    {
        string clean = Digits(code);
        if (clean != code) code = clean;
        if (string.IsNullOrEmpty(promptMessage)) promptMessage = "Use Keypad";
    }

    void OnDrawGizmosSelected()
    {
        if (!door) return;
        Gizmos.color = IsUnlocked ? unlockedColor : lockedColor;
        Gizmos.DrawLine(transform.position, door.transform.position);
        Gizmos.DrawWireSphere(door.transform.position, 0.15f);
    }
}