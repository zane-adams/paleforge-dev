using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The breaker box (demo step 2: needs a key, a fuse and the switch order).
// Press E on it: the view moves to a close-up (the game pauses).
//   1. Locked: "It's locked." The inventory opens with everything blacked out except the key.
//      The key goes in the keyhole and turns, and the lid swings open (if you set one).
//   2. No fuse: "The fuse slot is empty." Pick the fuse, and it slides into its slot.
//   3. The switches: pick one with A/D/W/S (or the mouse) and flip it with E.
//      Order mode: flip the right switches in the right order. A wrong one trips the breaker and resets them all.
//      Pattern mode: set every switch up or down to match the pattern.
//   When it's solved the power comes back on and On Power On is called (hook up lights, doors and so on there).
// Put this on the fuse box. Drag your 14 switches in left to right, top row first.
public class FuseBox : MonoBehaviour
{
    public static bool IsBusy => busyCount > 0;
    public static bool LookedAt { get; private set; }
    private static int busyCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { busyCount = 0; LookedAt = false; }

    public enum Mode { Order, Pattern }

    [Header("Lock")]
    public bool locked = true;
    [KeyItem] public string keyItem = "Breaker Box Key";
    public bool useUpKey = true;
    [Tooltip("The keyhole on your model. The key goes in here.")]
    public Transform keyhole;
    [Tooltip("How long the key looks on screen (metres).")]
    public float keySize = 0.12f;
    [Tooltip("Extra turn of the key model (same as on the doors).")]
    public Vector3 keyRotation = new Vector3(180f, 0f, 90f);
    public bool flipKeyModel = false;
    [Tooltip("Optional. The box's door or lid, swung open once it's unlocked.")]
    public Transform lid;
    public enum Edge { PlusZ, MinusZ, PlusX, MinusX, PlusY, MinusY }
    [Tooltip("Which edge of the lid the hinge is on, using the lid's own axes (PlusZ = the edge its blue Z arrow points to).")]
    public Edge lidHingeEdge = Edge.PlusZ;
    [Tooltip("Optional. An empty object placed exactly on the hinge (a child of the box, not the lid). Overrides where the hinge sits; the edge above still sets which way it swings.")]
    public Transform lidHingePoint;
    [Tooltip("How far the lid swings open around its hinge edge (degrees). If it swings into the box, make it negative.")]
    public float lidOpenAngle = 100f;

    [Header("Fuse")]
    public bool hasFuse = false;
    [KeyItem] public string fuseItem = "Fuse";
    [Tooltip("The fuse sitting in its slot on your model. Hidden until the player puts the fuse in.")]
    public GameObject fuseInSlot;

    [Header("Switches")]
    [Tooltip("Your switches, left to right, top row first. Switch 1 is the first one here.")]
    public Transform[] switches = new Transform[14];
    [Tooltip("How many switches in a row (for moving up and down between rows).")]
    public int switchesPerRow = 7;
    [Tooltip("The axis each switch turns around to flip (its own axis).")]
    public Vector3 flipAxis = Vector3.right;
    [Tooltip("How far a switch turns when flipped up (degrees). Use a negative number to flip the other way.")]
    public float flipAngle = 50f;
    public Mode mode = Mode.Order;
    [Tooltip("Order mode: the switch numbers to flip, in order (e.g. 3, 11, 7, 14, 1).")]
    public string switchOrder = "3, 11, 7, 14, 1";
    [Tooltip("Pattern mode: 1 = up, 0 = down, one for each switch (e.g. 10110010011010).")]
    public string switchPattern = "10110010011010";
    [Tooltip("Damage when the breaker trips on a wrong switch (0 = none).")]
    public float shockDamage = 0f;
    public Color highlightColor = new Color(1f, 0.85f, 0.35f);

    [Header("When It's Solved")]
    [Tooltip("Optional. A light on the box that turns on with the power.")]
    public Light powerLight;
    public UnityEvent onPowerOn;

    [Header("View")]
    [Tooltip("Optional. Where the close-up camera sits (blue arrow facing the box). Empty = in front of the box.")]
    public Transform viewPoint;
    public float viewDistance = 0.9f;
    [Tooltip("Optional. Where the floating arrow sits. Empty = above the box.")]
    public Transform arrowPoint;

