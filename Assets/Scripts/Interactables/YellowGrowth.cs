using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

// The yellow growth blocking the path (demo step 8).
// It slowly pulses while it sits there. Press E on it: the first time the player looks it over,
// then the inventory opens with everything blacked out except the filled syringe.
// Using the syringe: a close-up of the needle going in, the growth throbs faster and faster,
// then bursts into yellow gibs and the path is clear.
// Put this on the growth object. It needs a mesh (and ideally a collider so it blocks the way).
public class YellowGrowth : MonoBehaviour
{
    public static bool IsBusy => busyCount > 0;
    public static bool LookedAt { get; private set; }
    private static int busyCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { busyCount = 0; LookedAt = false; }

    [Header("Item")]
    [Tooltip("The item that kills it (the filled syringe, made in the inventory with Item Combos).")]
    [KeyItem] public string syringeItem = "Solvent";
    [Tooltip("Take the syringe out of the inventory once it's used.")]
    public bool useUpSyringe = true;

    [Header("Text")]
    [TextArea(2, 4)] public string inspectText = "A mass of yellow growth blocks the way. It swells and shrinks, like it's breathing.";
    [Tooltip("Shown on later tries, before the inventory opens.")]
    public string againText = "The growth blocks the way.";

    [Header("Inspect View")]
    [Tooltip("Optional. Where the camera sits while looking the growth over (its blue arrow points at the growth). Empty = picked automatically.")]
    public Transform inspectView;
    [Tooltip("How far back the automatic inspect camera sits (metres).")]
    public float inspectDistance = 1.8f;
    [Tooltip("Optional. Where the floating arrow (billboard) sits. Empty = above the top of the growth.")]
    public Transform arrowPoint;

    [Header("Idle Pulse")]
    [Tooltip("The part that pulses. Empty = this object.")]
    public Transform visual;
    [Tooltip("Pulses per second while it sits there.")]
    public float pulseSpeed = 0.35f;
    [Tooltip("How much it swells (0.05 = 5%).")]
    public float pulseAmount = 0.05f;

    [Header("Injection")]
    [Tooltip("Optional. Where the needle goes in. Empty = the side of the growth facing the player.")]
    public Transform injectPoint;
    [Tooltip("How long the syringe looks on screen (metres).")]
    public float syringeSize = 0.22f;
    [Tooltip("Tick if the syringe goes in back to front.")]
    public bool flipSyringeModel = false;
    [Tooltip("Extra turn of the syringe model (degrees).")]
    public Vector3 syringeRotation = Vector3.zero;
    [Tooltip("How far the close-up camera sits from the needle (metres).")]
    public float closeUpDistance = 0.9f;
    [Tooltip("Seconds of fast throbbing before it bursts.")]
    public float throbTime = 1.8f;

    [Header("Burst")]
    [Tooltip("Tint for the gibs. Leave white if your texture already has the colour.")]
    public Color gibColor = new Color(0.85f, 0.72f, 0.12f);
    [Tooltip("Your texture for the gibs (empty = plain colour).")]
    public Texture gibTexture;
    [Tooltip("How many times the texture repeats across each gib.")]
    public Vector2 gibTextureTiling = Vector2.one;
    [Tooltip("Optional. Use your own material instead (the texture and colour above are then ignored).")]
    public Material gibMaterialOverride;
    [Tooltip("Smallest gib size (metres).")]
    public float gibSizeMin = 0.25f;
    [Tooltip("Biggest gib size (metres).")]
    public float gibSizeMax = 0.6f;
    [Range(5, 120)] public int gibCount = 30;
    [Tooltip("Optional. Your own gib models; random ones are picked. Empty = simple lumps.")]
    public GameObject[] gibPrefabs;
    [Tooltip("How hard the gibs fly out.")]
    public float burstForce = 5f;
    [Tooltip("Seconds before the gibs start dissolving. 0 = they stay.")]
    public float dissolveAfter = 4f;
    [Tooltip("How long the dissolving takes (seconds).")]
    public float dissolveTime = 2f;

