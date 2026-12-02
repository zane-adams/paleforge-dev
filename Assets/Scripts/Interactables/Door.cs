using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

// A swinging door on a "rubber band". Put this on the door (the leaf, or a parent holding its meshes).
// The player pushes it open by walking into it; the moment they stop touching it, an elastic pull
// snaps it back shut. It measures itself from its meshes and builds its own upright hinge at runtime,
// so the model's pivot, axes and import rotation don't matter.
// Locked: it won't move for the player or enemies. Press E on it to try it (see DoorLock.cs).
// Double doors: tick "Is Double Door" on BOTH halves (same parent, side by side). They lock and unlock together.
public class Door : MonoBehaviour
{
    public enum HingeSide { Left, Right }

    [Header("Hinge")]
    [Tooltip("Which edge the hinge is on. Select the door: the yellow line shows it. Flip if wrong.")]
    public HingeSide hingeSide = HingeSide.Left;

    [Header("Swing")]
    [Tooltip("Hard stop. The door bounces off this.")]
    public float maxSwing = 110f;
    [Range(0f, 1f)] public float bounce = 0.35f;
    [Tooltip("Initial swing speed (degrees/sec) when the player first runs into it.")]
    public float pushSpeed = 220f;
    [Tooltip("While you push, the door's edge moves this much faster than you, so it stays just ahead.")]
    public float pushFollow = 1.15f;
    [Tooltip("How close the player must be to the door to count as touching it.")]
    public float contactPadding = 0.12f;

    [Header("Rubber Band")]
    [Tooltip("How hard it pulls back shut. Higher = snappier.")]
    public float bandStiffness = 30f;
    [Tooltip("Resistance while swinging. Lower = more wobble.")]
    public float bandDamping = 5f;
    [Tooltip("Holds open (no pull) while the creature is this close, so it never slams into it.")]
    public float creatureClearRadius = 0.6f;

    [Header("Blast")]
    [Tooltip("Swing speed when the creature blasts it.")]
    public float blastSpeed = 1200f;
    [Tooltip("Off: a blasted door stays open (or drifts shut, below). On: the rubber band snaps it back right away.")]
    public bool bandAfterBlast = false;
    public float blastOpenAngle = 100f;
    [Tooltip("After a blast, wait a while, then slowly drift shut.")]
    public bool driftShutAfterBlast = true;
    [Tooltip("Seconds a blasted door hangs open before it starts drifting shut.")]
    public float blastStayOpenTime = 4f;
    [Tooltip("Pull while drifting shut. Much lower than Band Stiffness for a slow, heavy creak.")]
    public float driftStiffness = 3f;
    public float driftDamping = 3f;

    [Header("Double Door")]
    [Tooltip("Tick on BOTH halves of a double door (same parent, side by side). Otherwise this door never pairs with a neighbour, so locking it won't affect any other door.")]
    public bool isDoubleDoor = false;

    [Header("Lock")]
    [Tooltip("Locked doors don't open for the player or enemies. Press E on one to try it.")]
    public bool locked = false;
    [Tooltip("The item that unlocks it (from the Item Pickups in the scene). None = it can't be unlocked with an item " +
             "(call Unlock() from a script, e.g. for the cell doors).")]
    [KeyItem] public string keyItem = "";
    [Tooltip("Take the key out of the inventory after using it.")]
    public bool useUpKey = false;
    [Tooltip("Optional: where the lock / handle is, for the close-up. Empty = worked out from the door.")]
    public Transform lockPoint;
    [Tooltip("How far the lock arrow sits out from the door, towards the player (metres).")]
    public float lockArrowOut = 0.18f;
    [Tooltip("Tick if the key goes into the lock the wrong way round (handle first) in the unlock close-up.")]
    public bool flipKeyModel = false;
    [Tooltip("Extra turn of the key in the unlock close-up (degrees). Z spins it round the way it goes in.")]
    public Vector3 keyRotation = new Vector3(180f, 0f, 90f);
    [Tooltip("Played when the player tries the locked door (empty = a built-in rattle).")]
    public AudioClip lockedSound;
    [Tooltip("Played when it's unlocked (empty = a built-in clunk).")]
    public AudioClip unlockSound;

