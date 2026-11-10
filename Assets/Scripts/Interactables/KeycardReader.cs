using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Events;

// A keycard reader for the boss room doors (BossArenaIntro).
// Its light is green while the doors are open, and turns red when the intro slams them shut.
// Look at it and press interact: the view moves in for a close-up and a line of text shows.
//   Outside: "Looks like a keycard reader."
//   Inside (doors shut): you're told it needs a keycard, then the inventory opens with only the
//   keycard usable. Use it: the card swipes, it beeps, the light goes green and the doors open.
// The boss drops the keycard when he dies (set Drop On Death on the BossAI).
public class KeycardReader : MonoBehaviour
{
    public enum Side { Outside, Inside }
    public enum Controls { BossArenaDoors, OtherDoor }

    // a reader being looked at (the aim dot shows for this)
    public static bool LookedAt => lookTime >= 0f && Time.unscaledTime - lookTime < 0.05f;
    private static float lookTime = -1f;
    public static bool IsBusy => busyCount > 0;
    private static int busyCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { lookTime = -1f; busyCount = 0; }

    [Header("Setup")]
    [Tooltip("Boss Arena Doors: the doors the boss intro shuts. Other Door: any other door (e.g. the lab), locked from the start.")]
    public Controls controls = Controls.BossArenaDoors;
    [Tooltip("Boss arena only. Outside: just looked at. Inside: the keycard is used here to open the doors.")]
    public Side side = Side.Inside;
    [Tooltip("Boss arena only. The boss room doors it belongs to.")]
    public BossArenaIntro doors;

    [Header("Other Door (when Controls = Other Door)")]
    [Tooltip("Optional. A Sliding Door to open.")]
    public SlidingDoor slidingDoor;
    [Tooltip("Optional. Door panels to slide open, in each panel's own space (yellow lines when selected).")]
    public Elevator.DoorPanel[] doorPanels = new Elevator.DoorPanel[0];
    [Tooltip("Seconds for the panels to slide open.")]
    public float panelOpenTime = 1.5f;
    [Tooltip("Anything else to do when it's unlocked (lights, sounds, other scripts).")]
    public UnityEvent onUnlocked;
    [KeyItem, Tooltip("The item that opens it.")]
    public string keyItem = "Keycard";
    [Tooltip("Take the keycard out of the inventory once it's used.")]
    public bool useUpKey = false;

    [Header("Light")]
    [Tooltip("The light part of the model. Empty = no glowing part, just the little point light.")]
    public Renderer indicator;
    [Tooltip("Which material of that renderer is the light (-1 = all of them).")]
    public int indicatorMaterial = -1;
    public Color openColor = new Color(0.2f, 1f, 0.3f);
    public Color lockedColor = new Color(1f, 0.15f, 0.1f);
    [Tooltip("Adds a small point light so it glows on the wall.")]
    public bool addPointLight = true;
    public float lightRange = 1.2f;
    public float lightIntensity = 0.8f;

    [Header("Text")]
    public string lookText = "Looks like a keycard reader.";
    public string lockedText = "The light is red. It needs a keycard.";
    public string openText = "The light is green. The door is unlocked.";
    public string usedText = "You swiped the {0}.";

    [Header("View")]
    [Tooltip("Optional. Where the close-up camera sits (blue arrow facing the reader). Empty = in front of it, on your side.")]
    public Transform viewPoint;
    public float viewDistance = 0.5f;
    [Tooltip("How close you have to be to use it (metres).")]
    public float reach = 2.2f;
    [Tooltip("Optional. Where the floating arrow sits. Empty = in front of the reader.")]
    public Transform arrowPoint;
    public float arrowSize = 0.1f;
    [Tooltip("How big the card looks in the close-up (metres across).")]
    public float cardSize = 0.17f;
    [Tooltip("How far in front of the reader's surface the card stops (metres).")]
    public float cardHover = 0.02f;
    [Tooltip("Extra turn for the card (e.g. 0,180,0 if you see its back, 0,0,90 to stand it up).")]
    public Vector3 cardRotation = Vector3.zero;

