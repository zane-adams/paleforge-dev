using System;
using UnityEngine;
using UnityEngine.InputSystem;

// A kitchen knife for close-up fights. Added to the Player automatically (add it yourself to change the settings).
// Pick up a knife (Item Pickup set to Knife), then press 3 to take it out.
//   Left click   swing (keep clicking to chain different swings)
//   Right click  hold to guard: you take much less damage, but the blade wears down
// The knife wears down with every hit that lands and every blow it blocks. Its condition shows as a bar
// in the inventory. When it reaches zero it breaks and is gone.
// All the movement is procedural: no animation clips needed.
[DefaultExecutionOrder(150)] // after PlayerLook, so it follows the final camera
public class Knife : MonoBehaviour
{
    [Header("Controls")]
    public InputAction attackAction = Bind("KnifeAttack", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
    public InputAction guardAction = Bind("KnifeGuard", "<Mouse>/rightButton", "<Gamepad>/leftTrigger");

    [Header("Attacking")]
    public float damage = 12f;
    [Tooltip("How far the blade reaches (metres).")]
    public float reach = 1.8f;
    [Tooltip("How forgiving the aim is (metres around the centre of the screen).")]
    public float hitRadius = 0.22f;
    [Tooltip("Seconds for one full swing.")]
    public float swingTime = 0.5f;
    [Tooltip("Pause after a swing finishes before the next one can start (seconds). Clicking early queues the next swing.")]
    public float attackCooldown = 0.35f;
    public LayerMask hitMask = Physics.DefaultRaycastLayers;

    [Header("Guarding")]
    [Tooltip("Damage taken while guarding, compared to normal (0.3 = 70% less).")]
    [Range(0f, 1f)] public float guardDamageMultiplier = 0.3f;
    [Range(0.2f, 1f)] public float guardMoveSpeed = 0.7f;
    [Tooltip("Where the knife moves to when guarding, from the hold position (right, up, forward in metres).")]
    public Vector3 guardPosition = new Vector3(-0.14f, -0.05f, -0.03f);
    [Tooltip("Which way the blade points when guarding, in your view (x right, y up, z forward). Default: across the body to the left, tipped up a little.")]
    public Vector3 guardBladeDirection = new Vector3(-1f, 0.15f, 0.2f);
    [Tooltip("Spin of the blade around its length while guarding (degrees), to turn the flat or the edge toward the enemy.")]
    public float guardTwist = 0f;

    [Header("Durability (the knife's condition)")]
    [Tooltip("Lost each time a swing lands on something that can be hurt.")]
    public float wearPerHit = 6f;
    [Tooltip("Lost each time you block a blow...")]
    public float wearPerBlock = 4f;
    [Tooltip("...plus this much for every point of damage the guard stopped.")]
    public float wearPerBlockedDamage = 0.25f;

    [Header("In Hand")]
    [Tooltip("Where it's held, relative to the camera (right, up, forward) in metres.")]
    public Vector3 holdPosition = new Vector3(0.17f, -0.05f, 0.33f);
    [Tooltip("How it's angled in the hand (degrees).")]
    public Vector3 holdRotation = new Vector3(75f, 160f, 0f);
    [SerializeField, HideInInspector] private int settingsVersion;
    [Tooltip("Length of the knife on screen (metres).")]
    public float knifeLength = 0.27f;
    [Tooltip("Tick if the knife is held back to front (handle pointing away from you).")]
    public bool flipBlade = false;
    [Tooltip("Spin of the knife around its own length (degrees), so the edge faces down.")]
    public float bladeRoll = 0f;
    [Tooltip("How tightly it follows your view. Lower = more sway.")]
    public float followSpeed = 16f;
    public float raiseTime = 0.3f;

    [Header("Sprint")]
    [Tooltip("While sprinting the knife is held low. Offset (metres) and tilt (degrees, in view space).")]
    public Vector3 sprintPosition = new Vector3(0.02f, -0.07f, -0.06f);
    public Vector3 sprintRotation = new Vector3(28f, 0f, 0f);
    [Tooltip("How much it swings with your steps while sprinting.")]
    public float sprintSwing = 1f;

    [Header("Sounds (optional)")]
    public AudioClip[] swingSounds;
    public AudioClip[] hitFleshSounds;
    public AudioClip[] hitWallSounds;
    public AudioClip[] blockSounds;
    public AudioClip breakSound;
    public AudioClip drawSound;
    [Range(0f, 1f)] public float volume = 0.85f;

    public bool IsGuarding { get; private set; }
    public bool IsSwinging => swing >= 0;
    public bool IsHolstering => holstering;

    // ---------------- the swings ----------------

    // Each swing: wind up, cut through, come back. Offsets are added to the hold pose.
    struct Key { public float t; public Vector3 pos, rot; public Key(float t, Vector3 p, Vector3 r) { this.t = t; pos = p; rot = r; } }
    struct Swing { public string name; public Key[] keys; public float hitAt; }

    static readonly Swing[] Swings =
    {
        new Swing { name = "Slash", hitAt = 0.36f, keys = new[] {
            new Key(0f,    Vector3.zero, Vector3.zero),
            new Key(0.26f, new Vector3(0.11f, 0.03f, -0.05f),  new Vector3(-12f, 48f, -75f)),
            new Key(0.46f, new Vector3(-0.30f, -0.07f, 0.10f), new Vector3(6f, -62f, -82f)),
            new Key(1f,    Vector3.zero, Vector3.zero) } },

        new Swing { name = "Backhand", hitAt = 0.36f, keys = new[] {
            new Key(0f,    Vector3.zero, Vector3.zero),
            new Key(0.26f, new Vector3(-0.22f, 0.02f, -0.02f), new Vector3(-6f, -55f, 72f)),
            new Key(0.46f, new Vector3(0.14f, -0.08f, 0.10f),  new Vector3(6f, 58f, 82f)),
            new Key(1f,    Vector3.zero, Vector3.zero) } },

        new Swing { name = "Chop", hitAt = 0.38f, keys = new[] {
            new Key(0f,    Vector3.zero, Vector3.zero),
            new Key(0.28f, new Vector3(-0.02f, 0.09f, -0.06f), new Vector3(-72f, -4f, -12f)),
            new Key(0.48f, new Vector3(-0.06f, -0.17f, 0.13f), new Vector3(42f, -6f, -6f)),
            new Key(1f,    Vector3.zero, Vector3.zero) } },

        new Swing { name = "Stab", hitAt = 0.34f, keys = new[] {
            new Key(0f,    Vector3.zero, Vector3.zero),
            new Key(0.24f, new Vector3(0.02f, -0.01f, -0.11f), new Vector3(6f, 2f, 0f)),
            new Key(0.42f, new Vector3(-0.05f, 0.03f, 0.24f),  new Vector3(-6f, -4f, 0f)),
            new Key(1f,    Vector3.zero, Vector3.zero) } },
    };


    // ---------------- state ----------------

    private Camera cam;
    private PlayerLook look;
    private PlayerMotor motor;
    private PlayerHealth health;
    private PlayerKnockdown knockdown;
    private Transform root, modelHolder;
    private Vector3 lengthAxis = Vector3.forward;   // the knife's long axis, in the hand's own space
    private GameObject builtFrom;
    private AudioSource audioSource;
    private Quaternion lagged;

    private int swing = -1, lastSwing = -1;
    private float swingT;
    private bool hitDone, comboQueued;
    private float nextSwingTime;
    private float guardBlend, guardHit, lowerT = 1f, bounce;
    private float sprintT;   // 0 = ready, 1 = held low for sprinting
    private bool holstering;
    private Action holsterDone;
    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];
    private Func<float, float> blockFilter;