    [Header("Sound")]
    public AudioClip openSound;
    public AudioClip blastSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float volume = 1f;

    public static readonly List<Door> All = new List<Door>();

    /// <summary>Open enough to walk through (or blasted open).</summary>
    public bool IsOpen => blastedOpen || Mathf.Abs(angle) > 15f;
    /// <summary>Bottom centre of the closed doorway.</summary>
    public Vector3 Center { get; private set; }
    public Vector3 Forward { get; private set; }
    public Vector3 Right { get; private set; }
    public float Width { get; private set; }
    /// <summary>World height of the top of the doorway.</summary>
    public float TopY { get; private set; }

    /// <summary>
    /// Does this agent's route actually go through this doorway within the next 'ahead' metres?
    /// (So enemies only open doors they mean to walk through, not every door they pass.)
    /// </summary>
    public bool OnPathOf(NavMeshAgent a, float ahead = 3f)
    {
        if (!a || !a.isActiveAndEnabled) return false;
        Vector3 half = Right * (Width * 0.5f);
        Vector2 d0 = new Vector2(Center.x - half.x, Center.z - half.z);
        Vector2 d1 = new Vector2(Center.x + half.x, Center.z + half.z);
        Vector3 pos = a.transform.position;
        Vector2 p2 = new Vector2(pos.x, pos.z);

        // heading at the doorway right now: lined up with it, and moving across it (not along the wall)
        Vector3 v = a.desiredVelocity; v.y = 0f;
        if (v.sqrMagnitude < 0.0004f) v = a.velocity;
        v.y = 0f;
        if (v.sqrMagnitude > 0.0004f)
        {
            Vector3 off = pos - Center; off.y = 0f;
            float across = Mathf.Abs(Vector3.Dot(off, Right));
            float along = Vector3.Dot(off, Forward);
            float into = Vector3.Dot(v.normalized, Forward);
            if (across < Width * 0.5f + 0.7f && Mathf.Abs(along) < ahead
                && Mathf.Abs(into) > 0.35f && Mathf.Sign(into) != Mathf.Sign(along == 0f ? -into : along))
                return true;

            Vector3 tip = pos + v.normalized * ahead;
            if (SegmentsCross(p2, new Vector2(tip.x, tip.z), d0, d1)) return true;
        }

        // or its route goes through it
        if (!a.isOnNavMesh || !a.hasPath) return false;
        Vector3[] corners = a.path.corners;
        Vector3 from = pos;
        float left = ahead;
        for (int i = 0; i < corners.Length && left > 0f; i++)
        {
            Vector3 to = corners[i];
            Vector3 seg = to - from; seg.y = 0f;
            float len = seg.magnitude;
            if (len < 0.001f) continue;
            if (len > left) { to = from + seg / len * left; len = left; }
            if (SegmentsCross(new Vector2(from.x, from.z), new Vector2(to.x, to.z), d0, d1)) return true;
            left -= len;
            from = to;
        }

        // a route that stops dead at the door (the doorway isn't open on the NavMesh): its goal is on the far side
        if (a.pathStatus == NavMeshPathStatus.PathPartial)
        {
            Vector3 end = corners.Length > 0 ? corners[corners.Length - 1] : pos;
            Vector3 goal = a.destination;
            float endSide = Vector3.Dot(end - Center, Forward), goalSide = Vector3.Dot(goal - Center, Forward);
            Vector3 endFlat = end - Center; endFlat.y = 0f;
            if (Mathf.Sign(endSide) != Mathf.Sign(goalSide) && endFlat.magnitude < Width + 1f
                && (pos - end).magnitude < ahead) return true;
        }
        return false;
    }