    [Header("Sounds (empty = built-in)")]
    public AudioClip acceptSound, denySound, swipeSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    private Camera cam;
    private InputManager playerInput;
    private Bounds localBounds;
    private InteractArrow arrow;
    private Transform arrowHost;
    private Light glow;
    private Material[] mats;
    private bool busy, shownLocked;
    private AudioSource fx;

    private Canvas canvas;
    private CanvasGroup group;
    private Text message;
    private HintLine hint;

    // Other Door mode: picked in Controls, or simply because a door is filled in under Other Door.
    bool OtherMode
    {
        get
        {
            if (controls == Controls.OtherDoor || slidingDoor) return true;
            if (doorPanels != null) foreach (Elevator.DoorPanel d in doorPanels) if (d != null && d.door) return true;
            return false;
        }
    }

    bool Locked => OtherMode ? !otherUnlocked && !accepted : doors && doors.DoorsShut && !accepted;
    private bool otherUnlocked;
    public bool Unlocked => OtherMode ? otherUnlocked : !(doors && doors.DoorsShut);
    private bool accepted;   // the card was just accepted (green straight away, before the doors start moving)

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            playerInput = p.GetComponentInChildren<InputManager>();
            PlayerLook look = p.GetComponentInChildren<PlayerLook>();
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;
        if (!doors && !OtherMode) doors = FindFirstObjectByType<BossArenaIntro>();
        foreach (Elevator.DoorPanel d in doorPanels)
        {
            if (d == null || !d.door) continue;
            if (d.door.gameObject.isStatic)
                Debug.LogWarning($"KeycardReader '{name}': door panel '{d.door.name}' is marked Static, so it can't move. Untick Static at the top of its Inspector.", d.door);
            if (d.openOffset.sqrMagnitude < 0.0001f)
                Debug.LogWarning($"KeycardReader '{name}': door panel '{d.door.name}' has no Open Offset, so it won't move.", d.door);
            d.closedLocal = d.door.localPosition;
            Vector3 world = d.door.rotation * d.openOffset;
            d.openLocal = d.closedLocal + (d.door.parent ? d.door.parent.InverseTransformVector(world) : world);
        }
        localBounds = ModelUtil.LocalBounds(transform, transform);

        if (indicator) mats = indicator.materials;
        if (addPointLight)
        {
            glow = new GameObject("Reader Light").AddComponent<Light>();
            glow.transform.SetParent(transform, false);
            Vector3 at = indicator ? indicator.bounds.center : transform.TransformPoint(localBounds.center);
            glow.transform.position = at;
            glow.type = LightType.Point;
            glow.range = lightRange;
            glow.intensity = lightIntensity;
            glow.shadows = LightShadows.None;
        }

        arrowHost = new GameObject($"{name} Arrow").transform;
        arrow = arrowHost.gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint ? arrowPoint : arrowHost;
        arrow.size = arrowSize;
        AimDot.Ensure();

        fx = gameObject.AddComponent<AudioSource>();
        fx.ignoreListenerPause = true;   // heard in the close-up while the game is paused
        fx.playOnAwake = false;
        fx.spatialBlend = 0f;
        if (!acceptSound) acceptSound = Resources.Load<AudioClip>("Keycard/keycard_accept");
        if (!denySound) denySound = Resources.Load<AudioClip>("Keycard/keycard_deny");
        if (!swipeSound) swipeSound = Resources.Load<AudioClip>("Elevator/elevator_button");

