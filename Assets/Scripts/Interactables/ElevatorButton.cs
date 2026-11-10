using UnityEngine;

// A button for the Elevator. Inside the car: Go Ground / Go Basement. Outside on each floor: Call.
// Look at it (the aim dot and the floating arrow show up) and press interact. It pushes in, clicks,
// and glows while the elevator is on its way or riding.
public class ElevatorButton : MonoBehaviour
{
    // any button being looked at (the aim dot shows for this)
    public static bool LookedAt => lookTime >= 0f && Time.unscaledTime - lookTime < 0.05f;
    private static float lookTime = -1f;

    // statics survive between plays when domain reload is off: start clean
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() => lookTime = -1f;

    public enum Action { Call, GoGround, GoBasement }

    [Tooltip("Empty = the elevator this button is inside (call buttons outside must be set).")]
    public Elevator elevator;
    public Action action = Action.Call;
    [Tooltip("How close you have to be to press it (metres).")]
    public float reach = 2.2f;
    [Tooltip("Optional. Where the floating arrow sits. Empty = just above the button.")]
    public Transform arrowPoint;
    [Tooltip("Size of the floating arrow (metres).")]
    public float arrowSize = 0.08f;
    [Tooltip("How far the arrow floats out from the button, towards you (metres).")]
    public float arrowOut = 0.15f;
    [Tooltip("Extra space around the button that still counts as looking at it (metres).")]
    public float aimPadding = 0.06f;

    [Header("Press")]
    [Tooltip("How far it pushes in, in its own space. Flip the sign if it pops out instead.")]
    public Vector3 pressOffset = new Vector3(0f, 0f, 0.006f);
    public float pressTime = 0.15f;
    public AudioClip clickSound;
    [Range(0f, 1f)] public float volume = 0.7f;

    [Header("Glow while waiting (optional)")]
    public bool glow = true;
    public Color glowColor = new Color(1f, 0.75f, 0.3f);

    private Vector3 rest;
    private float pressT = 1f;
    private AudioSource source;
    private Material[] mats;
    private bool waiting, lit;
    private Camera cam;
    private InputManager playerInput;
    private InteractArrow arrow;
    private Bounds localBounds;
    private Transform arrowHost;   // the arrow lives on its own object (not under the button, so its scale can't warp it)

    void Start()
    {
        if (!elevator) elevator = GetComponentInParent<Elevator>();
        if (!elevator) Debug.LogWarning($"ElevatorButton '{name}': drag the elevator into the Elevator slot.", this);
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            playerInput = p.GetComponentInChildren<InputManager>();
            PlayerLook look = p.GetComponentInChildren<PlayerLook>();
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;

        MakeSelectable();
        localBounds = ModelUtil.LocalBounds(transform, transform);

        arrowHost = new GameObject($"{name} Arrow").transform;
        arrow = arrowHost.gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint ? arrowPoint : arrowHost;
        arrow.size = arrowSize;
        arrow.offset = new Vector3(0f, 0.05f, 0f);
        AimDot.Ensure();

        rest = transform.localPosition;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.minDistance = 1f;
        source.maxDistance = 12f;
        source.rolloffMode = AudioRolloffMode.Linear;
        if (!clickSound) clickSound = Resources.Load<AudioClip>("Elevator/elevator_button");

        Renderer r = GetComponent<Renderer>();
        if (!r) r = GetComponentInChildren<Renderer>();
        if (r) mats = r.materials;
        SetLit(false);
    }