    // A route that stops short at a shut (unlocked) door: the door is all that's in the way.
    public static bool ClosedDoorAtEnd(NavMeshPath path)
    {
        if (path == null || path.corners.Length == 0) return false;
        Vector3 end = path.corners[path.corners.Length - 1];
        foreach (Door d in All)
        {
            if (!d || d.IsOpen || d.Locked) continue;
            Vector3 off = end - d.Center; off.y = 0f;
            if (Mathf.Abs(Vector3.Dot(off, d.Right)) < d.Width * 0.5f + 0.6f && Mathf.Abs(Vector3.Dot(off, d.Forward)) < 1.2f)
                return true;
        }
        return false;
    }

    static bool SegmentsCross(Vector2 p1, Vector2 p2, Vector2 q1, Vector2 q2)
    {
        float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        Vector2 r = p2 - p1, s = q2 - q1;
        float den = Cross(r, s);
        if (Mathf.Abs(den) < 1e-6f) return false;   // parallel: walking along the door, not through it
        float t = Cross(q1 - p1, s) / den;
        float u = Cross(q1 - p1, r) / den;
        return t >= 0f && t <= 1f && u >= -0.05f && u <= 1.05f;
    }

    private Transform hinge;
    private Quaternion hingeBaseRotation;
    private Vector3 leafDirLocal;      // hinge -> free edge, in hinge space
    private float angle, angularVelocity;
    private bool blastedOpen;
    private bool drifting;
    private bool openSoundArmed = true;   // plays the open sound once per opening
    private float blastTimer;

    private Collider[] colliders;
    private Transform originalParent;
    private readonly List<Door> partners = new List<Door>();
    private float rattle;
    private NavMeshObstacle blocker;
    private InteractArrow lockArrow;           // the arrow billboard on the lock
    private static int lockLookFrame = -10;
    private int aimedFrame = -10;              // last frame the player was looking at this door
    /// <summary>True while the player is looking right at a locked door's lock (lights up the centre dot).</summary>
    public static bool LockLookedAt
    {
        get { int d = Time.frameCount - lockLookFrame; return d >= 0 && d <= 1; }
    }