        BuildUI();
        SetLight(!Locked);
    }

    void OnDisable()
    {
        if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
        if (arrow) arrow.visible = false;
    }

    // Opens whatever this reader controls.
    void OpenTarget()
    {
        if (!OtherMode)
        {
            if (doors) doors.OpenDoors();
            else Debug.LogWarning($"KeycardReader '{name}': nothing to open. Set Doors (boss arena) or fill in Other Door.", this);
            return;
        }
        otherUnlocked = true;
        Debug.Log($"KeycardReader '{name}': unlocked. Opening {(slidingDoor ? "sliding door '" + slidingDoor.name + "' " : "")}{doorPanels.Length} door panel(s).", this);
        if (slidingDoor) slidingDoor.Open();
        if (doorPanels.Length > 0) StartCoroutine(OpenPanels());
        onUnlocked?.Invoke();
    }

    IEnumerator OpenPanels()
    {
        yield return new WaitForSecondsRealtime(0.5f);
        while (GameMenu.Open) yield return null;   // after the close-up ends, so you see it
        AudioClip open = Resources.Load<AudioClip>("Elevator/elevator_door_open");
        Vector3 mid = Vector3.zero;
        int n = 0;
        foreach (Elevator.DoorPanel d in doorPanels) if (d != null && d.door) { mid += d.door.position; n++; }
        if (open && n > 0) AudioSource.PlayClipAtPoint(open, mid / n, volume);
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, panelOpenTime));
            float e = t * t * (3f - 2f * t);
            foreach (Elevator.DoorPanel d in doorPanels)
                if (d != null && d.door) d.door.localPosition = Vector3.Lerp(d.closedLocal, d.openLocal, e);
            yield return null;
        }
    }

    void OnDrawGizmosSelected()
    {
        if (!OtherMode) return;
        Gizmos.color = Color.yellow;
        foreach (Elevator.DoorPanel d in doorPanels)
        {
            if (d == null || !d.door) continue;
            Vector3 to = d.door.position + d.door.rotation * d.openOffset;
            Gizmos.DrawLine(d.door.position, to);
            Gizmos.DrawWireSphere(to, 0.05f);
        }
    }

    void OnDestroy()
    {
        if (arrowHost) Destroy(arrowHost.gameObject);
        if (canvas) Destroy(canvas.gameObject);
    }

    void Update()
    {
        SetLight(!Locked);

        bool near = !busy && cam && !GameMenu.Open && Looking();
        if (near) lookTime = Time.unscaledTime;
        if (arrowHost && cam && !arrowPoint)
        {
            Vector3 face = transform.TransformPoint(localBounds.ClosestPoint(transform.InverseTransformPoint(cam.transform.position)));
            Vector3 toCam = (cam.transform.position - face);
            toCam = toCam.sqrMagnitude > 0.0001f ? toCam.normalized : -cam.transform.forward;
            arrowHost.position = face + toCam * 0.15f;
        }
        if (arrow) arrow.visible = near;
        if (near && playerInput && playerInput.enabled && playerInput.onFoot.enabled
            && playerInput.onFoot.Interact.WasPressedThisFrame() && GameMenu.PlayerCanOpen())
            StartCoroutine(Use());
    }

    // ======================================================================
    // Light
    // ======================================================================

    private bool lightKnown, lightGreen;

    void SetLight(bool green)
    {
        if (lightKnown && lightGreen == green) return;
        lightKnown = true;
        lightGreen = green;
        Color c = green ? openColor : lockedColor;
        if (glow) glow.color = c;
        if (mats == null) return;
        for (int i = 0; i < mats.Length; i++)
        {
            if (indicatorMaterial >= 0 && i != indicatorMaterial) continue;
            Material m = mats[i];
            if (!m) continue;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Emission")) m.SetFloat("_Emission", 1f);   // PS1/Lit: glows regardless of lighting
            if (m.HasProperty("_EmissionColor"))                           // URP Lit
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 2f);
            }
        }
    }

    // ======================================================================
    // Looking at it
    // ======================================================================

    bool Looking()
    {
        Vector3 o = cam.transform.position, f = cam.transform.forward;
        bool hitSomething = Physics.Raycast(o, f, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore);
        if (hitSomething && hit.collider.transform.IsChildOf(transform)) return true;
        if (localBounds.size.sqrMagnitude <= 0f) return false;
        Vector3 lo = transform.InverseTransformPoint(o);
        Vector3 ld = transform.InverseTransformVector(f);
        Bounds b = localBounds;
        Vector3 s = transform.lossyScale;
        b.Expand(new Vector3(0.1f / Mathf.Max(0.0001f, Mathf.Abs(s.x)), 0.1f / Mathf.Max(0.0001f, Mathf.Abs(s.y)), 0.1f / Mathf.Max(0.0001f, Mathf.Abs(s.z))));
        if (!b.IntersectRay(new Ray(lo, ld), out float d)) return false;
        float dist = Vector3.Distance(o, transform.TransformPoint(lo + ld.normalized * d));
        return dist <= reach && !(hitSomething && hit.distance < dist - 0.05f);
    }

    // ======================================================================
    // The close-up
    // ======================================================================

    IEnumerator Use()
    {
        busy = true;
        busyCount++;
        GameMenu.Push(false);
        if (arrow) arrow.HideNow();

        Transform ct = cam.transform;
        Vector3 homeLocalPos = ct.localPosition;
        Quaternion homeLocalRot = ct.localRotation;
        var hidden = new List<Renderer>();
        try
        {
            // hide the player for the close-up: body, gun and flashlight
            PlayerLook look = ct.GetComponentInParent<PlayerLook>();
            Transform body = look ? look.transform : ct;
            foreach (Renderer rend in body.GetComponentsInChildren<Renderer>())
                if (rend.enabled) { rend.enabled = false; hidden.Add(rend); }

            Vector3 centre = transform.TransformPoint(localBounds.center);
            Vector3 outward = ct.position - centre;
            outward.y = 0f;
            outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : -transform.forward;
            Vector3 camPos;
            Quaternion camRot;
            if (viewPoint) { camPos = viewPoint.position; camRot = viewPoint.rotation; }
            else
            {
                camPos = centre + outward * viewDistance + Vector3.up * 0.06f;
                camRot = Quaternion.LookRotation(centre - camPos, Vector3.up);
            }
            yield return Move(ct, ct.position, ct.rotation, camPos, camRot, 0.45f);
            canvas.gameObject.SetActive(true);

            bool usable = OtherMode || side == Side.Inside;   // the outside arena reader is only looked at
            if (!usable || !Locked)
            {
                yield return Say(!usable ? (Locked ? lockedText : lookText) : openText, true);
            }
            else
            {
                if (denySound) fx.PlayOneShot(denySound, volume);
                yield return Say(lockedText, false);
                yield return Wait(0.9f);
                group.alpha = 0f;

                // pick an item: everything but the keycard is blacked out
                InventoryItem picked = null;
                bool done = false;
                Inventory inv = Inventory.Instance;
                if (inv) inv.OpenForUse(Fits, it => { picked = it; done = true; });
                else done = true;
                while (!done) yield return null;

                if (picked != null)
                {
                    yield return Swipe(picked, centre, outward);
                    OpenTarget();
                    accepted = false;   // the doors are open now, so it stays green
                    SetLight(true);
                    if (useUpKey && inv) inv.Remove(picked);
                    yield return Say(string.Format(usedText, picked.displayName), false);
                    yield return Wait(1.4f);
                }
            }
            group.alpha = 0f;

            // back to the player's view
            yield return Move(ct, ct.position, ct.rotation, ct.parent ? ct.parent.TransformPoint(homeLocalPos) : homeLocalPos,
                              ct.parent ? ct.parent.rotation * homeLocalRot : homeLocalRot, 0.3f);
        }
        finally
        {
            if (ct) { ct.localPosition = homeLocalPos; ct.localRotation = homeLocalRot; }
            foreach (Renderer rend in hidden) if (rend) rend.enabled = true;
            if (group) group.alpha = 0f;
            if (canvas) canvas.gameObject.SetActive(false);
            GameMenu.Pop();
            busy = false;
            busyCount = Mathf.Max(0, busyCount - 1);
        }
    }

    bool Fits(InventoryItem item) => item != null && !string.IsNullOrEmpty(keyItem) && (item.id == keyItem || item.displayName == keyItem);

    // The card comes up flat against the reader, taps it, and is pulled back.
    IEnumerator Swipe(InventoryItem card, Vector3 centre, Vector3 outward)
    {
        if (!card.model) { if (swipeSound) fx.PlayOneShot(swipeSound, volume); yield return Wait(0.4f); yield break; }

        // turn the card so its flat face points at the reader and its long side is level
        Bounds cb = ModelUtil.LocalBounds(card.model.transform, card.model.transform);
        Vector3 sz = cb.size;
        Vector3 thin = sz.x <= sz.y && sz.x <= sz.z ? Vector3.right : (sz.y <= sz.z ? Vector3.up : Vector3.forward);
        Vector3 lng = sz.x >= sz.y && sz.x >= sz.z ? Vector3.right : (sz.y >= sz.z ? Vector3.up : Vector3.forward);
        if (lng == thin) lng = thin == Vector3.right ? Vector3.up : Vector3.right;
        Quaternion lay = Quaternion.LookRotation(Vector3.forward, Vector3.right) * Quaternion.Inverse(Quaternion.LookRotation(thin, lng));
        GameObject k = ModelUtil.Spawn(card.model, null, cardSize, lay);
        try
        {
            Transform kt = k.transform;
            Quaternion face = Quaternion.LookRotation(outward, Vector3.up) * Quaternion.Euler(cardRotation);
            kt.rotation = face;
            // the reader's front surface (on your side), then hover just off it
            Vector3 surface = transform.TransformPoint(localBounds.ClosestPoint(transform.InverseTransformPoint(centre + outward * 2f)));
            float depth = Vector3.Dot(surface - centre, outward);
            float half = 0.5f * CardThickness(kt, outward);
            Vector3 touch = centre + outward * (Mathf.Max(0f, depth) + half + cardHover);
            Vector3 start = touch + outward * 0.3f + Vector3.down * 0.08f;

            float t = 0f;
            while (t < 1f)   // up to the reader
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.55f);
                float e = 1f - (1f - t) * (1f - t);
                kt.SetPositionAndRotation(Vector3.Lerp(start, touch, e), face);
                yield return null;
            }
            if (swipeSound) fx.PlayOneShot(swipeSound, volume);   // tap
            yield return Wait(0.12f);
            if (acceptSound) fx.PlayOneShot(acceptSound, volume);  // beep, and the light goes green
            accepted = true;
            SetLight(true);
            yield return Wait(0.45f);
            t = 0f;
            while (t < 1f)   // pulled back
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.4f);
                kt.position = Vector3.Lerp(touch, start, t * t);
                yield return null;
            }
        }
        finally
        {
            if (k) Destroy(k);
        }
    }

    // How thick the spawned card is along a direction (metres).
    static float CardThickness(Transform card, Vector3 dir)
    {
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (Renderer r in card.GetComponentsInChildren<Renderer>())
        {
            Bounds b = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                float d = Vector3.Dot(c - card.position, dir);
                lo = Mathf.Min(lo, d);
                hi = Mathf.Max(hi, d);
            }
        }
        return hi > lo ? Mathf.Min(hi - lo, 0.05f) : 0.01f;
    }

    // ======================================================================
    // UI (same look as the locked door close-up)
    // ======================================================================

    void BuildUI()
    {
        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Keycard Reader Canvas", 190);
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
        hint.Rect.sizeDelta = new Vector2(1000f, 36f);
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

    static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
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
}
