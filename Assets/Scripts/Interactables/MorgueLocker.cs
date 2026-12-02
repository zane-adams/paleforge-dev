using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

// A morgue locker: a hinged door and a slide-out bed (tray).
// Look at it and press interact to take hold. Then S (or the stick back) pulls it open slowly, and W (stick
// forward) pushes it shut: first the door swings, then the bed rolls out. Press interact again to let go.
// You can't walk while you're holding it.
//
// Contents (optional):
//   Zombie: laid out on the bed, dead still. Tick Zombie Wakes Up and it comes round once the bed is all the way
//           out, rolls off and attacks. Untick it and it just lies there.
//   Item:   an Item Pickup on the bed (e.g. a key). It can only be picked up once the bed is out.
//
// Setup:
//   1. Put this on the locker's root object, with the door and the bed as children.
//   2. Door: drag it in and pick which side its hinge is on (the orange line shows the hinge).
//   3. Bed: drag it in. It slides out towards the door (the yellow line shows where it goes).
//   4. Zombie: place it anywhere (it's laid on the bed by itself). Item: make it a child of the bed.
[DefaultExecutionOrder(1000)]   // after the player's own look and movement each frame
public class MorgueLocker : MonoBehaviour
{
    // a locker being looked at (the aim dot shows for this)
    public static bool LookedAt => lookTime >= 0f && Time.unscaledTime - lookTime < 0.05f;
    private static float lookTime = -1f;
    public static MorgueLocker Holding { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { lookTime = -1f; Holding = null; }

    public enum HingeSide { Left, Right, Top, Bottom }

    [Header("Door")]
    public Transform door;
    [Tooltip("Which edge of the door the hinge is on, as you face the locker (orange line).")]
    public HingeSide hingeSide = HingeSide.Left;
    [Tooltip("How far it swings open (degrees). It always swings out towards you.")]
    public float doorOpenAngle = 100f;
    [Tooltip("How fast the door swings (fraction of the way per second).")]
    public float doorSwingSpeed = 0.9f;

    [Header("Bed")]
    public Transform bed;
    [Tooltip("Tick if the bed slides the wrong way (it normally slides towards the door).")]
    public bool flipOut = false;
    [Tooltip("How far it slides out (metres).")]
    public float outDistance = 1.6f;
    [Tooltip("How fast it slides (metres per second).")]
    public float bedSlideSpeed = 0.55f;

    [Header("Contents")]
    [Tooltip("Optional. A zombie to lay on the bed (place it anywhere; it's moved onto the bed).")]
    public ZombieAI zombie;
    [Tooltip("The zombie comes round and attacks once the bed is all the way out. Off: it's just a body.")]
    public bool zombieWakesUp = false;
    [Tooltip("Seconds after the bed is out before it moves.")]
    public float wakeDelay = 0.8f;
    [Tooltip("If you let go with the door open (and the zombie wakes up), the chance it climbs out on its own, feet first. 0 = never.")]
    [Range(0f, 1f)] public float escapeChance = 0.6f;
    [Tooltip("Seconds after you let go (door open) before it might climb out.")]
    public Vector2 escapeDelay = new Vector2(2f, 5f);
    [Tooltip("Lay it feet towards the door (on) or head towards the door (off). It can only climb out feet first.")]
    public bool feetFirst = true;
    [Tooltip("Optional. Where its hips go. Empty = the middle of the bed's top.")]
    public Transform bodyPoint;
    [Tooltip("Nudges the body up (+) or down (-) on the bed (metres), if it floats or sinks in.")]
    public float bodyRaise = 0f;
    [Tooltip("Optional. An Item Pickup on the bed (make it a child of the bed). Only usable once the bed is out.")]
    public ItemPickup item;

    [Header("Player While Holding")]
    [Tooltip("Walk you into place in front of the locker and turn you to face it, then step you back with the bed.")]
    public bool guidePlayer = true;
    [Tooltip("How far in front of the locker you stand while the door swings (metres).")]
    public float doorStandDistance = 0.9f;
    [Tooltip("How close you stay to the end of the bed as it comes out (metres).")]
    public float bedStandDistance = 0.45f;

    [Header("Use")]
    [Tooltip("How close you have to be (metres).")]
    public float reach = 2.2f;
    [Tooltip("Optional. Where the floating arrow sits. Empty = in front of the door.")]
    public Transform arrowPoint;

    [Header("Sounds (empty = built-in)")]
    public AudioClip creakSound, rollLoop, latchOpenSound, latchShutSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    // 0 = shut. With a door and a bed: 0..1 is the door swinging, 1..2 the bed coming out.
    public float Openness { get; private set; }
    public bool BedOut => !bed || BedAmount >= 0.98f;

    private float MaxOpen => (door ? 1f : 0f) + (bed ? 1f : 0f);
    private float DoorAmount => door ? Mathf.Clamp01(Openness) : 0f;
    private float BedAmount => bed ? Mathf.Clamp01(Openness - (door ? 1f : 0f)) : 0f;

    private Vector3 doorClosedPos, bedClosedPos, bedOutLocal, hingePivotLocal, hingeAxisLocal;
    private Quaternion doorClosedRot;
    private Vector3 outWorld = Vector3.forward;
    private Camera cam;
    private Transform player;
    private InputManager playerInput;
    private InteractArrow arrow;
    private Transform arrowHost;
    private Bounds localBounds;
    private AudioSource fx, roll;
    private InputAction pushPull;
    private int grabFrame = -10;
    private bool woke, wasMoving, laid;
    private Transform zombieParent;
    private Vector3 lyingPos;        // the body's place on the bed (bed space)
    private Quaternion lyingRot;
    private bool rootMotionWas, rootMotionSaved;
    private float escapeAt = -1f;       // when it might climb out (-1 = not counting)
    private int itemBlockFrame = -10;   // an item had the aim this frame or last: the locker stays out of it
    private Vector3 frontPoint;   // middle of the locker's front, shut
    private CharacterController cc;
    private PlayerLook look;
    private PlayerHealth health;

    // ======================================================================
    // Setup
    // ======================================================================

    void Awake()
    {
        pushPull = new InputAction("MorguePushPull", InputActionType.Value);
        pushPull.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/s").With("Positive", "<Keyboard>/w");
        pushPull.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/downArrow").With("Positive", "<Keyboard>/upArrow");
        pushPull.AddBinding("<Gamepad>/leftStick/y");
    }

    void OnEnable()
    {
        pushPull.Enable();
        PlayerDeath.Respawned += ResetLocker;
    }

    void OnDisable()
    {
        pushPull.Disable();
        PlayerDeath.Respawned -= ResetLocker;
        if (Holding == this) LetGo();
        if (arrow) arrow.visible = false;
    }

    // Hit by anything while holding a locker: you let go of it.
    void OnHurt(float amount)
    {
        if (Holding == this) LetGo();
    }

    void OnDestroy()
    {
        if (health) health.Damaged -= OnHurt;
        if (arrowHost) Destroy(arrowHost.gameObject);
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            playerInput = p.GetComponentInChildren<InputManager>();
            look = p.GetComponentInChildren<PlayerLook>();
            cc = p.GetComponentInChildren<CharacterController>();
            health = p.GetComponentInChildren<PlayerHealth>();
            if (health) health.Damaged += OnHurt;
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;

        // worked out in world space from where the parts are, so the model's own axes don't matter
        outWorld = OutWorld();
        if (door)
        {
            doorClosedPos = door.localPosition;
            doorClosedRot = door.localRotation;
            Hinge(outWorld, out Vector3 pivotWorld, out Vector3 axisWorld);
            hingePivotLocal = door.parent ? door.parent.InverseTransformPoint(pivotWorld) : pivotWorld;
            hingeAxisLocal = door.parent ? door.parent.InverseTransformDirection(axisWorld) : axisWorld;
        }
        if (bed)
        {
            bedClosedPos = bed.localPosition;
            Vector3 world = outWorld * outDistance;
            bedOutLocal = bed.parent ? bed.parent.InverseTransformVector(world) : world;

            // the bed has to be solid, or a body falls straight through it
            bool solid = false;
            foreach (Collider c in bed.GetComponentsInChildren<Collider>())
                if (c && !c.isTrigger && !(zombie && c.transform.IsChildOf(zombie.transform)) && !(item && c.transform.IsChildOf(item.transform))) solid = true;
            if (!solid)
            {
                Bounds lb = ModelUtil.LocalBounds(bed, bed);
                BoxCollider box = bed.gameObject.AddComponent<BoxCollider>();
                box.center = lb.center;
                box.size = lb.size;
            }
        }
        // the item rides on the bed (it's put under the bed, so you don't have to)
        if (item && bed && !item.transform.IsChildOf(bed))
        {
            item.transform.SetParent(bed, true);
        }
        if (item)
            foreach (Rigidbody rb in item.GetComponentsInChildren<Rigidbody>()) rb.isKinematic = true;   // no sliding off

        Transform front = door ? door : bed;
        frontPoint = front ? WorldBox(front).center + outWorld * Extent(front, outWorld) : transform.position;
        localBounds = PartsBounds();

        arrowHost = new GameObject($"{name} Arrow").transform;
        arrow = arrowHost.gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint ? arrowPoint : arrowHost;
        arrow.size = 0.12f;
        AimDot.Ensure();

        fx = gameObject.AddComponent<AudioSource>();
        roll = gameObject.AddComponent<AudioSource>();
        foreach (AudioSource a in new[] { fx, roll })
        {
            a.playOnAwake = false;
            a.spatialBlend = 1f;
            a.rolloffMode = AudioRolloffMode.Linear;
            a.minDistance = 1.5f;
            a.maxDistance = 18f;
        }
        roll.loop = true;
        if (!creakSound) creakSound = Resources.Load<AudioClip>("Morgue/morgue_door_creak");
        if (!rollLoop) rollLoop = Resources.Load<AudioClip>("Morgue/morgue_tray_roll_loop");
        if (!latchOpenSound) latchOpenSound = Resources.Load<AudioClip>("Morgue/morgue_latch_open");
        if (!latchShutSound) latchShutSound = Resources.Load<AudioClip>("Morgue/morgue_latch_shut");

        Openness = 0f;
        Apply();
        if (zombie) { zombieParent = zombie.transform.parent; StartCoroutine(LayZombie()); }
        UpdateItem();
    }

    // The door and bed together, in this object's space (what you aim at).
    Bounds PartsBounds()
    {
        bool any = false;
        Bounds b = new Bounds();
        foreach (Transform part in new[] { door, bed })
        {
            if (!part) continue;
            Bounds pb = ModelUtil.LocalBounds(part, transform);
            if (pb.size.sqrMagnitude <= 0f) continue;
            if (!any) { b = pb; any = true; } else b.Encapsulate(pb);
        }
        return any ? b : ModelUtil.LocalBounds(transform, transform);
    }

    // ======================================================================
    // Every frame
    // ======================================================================

    void Update()
    {
        if (Holding == this) Hold();
        else
        {
            bool near = Holding == null && cam && !GameMenu.Open && Looking();
            // an item you're looking right at (like the key on this bed) comes first: grab that, not the locker
            // (also the frame after: the pickup may have used this same key press and already be gone)
            ItemPickup focusedItem = ItemPickup.Focused;
            if (focusedItem && focusedItem.isActiveAndEnabled && focusedItem.LookedAtDirectly()) itemBlockFrame = Time.frameCount + 1;
            if (Time.frameCount <= itemBlockFrame) near = false;
            if (near) lookTime = Time.unscaledTime;
            if (arrow) arrow.visible = near;
            if (arrowHost && cam && !arrowPoint)
            {
                Vector3 face = transform.TransformPoint(localBounds.ClosestPoint(transform.InverseTransformPoint(cam.transform.position)));
                Vector3 toCam = cam.transform.position - face;
                arrowHost.position = face + (toCam.sqrMagnitude > 0.0001f ? toCam.normalized : -cam.transform.forward) * 0.15f;
            }
            if (near && playerInput && playerInput.enabled && playerInput.onFoot.enabled
                && playerInput.onFoot.Interact.WasPressedThisFrame() && GameMenu.PlayerCanOpen())
                Grab();
            if (roll.isPlaying) roll.Stop();
            Escape();
        }
        UpdateItem();
    }

    // Left with the door open: the body might climb out by itself, feet first.
    void Escape()
    {
        bool canEscape = Holding != this && zombie && zombieWakesUp && laid && !woke && feetFirst && escapeChance > 0f && (!door || DoorAmount >= 0.9f);
        if (!canEscape) { escapeAt = -1f; return; }
        if (escapeAt < 0f) { escapeAt = Time.time + Random.Range(escapeDelay.x, Mathf.Max(escapeDelay.x, escapeDelay.y)); return; }
        if (Time.time < escapeAt) return;
        escapeAt = float.MaxValue;   // one try each time you leave it
        if (Random.value < escapeChance) StartCoroutine(ClimbOut());
    }

    void Grab()
    {
        Holding = this;
        grabFrame = Time.frameCount;
        // both hands on the handle: the gun (or knife) goes away
        WeaponSwitcher ws = WeaponSwitcher.Instance;
        if (ws && ws.Current >= 0) ws.PutAway();
        escapeAt = -1f;
        if (arrow) arrow.HideNow();
        if (playerInput)
        {
            playerInput.onFoot.Movement.Disable();   // your legs stay put; W and S work the locker
            if (guidePlayer) playerInput.onFoot.Look.Disable();   // and you look at what you're doing
        }
        if (guidePlayer && look) look.lookLocked = true;
        if (guidePlayer && (!look || !cc))
            Debug.LogWarning($"MorgueLocker '{name}': couldn't find the player's {(look ? "CharacterController" : "PlayerLook")}, so it can't line you up.", this);
        HintToast.Show(InputHints.UsingGamepad
            ? "Left stick back: pull open     forward: push shut     {Cross}: let go"
            : "S: pull open     W: push shut     E: let go", 4f);
    }

    void LetGo()
    {
        if (Holding == this) Holding = null;
        if (playerInput) { playerInput.onFoot.Movement.Enable(); playerInput.onFoot.Look.Enable(); }
        if (look) look.lookLocked = false;
        if (roll) roll.Stop();
        wasMoving = false;
    }

    void Hold()
    {
        // let go: interact again, walked off, a menu, or dead
        bool dead = player && player.GetComponentInChildren<PlayerHealth>() is PlayerHealth h && h.IsDead;
        // walked off (not while it's moving you about)
        Vector3 bedEnd = frontPoint + outWorld * (BedAmount * (bed ? outDistance : 0f));
        bool far = !guidePlayer && player && Vector3.Distance(player.position, bedEnd) > reach + 1.5f;
        if (dead || far || GameMenu.Open
            || (Time.frameCount > grabFrame && playerInput && playerInput.onFoot.Interact.WasPressedThisFrame()))
        {
            LetGo();
            return;
        }

        float input = -pushPull.ReadValue<float>();   // back (S) pulls it towards you, forward (W) pushes it in
        if (Mathf.Abs(input) < 0.2f) input = 0f;
        float before = Openness;
        if (input != 0f)
        {
            bool inDoorPart = door && (Openness < 1f || (Openness <= 1f && input < 0f));
            float rate = inDoorPart ? doorSwingSpeed : bedSlideSpeed / Mathf.Max(0.1f, outDistance);
            Openness = Mathf.Clamp(Openness + input * rate * Time.deltaTime, 0f, MaxOpen);
        }
        bool moving = !Mathf.Approximately(before, Openness);
        Apply();
        Sounds(before, moving);

        // pushed all the way shut, or pulled all the way out: that's it, let go
        if ((input < 0f && Openness <= 0.0001f) || (input > 0f && Openness >= MaxOpen - 0.0001f))
        {
            LetGo();
            if (zombie && zombieWakesUp && !woke && BedOut) StartCoroutine(Wake());
            return;
        }

        // the body on the bed comes round once it's all the way out
        if (zombie && zombieWakesUp && !woke && BedOut) StartCoroutine(Wake());
    }

    // You stand square in front of the locker, facing it, and step back as the bed comes out.
    void Guide()
    {
        if (!guidePlayer || !cc || !look) return;
        float k = 1f - Mathf.Exp(-8f * Time.deltaTime);

        // back far enough for the door to swing, then right at the end of the bed as it comes out
        float bedOut = BedAmount * (bed ? outDistance : 0f);
        float stand = Mathf.Max(bedOut + bedStandDistance, Mathf.Lerp(doorStandDistance, bedStandDistance, bed ? Mathf.Clamp01(BedAmount * 3f) : 0f));
        Vector3 target = frontPoint + outWorld * stand;
        Vector3 delta = target - cc.transform.position;
        delta.y = 0f;
        if (delta.sqrMagnitude > 0.000001f) cc.Move(delta * k);

        // look at the door while it opens, then at the bed as it comes out
        Vector3 lookAt = bed && BedAmount > 0.05f ? BedTop() : frontPoint;
        Vector3 dir = lookAt - cam.transform.position;
        float flat = new Vector2(dir.x, dir.z).magnitude;
        if (flat < 0.05f) return;
        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(dir.y, flat) * Mathf.Rad2Deg;   // positive looks down
        float k2 = 1f - Mathf.Exp(-6f * Time.deltaTime);
        look.SnapRotation(look.Yaw + Mathf.DeltaAngle(look.Yaw, yaw) * k2, Mathf.Lerp(look.Pitch, pitch, k2));
    }

    void Sounds(float before, bool moving)
    {
        bool doorPart = door && Openness <= 1f && before <= 1f;
        if (moving && !wasMoving)
        {
            if (before <= 0.001f && latchOpenSound) fx.PlayOneShot(latchOpenSound, 0.8f * volume);   // unlatched
            if (doorPart && creakSound) fx.PlayOneShot(creakSound, 0.7f * volume);
        }
        bool rolling = moving && bed && Openness > (door ? 1f : 0f);
        if (rolling && !roll.isPlaying && rollLoop) { roll.clip = rollLoop; roll.volume = 0.6f * volume; roll.Play(); }
        if (!rolling && roll.isPlaying) roll.Stop();
        if (moving && Openness <= 0.001f && before > 0.001f && latchShutSound) fx.PlayOneShot(latchShutSound, volume);   // clunk, shut
        wasMoving = moving;
    }

    void Apply()
    {
        if (door)
        {
            Quaternion q = Quaternion.AngleAxis(Mathf.Abs(doorOpenAngle) * Ease(DoorAmount), hingeAxisLocal);
            door.localRotation = q * doorClosedRot;
            door.localPosition = hingePivotLocal + q * (doorClosedPos - hingePivotLocal);
        }
        if (bed) bed.localPosition = bedClosedPos + bedOutLocal * BedAmount;
    }

    static float Ease(float t) => t * t * (3f - 2f * t);

    // Out of the locker: from the bed towards the door, level. (No door: this object's forward.)
    Vector3 OutWorld()
    {
        Vector3 o = Vector3.zero;
        if (door && bed) o = WorldBox(door).center - WorldBox(bed).center;
        if (o.y * o.y > o.x * o.x + o.z * o.z) o = Vector3.zero;   // mostly up/down: not useful
        o.y = 0f;
        if (o.sqrMagnitude < 0.0001f) { o = transform.forward; o.y = 0f; }
        if (o.sqrMagnitude < 0.0001f) o = Vector3.forward;
        o.Normalize();
        return flipOut ? -o : o;
    }

    // The hinge line on the chosen edge of the door, and which way round it turns so the door swings out.
    void Hinge(Vector3 outDir, out Vector3 pivot, out Vector3 axis)
    {
        Bounds b = WorldBox(door);
        Vector3 right = Vector3.Cross(Vector3.up, -outDir).normalized;   // your right as you stand facing the locker
        Vector3 c = b.center;
        float halfW = Extent(door, right), halfH = Extent(door, Vector3.up);
        switch (hingeSide)
        {
            case HingeSide.Left: pivot = c - right * halfW; axis = Vector3.up; break;
            case HingeSide.Right: pivot = c + right * halfW; axis = Vector3.up; break;
            case HingeSide.Top: pivot = c + Vector3.up * halfH; axis = right; break;
            default: pivot = c - Vector3.up * halfH; axis = right; break;
        }
        // turn the way that moves the door's middle outwards
        Vector3 r = c - pivot;
        if (Vector3.Dot(Vector3.Cross(axis, r), outDir) < 0f) axis = -axis;
    }

    // The part's mesh box in world space (tight, from its own bounds).
    static Bounds WorldBox(Transform part)
    {
        Bounds lb = ModelUtil.LocalBounds(part, part);
        Bounds b = new Bounds(part.TransformPoint(lb.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(part.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        return b;
    }

    // Half the part's size along a world direction.
    static float Extent(Transform part, Vector3 dir)
    {
        Bounds lb = ModelUtil.LocalBounds(part, part);
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 w = part.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            float d = Vector3.Dot(w, dir);
            lo = Mathf.Min(lo, d);
            hi = Mathf.Max(hi, d);
        }
        return hi > lo ? (hi - lo) * 0.5f : 0.3f;
    }

    void UpdateItem()
    {
        if (!item) return;
        bool usable = (BedAmount >= 0.85f || !bed) && Holding != this;   // not while you've got hold of the locker
        if (item.enabled != usable)
        {
            item.enabled = usable;
            if (!usable) { InteractArrow a = item.GetComponent<InteractArrow>(); if (a) a.HideNow(); }
        }
    }

    bool Looking()
    {
        Vector3 o = cam.transform.position, f = cam.transform.forward;
        bool hitSomething = Physics.Raycast(o, f, out RaycastHit hit, reach, ~0, QueryTriggerInteraction.Ignore);
        if (hitSomething && hit.collider.transform.IsChildOf(transform)
            && !(zombie && hit.collider.transform.IsChildOf(zombie.transform))
            && !(item && hit.collider.transform.IsChildOf(item.transform))) return true;
        if (localBounds.size.sqrMagnitude <= 0f) return false;
        Vector3 lo = transform.InverseTransformPoint(o);
        Vector3 ld = transform.InverseTransformVector(f);
        if (!localBounds.IntersectRay(new Ray(lo, ld), out float d)) return false;
        float dist = Vector3.Distance(o, transform.TransformPoint(lo + ld.normalized * d));
        return dist <= reach && !(hitSomething && hit.distance < dist - 0.05f && !hit.collider.transform.IsChildOf(transform));
    }

    // ======================================================================
    // The body on the bed
    // ======================================================================

    // Lays the zombie on its back on the bed, stiff and still, and fixes it there so it slides with the bed.
    IEnumerator LayZombie()
    {
        yield return null;
        yield return null;   // let the zombie finish setting itself up
        if (!zombie || !bed) yield break;

        zombie.enabled = false;
        NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
        if (agent) agent.enabled = false;
        ZombieFootsteps steps = zombie.GetComponent<ZombieFootsteps>();
        if (steps) steps.enabled = false;
        laid = false;
        Animator anim = zombie.GetComponentInChildren<Animator>();
        if (anim)
        {
            if (!rootMotionSaved) { rootMotionWas = anim.applyRootMotion; rootMotionSaved = true; }
            anim.enabled = true;
            anim.applyRootMotion = false;   // the animation mustn't walk it off the bed
        }
        if (zombie.Body && zombie.Body.IsRagdoll) zombie.ResetToHome();   // back together and on its feet first
        zombie.enabled = false;
        if (agent) agent.enabled = false;

        // stand it up straight to measure it
        zombie.transform.SetParent(zombieParent, true);
        zombie.transform.rotation = Quaternion.identity;
        yield return null;   // one animated pose
        Transform hips = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
        float hipHeight = hips ? hips.position.y - zombie.transform.position.y : 0.9f * zombie.transform.lossyScale.y;

        // on its back along the bed, head towards the back of the locker (feet first) or the door
        Vector3 headDir = feetFirst ? -outWorld : outWorld;
        Vector3 hipsAt = (bodyPoint ? bodyPoint.position : BedTop() + Vector3.up * 0.13f * zombie.transform.lossyScale.y) + Vector3.up * bodyRaise;
        zombie.transform.SetPositionAndRotation(hipsAt - headDir * hipHeight, Quaternion.LookRotation(Vector3.up, headDir));
        zombie.transform.SetParent(bed, true);
        yield return null;   // the pose follows the new angle

        // dead still: the pose is frozen (no animation, no physics) and pinned to the bed every frame
        if (anim) anim.enabled = false;
        lyingPos = zombie.transform.localPosition;
        lyingRot = zombie.transform.localRotation;
        laid = true;
        woke = false;
    }

    // Keeps the body exactly in place on the bed, whatever else tries to move it.
    void LateUpdate()
    {
        if (Holding == this) Guide();
        if (!laid || woke || !zombie || zombie.transform.parent != bed) return;
        zombie.transform.localPosition = lyingPos;
        zombie.transform.localRotation = lyingRot;
    }

    // The middle of the bed's top surface (where it is right now).
    Vector3 BedTop()
    {
        bool any = false;
        Bounds b = new Bounds(bed.position, Vector3.zero);
        foreach (Renderer r in bed.GetComponentsInChildren<Renderer>())
        {
            if (zombie && r.transform.IsChildOf(zombie.transform)) continue;
            if (item && r.transform.IsChildOf(item.transform)) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return new Vector3(b.center.x, b.max.y, b.center.z);
    }

    IEnumerator Wake()
    {
        woke = true;
        laid = false;
        LetGo();   // hands off: run!
        yield return new WaitForSeconds(0.15f);
        if (!zombie || !zombie.Body) yield break;
        Transform zt = zombie.transform;
        zt.SetParent(zombieParent, true);

        // it rolls off the side of the bed onto the floor, clear of the bed (moved by hand, so it can't sink into it)
        Vector3 side = -Vector3.Cross(Vector3.up, -outWorld).normalized;   // your left, as you face the locker
        Vector3 headDir = zt.up;   // lying down, its up points to its head
        Vector3 startPos = zt.position;
        Quaternion startRot = zt.rotation;
        Bounds bedBox = WorldBox(bed);
        float clear = Vector3.Dot(bedBox.center - startPos, side) + Extent(bed, side) + 0.6f * Mathf.Max(0.5f, zt.lossyScale.y);
        Vector3 over = startPos + side * clear;
        float floorY = FloorBelow(over, startPos.y - 1f);
        Vector3 endPos = new Vector3(over.x, floorY + 0.14f * Mathf.Max(0.5f, zt.lossyScale.y), over.z);
        // roll its face towards the way it's falling, so it lands face down (and gets up from that)
        float roll = Vector3.Dot(zt.forward, Vector3.Cross(headDir, side)) > 0f ? 110f : -110f;
        Quaternion endRot = Quaternion.AngleAxis(roll, headDir) * startRot;
        if (Vector3.Dot(endRot * Vector3.forward, side) < 0f) endRot = Quaternion.AngleAxis(-roll, headDir) * startRot;

        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.55f);
            float e = t * t;   // tips over slowly, then drops
            zt.SetPositionAndRotation(Vector3.Lerp(startPos, endPos, e) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.2f,
                                      Quaternion.Slerp(startRot, endRot, e));
            yield return null;
        }
        if (latchShutSound) fx.PlayOneShot(latchShutSound, 0.4f * volume);   // a thud on the tiles
        GetUpFromFloor();
    }

    // Lying on the floor: stand its root up (keeping the body exactly where it is), go limp, then come round.
    void GetUpFromFloor()
    {
        Transform zt = zombie.transform;
        var bones = zombie.GetComponentsInChildren<Transform>(true);
        var pos = new Vector3[bones.Length];
        var rot = new Quaternion[bones.Length];
        for (int i = 0; i < bones.Length; i++) { pos[i] = bones[i].position; rot[i] = bones[i].rotation; }
        Vector3 head = zt.up;
        head.y = 0f;
        zt.rotation = Quaternion.LookRotation(head.sqrMagnitude > 0.0001f ? -head.normalized : Vector3.forward, Vector3.up);
        for (int i = 0; i < bones.Length; i++)
            if (bones[i] != zt) bones[i].SetPositionAndRotation(pos[i], rot[i]);

        Animator za = zombie.GetComponentInChildren<Animator>();
        if (za && rootMotionSaved) za.applyRootMotion = rootMotionWas;   // back to how it normally walks
        zombie.enabled = true;
        zombie.HangLimp(0f);       // limp on the floor...
        zombie.WakeUp(wakeDelay);  // ...then it comes round and gets up
    }

    // It slides itself out of the locker feet first along the bed, tips off the end onto the floor, and gets up.
    IEnumerator ClimbOut()
    {
        if (!zombie || !zombie.Body) yield break;
        woke = true;
        laid = false;
        Transform zt = zombie.transform;
        zt.SetParent(zombieParent, true);

        Vector3 headDir = zt.up;   // lying down, its up points to its head
        Vector3 feetDir = -headDir;
        feetDir.y = 0f;
        feetDir = feetDir.sqrMagnitude > 0.0001f ? feetDir.normalized : outWorld;
        Animator anim = zombie.GetComponentInChildren<Animator>();
        Transform hips = anim && anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
        Vector3 hipsPos = hips ? hips.position : zt.position + headDir * 0.9f;
        float scale = Mathf.Max(0.5f, zt.lossyScale.y);

        // slide out until its hips are past the end of the bed (or the doorway)
        Vector3 frontEnd = frontPoint + outWorld * (BedAmount * (bed ? outDistance : 0f));
        float slide = Mathf.Max(0f, Vector3.Dot(frontEnd - hipsPos, feetDir) + 0.25f * scale);
        Vector3 p0 = zt.position, p1 = p0 + feetDir * slide;
        if (rollLoop) fx.PlayOneShot(rollLoop, 0.5f * volume);
        float slideTime = Mathf.Clamp(slide / 0.9f, 0.6f, 2.5f);
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / slideTime);
            float jerk = Mathf.PerlinNoise(t * 9f, 0.3f) * 0.6f + 0.4f;   // dragging itself in jerks
            zt.position = Vector3.Lerp(p0, p1, Mathf.SmoothStep(0f, 1f, t) * jerk + t * (1f - jerk));
            yield return null;
        }
        zt.position = p1;

        // tips off the end, face down onto the floor
        Vector3 over = p1 + feetDir * 0.55f * scale;
        float floorY = FloorBelow(over, p1.y - 1f);
        Vector3 p2 = new Vector3(over.x, floorY + 0.14f * scale, over.z);
        Quaternion r1 = zt.rotation, r2 = Quaternion.AngleAxis(110f, headDir) * r1;
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.5f);
            float e = t * t;
            zt.SetPositionAndRotation(Vector3.Lerp(p1, p2, e) + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.12f, Quaternion.Slerp(r1, r2, e));
            yield return null;
        }
        if (latchShutSound) fx.PlayOneShot(latchShutSound, 0.4f * volume);   // a thud on the tiles
        GetUpFromFloor();
    }

    // The floor's height under a point (not the bed, the door or the body).
    float FloorBelow(Vector3 at, float fallback)
    {
        float best = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(at + Vector3.up * 0.5f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || (zombie && t.IsChildOf(zombie.transform)) || h.rigidbody && !h.rigidbody.isKinematic) continue;
            if (h.point.y > best) best = h.point.y;
        }
        return best > float.MinValue ? best : fallback;
    }

    // ======================================================================
    // Player died: shut, and laid out again
    // ======================================================================

    void ResetLocker()
    {
        StopAllCoroutines();
        if (Holding == this) LetGo();
        Openness = 0f;
        Apply();
        woke = false;
        escapeAt = -1f;
        if (zombie) StartCoroutine(LayZombie());
        UpdateItem();
    }

    // ======================================================================
    // Scene view helpers
    // ======================================================================

    void OnDrawGizmosSelected()
    {
        if (Application.isPlaying) return;   // shows the shut layout
        Vector3 o = OutWorld();
        if (door)
        {
            Gizmos.color = new Color(1f, 0.55f, 0.1f);
            Hinge(o, out Vector3 p, out Vector3 a);
            float len = hingeSide == HingeSide.Left || hingeSide == HingeSide.Right ? Extent(door, Vector3.up) : Extent(door, a);
            Gizmos.DrawLine(p - a * len, p + a * len);
            Gizmos.DrawWireSphere(p, 0.04f);
        }
        if (bed)
        {
            Gizmos.color = Color.yellow;
            Vector3 from = WorldBox(bed).center;
            Gizmos.DrawLine(from, from + o * outDistance);
            Gizmos.DrawWireSphere(from + o * outDistance, 0.05f);
        }
    }
}