    [Header("Sounds (optional, simple ones are made if empty)")]
    public AudioClip injectSound;
    public AudioClip throbSound;
    public AudioClip burstSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    private Vector3 baseScale;
    private bool inspected, dead, busy, talking;
    private float pulseTime;
    private Camera cam;
    private Transform player;
    private InputManager playerInput;
    private InteractArrow arrow;
    private AudioSource audioSource;
    private Bounds localBounds;
    private Material gibMaterial;

    // UI
    private Canvas canvas;
    private CanvasGroup group;
    private Text message;
    private HintLine hint;

    void Start()
    {
        if (!visual) visual = transform;
        baseScale = visual.localScale;
        localBounds = ModelUtil.LocalBounds(transform, transform);

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            playerInput = p.GetComponentInChildren<InputManager>();
            PlayerLook look = p.GetComponentInChildren<PlayerLook>();
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerPause = true;   // still heard while the game is paused for the close-up
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        arrow = gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint;
        AimDot.Ensure();
        BuildUI();
    }

    void OnDisable()
    {
        if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
        talking = false;
        LookedAt = false;
        FreezePlayer(false);
    }

    void Update()
    {
        if (dead) return;

        // slow breathing: wider while it's shorter, a bit uneven so it looks alive
        if (!busy)
        {
            pulseTime += Time.deltaTime * pulseSpeed * Mathf.PI * 2f;
            SetPulse(Mathf.Sin(pulseTime) + 0.3f * Mathf.Sin(pulseTime * 2.3f + 1f), pulseAmount);
        }

        bool near = !busy && !talking && cam && !GameMenu.Open && Looking(2.4f);
        LookedAt = near;
        arrow.visible = near;
        if (near && playerInput && playerInput.enabled && playerInput.onFoot.enabled
            && playerInput.onFoot.Interact.WasPressedThisFrame() && GameMenu.PlayerCanOpen())
            StartCoroutine(Interact());
    }

    void SetPulse(float wave, float amount)
    {
        float a = wave * amount;
        visual.localScale = Vector3.Scale(baseScale, new Vector3(1f + a, 1f - a * 0.6f, 1f + a * 0.8f));
    }

    // Looking at any part of it (a collider, or just its mesh), with nothing in the way.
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
    // Inspect, then use an item on it
    // ======================================================================