    [Header("Text")]
    public string lockedText = "The breaker box is locked.";
    public string fuseText = "The fuse slot is empty.";
    public string solvedText = "The power is back on.";
    public string doneText = "The power is on.";

    [Header("Sounds (optional, simple ones are made if empty)")]
    public AudioClip rattleSound, unlockSound, lidSound, fuseSound, switchSound, tripSound, powerSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool Solved { get; private set; }

    private Camera cam;
    private Transform player;
    private InputManager playerInput;
    private InteractArrow arrow;
    private AudioSource audioSource;
    private Bounds localBounds;
    private bool busy;

    private bool[] up;
    private float[] flip;          // 0 = down .. 1 = up (animated)
    private Quaternion[] restRot;
    private int[] order;
    private bool[] pattern;
    private int progress, selected;
    private List<Material>[] mats;
    private List<Color>[] matColors;
    private Vector3 fuseLocalPos;
    private Quaternion lidRest;
    private Vector3 lidRestPos, lidHinge;   // the hinge point, in the lid's own space
    private Vector3 lidAxis;                // the hinge line's direction, in the lid's own space

    private Canvas canvas;
    private CanvasGroup group;
    private Text message;
    private HintLine hint;

    // ======================================================================
    // Setup
    // ======================================================================

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            playerInput = p.GetComponentInChildren<InputManager>();
            PlayerLook look = p.GetComponentInChildren<PlayerLook>();
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;

        localBounds = ModelUtil.LocalBounds(transform, transform);
        if (lid)
        {
            lidRest = lid.localRotation;
            lidRestPos = lid.localPosition;
            Bounds lb = ModelUtil.LocalBounds(lid, lid);
            Vector3 c = lb.center, e = lb.extents;
            switch (lidHingeEdge)
            {
                case Edge.PlusZ: lidHinge = c + new Vector3(0f, 0f, e.z); break;
                case Edge.MinusZ: lidHinge = c - new Vector3(0f, 0f, e.z); break;
                case Edge.PlusX: lidHinge = c + new Vector3(e.x, 0f, 0f); break;
                case Edge.MinusX: lidHinge = c - new Vector3(e.x, 0f, 0f); break;
                case Edge.PlusY: lidHinge = c + new Vector3(0f, e.y, 0f); break;
                default: lidHinge = c - new Vector3(0f, e.y, 0f); break;
            }
            if (lidHingePoint) lidHinge = lid.InverseTransformPoint(lidHingePoint.position);   // your own hinge spot
            // the hinge runs along the lid's long side that isn't the hinge direction (not its thickness)
            int hingeDir = lidHingeEdge <= Edge.MinusZ ? 2 : lidHingeEdge <= Edge.MinusX ? 0 : 1;
            int a = (hingeDir + 1) % 3, b = (hingeDir + 2) % 3;
            Vector3 sz = Vector3.Scale(lb.size, lid.localScale);
            int along = Mathf.Abs(sz[a]) >= Mathf.Abs(sz[b]) ? a : b;
            lidAxis = along == 0 ? Vector3.right : along == 1 ? Vector3.up : Vector3.forward;
        }
        if (fuseInSlot)
        {
            fuseLocalPos = fuseInSlot.transform.localPosition;
            fuseInSlot.SetActive(hasFuse);
        }