    // statics keep their values between Play sessions (no domain reload), so clear them each time
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        lockLookFrame = -10;
        All.Clear();
    }

    public bool Locked => locked;
    /// <summary>The key for this door (or its other half).</summary>
    public string KeyItem
    {
        get
        {
            if (!string.IsNullOrEmpty(keyItem)) return keyItem;
            foreach (Door d in partners) if (d && !string.IsNullOrEmpty(d.keyItem)) return d.keyItem;
            return "";
        }
    }
    private Transform player;
    private CharacterController playerController;
    private PlayerMotor playerMotor;
    private InputManager playerInput;
    private Camera playerCam;
    private NavMeshAgent[] agents;

    void Reset()
    {
        // keep the door out of the NavMesh bake so the doorway stays walkable
        NavMeshModifier mod = GetComponent<NavMeshModifier>();
        if (!mod) mod = gameObject.AddComponent<NavMeshModifier>();
        mod.ignoreFromBuild = true;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Awake()
    {
        if (!Measure(out Vector3 center, out Vector3 right, out Vector3 forward,
                     out float width, out float topY, out Vector3 hingePos))
        {
            Debug.LogWarning($"Door '{name}' has no meshes or colliders to measure.", this);
            enabled = false;
            return;
        }

        Center = center;
        Right = right;
        Forward = forward;
        Width = width;
        TopY = topY;

        originalParent = transform.parent;
        hinge = new GameObject(name + " Hinge").transform;
        hinge.SetPositionAndRotation(hingePos, Quaternion.LookRotation(forward, Vector3.up));
        hinge.SetParent(transform.parent, true);
        transform.SetParent(hinge, true);
        hingeBaseRotation = hinge.localRotation;

        Vector3 leafDir = hingeSide == HingeSide.Left ? right : -right;
        leafDirLocal = hinge.InverseTransformDirection(leafDir);

        colliders = GetComponentsInChildren<Collider>();
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            playerController = p.GetComponent<CharacterController>();
            playerMotor = p.GetComponent<PlayerMotor>();
            playerInput = p.GetComponent<InputManager>();
            PlayerLook look = p.GetComponent<PlayerLook>();
            playerCam = look && look.cam ? look.cam : Camera.main;
        }
        agents = FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);

        // a double door: another double door under the same parent, right next to this one.
        // Only doors with "Is Double Door" ticked ever pair up.
        partners.Clear();
        if (originalParent && isDoubleDoor)
            foreach (Door d in All)
                if (d && d != this && d.isDoubleDoor && d.originalParent == originalParent && d.hinge
                    && FlatDistance(d.Center, Center) < (d.Width + Width) * 0.75f + 0.3f) partners.Add(d);
        foreach (Door d in partners) if (d.locked) locked = true;   // either half locked = both locked
        ApplyLock();
    }

    // ---------------- locking ----------------

    public void Unlock() { foreach (Door d in Group()) d.SetLocked(false); }
    public void Lock() { foreach (Door d in Group()) d.SetLocked(true); }

    List<Door> Group()
    {
        var g = new List<Door> { this };
        foreach (Door d in partners) if (d) g.Add(d);
        return g;
    }

    void SetLocked(bool value)
    {
        locked = value;
        ApplyLock();
        MapDoor md = FindMapDoor();
        if (md) md.locked = value;   // updates the map (only shows once the player has seen the door)
    }

    // Can be pressed on while locked; blocks enemy paths while locked.
    void ApplyLock()
    {
        if (locked && colliders != null)
            foreach (Collider c in colliders)
                if (c && !c.isTrigger && !c.GetComponent<DoorInteract>()) c.gameObject.AddComponent<DoorInteract>().door = this;

        if (locked && !blocker && hinge)
        {
            // a NavMesh hole in the doorway, so enemies path around instead of walking into it
            var go = new GameObject(name + " Lock Blocker");
            go.transform.SetParent(originalParent, false);
            float h = Mathf.Max(0.5f, TopY - Center.y);
            go.transform.SetPositionAndRotation(Center + Vector3.up * h * 0.5f, Quaternion.LookRotation(Forward, Vector3.up));
            blocker = go.AddComponent<NavMeshObstacle>();
            blocker.shape = NavMeshObstacleShape.Box;
            blocker.size = new Vector3(Width, h, 0.3f);
            blocker.carving = true;
        }
        if (blocker) blocker.enabled = locked;
    }

    // The player pressed E on it.
    public void Inspect()
    {
        if (locked) DoorLockView.Show(this);
    }

    // Locked doors listen for E themselves (so it works whatever layer the door is on,
    // and when a frame or parent collider is in the way of the normal interact ray).
    void CheckInspect()
    {
        if (!playerInput || !playerInput.enabled || !playerInput.onFoot.enabled || GameMenu.Open || !playerCam) return;
        if (!playerInput.onFoot.Interact.WasPressedThisFrame()) return;

        Vector3 o = playerCam.transform.position, f = playerCam.transform.forward;
        if (FlatDistance(o, Center) > Width + 2.5f) return;

        bool aimed = AimedAt(3f);
        if (!aimed)
        {
            // nothing solid hit: still counts if you're close and looking at the doorway
            Vector3 to = Center + Vector3.up * 1f - o;
            aimed = to.magnitude < 2.2f && Vector3.Angle(f, to) < 25f;
        }
        if (aimed) Inspect();
    }

    // Is the middle of the screen on this door (either half of a double door, or its frame)?
    bool AimedAt(float range)
    {
        if (!playerCam) return false;
        Vector3 o = playerCam.transform.position, f = playerCam.transform.forward;
        if (FlatDistance(o, Center) > Width + range) return false;
        if (!Physics.Raycast(o, f, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore)) return false;
        Transform t = hit.collider.transform;
        if (t.IsChildOf(hinge)) return true;
        foreach (Door d in partners) if (d && d.hinge && t.IsChildOf(d.hinge)) return true;
        // something else under the same parent (a frame): only if the hit is right in the doorway opening
        return originalParent && t.IsChildOf(originalParent) && InDoorway(hit.point);
    }

    bool InDoorway(Vector3 p)
    {
        Vector3 d = p - Center;
        float across = Mathf.Abs(Vector3.Dot(d, Right));
        float through = Mathf.Abs(Vector3.Dot(d, Forward));
        float half = Width * 0.5f;
        foreach (Door o in partners) if (o) half = Mathf.Max(half, Mathf.Abs(Vector3.Dot(o.Center - Center, Right)) + o.Width * 0.5f);
        return across <= half + 0.15f && through <= 0.35f && p.y >= Center.y - 0.1f && p.y <= TopY + 0.2f;
    }

    // Where the lock / handle is.
    Vector3 LockPosition()
    {
        Vector3 leaf = hingeSide == HingeSide.Left ? Right : -Right;   // hinge -> handle edge
        return lockPoint ? lockPoint.position : hinge.position + leaf * Mathf.Max(0.1f, Width - 0.12f) + Vector3.up * 1f;
    }

    // The lock, and the direction straight out of the door towards the viewer (for the key going in).
    public void LockSpot(Vector3 viewer, out Vector3 lockPos, out Vector3 outward)
    {
        lockPos = LockPosition();
        outward = Forward * (Vector3.Dot(viewer - Center, Forward) >= 0f ? 1f : -1f);
    }

    // A double door shows one arrow, on the half that comes first.
    bool ShowsMarker()
    {
        foreach (Door d in partners) if (d && d.GetInstanceID() < GetInstanceID()) return false;
        return true;
    }

    static bool Recent(int frame) { int d = Time.frameCount - frame; return d >= 0 && d <= 1; }

    // Looking at a locked door lights up the centre dot, and then the arrow shows on its lock.
    void UpdateLockMarker()
    {
        if (locked && !GameMenu.Open && AimedAt(2.6f))
        {
            aimedFrame = Time.frameCount;
            lockLookFrame = Time.frameCount;   // the centre dot
            if (!lockArrow) AimDot.Ensure();
        }
        bool show = locked && ShowsMarker();
        if (show && !lockArrow)
        {
            var go = new GameObject(name + " Lock Marker");
            go.transform.position = LockPosition();
            go.transform.SetParent(transform, true);
            lockArrow = go.AddComponent<InteractArrow>();
            lockArrow.offset = new Vector3(0f, 0.08f, 0f);
            lockArrow.size = 0.12f;
            AimDot.Ensure();
        }
        if (!lockArrow) return;
        bool active = show && !GameMenu.Open;   // gone during the close-up and menus
        if (lockArrow.gameObject.activeSelf != active) lockArrow.gameObject.SetActive(active);
        if (!active || !playerCam) return;

        // out in front of the door on the player's side, so it isn't buried in it
        Vector3 side = Forward * (Vector3.Dot(playerCam.transform.position - Center, Forward) >= 0f ? 1f : -1f);
        lockArrow.transform.position = LockPosition() + side * lockArrowOut;

        // shown while the player looks at either half
        bool looking = Recent(aimedFrame);
        foreach (Door d in partners) if (d && Recent(d.aimedFrame)) looking = true;
        lockArrow.visible = looking;
    }

    public bool Fits(InventoryItem item)
    {
        string key = KeyItem;
        return item != null && !string.IsNullOrEmpty(key) && (item.id == key || item.displayName == key);
    }

    public void SetRattle(float degrees) => rattle = degrees;

    // Where the camera goes for the close-up of the lock: an angled view from the player's side.
    public void LockView(Vector3 viewer, out Vector3 camPos, out Quaternion camRot)
    {
        Vector3 leaf = hingeSide == HingeSide.Left ? Right : -Right;   // hinge -> handle edge
        Vector3 lockPos = LockPosition();
        Vector3 side = Forward * (Vector3.Dot(viewer - Center, Forward) >= 0f ? 1f : -1f);
        camPos = lockPos + side * 0.55f - leaf * 0.28f + Vector3.up * 0.12f;
        camRot = Quaternion.LookRotation(lockPos - camPos, Vector3.up);
    }

    // Puts the door (both halves of a double door) on the map, showing whether it's locked.
    public void AddToMap()
    {
        MapDoor md = FindMapDoor();
        if (!md) md = gameObject.AddComponent<MapDoor>();
        List<Door> g = Group();
        Vector3 mid = Vector3.zero;
        float width = 0f;
        foreach (Door d in g) { mid += d.Center; width += d.Width; }
        mid /= g.Count;
        md.SetShape(mid + Vector3.up, Right, width);
        md.SetLocked(locked);
    }

    MapDoor FindMapDoor()
    {
        foreach (Door d in Group())
        {
            MapDoor md = d.GetComponent<MapDoor>();
            if (md) return md;
        }
        return null;
    }

    // First contact: a kick away from the pusher. pushDirection = the way they face/move.
    public void Open(Vector3 pushDirection, float strength = 1f)
    {
        if (IsOpen || locked) return;
        Kick(pushDirection, pushSpeed * strength);
    }

    // Violent open: slams to the stop and bounces.
    public void Blast(Vector3 pushDirection)
    {
        if (locked) return;
        Kick(pushDirection, blastSpeed);
        blastedOpen = !bandAfterBlast;
        blastTimer = 0f;
        if (blastSound) AudioSource.PlayClipAtPoint(blastSound, Center, volume);
    }

    // Snap shut (used on respawn).
    public void ResetClosed()
    {
        angle = angularVelocity = 0f;
        blastedOpen = false;
        drifting = false;
        openSoundArmed = true;
        if (hinge) hinge.localRotation = hingeBaseRotation;
    }

    void Kick(Vector3 pushDirection, float speed)
    {
        pushDirection.y = 0f;
        if (pushDirection.sqrMagnitude < 0.0001f) pushDirection = Forward;
        angularVelocity = SignToward(pushDirection) * speed;
        drifting = false;
    }

    // +1 or -1: which way the angle must change to move the free edge along 'direction'.
    float SignToward(Vector3 direction)
    {
        Vector3 leafNow = hinge.TransformDirection(leafDirLocal);
        Vector3 edgeMotion = Vector3.Cross(Vector3.up, leafNow);
        return Vector3.Dot(edgeMotion, direction) >= 0f ? 1f : -1f;
    }

    void Update()
    {
        if (!hinge) return;
        if (locked) CheckInspect();
        UpdateLockMarker();
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        bool playerTouching = PlayerTouching(out Vector3 awayFromPlayer, out Vector3 contact);
        bool creatureNear = CreatureNear();

        if (blastedOpen)
        {
            // hangs open at the blast angle for a while...
            float target = Mathf.Sign(angle == 0f ? 1f : angle) * blastOpenAngle;
            angularVelocity += ((target - angle) * 40f - angularVelocity * 9f) * dt;

            // ...then lets go and drifts shut (once the creature has moved on)
            blastTimer += dt;
            if (driftShutAfterBlast && blastTimer >= blastStayOpenTime && !creatureNear)
            {
                blastedOpen = false;
                drifting = true;
            }
        }
        else if (playerTouching && !locked)
        {
            // the door moves exactly as fast as the player pushes it: ease forward to creep it open,
            // stop and it stays where it is, back off and the rubber band takes over
            float sign = SignToward(awayFromPlayer);
            Vector3 push = playerMotor ? playerMotor.DesiredVelocity
                         : (playerController ? playerController.velocity : Vector3.zero);
            push.y = 0f;

            float into = Mathf.Max(0f, Vector3.Dot(push, awayFromPlayer));          // m/s into the door
            float lever = Mathf.Max(FlatDistance(contact, hinge.position), 0.3f);  // distance from hinge
            float follow = into / lever * Mathf.Rad2Deg * pushFollow;               // edge speed -> degrees/sec

            float along = angularVelocity * sign; // current speed away from the player
            if (along < follow) angularVelocity = sign * follow;
            if (angularVelocity * sign < 0f) angularVelocity = 0f; // never swing back into them
        }
        else if (creatureNear && !locked && (Mathf.Abs(angle) > 2f || Mathf.Abs(angularVelocity) > 1f))
        {
            // the creature is passing through: hold it wide open so it never swings into it
            float dir = Mathf.Abs(angle) > 2f ? Mathf.Sign(angle) : Mathf.Sign(angularVelocity);
            angularVelocity += ((dir * 85f - angle) * 20f - angularVelocity * 6f) * dt;
        }
        else
        {
            // rubber band: pull harder the further it's open (gently if drifting after a blast)
            float k = drifting ? driftStiffness : bandStiffness;
            float c = drifting ? driftDamping : bandDamping;
            angularVelocity += (-angle * k - angularVelocity * c) * dt;
        }

        float before = angle;
        angle += angularVelocity * dt;

        // play the open sound once when the door starts swinging open (not for blasts, they have their own sound)
        if (openSoundArmed && Mathf.Abs(angle) > 4f)
        {
            openSoundArmed = false;
            if (openSound && !blastedOpen)
                AudioSource.PlayClipAtPoint(openSound, Center, volume);
        }
        else if (!openSoundArmed && Mathf.Abs(angle) < 1f)
        {
            openSoundArmed = true;   // door is shut again, ready for next time
        }

        if (Mathf.Abs(angle) > maxSwing)
        {
            angle = Mathf.Sign(angle) * maxSwing;
            angularVelocity = -angularVelocity * bounce;
        }

        // the frame stops it when snapping shut: no swinging through to the other side
        if (!blastedOpen && before != 0f && Mathf.Sign(before) != Mathf.Sign(angle) && !playerTouching)
        {
            angle = 0f;
            if (Mathf.Abs(angularVelocity) > 60f && closeSound)
                AudioSource.PlayClipAtPoint(closeSound, Center, volume * Mathf.Clamp01(Mathf.Abs(angularVelocity) / 300f));
            angularVelocity = 0f;
        }

        if (Mathf.Abs(angle) < 0.05f && Mathf.Abs(angularVelocity) < 0.5f)
        {
            angle = 0f;
            angularVelocity = 0f;
        }
        if (angle == 0f) drifting = false;

        hinge.localRotation = hingeBaseRotation * Quaternion.Euler(0f, angle + rattle, 0f);
    }

    // Is the player's capsule touching the door? Also returns the direction to push the door
    // (away from them) and where they're touching it.
    bool PlayerTouching(out Vector3 awayFromPlayer, out Vector3 contact)
    {
        awayFromPlayer = Vector3.zero;
        contact = Vector3.zero;
        if (!player || colliders == null) return false;

        float radius = playerController ? playerController.radius : 0.4f;
        Vector3 p = playerController ? player.TransformPoint(playerController.center) : player.position + Vector3.up;

        foreach (Collider c in colliders)
        {
            if (!c || !c.enabled || c.isTrigger) continue;
            Vector3 closest = (c is MeshCollider mc && !mc.convex) ? c.bounds.ClosestPoint(p) : c.ClosestPoint(p);

            Vector3 d = closest - p;
            d.y = 0f;
            if (d.magnitude <= radius + contactPadding)
            {
                contact = closest;
                // push the door away from the side the player is on
                Vector3 normal = hinge.forward;
                float side = Vector3.Dot(p - hinge.position, normal) >= 0f ? 1f : -1f;
                awayFromPlayer = -side * normal;
                return true;
            }
        }
        return false;
    }

    // Everything that walks on the NavMesh, looked up again every second (shared by all doors), so enemies
    // that appear later (like the Enforcer in an ambush) count too.
    static NavMeshAgent[] liveAgents = new NavMeshAgent[0];
    static bool[] liveIsBig = new bool[0];
    static float nextAgentScan = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetAgentScan() { liveAgents = new NavMeshAgent[0]; liveIsBig = new bool[0]; nextAgentScan = -1f; }

    static void ScanAgents()
    {
        if (Time.time < nextAgentScan) return;
        nextAgentScan = Time.time + 1f;
        liveAgents = FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);
        liveIsBig = new bool[liveAgents.Length];
        for (int i = 0; i < liveAgents.Length; i++) liveIsBig[i] = liveAgents[i].GetComponent<CreatureAI>();
    }

    bool CreatureNear()
    {
        ScanAgents();
        float reach = Width + creatureClearRadius;
        for (int i = 0; i < liveAgents.Length; i++)
        {
            NavMeshAgent a = liveAgents[i];
            if (!a || !a.isActiveAndEnabled) continue;
            // the big one gets the door held open from further away, so it's wide before he reaches it
            if (FlatDistance(a.transform.position, Center) < reach + (liveIsBig[i] ? 1.2f : 0f)) return true;
        }
        return false;
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // Works out the door's width, thickness and height from its meshes in world space.
    bool Measure(out Vector3 center, out Vector3 right, out Vector3 forward,
                 out float width, out float topY, out Vector3 hingePos)
    {
        center = right = forward = hingePos = Vector3.zero;
        width = topY = 0f;

        // the transform axis closest to vertical is "up"; the other two are candidates
        Vector3[] axes = { transform.right, transform.up, transform.forward };
        int upIndex = 0;
        for (int i = 1; i < 3; i++)
            if (Mathf.Abs(axes[i].y) > Mathf.Abs(axes[upIndex].y)) upIndex = i;

        Vector3 a = Flat(axes[(upIndex + 1) % 3]);
        Vector3 b = Flat(axes[(upIndex + 2) % 3]);
        b = Flat(b - Vector3.Dot(b, a) * a);
        if (a == Vector3.zero || b == Vector3.zero) return false;

        float minA = float.MaxValue, maxA = float.MinValue;
        float minB = float.MaxValue, maxB = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        bool any = false;

        void Add(Vector3 w)
        {
            float pa = Vector3.Dot(w, a), pb = Vector3.Dot(w, b);
            minA = Mathf.Min(minA, pa); maxA = Mathf.Max(maxA, pa);
            minB = Mathf.Min(minB, pb); maxB = Mathf.Max(maxB, pb);
            minY = Mathf.Min(minY, w.y); maxY = Mathf.Max(maxY, w.y);
            any = true;
        }

        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            Bounds lb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3(
                    (i & 1) == 0 ? lb.min.x : lb.max.x,
                    (i & 2) == 0 ? lb.min.y : lb.max.y,
                    (i & 4) == 0 ? lb.min.z : lb.max.z);
                Add(mf.transform.TransformPoint(c));
            }
        }

        if (!any)
        {
            foreach (Collider col in GetComponentsInChildren<Collider>())
            {
                Bounds wb = col.bounds;
                Add(wb.min);
                Add(wb.max);
            }
        }
        if (!any) return false;

        // the longer horizontal side is the width, the shorter is the thickness
        bool aIsWidth = (maxA - minA) >= (maxB - minB);
        right = aIsWidth ? a : b;
        forward = aIsWidth ? b : a;
        float minR = aIsWidth ? minA : minB, maxR = aIsWidth ? maxA : maxB;
        float minF = aIsWidth ? minB : minA, maxF = aIsWidth ? maxB : maxA;

        width = maxR - minR;
        topY = maxY;
        float midF = (minF + maxF) * 0.5f;
        center = right * ((minR + maxR) * 0.5f) + forward * midF + Vector3.up * minY;
        hingePos = right * (hingeSide == HingeSide.Left ? minR : maxR) + forward * midF + Vector3.up * minY;
        return true;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
    }

    void OnDrawGizmosSelected()
    {
        Vector3 c, r, f, h;
        float w, top;

        if (Application.isPlaying && hinge)
        {
            c = Center; r = Right; f = Forward; w = Width; top = TopY;
            h = hinge.position;
        }
        else if (!Measure(out c, out r, out f, out w, out top, out h)) return;

        // doorway outline (cyan) and hinge (yellow)
        Vector3 bl = c - r * (w * 0.5f), br = c + r * (w * 0.5f);
        Vector3 up = Vector3.up * (top - c.y);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(bl, bl + up);
        Gizmos.DrawLine(br, br + up);
        Gizmos.DrawLine(bl + up, br + up);
        Gizmos.DrawLine(c, c + f * 0.5f);

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(h, h + up);
        Gizmos.DrawSphere(h, 0.06f);
    }
}