    // The look-over runs with the game still going (enemies keep coming): the camera moves to a view of the growth
    // and the player can't move. The game only pauses once the player chooses to use an item.
    IEnumerator Interact()
    {
        talking = true;
        arrow.visible = false;
        LookedAt = false;
        InventoryItem picked = null;
        bool paused = false, popped = false, hurt = false;
        Transform ct = cam.transform;
        Vector3 homeLocalPos = ct.localPosition;
        Quaternion homeLocalRot = ct.localRotation;
        Vector3 eye = ct.position;
        PlayerHealth health = player ? player.GetComponentInChildren<PlayerHealth>() : null;
        System.Action<float> onHurt = _ => hurt = true;
        if (health) health.Damaged += onHurt;
        FreezePlayer(true);
        try
        {
            // camera to the inspect view
            InspectPose(eye, out Vector3 viewPos, out Quaternion viewRot);
            yield return Move(ct, ct.position, ct.rotation, viewPos, viewRot, 0.5f);

            message.text = inspected ? againText : inspectText;
            inspected = true;
            hint.Content = InputHints.UsingGamepad ? "{Cross}  Use Item          {Circle}  Leave" : "E  Use Item          ESC  Leave";
            canvas.gameObject.SetActive(true);
            group.alpha = 1f;
            yield return null;   // so the E that opened it doesn't also choose

            bool use = false;
            while (true)
            {
                ct.SetPositionAndRotation(viewPos, viewRot);
                if (hurt || (health && health.IsDead)) break;   // attacked: snap out of it
                if (GameMenu.Open) break;
                if (UsePressed()) { use = true; break; }
                if (LeavePressed()) break;
                yield return null;
            }
            group.alpha = 0f;
            canvas.gameObject.SetActive(false);

            if (use)
            {
                // now pause, and pick an item: everything but the syringe is blacked out
                GameMenu.Push(false);
                paused = true;
                busy = true;
                busyCount++;
                bool done = false;
                Inventory inv = Inventory.Instance;
                if (inv) inv.OpenForUse(Fits, item => { picked = item; done = true; });
                else done = true;
                while (!done) yield return null;

                if (picked != null)
                {
                    yield return Inject(picked, eye, homeLocalPos, homeLocalRot);
                    if (useUpSyringe && inv) inv.Remove(picked);
                    GameMenu.Pop();
                    popped = true;
                    FreezePlayer(false);
                    if (health) health.Damaged -= onHurt;
                    Burst();
                    yield break;
                }
            }

            // back to the player's view
            if (!hurt)
                yield return Move(ct, ct.position, ct.rotation,
                                  ct.parent ? ct.parent.TransformPoint(homeLocalPos) : homeLocalPos,
                                  ct.parent ? ct.parent.rotation * homeLocalRot : homeLocalRot, 0.35f);
        }
        finally
        {
            if (health) health.Damaged -= onHurt;
            if (ct) { ct.localPosition = homeLocalPos; ct.localRotation = homeLocalRot; }
            FreezePlayer(false);
            if (group) group.alpha = 0f;
            if (canvas) canvas.gameObject.SetActive(false);
            if (paused && !popped) GameMenu.Pop();
            if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
            talking = false;
        }
    }