    // Gives it a collider that fits the button, if it has none.
    void MakeSelectable()
    {
        if (!GetComponentInChildren<Collider>())
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            Renderer[] rs = GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                foreach (Renderer r in rs)
                {
                    Bounds b = r.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                        Vector3 l = transform.InverseTransformPoint(corner);
                        min = Vector3.Min(min, l);
                        max = Vector3.Max(max, l);
                    }
                }
                box.center = (min + max) * 0.5f;
                Vector3 s = transform.lossyScale;
                Vector3 floor = new Vector3(0.04f / Mathf.Max(0.0001f, Mathf.Abs(s.x)), 0.04f / Mathf.Max(0.0001f, Mathf.Abs(s.y)), 0.04f / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
                box.size = Vector3.Max(max - min, floor);   // never paper thin, so it's easy to aim at
            }
        }
    }

    void OnDisable()
    {
        if (arrow) arrow.visible = false;
    }

    void OnDestroy()
    {
        if (arrowHost) Destroy(arrowHost.gameObject);
    }

    // Is the middle of the screen on this button, within reach, with nothing in the way?
    bool Looking()
    {
        if (!cam) return false;
        Vector3 o = cam.transform.position, f = cam.transform.forward;
        bool hitSomething = Physics.Raycast(o, f, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore);
        if (hitSomething && hit.collider.transform.IsChildOf(transform)) return true;
        if (localBounds.size.sqrMagnitude <= 0f) return false;
        Vector3 lo = transform.InverseTransformPoint(o);
        Vector3 ld = transform.InverseTransformVector(f);
        Bounds b = localBounds;
        Vector3 s = transform.lossyScale;
        b.Expand(new Vector3(2f * aimPadding / Mathf.Max(0.0001f, Mathf.Abs(s.x)),
                             2f * aimPadding / Mathf.Max(0.0001f, Mathf.Abs(s.y)),
                             2f * aimPadding / Mathf.Max(0.0001f, Mathf.Abs(s.z))));   // easier to aim at
        if (!b.IntersectRay(new Ray(lo, ld), out float d)) return false;
        float dist = Vector3.Distance(o, transform.TransformPoint(lo + ld.normalized * d));
        return dist <= reach && !(hitSomething && hit.distance < dist - 0.05f);
    }

    void Press()
    {
        pressT = 0f;
        if (clickSound) source.PlayOneShot(clickSound, volume);
        if (!elevator) { Debug.LogWarning($"ElevatorButton '{name}': no elevator set. Drag the Elevator into its Elevator slot.", this); return; }
        bool wasBusy = elevator.Busy;
        string why = elevator.WhyNot(action == Action.Call ? (Elevator.Floor?)null
                                     : action == Action.GoGround ? Elevator.Floor.Ground : Elevator.Floor.Basement);
        if (why != null) Debug.Log($"ElevatorButton '{name}' ({action}) on '{elevator.name}': {why}", this);
        switch (action)
        {
            case Action.Call: elevator.Call(); break;
            case Action.GoGround: elevator.GoTo(Elevator.Floor.Ground); break;
            case Action.GoBasement: elevator.GoTo(Elevator.Floor.Basement); break;
        }
        waiting = !wasBusy && elevator.Busy;
    }

    void Update()
    {
        bool near = !GameMenu.Open && Looking();
        if (arrowHost && cam)
        {
            // float just in front of the side of the button facing you, out towards you
            Vector3 lc = localBounds.ClosestPoint(transform.InverseTransformPoint(cam.transform.position));
            Vector3 face = transform.TransformPoint(lc);
            Vector3 toCam = cam.transform.position - face;
            toCam = toCam.sqrMagnitude > 0.0001f ? toCam.normalized : -cam.transform.forward;
            arrowHost.position = face + toCam * arrowOut;
        }
        if (near) lookTime = Time.unscaledTime;
        if (arrow) arrow.visible = near;
        if (near && playerInput && playerInput.enabled && playerInput.onFoot.enabled
            && playerInput.onFoot.Interact.WasPressedThisFrame() && GameMenu.PlayerCanOpen())
            Press();

        // push in and back out
        if (pressT < 1f)
        {
            pressT = Mathf.Min(1f, pressT + Time.deltaTime / Mathf.Max(0.02f, pressTime * 2f));
            float k = Mathf.Sin(pressT * Mathf.PI);
            transform.localPosition = rest + pressOffset * k;
        }

        if (waiting && elevator && !elevator.Busy) waiting = false;
        if (glow && waiting != lit) SetLit(waiting);
    }

    void SetLit(bool on)
    {
        lit = on;
        if (mats == null) return;
        foreach (Material m in mats)
        {
            if (!m) continue;
            if (m.HasProperty("_Emission")) m.SetFloat("_Emission", on ? 1f : 0f);   // PS1/Lit
            if (m.HasProperty("_EmissionColor"))                                   // URP Lit
            {
                if (on) m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", on ? glowColor * 2f : Color.black);
            }
        }
    }
}