        int n = switches.Length;
        up = new bool[n];
        flip = new float[n];
        restRot = new Quaternion[n];
        mats = new List<Material>[n];
        matColors = new List<Color>[n];
        for (int i = 0; i < n; i++)
        {
            Transform s = switches[i];
            mats[i] = new List<Material>();
            matColors[i] = new List<Color>();
            if (!s) continue;
            restRot[i] = s.localRotation;
            if (!s.GetComponentInChildren<Collider>()) s.gameObject.AddComponent<BoxCollider>();   // for the mouse
            foreach (Renderer r in s.GetComponentsInChildren<Renderer>())
                foreach (Material m in r.materials)
                {
                    mats[i].Add(m);
                    matColors[i].Add(BaseColor(m));
                }
        }
        ParseSolution();

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerPause = true;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        arrow = gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint;
        AimDot.Ensure();
        BuildUI();
    }

    void ParseSolution()
    {
        var list = new List<int>();
        foreach (string part in (switchOrder ?? "").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, out int k) && k >= 1 && k <= switches.Length) list.Add(k - 1);
            else Debug.LogWarning($"FuseBox: '{part}' in Switch Order isn't a switch number (1 to {switches.Length}).", this);
        order = list.ToArray();

        pattern = new bool[switches.Length];
        string pat = (switchPattern ?? "").Replace(" ", "");
        for (int i = 0; i < pattern.Length; i++) pattern[i] = i < pat.Length && pat[i] == '1';

        if (mode == Mode.Order && order.Length == 0) Debug.LogWarning("FuseBox: Switch Order is empty.", this);
        for (int i = 0; i < switches.Length; i++)
            if (!switches[i]) Debug.LogWarning($"FuseBox: switch {i + 1} isn't set.", this);
    }

    void OnDisable()
    {
        if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
        LookedAt = false;
    }

    void Update()
    {
        AnimateSwitches(Time.unscaledDeltaTime);
        bool near = !busy && cam && !GameMenu.Open && Looking(2.2f);
        LookedAt = near;
        arrow.visible = near;
        if (near && playerInput && playerInput.enabled && playerInput.onFoot.enabled
            && playerInput.onFoot.Interact.WasPressedThisFrame() && GameMenu.PlayerCanOpen())
            StartCoroutine(Use());
    }

    bool Looking(float range)
    {
        Vector3 o = cam.transform.position, f = cam.transform.forward;
        bool hitSomething = Physics.Raycast(o, f, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore);
        if (hitSomething && hit.collider.transform.IsChildOf(transform)) return true;
        if (localBounds.size.sqrMagnitude <= 0f) return false;
        Vector3 lo = transform.InverseTransformPoint(o);
        Vector3 ld = transform.InverseTransformVector(f);
        if (!localBounds.IntersectRay(new Ray(lo, ld), out float d)) return false;
        float dist = Vector3.Distance(o, transform.TransformPoint(lo + ld.normalized * d));
        return dist <= range && !(hitSomething && hit.distance < dist - 0.05f);
    }

    // ======================================================================
    // Using it
    // ======================================================================

    IEnumerator Use()
    {
        busy = true;
        busyCount++;
        arrow.HideNow();
        LookedAt = false;
        GameMenu.Push(true);
        Transform ct = cam.transform;
        Vector3 homeLocalPos = ct.localPosition;
        Quaternion homeLocalRot = ct.localRotation;
        Vector3 eye = ct.position;
        var hidden = new List<Renderer>();
        try
        {
            // hide the player and whatever's in their hands
            Transform body = player ? player : ct;
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hidden.Add(r); }

            Vector3 outward = Front(eye);
            View(outward, out Vector3 viewPos, out Quaternion viewRot);
            yield return Move(ct, ct.position, ct.rotation, viewPos, viewRot, 0.45f);
            canvas.gameObject.SetActive(true);
            bool leave = false;

            if (Solved)
            {
                yield return Say(doneText, true);
                leave = true;
            }

            // 1. the lock
            if (!leave && locked)
            {
                Play(rattleSound ? rattleSound : Clips.Rattle(), 0.8f);
                yield return RattleLid();
                yield return Say(lockedText, false);
                yield return Wait(0.7f);
                group.alpha = 0f;
                var pick = new Pick();
                yield return ChooseItem(KeyFits, pick);
                if (pick.item == null) leave = true;
                else
                {
                    yield return InsertKey(pick.item, outward);
                    if (useUpKey && Inventory.Instance) Inventory.Instance.Remove(pick.item);
                    locked = false;
                    yield return OpenLid();
                    yield return Say("You used the " + pick.item.displayName + ".", false);
                    yield return Wait(1f);
                }
            }

            // 2. the fuse
            if (!leave && !hasFuse)
            {
                yield return Say(fuseText, false);
                yield return Wait(0.8f);
                group.alpha = 0f;
                var pick = new Pick();
                yield return ChooseItem(FuseFits, pick);
                if (pick.item == null) leave = true;
                else
                {
                    yield return InsertFuse(outward);
                    if (Inventory.Instance) Inventory.Instance.Remove(pick.item);
                    hasFuse = true;
                    yield return Say("You put in the " + pick.item.displayName + ".", false);
                    yield return Wait(1f);
                }
            }

            // 3. the switches
            if (!leave && !Solved)
            {
                yield return Switches(viewPos, viewRot);
                if (Solved)
                {
                    yield return Wait(0.6f);
                    yield return Say(solvedText, true);
                }
            }

            group.alpha = 0f;
            yield return Move(ct, ct.position, ct.rotation,
                              ct.parent ? ct.parent.TransformPoint(homeLocalPos) : homeLocalPos,
                              ct.parent ? ct.parent.rotation * homeLocalRot : homeLocalRot, 0.3f);
        }
        finally
        {
            if (ct) { ct.localPosition = homeLocalPos; ct.localRotation = homeLocalRot; }
            foreach (Renderer r in hidden) if (r) r.enabled = true;
            if (group) group.alpha = 0f;
            if (canvas) canvas.gameObject.SetActive(false);
            ShowHighlight(-1);
            GameMenu.Pop();
            if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
        }
    }

    class Pick { public InventoryItem item; }

    IEnumerator ChooseItem(Func<InventoryItem, bool> fits, Pick pick)
    {
        bool done = false;
        Inventory inv = Inventory.Instance;
        if (inv) inv.OpenForUse(fits, item => { pick.item = item; done = true; });
        else done = true;
        while (!done) yield return null;
    }

    bool KeyFits(InventoryItem i) => Is(i, keyItem);
    bool FuseFits(InventoryItem i) => Is(i, fuseItem);
    static bool Is(InventoryItem i, string name) => i != null && !string.IsNullOrEmpty(name) && (i.id == name || i.displayName == name);

    // The face of the box toward the player (one of its own sides).
    Vector3 Front(Vector3 eye)
    {
        Vector3 to = eye - transform.TransformPoint(localBounds.center);
        to.y = 0f;
        Vector3[] sides = { transform.forward, -transform.forward, transform.right, -transform.right };
        Vector3 best = sides[0];
        float bestDot = -2f;
        foreach (Vector3 s in sides)
        {
            Vector3 h = new Vector3(s.x, 0f, s.z).normalized;
            float d = Vector3.Dot(h, to.normalized);
            if (d > bestDot) { bestDot = d; best = h; }
        }
        return best;
    }

    void View(Vector3 outward, out Vector3 pos, out Quaternion rot)
    {
        if (viewPoint)
        {
            pos = viewPoint.position;
            rot = viewPoint.rotation;
            return;
        }
        Vector3 centre = transform.TransformPoint(localBounds.center);
        pos = centre + outward * viewDistance;
        rot = Quaternion.LookRotation(centre - pos, Vector3.up);
    }

    // ======================================================================
    // Lock, lid and fuse
    // ======================================================================

    IEnumerator RattleLid()
    {
        float t = 0f;
        while (t < 0.6f)
        {
            t += Time.unscaledDeltaTime;
            float a = Mathf.Sin(t * 55f) * 1.5f * (1f - t / 0.6f);
            PoseLid(lidRest * Quaternion.AngleAxis(a * Mathf.Sign(lidOpenAngle), lidAxis));
            yield return null;
        }
        PoseLid(lidRest);
    }

    // Turns the lid while keeping its hinge edge where it is.
    void PoseLid(Quaternion rot)
    {
        if (!lid) return;
        Vector3 h = Vector3.Scale(lid.localScale, lidHinge);
        Vector3 hingeInParent = lidRestPos + lidRest * h;
        lid.localRotation = rot;
        lid.localPosition = hingeInParent - rot * h;
    }

    IEnumerator OpenLid()
    {
        if (!lid) yield break;
        Play(lidSound ? lidSound : Clips.Creak(), 0.8f);
        Quaternion open = lidRest * Quaternion.AngleAxis(lidOpenAngle, lidAxis);
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.9f);
            float e = 1f - (1f - t) * (1f - t) * (1f - t);
            PoseLid(Quaternion.Slerp(lidRest, open, e));
            yield return null;
        }
    }

    IEnumerator InsertKey(InventoryItem key, Vector3 outward)
    {
        Play(unlockSound ? unlockSound : Clips.Unlock(), 0.9f, 0.9f);
        if (!key.model || !keyhole) { yield return Wait(0.6f); yield break; }

        Bounds b = ModelUtil.LocalBounds(key.model.transform, key.model.transform);
        Vector3 s = b.size;
        Vector3 axis = s.x >= s.y && s.x >= s.z ? Vector3.right : (s.y >= s.z ? Vector3.up : Vector3.forward);
        if (flipKeyModel) axis = -axis;
        GameObject k = ModelUtil.Spawn(key.model, null, keySize, Quaternion.FromToRotation(axis, Vector3.forward));
        try
        {
            Transform kt = k.transform;
            Vector3 hole = keyhole.position;
            Quaternion into = Quaternion.LookRotation(-outward, Vector3.up);
            Vector3 start = hole + outward * 0.22f + Vector3.down * 0.02f;
            Vector3 end = hole + outward * (0.02f + keySize * 0.2f);
            float t = 0f;
            while (t < 1f)   // in
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.8f);
                float e = 1f - (1f - t) * (1f - t);
                kt.SetPositionAndRotation(Vector3.Lerp(start, end, e), into * Quaternion.Euler(0f, 0f, 15f * (1f - e)) * Quaternion.Euler(keyRotation));
                yield return null;
            }
            yield return Wait(0.2f);
            t = 0f;
            while (t < 1f)   // turn
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.6f);
                float e = t * t * (3f - 2f * t);
                kt.rotation = into * Quaternion.Euler(0f, 0f, -90f * e) * Quaternion.Euler(keyRotation);
                yield return null;
            }
            yield return Wait(0.4f);
            t = 0f;
            while (t < 1f)   // out
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.45f);
                kt.position = Vector3.Lerp(end, start, t * t);
                yield return null;
            }
        }
        finally
        {
            if (k) Destroy(k);
        }
    }

    IEnumerator InsertFuse(Vector3 outward)
    {
        if (!fuseInSlot) { Play(fuseSound ? fuseSound : Clips.Clunk(), 0.9f); yield return Wait(0.5f); yield break; }
        Transform f = fuseInSlot.transform;
        fuseInSlot.SetActive(true);
        Vector3 end = f.parent ? f.parent.TransformPoint(fuseLocalPos) : fuseLocalPos;
        Vector3 start = end + outward * 0.2f;
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.6f);
            float e = t < 0.85f ? Mathf.SmoothStep(0f, 0.9f, t / 0.85f) : Mathf.Lerp(0.9f, 1f, (t - 0.85f) / 0.15f);   // slide, then push home
            f.position = Vector3.Lerp(start, end, e);
            yield return null;
        }
        f.localPosition = fuseLocalPos;
        Play(fuseSound ? fuseSound : Clips.Clunk(), 0.9f);
        yield return Wait(0.3f);
    }

    // ======================================================================
    // The switches
    // ======================================================================

    IEnumerator Switches(Vector3 viewPos, Quaternion viewRot)
    {
        if (switches.Length == 0) { Solve(); yield break; }
        selected = Mathf.Clamp(selected, 0, switches.Length - 1);
        Transform ct = cam.transform;
        bool padHints = InputHints.UsingGamepad;
        SetSwitchHints();
        group.alpha = 1f;
        yield return null;
        Vector2Int stickDir = Vector2Int.zero;
        float stickRepeat = 0f;

        while (!Solved)
        {
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            Mouse mouse = Mouse.current;
            if (padHints != InputHints.UsingGamepad) { padHints = InputHints.UsingGamepad; SetSwitchHints(); }

            int move = 0;
            if (kb != null)
            {
                if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) move = 1;
                if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) move = -1;
                if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) move = switchesPerRow;
                if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) move = -switchesPerRow;
            }
            if (pad != null)
            {
                if (pad.dpad.right.wasPressedThisFrame) move = 1;
                if (pad.dpad.left.wasPressedThisFrame) move = -1;
                if (pad.dpad.down.wasPressedThisFrame) move = switchesPerRow;
                if (pad.dpad.up.wasPressedThisFrame) move = -switchesPerRow;
                Vector2 v = pad.leftStick.ReadValue();
                Vector2Int dir = v.magnitude < 0.55f ? Vector2Int.zero
                    : Mathf.Abs(v.x) > Mathf.Abs(v.y) ? new Vector2Int(v.x > 0f ? 1 : -1, 0) : new Vector2Int(0, v.y > 0f ? 1 : -1);
                if (dir != stickDir) { stickDir = dir; stickRepeat = 0.4f; if (dir != Vector2Int.zero) move = dir.x != 0 ? dir.x : -dir.y * switchesPerRow; }
                else if (dir != Vector2Int.zero && (stickRepeat -= Time.unscaledDeltaTime) <= 0f) { stickRepeat = 0.16f; move = dir.x != 0 ? dir.x : -dir.y * switchesPerRow; }
            }
            if (move != 0)
            {
                int next = selected + move;
                if (next >= 0 && next < switches.Length && switches[next]) { selected = next; Play(switchSound ? switchSound : Clips.Click(), 0.25f, 1.6f); }
            }

            // mouse: hover picks, click flips
            bool click = false;
            if (mouse != null)
            {
                Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Collide))
                    for (int i = 0; i < switches.Length; i++)
                        if (switches[i] && hit.collider.transform.IsChildOf(switches[i]))
                        {
                            if (mouse.delta.ReadValue().sqrMagnitude > 0.01f) selected = i;
                            if (mouse.leftButton.wasPressedThisFrame) { selected = i; click = true; }
                        }
            }

            bool flipIt = click || (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                          || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            bool reset = (kb != null && kb.rKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
            bool leave = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                         || (mouse != null && mouse.rightButton.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);

            if (leave) break;
            if (reset) { ResetSwitches(); Play(switchSound ? switchSound : Clips.Click(), 0.7f, 0.8f); }
            else if (flipIt) yield return Flip(selected, viewPos, viewRot);

            message.text = "Switch " + (selected + 1) + (up[selected] ? "  (up)" : "  (down)");
            ShowHighlight(selected);
            yield return null;
        }
        ShowHighlight(-1);
    }

    void SetSwitchHints()
    {
        hint.Content = InputHints.UsingGamepad
            ? "{LStick}  Select          {Cross}  Flip          {Triangle}  Reset          {Circle}  Leave"
            : "WASD / MOUSE  Select          E / CLICK  Flip          R  Reset          ESC  Leave";
    }

    IEnumerator Flip(int i, Vector3 viewPos, Quaternion viewRot)
    {
        if (i < 0 || i >= switches.Length || !switches[i]) yield break;
        if (mode == Mode.Order)
        {
            if (up[i]) { Play(switchSound ? switchSound : Clips.Click(), 0.4f, 0.7f); yield break; }   // already on: stays up until a reset
            up[i] = true;
            Play(switchSound ? switchSound : Clips.Click(), 0.9f);
            if (progress < order.Length && order[progress] == i)
            {
                progress++;
                if (progress >= order.Length) { yield return Wait(0.25f); Solve(); }
            }
            else
            {
                yield return Wait(0.2f);
                yield return Trip(viewPos, viewRot);
            }
        }
        else
        {
            up[i] = !up[i];
            Play(switchSound ? switchSound : Clips.Click(), 0.9f);
            bool match = true;
            for (int k = 0; k < up.Length; k++) if (switches[k] && up[k] != pattern[k]) { match = false; break; }
            if (match) { yield return Wait(0.25f); Solve(); }
        }
    }

    // A wrong switch: spark, bang, everything drops back down.
    IEnumerator Trip(Vector3 viewPos, Quaternion viewRot)
    {
        Play(tripSound ? tripSound : Clips.Trip(), 1f);
        var go = new GameObject("Breaker Spark");
        go.transform.position = transform.TransformPoint(localBounds.center) + Front(cam.transform.position) * 0.15f;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.75f, 0.4f);
        l.range = 3f;
        Transform ct = cam.transform;
        float t = 0f;
        while (t < 0.35f)
        {
            t += Time.unscaledDeltaTime;
            float k = 1f - t / 0.35f;
            l.intensity = UnityEngine.Random.value < 0.5f ? 6f * k : 1f * k;   // flicker
            ct.SetPositionAndRotation(viewPos + UnityEngine.Random.insideUnitSphere * 0.01f * k, viewRot);
            yield return null;
        }
        Destroy(go);
        ct.SetPositionAndRotation(viewPos, viewRot);
        ResetSwitches();
        if (shockDamage > 0f && player)
        {
            PlayerHealth h = player.GetComponentInChildren<PlayerHealth>();
            if (h) h.TakeDamage(shockDamage);
        }
        message.text = "The breaker tripped.";
        yield return Wait(0.8f);
    }

    void ResetSwitches()
    {
        for (int i = 0; i < up.Length; i++) up[i] = false;
        progress = 0;
    }

    void Solve()
    {
        Solved = true;
        ShowHighlight(-1);
        Play(powerSound ? powerSound : Clips.Power(), 1f);
        if (powerLight) powerLight.enabled = true;
        message.text = "";
        hint.Content = "";
        onPowerOn?.Invoke();
    }

    void AnimateSwitches(float dt)
    {
        if (up == null) return;
        for (int i = 0; i < switches.Length; i++)
        {
            if (!switches[i]) continue;
            flip[i] = Mathf.MoveTowards(flip[i], up[i] ? 1f : 0f, dt * 9f);
            float e = flip[i] * flip[i] * (3f - 2f * flip[i]);
            switches[i].localRotation = restRot[i] * Quaternion.AngleAxis(flipAngle * e, flipAxis);
        }
    }

    // The selected switch glows; the rest go back to their own colour.
    void ShowHighlight(int index)
    {
        if (mats == null) return;
        float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f);
        for (int i = 0; i < mats.Length; i++)
            for (int m = 0; m < mats[i].Count; m++)
                SetBaseColor(mats[i][m], i == index ? Color.Lerp(matColors[i][m], highlightColor, pulse) : matColors[i][m]);
    }

    static Color BaseColor(Material m)
    {
        if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
        if (m.HasProperty("_Color")) return m.GetColor("_Color");
        return Color.white;
    }

    static void SetBaseColor(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    // ======================================================================
    // Text box
    // ======================================================================

    void BuildUI()
    {
        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Fuse Box Canvas", 190);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        Image back = UIUtil.Image("Back", canvas.transform, new Color(0f, 0f, 0f, 0.65f));
        RectTransform r = back.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0f, 140f);
        r.sizeDelta = new Vector2(1000f, 64f);
        message = UIUtil.Text("Message", r, font, 30, new Color(0.95f, 0.93f, 0.88f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(message.rectTransform, 6f);
        hint = HintLine.Create("Hint", canvas.transform, font, 20, new Color(0.7f, 0.7f, 0.66f), TextAnchor.MiddleCenter);
        hint.Rect.anchorMin = hint.Rect.anchorMax = hint.Rect.pivot = new Vector2(0.5f, 0f);
        hint.Rect.anchoredPosition = new Vector2(0f, 90f);
        hint.Rect.sizeDelta = new Vector2(1300f, 36f);
        canvas.gameObject.SetActive(false);
    }

    IEnumerator Say(string text, bool waitForPress)
    {
        message.text = text;
        hint.Content = waitForPress ? (InputHints.UsingGamepad ? "{Cross}  OK" : "E  OK") : "";
        group.alpha = 1f;
        if (!waitForPress) yield break;
        yield return Wait(0.25f);
        while (!Pressed()) yield return null;
    }

    static bool Pressed()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
            || (mouse != null && mouse.leftButton.wasPressedThisFrame)
            || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame));
    }

    static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    static IEnumerator Move(Transform ct, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float time)
    {
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / time);
            float e = t * t * (3f - 2f * t);
            ct.SetPositionAndRotation(Vector3.Lerp(p0, p1, e), Quaternion.Slerp(r0, r1, e));
            yield return null;
        }
    }

    void Play(AudioClip clip, float vol, float pitch = 1f)
    {
        if (!clip) return;
        audioSource.pitch = pitch;
        audioSource.PlayOneShot(clip, vol * volume);
    }

    // ======================================================================
    // Default sounds, made in code
    // ======================================================================

    static class Clips
    {
        static AudioClip click, rattle, unlock, creak, clunk, trip, power;
        const int Rate = 22050;

        static AudioClip Make(string name, float seconds, Func<float, System.Random, float> f, int seed)
        {
            int n = (int)(Rate * seconds);
            var d = new float[n];
            var rng = new System.Random(seed);
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)Rate, rng), -1f, 1f);
            AudioClip c = AudioClip.Create(name, n, 1, Rate, false);
            c.SetData(d, 0);
            return c;
        }

        static float Noise(System.Random r) => (float)r.NextDouble() * 2f - 1f;

        public static AudioClip Click() => click ? click : click = Make("Switch Click", 0.12f,
            (t, r) => (Mathf.Sin(t * 2400f * 6.283f) * 0.5f + Noise(r) * 0.5f) * Mathf.Exp(-t * 80f), 1);

        public static AudioClip Rattle() => rattle ? rattle : rattle = Make("Box Rattle", 0.5f,
            (t, r) => { float h = (t * 14f) % 1f; return (Mathf.Sin(t * 1800f * 6.283f) * 0.5f + Noise(r) * 0.5f) * Mathf.Exp(-h * 12f) * 0.6f; }, 2);

        public static AudioClip Unlock() => unlock ? unlock : unlock = Make("Box Unlock", 1.5f,
            (t, r) =>
            {
                float scrape = t < 0.8f ? Noise(r) * 0.12f * Mathf.Sin(t / 0.8f * Mathf.PI) : 0f;   // key sliding in
                float k = t - 1.05f;
                float clack = k > 0f ? (Mathf.Sin(k * 300f * 6.283f) * 0.6f + Noise(r) * 0.4f) * Mathf.Exp(-k * 35f) : 0f;   // lock turns
                return scrape + clack * 0.8f;
            }, 3);

        public static AudioClip Creak() => creak ? creak : creak = Make("Lid Creak", 0.9f,
            (t, r) => Mathf.Sin(t * (220f + 60f * Mathf.Sin(t * 9f)) * 6.283f) * Mathf.Sin(t / 0.9f * Mathf.PI) * 0.25f + Noise(r) * 0.03f, 4);

        public static AudioClip Clunk() => clunk ? clunk : clunk = Make("Fuse Clunk", 0.35f,
            (t, r) => (Mathf.Sin(t * 160f * 6.283f) * 0.7f + Noise(r) * 0.3f) * Mathf.Exp(-t * 18f), 5);

        public static AudioClip Trip() => trip ? trip : trip = Make("Breaker Trip", 0.9f,
            (t, r) =>
            {
                float bang = (Noise(r) * 0.8f + Mathf.Sin(t * 70f * 6.283f) * 0.6f) * Mathf.Exp(-t * 9f);
                float buzz = Mathf.Sign(Mathf.Sin(t * 120f * 6.283f)) * 0.15f * Mathf.Exp(-t * 4f);
                return bang + buzz;
            }, 6);

        public static AudioClip Power() => power ? power : power = Make("Power On", 2.2f,
            (t, r) =>
            {
                float clunk = (Mathf.Sin(t * 90f * 6.283f) * 0.8f + Noise(r) * 0.3f) * Mathf.Exp(-t * 10f);
                float hum = (Mathf.Sin(t * 60f * 6.283f) + 0.5f * Mathf.Sin(t * 120f * 6.283f)) * 0.18f * Mathf.Clamp01(t * 2f) * Mathf.Clamp01((2.2f - t) * 2f);
                return clunk + hum;
            }, 7);
    }
}