    // Where the inspect camera goes: your Inspect View, or back from the growth on the player's side.
    void InspectPose(Vector3 eye, out Vector3 pos, out Quaternion rot)
    {
        if (inspectView)
        {
            pos = inspectView.position;
            rot = inspectView.rotation;
            return;
        }
        Bounds wb = WorldBounds();
        Vector3 dir = eye - wb.center;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) dir = -transform.forward;
        dir.Normalize();
        Vector3 edge = wb.ClosestPoint(wb.center + dir * 50f);
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        pos = edge + dir * inspectDistance + side * inspectDistance * 0.25f;
        pos.y = Mathf.Clamp(eye.y, wb.min.y + 0.3f, wb.max.y + 0.6f);
        rot = Quaternion.LookRotation(wb.center - pos, Vector3.up);
    }

    // Stops the player moving, looking, shooting and interacting (without pausing the game),
    // and hides their body and whatever they're holding. Same as the intercom does.
    private readonly List<Behaviour> frozen = new List<Behaviour>();
    private readonly List<Renderer> hiddenRenderers = new List<Renderer>();

    void FreezePlayer(bool freeze)
    {
        if (freeze)
        {
            if (frozen.Count > 0 || hiddenRenderers.Count > 0) return;
            if (player)
                foreach (MonoBehaviour mb in player.GetComponentsInChildren<MonoBehaviour>())
                {
                    if (!mb.enabled) continue;
                    string n = mb.GetType().Name;
                    if (n == "InputManager" || n == "PlayerLook" || n == "PlayerInteract" || n == "WeaponSwitcher" ||
                        n == "Pistol" || n == "Shotgun")
                    {
                        mb.enabled = false;
                        frozen.Add(mb);
                    }
                }
            Transform body = player ? player : cam.transform;
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
            if (player && !cam.transform.IsChildOf(player))
                foreach (Renderer r in cam.GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; hiddenRenderers.Add(r); }
        }
        else
        {
            foreach (Renderer r in hiddenRenderers) if (r) r.enabled = true;
            hiddenRenderers.Clear();
            foreach (Behaviour b in frozen) if (b) b.enabled = true;
            frozen.Clear();
        }
    }

    static bool UsePressed()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
            || (pad != null && pad.buttonSouth.wasPressedThisFrame);
    }

    static bool LeavePressed()
    {
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
    }

    bool Fits(InventoryItem item) =>
        item != null && !string.IsNullOrEmpty(syringeItem) && (item.id == syringeItem || item.displayName == syringeItem);

    // Close-up: the needle goes in, the plunger's pushed, then it throbs faster and faster.
    IEnumerator Inject(InventoryItem syringe, Vector3 eye, Vector3 homeLocalPos, Quaternion homeLocalRot)
    {
        Transform ct = cam.transform;
        GameObject s = null;
        try
        {
            Spot(eye, out Vector3 point, out Vector3 outward);
            Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            Vector3 camPos = point + outward * closeUpDistance + side * closeUpDistance * 0.45f + Vector3.up * closeUpDistance * 0.2f;
            Quaternion camRot = Quaternion.LookRotation(point - camPos, Vector3.up);
            Vector3 fromPos = ct.position;
            Quaternion fromRot = ct.rotation;
            yield return Move(ct, fromPos, fromRot, camPos, camRot, 0.5f);

            // the syringe, long side pointing into the growth
            if (syringe.model)
            {
                Bounds b = ModelUtil.LocalBounds(syringe.model.transform, syringe.model.transform);
                Vector3 sz = b.size;
                Vector3 axis = sz.x >= sz.y && sz.x >= sz.z ? Vector3.right : (sz.y >= sz.z ? Vector3.up : Vector3.forward);
                if (flipSyringeModel) axis = -axis;
                s = ModelUtil.Spawn(syringe.model, null, syringeSize, Quaternion.FromToRotation(axis, Vector3.forward));
            }
            Quaternion into = Quaternion.LookRotation(-outward, Vector3.up) * Quaternion.Euler(syringeRotation);
            Vector3 start = point + outward * (syringeSize * 1.6f);
            Vector3 stuck = point + outward * (syringeSize * 0.35f);
            Vector3 deep = point + outward * (syringeSize * 0.2f);

            float t = 0f;
            while (t < 1f)   // needle in
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.7f);
                float e = 1f - (1f - t) * (1f - t);
                if (s) s.transform.SetPositionAndRotation(Vector3.Lerp(start, stuck, e), into);
                yield return null;
            }
            audioSource.PlayOneShot(injectSound ? injectSound : HissClip(), volume);
            t = 0f;
            while (t < 1f)   // push it all in
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.8f);
                if (s) s.transform.position = Vector3.Lerp(stuck, deep, t) + Random.insideUnitSphere * 0.002f;
                SetPulse(Mathf.Sin(t * 14f), pulseAmount * 0.6f);
                yield return null;
            }
            yield return Wait(0.2f);
            t = 0f;
            while (t < 1f)   // pull out
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.4f);
                if (s) s.transform.position = Vector3.Lerp(deep, start, t * t);
                yield return null;
            }
            if (s) Destroy(s);

            // throbbing, faster and harder, the camera shaking with it
            audioSource.PlayOneShot(throbSound ? throbSound : ThrobClip(throbTime), volume);
            t = 0f;
            float phase = 0f;
            while (t < throbTime)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                float k = t / throbTime;
                phase += dt * Mathf.Lerp(2f, 11f, k * k) * Mathf.PI * 2f;
                SetPulse(Mathf.Sin(phase), Mathf.Lerp(0.06f, 0.2f, k));
                ct.SetPositionAndRotation(camPos + Random.insideUnitSphere * 0.006f * k, camRot);
                yield return null;
            }

            // back to the player's view just before it goes
            yield return Move(ct, ct.position, ct.rotation,
                              ct.parent ? ct.parent.TransformPoint(homeLocalPos) : homeLocalPos,
                              ct.parent ? ct.parent.rotation * homeLocalRot : homeLocalRot, 0.3f);
        }
        finally
        {
            if (s) Destroy(s);
            if (ct) { ct.localPosition = homeLocalPos; ct.localRotation = homeLocalRot; }
        }
    }

    // Where the needle goes in, and which way is "out" of the growth there.
    void Spot(Vector3 viewer, out Vector3 point, out Vector3 outward)
    {
        if (injectPoint)
        {
            point = injectPoint.position;
            outward = injectPoint.forward;
            return;
        }
        Bounds wb = WorldBounds();
        Vector3 aim = new Vector3(wb.center.x, Mathf.Clamp(viewer.y - 0.25f, wb.min.y + 0.2f, wb.max.y - 0.1f), wb.center.z);
        Vector3 dir = viewer - aim;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f) dir = -transform.forward;
        dir.Normalize();
        point = aim;
        outward = dir;
        // find the actual surface facing the viewer
        Vector3 from = aim + dir * (wb.extents.magnitude + 1f);
        foreach (RaycastHit h in Physics.RaycastAll(from, -dir, wb.extents.magnitude + 1f, ~0, QueryTriggerInteraction.Ignore))
            if (h.collider.transform.IsChildOf(transform)) { point = h.point; return; }
        point = wb.ClosestPoint(from);
    }

    Bounds WorldBounds()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is LineRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // ======================================================================
    // The burst
    // ======================================================================

    void Burst()
    {
        dead = true;
        LookedAt = false;
        arrow.visible = false;
        Bounds wb = WorldBounds();
        Vector3 centre = wb.center;

        // a quick yellow flash
        var flash = new GameObject("Growth Burst Light");
        flash.transform.position = centre;
        Light l = flash.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = gibColor;
        l.range = 6f;
        l.intensity = 4f;
        flash.AddComponent<FadeLight>();

        // the sound plays from where it was
        var sound = new GameObject("Growth Burst Sound");
        sound.transform.position = centre;
        AudioSource a = sound.AddComponent<AudioSource>();
        a.spatialBlend = 0.6f;
        AudioClip clip = burstSound ? burstSound : BurstClip();
        a.PlayOneShot(clip, volume);
        Destroy(sound, clip.length + 0.2f);

        // gibs everywhere
        Collider[] playerColliders = player ? player.GetComponentsInChildren<Collider>() : new Collider[0];
        if (gibMaterial == null) gibMaterial = MakeGibMaterial();
        for (int i = 0; i < gibCount; i++)
        {
            Vector3 p = new Vector3(Random.Range(wb.min.x, wb.max.x), Random.Range(wb.min.y, wb.max.y), Random.Range(wb.min.z, wb.max.z));
            p = Vector3.Lerp(centre, p, 0.85f);
            GameObject g = MakeGib(p);
            Rigidbody rb = g.GetComponent<Rigidbody>();
            if (!rb) rb = g.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.15f, g.transform.localScale.magnitude * 2f);   // big lumps are heavier
            rb.linearDamping = 0.3f;
            rb.angularDamping = 0.5f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 dir = (p - centre);
            dir.y = Mathf.Abs(dir.y) + 0.4f;
            rb.linearVelocity = dir.normalized * burstForce * Random.Range(0.5f, 1.3f) + Vector3.up * Random.Range(1f, 3.5f);
            rb.angularVelocity = Random.insideUnitSphere * 12f;
            foreach (Collider gc in g.GetComponentsInChildren<Collider>())
                foreach (Collider pc in playerColliders) if (pc) Physics.IgnoreCollision(gc, pc, true);
            Gib gib = g.AddComponent<Gib>();
            gib.owner = this;
            gib.lifetime = dissolveAfter;
            gib.dissolveTime = Mathf.Max(0.1f, dissolveTime);
        }

        // clear the path: no collisions, nothing for enemies to path around, then gone
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        foreach (UnityEngine.AI.NavMeshObstacle o in GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>()) o.enabled = false;
        gameObject.SetActive(false);
    }

    GameObject MakeGib(Vector3 pos)
    {
        GameObject g;
        if (gibPrefabs != null && gibPrefabs.Length > 0)
        {
            GameObject prefab = gibPrefabs[Random.Range(0, gibPrefabs.Length)];
            if (prefab)
            {
                g = Instantiate(prefab, pos, Random.rotation);
                g.SetActive(true);
                if (!g.GetComponentInChildren<Collider>()) g.AddComponent<SphereCollider>().radius = 0.05f;
                return g;
            }
        }
        // a torn, lumpy chunk of the growth (one of several shapes made in code)
        Mesh mesh = LumpMeshes()[Random.Range(0, LumpCount)];
        g = new GameObject("Growth Gib");
        g.transform.SetPositionAndRotation(pos, Random.rotation);
        float s = Random.Range(gibSizeMin, Mathf.Max(gibSizeMin, gibSizeMax));
        g.transform.localScale = new Vector3(s * Random.Range(0.8f, 1.3f), s * Random.Range(0.6f, 1f), s * Random.Range(0.8f, 1.3f));
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterial = gibMaterial;
        MeshCollider mc = g.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = true;

        // each chunk a slightly different shade, like real tissue
        if (!gibMaterialOverride)
        {
            var block = new MaterialPropertyBlock();
            Color c = gibColor * Random.Range(0.75f, 1.1f);
            c = Color.Lerp(c, new Color(0.55f, 0.35f, 0.08f), Random.Range(0f, 0.3f));   // some darker, browner bits
            c.a = 1f;
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            mr.SetPropertyBlock(block);
        }
        return g;
    }

    // Lumpy chunk shapes: a sphere pushed in and out with noise, with one or two flat torn faces.
    const int LumpCount = 8;
    static Mesh[] lumps;

    static Mesh[] LumpMeshes()
    {
        if (lumps != null && lumps[0]) return lumps;
        lumps = new Mesh[LumpCount];
        for (int i = 0; i < LumpCount; i++) lumps[i] = MakeLump(1234 + i * 97);
        return lumps;
    }

    static Mesh MakeLump(int seed)
    {
        var rng = new System.Random(seed);
        System.Func<float> R = () => (float)rng.NextDouble();
        const int lon = 14, lat = 9;
        Vector3 off = new Vector3(R() * 50f, R() * 50f, R() * 50f);
        float lumpiness = 0.35f + R() * 0.3f;

        // torn faces: where the chunk ripped off the main mass
        int cuts = 1 + (R() < 0.5f ? 1 : 0);
        var cutN = new Vector3[cuts];
        var cutD = new float[cuts];
        for (int c = 0; c < cuts; c++)
        {
            cutN[c] = new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f).normalized;
            cutD[c] = 0.25f + R() * 0.25f;
        }

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int y = 0; y <= lat; y++)
        {
            float v = y / (float)lat;
            float theta = v * Mathf.PI;
            for (int x = 0; x <= lon; x++)
            {
                float u = x / (float)lon;
                float phi = u * Mathf.PI * 2f;
                Vector3 d = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                // big soft lumps plus small wet bumps
                float big = Noise3(d * 1.6f + off);
                float small = Noise3(d * 5f + off * 1.7f);
                float r = 1f + (big - 0.5f) * lumpiness * 2f + (small - 0.5f) * 0.18f;
                for (int c = 0; c < cuts; c++)
                {
                    float dot = Vector3.Dot(d, cutN[c]);
                    if (dot > 0.01f) r = Mathf.Min(r, cutD[c] / dot + (small - 0.5f) * 0.08f);   // flat-ish ripped side
                }
                verts.Add(d * Mathf.Max(0.15f, r) * 0.5f);
                uvs.Add(new Vector2(u * 2f, v));
            }
        }
        for (int y = 0; y < lat; y++)
            for (int x = 0; x < lon; x++)
            {
                int a = y * (lon + 1) + x, b = a + lon + 1;
                tris.Add(a); tris.Add(a + 1); tris.Add(b);
                tris.Add(a + 1); tris.Add(b + 1); tris.Add(b);
            }
        var m = new Mesh { name = "Growth Gib" };
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        m.RecalculateTangents();
        return m;
    }

    static float Noise3(Vector3 p) =>
        (Mathf.PerlinNoise(p.x, p.y) + Mathf.PerlinNoise(p.y + 31.7f, p.z) + Mathf.PerlinNoise(p.z + 71.3f, p.x)) / 3f;

    Material MakeGibMaterial()
    {
        if (gibMaterialOverride) return gibMaterialOverride;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) sh = Shader.Find("Standard");
        var m = new Material(sh) { name = "Growth Gib" };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", gibColor);
        if (m.HasProperty("_Color")) m.SetColor("_Color", gibColor);
        if (gibTexture)
        {
            foreach (string t in new[] { "_BaseMap", "_MainTex" })
                if (m.HasProperty(t)) { m.SetTexture(t, gibTexture); m.SetTextureScale(t, gibTextureTiling); }
        }
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.7f);   // wet
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.7f);
        return m;
    }

    // ======================================================================
    // Message box
    // ======================================================================

    void BuildUI()
    {
        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Growth Canvas", 190);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        Image back = UIUtil.Image("Back", canvas.transform, new Color(0f, 0f, 0f, 0.65f));
        RectTransform r = back.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0f, 140f);
        r.sizeDelta = new Vector2(1200f, 90f);
        message = UIUtil.Text("Message", r, font, 28, new Color(0.95f, 0.93f, 0.88f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(message.rectTransform, 8f);
        hint = HintLine.Create("Hint", canvas.transform, font, 20, new Color(0.7f, 0.7f, 0.66f), TextAnchor.MiddleCenter);
        hint.Rect.anchorMin = hint.Rect.anchorMax = hint.Rect.pivot = new Vector2(0.5f, 0f);
        hint.Rect.anchoredPosition = new Vector2(0f, 95f);
        hint.Rect.sizeDelta = new Vector2(1000f, 36f);
        canvas.gameObject.SetActive(false);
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

    // ======================================================================
    // Default sounds, made in code
    // ======================================================================

    static AudioClip hiss, burst;
    static readonly Dictionary<float, AudioClip> throbs = new Dictionary<float, AudioClip>();

    static AudioClip HissClip()
    {
        if (hiss) return hiss;
        const int rate = 22050;
        int n = (int)(rate * 0.8f);
        var d = new float[n];
        var rng = new System.Random(5);
        float prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            float hp = noise - prev; prev = noise;             // thin, hissy
            d[i] = hp * 0.25f * Mathf.Sin(k * Mathf.PI) ;
        }
        hiss = AudioClip.Create("Inject Hiss", n, 1, rate, false);
        hiss.SetData(d, 0);
        return hiss;
    }

    static AudioClip ThrobClip(float seconds)
    {
        if (throbs.TryGetValue(seconds, out AudioClip c) && c) return c;
        const int rate = 22050;
        int n = (int)(rate * Mathf.Max(0.2f, seconds));
        var d = new float[n];
        var rng = new System.Random(9);
        float phase = 0f, low = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)n;
            phase += Mathf.Lerp(2f, 11f, k * k) / rate;
            float beat = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(phase * Mathf.PI * 2f)), 4f);
            float noise = (float)rng.NextDouble() * 2f - 1f;
            low += (noise - low) * 0.04f;                       // muffled, wet
            d[i] = (low * 2.5f + Mathf.Sin(i / (float)rate * 60f * 6.283f) * 0.4f) * beat * Mathf.Lerp(0.3f, 0.8f, k);
        }
        c = AudioClip.Create("Growth Throb", n, 1, rate, false);
        c.SetData(d, 0);
        throbs[seconds] = c;
        return c;
    }

    static AudioClip BurstClip()
    {
        if (burst) return burst;
        const int rate = 22050;
        int n = (int)(rate * 1.2f);
        var d = new float[n];
        var rng = new System.Random(13);
        float low = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)rate;
            float noise = (float)rng.NextDouble() * 2f - 1f;
            low += (noise - low) * 0.15f;
            float thump = Mathf.Sin(k * Mathf.Lerp(90f, 40f, k) * 6.283f) * Mathf.Exp(-k * 9f);
            float splatter = low * Mathf.Exp(-k * 3.5f) * 1.6f;
            d[i] = Mathf.Clamp(thump * 0.9f + splatter, -1f, 1f);
        }
        burst = AudioClip.Create("Growth Burst", n, 1, rate, false);
        burst.SetData(d, 0);
        return burst;
    }

    // ---- helpers ----

    // One flying piece: wobbles like jelly when it hits something, then settles (or shrinks away).
    class Gib : MonoBehaviour
    {
        public YellowGrowth owner;
        public float lifetime, dissolveTime = 2f;
        private bool melting;
        private Vector3 meltScale, meltPos;
        private float age, wobble, wobbleTime;
        private Vector3 size;

        void Start() => size = transform.localScale;

        void OnCollisionEnter(Collision c)
        {
            float hit = c.relativeVelocity.magnitude;
            if (hit < 1f) return;
            wobble = Mathf.Min(0.35f, wobble + hit * 0.04f);
            wobbleTime = 0f;
        }

        void Update()
        {
            age += Time.deltaTime;
            // squash and stretch after a hit, dying away
            if (wobble > 0.001f)
            {
                wobbleTime += Time.deltaTime;
                wobble *= Mathf.Exp(-Time.deltaTime * 5f);
                float w = Mathf.Sin(wobbleTime * 28f) * wobble;
                transform.localScale = Vector3.Scale(size, new Vector3(1f + w, 1f - w, 1f + w));
            }
            Rigidbody rb = GetComponent<Rigidbody>();
            // once it's lying still, freeze it so it costs nothing
            if (rb && !rb.isKinematic && age > 1.5f && (rb.IsSleeping() || rb.linearVelocity.sqrMagnitude < 0.01f || age > 8f))
            {
                rb.isKinematic = true;
                foreach (Collider col in GetComponentsInChildren<Collider>()) col.enabled = false;
            }
            // dissolve: it slumps flat, spreads a little, shrinks and sinks away into the floor
            if (lifetime > 0f && age > lifetime)
            {
                Rigidbody body = GetComponent<Rigidbody>();
                if (!melting)
                {
                    melting = true;
                    wobble = 0f;
                    if (body) { body.isKinematic = true; }
                    foreach (Collider col in GetComponentsInChildren<Collider>()) col.enabled = false;
                    meltScale = transform.localScale;
                    meltPos = transform.position;
                }
                float k = Mathf.Clamp01((age - lifetime) / dissolveTime);
                float e = k * k * (3f - 2f * k);
                float shrink = 1f - e;
                float slump = Mathf.Lerp(1f, 0.15f, Mathf.Clamp01(e * 1.6f));          // flattens first
                float spread = 1f + 0.35f * Mathf.Sin(Mathf.Clamp01(e * 1.6f) * Mathf.PI * 0.5f) * shrink;
                transform.localScale = Vector3.Scale(meltScale, new Vector3(spread, slump, spread)) * Mathf.Max(0.001f, shrink);
                transform.position = meltPos + Vector3.down * (meltScale.y * 0.35f * e);   // settles down as it goes
                if (k >= 1f) Destroy(gameObject);
                return;
            }
        }
    }

    class FadeLight : MonoBehaviour
    {
        Light l;
        float start;
        void Start() { l = GetComponent<Light>(); start = l.intensity; }
        void Update()
        {
            l.intensity = Mathf.MoveTowards(l.intensity, 0f, start * Time.deltaTime * 3f);
            if (l.intensity <= 0f) Destroy(gameObject);
        }
    }
}