    static InputAction Bind(string name, params string[] paths)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (string p in paths) a.AddBinding(p);
        return a;
    }

    void Awake()
    {
        look = GetComponent<PlayerLook>();
        motor = GetComponent<PlayerMotor>();
        health = GetComponent<PlayerHealth>();
        knockdown = GetComponent<PlayerKnockdown>();
        cam = look && look.cam ? look.cam : GetComponentInChildren<Camera>();
        if (!cam) cam = Camera.main;
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        blockFilter = Block;
    }

    void OnEnable()
    {
        attackAction.Enable();
        guardAction.Enable();
        holstering = false;
        holsterDone = null;
        swing = -1;
        comboQueued = false;
        if (Build())
        {
            root.gameObject.SetActive(true);
            lowerT = 1f;
            lagged = cam.transform.rotation;
            Play(drawSound);
        }
    }

    // one-time update to the tuned hold and damage for a Knife component added before they changed
    void OnValidate()
    {
        if (settingsVersion >= 3) return;
        if (settingsVersion < 2)
        {
            holdPosition = new Vector3(0.17f, -0.05f, 0.33f);
            holdRotation = new Vector3(75f, 160f, 0f);
        }
        damage = 12f;
        settingsVersion = 3;
    }

    void OnDisable()
    {
        attackAction.Disable();
        guardAction.Disable();
        SetGuard(false);
        if (root) root.gameObject.SetActive(false);
        if (motor) motor.externalSpeedMultiplier = 1f;
        if (holstering)
        {
            holstering = false;
            Action d = holsterDone;
            holsterDone = null;
            d?.Invoke();
        }
    }

    void OnDestroy()
    {
        if (root) Destroy(root.gameObject);
    }

    // ---------------- the knife you're carrying ----------------

    InventoryItem Item()
    {
        Inventory inv = Inventory.Instance;
        return inv ? inv.FindKind(InventoryItem.Kind.Knife) : null;
    }

    // Makes the knife in your hand from the picked-up knife's look.
    bool Build()
    {
        if (!cam) return false;
        InventoryItem item = Item();
        if (item == null || !item.model) return root;
        if (root && builtFrom == item.model) return true;
        if (root) Destroy(root.gameObject);
        builtFrom = item.model;

        root = new GameObject("Knife (In Hand)").transform;
        root.SetParent(cam.transform, false);

        // point the long side forward (blade away from you), then roll so the edge faces down
        Bounds b = ModelUtil.LocalBounds(item.model.transform, item.model.transform);
        Vector3 s = b.size;
        Vector3 axis = s.x >= s.y && s.x >= s.z ? Vector3.right : (s.y >= s.z ? Vector3.up : Vector3.forward);
        // the handle end has more detail; the blade end is the other way unless flipped
        if (!flipBlade) axis = -axis;
        Quaternion orient = Quaternion.AngleAxis(bladeRoll, Vector3.forward) * Quaternion.FromToRotation(axis, Vector3.forward);
        modelHolder = ModelUtil.Spawn(item.model, root, knifeLength, orient).transform;
        // hold it by the handle: shift so the grip sits at the hand
        modelHolder.localPosition = new Vector3(0f, 0f, knifeLength * 0.3f);

        // measure which way the knife's length really runs in the hand (for the guard)
        Bounds lb = ModelUtil.LocalBounds(modelHolder, root);
        Vector3 ls = lb.size;
        lengthAxis = ls.x >= ls.y && ls.x >= ls.z ? Vector3.right : (ls.y >= ls.z ? Vector3.up : Vector3.forward);
        return true;
    }

    // ---------------- every frame ----------------

    void Update()
    {
        if (!root) { if (!Build()) return; root.gameObject.SetActive(true); }
        float dt = Time.deltaTime;

        bool down = (knockdown && knockdown.IsKnockedDown) || (health && health.IsDead) || holstering;
        lowerT = Mathf.MoveTowards(lowerT, down ? 1f : 0f, dt / Mathf.Max(0.05f, raiseTime));
        // sprinting: held low and can't be used
        bool sprinting = motor && motor.IsSprinting;
        sprintT = Mathf.MoveTowards(sprintT, sprinting ? 1f : 0f, dt / (sprinting ? 0.2f : 0.22f));
        if (motor && !down && !GameMenu.Open)
        {
            if (swing >= 0 || guardAction.IsPressed()) motor.BlockSprint();                // guarding or mid-swing: no sprint
            else if (sprinting && attackAction.WasPressedThisFrame()) motor.BlockSprint(0.4f); // attacking stops the sprint
        }
        bool ready = !down && lowerT < 0.05f && !GameMenu.Open && !sprinting && sprintT < 0.05f;

        if (holstering && lowerT >= 1f)
        {
            holstering = false;
            Action d = holsterDone;
            holsterDone = null;
            enabled = false;
            d?.Invoke();
            return;
        }

        // guard (hold right click), not in the middle of a swing
        bool wantGuard = ready && guardAction.IsPressed() && swing < 0;
        SetGuard(wantGuard);
        guardBlend = Mathf.MoveTowards(guardBlend, IsGuarding ? 1f : 0f, dt / 0.12f);
        guardHit = Mathf.MoveTowards(guardHit, 0f, dt / 0.25f);
        if (motor) motor.externalSpeedMultiplier = Mathf.Lerp(1f, guardMoveSpeed, guardBlend);

        // attack
        if (ready && attackAction.WasPressedThisFrame())
        {
            if (swing < 0 && guardBlend < 0.5f && Time.time >= nextSwingTime) StartSwing();
            else comboQueued = true;   // still swinging or cooling down: do it as soon as it's allowed
        }

        if (swing >= 0)
        {
            swingT += dt / Mathf.Max(0.1f, swingTime);
            if (!hitDone && swingT >= Swings[swing].hitAt)
            {
                hitDone = true;
                DoHit();
            }
            if (swingT >= 1f)
            {
                swing = -1;
                nextSwingTime = Time.time + attackCooldown;
            }
        }
        // a click made during the last swing or the cooldown
        if (comboQueued && swing < 0 && ready && Time.time >= nextSwingTime && guardBlend < 0.5f) StartSwing();
        if (guardBlend >= 0.5f) comboQueued = false;
        bounce = Mathf.MoveTowards(bounce, 0f, dt / 0.15f);
    }

    void StartSwing()
    {
        int next;
        do next = UnityEngine.Random.Range(0, Swings.Length);
        while (Swings.Length > 1 && next == lastSwing);
        swing = lastSwing = next;
        swingT = 0f;
        hitDone = false;
        comboQueued = false;
        Play(swingSounds, 0.9f);
    }

    void LateUpdate()
    {
        if (!root || !cam) return;
        float dt = Time.deltaTime;

        lagged = Quaternion.Slerp(lagged, cam.transform.rotation, 1f - Mathf.Exp(-followSpeed * dt));

        Vector3 pos = Vector3.zero, rot = Vector3.zero;
        if (swing >= 0) SamplePose(Swings[swing], Mathf.Clamp01(swingT), out pos, out rot);
        // swing turns happen in the view's own directions (yaw = left/right, pitch = up/down, roll = twist),
        // applied on top of the hold angle, so they look right however the knife is held
        Quaternion turn = Quaternion.Euler(rot);

        // guard: the blade swings round to point across the body (worked out from where it points in the hold)
        float g = guardBlend * guardBlend * (3f - 2f * guardBlend);
        if (g > 0.001f)
        {
            // where the blade points at rest, in view space (the end of the knife's length that points away from you)
            Vector3 bladeNow = Quaternion.Euler(holdRotation) * lengthAxis;
            if (bladeNow.z < 0f) bladeNow = -bladeNow;
            Vector3 bladeGuard = guardBladeDirection.sqrMagnitude > 0.0001f ? guardBladeDirection.normalized : Vector3.left;
            Quaternion guardTurn = Quaternion.AngleAxis(guardTwist, bladeGuard) * Quaternion.FromToRotation(bladeNow, bladeGuard);
            turn = Quaternion.Slerp(turn, guardTurn, g);
            pos = Vector3.Lerp(pos, guardPosition, g);
        }

        // jolts on top: a blow landing on the guard, the blade bouncing off a wall, lowering out of view
        float low = lowerT * lowerT * (3f - 2f * lowerT);
        float sp = sprintT * sprintT * (3f - 2f * sprintT);
        Vector3 sprintRot = Vector3.zero;
        if (sp > 0.001f)
        {
            PlayerMotor.SprintSwing(look ? look.BobPhase : Time.time * 12f, out Vector3 swingPos, out Vector3 swingRot);
            float sw = sprintSwing * (motor ? Mathf.Clamp01(motor.currentSpeed / 3f) : 1f);
            pos += (sprintPosition + swingPos * sw) * sp;
            sprintRot = (sprintRotation + swingRot * 0.8f * sw) * sp;
        }
        pos += new Vector3(0f, -0.01f, -0.05f) * guardHit + new Vector3(0.02f, 0f, -0.06f) * bounce + new Vector3(0.03f, -0.28f, -0.06f) * low;
        Quaternion jolt = Quaternion.Euler(new Vector3(-14f, 0f, 0f) * guardHit + new Vector3(10f, 8f, 0f) * bounce + new Vector3(40f, 0f, 0f) * low + sprintRot);

        root.localPosition = holdPosition + pos;
        root.localRotation = Quaternion.Inverse(cam.transform.rotation) * lagged * jolt * turn * Quaternion.Euler(holdRotation);
    }

    static void SamplePose(Swing s, float t, out Vector3 pos, out Vector3 rot)
    {
        Key[] k = s.keys;
        for (int i = 0; i < k.Length - 1; i++)
        {
            if (t > k[i + 1].t) continue;
            float u = Mathf.InverseLerp(k[i].t, k[i + 1].t, t);
            // the cut itself is fast and sharp; wind-up and recovery ease in and out
            u = i == 1 ? 1f - (1f - u) * (1f - u) : u * u * (3f - 2f * u);
            pos = Vector3.Lerp(k[i].pos, k[i + 1].pos, u);
            rot = Vector3.Lerp(k[i].rot, k[i + 1].rot, u);
            return;
        }
        pos = k[k.Length - 1].pos;
        rot = k[k.Length - 1].rot;
    }

    // ---------------- hitting things ----------------

    void DoHit()
    {
        Vector3 origin = cam.transform.position;
        Vector3 dir = cam.transform.forward;

        // straight down the middle first, then a slightly wider sweep
        if (!FindHit(Physics.RaycastNonAlloc(origin, dir, hitBuffer, reach, hitMask, QueryTriggerInteraction.Ignore), out RaycastHit hit)
            && !FindHit(Physics.SphereCastNonAlloc(origin, hitRadius, dir, hitBuffer, reach, hitMask, QueryTriggerInteraction.Ignore), out hit))
            return;   // swung at nothing

        ZombieHitbox zombiePart = hit.collider.GetComponent<ZombieHitbox>();
        IShootable target = zombiePart ? null : (hit.collider.GetComponent<IShootable>() ?? hit.collider.GetComponentInParent<IShootable>());
        if (zombiePart || target != null)
        {
            // zombies: cuts and blood, but no severed limbs or exploding heads from a knife
            if (zombiePart) zombiePart.OnMelee(hit, dir, damage);
            else target.OnShot(hit, dir, damage);
            Play(hitFleshSounds, 1f);
            Wear(wearPerHit);
        }
        else
        {
            // steel on a wall: it bounces back, no wear
            bounce = 1f;
            Play(hitWallSounds, 0.8f);
            if (swing >= 0) swingT = Mathf.Max(swingT, 0.6f);   // cut short
        }
    }

    bool FindHit(int count, out RaycastHit best)
    {
        best = default;
        float bestDist = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hitBuffer[i];
            if (!h.collider || h.collider.transform.IsChildOf(transform)) continue;
            if (h.distance <= 0f && h.point == Vector3.zero)
            {
                // started inside it (sphere sweep): use the nearest point instead
                h.point = h.collider.ClosestPoint(cam.transform.position);
            }
            if (h.distance < bestDist) { best = h; bestDist = h.distance; found = true; }
        }
        return found;
    }

    // ---------------- guarding ----------------

    void SetGuard(bool on)
    {
        if (on == IsGuarding) return;
        IsGuarding = on;
        if (!health) return;
        if (on) health.DamageFilter = blockFilter;
        else if (health.DamageFilter == blockFilter) health.DamageFilter = null;
    }

    // Called by PlayerHealth for each blow taken while guarding.
    float Block(float amount)
    {
        float taken = amount * guardDamageMultiplier;
        guardHit = 1f;
        Play(blockSounds, 1f);
        Wear(wearPerBlock + (amount - taken) * wearPerBlockedDamage);
        return taken;
    }

    // ---------------- wear and breaking ----------------

    void Wear(float amount)
    {
        InventoryItem item = Item();
        if (item == null || amount <= 0f) return;
        item.durability = Mathf.Max(0f, item.durability - amount);
        if (item.durability > 0f) return;

        // snapped
        if (breakSound) AudioSource.PlayClipAtPoint(breakSound, cam.transform.position, volume);
        HintToast.Show("The knife broke.", 3f);
        SetGuard(false);
        swing = -1;
        Inventory.Instance.Remove(item);
        builtFrom = null;
        if (root) { Destroy(root.gameObject); root = null; }
        WeaponSwitcher ws = WeaponSwitcher.Instance;
        if (ws && ws.IsEquipped(InventoryItem.Kind.Knife)) ws.PutAway();
        else enabled = false;
    }

    // ---------------- putting it away ----------------

    // Lowers it out of view, then switches it off and calls 'done' (used by WeaponSwitcher).
    public void Holster(Action done)
    {
        if (!isActiveAndEnabled || !root)
        {
            enabled = false;
            done?.Invoke();
            return;
        }
        SetGuard(false);
        swing = -1;
        holstering = true;
        holsterDone = done;
    }

    // ---------------- sound ----------------

    void Play(AudioClip clip)
    {
        if (clip) audioSource.PlayOneShot(clip, volume);
    }

    void Play(AudioClip[] clips, float vol)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip c = clips[UnityEngine.Random.Range(0, clips.Length)];
        if (!c) return;
        audioSource.pitch = UnityEngine.Random.Range(0.94f, 1.06f);
        audioSource.PlayOneShot(c, volume * vol);
    }
}
