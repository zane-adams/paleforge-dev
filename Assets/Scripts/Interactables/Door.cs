using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

// A swinging door on a "rubber band". Put this on the door (the leaf, or a parent holding its meshes).
// The player pushes it open by walking into it; the moment they stop touching it, an elastic pull
// snaps it back shut. It measures itself from its meshes and builds its own upright hinge at runtime,
// so the model's pivot, axes and import rotation don't matter.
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

    [Header("Lock")]
    [Tooltip("Locked: the player and zombies can't push it open. A Keypad pointed at this door locks it " +
             "automatically and unlocks it when the right code is entered.")]
    public bool locked = false;
    [Tooltip("The creature can still smash a locked door open while chasing you (it breaks the lock).")]
    public bool creatureBreaksLock = true;
    [Tooltip("Shown at the bottom of the screen when the player walks into it while it's locked. Empty = nothing.")]
    public string lockedMessage = "It's locked.";
    [Tooltip("Rattle / thunk when the player walks into it while it's locked.")]
    public AudioClip lockedSound;
    [Tooltip("How far it swings when a Keypad opens it and holds it open (degrees).")]
    public float heldOpenAngle = 95f;

    [Header("Sound")]
    public AudioClip openSound;
    public AudioClip blastSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float volume = 1f;

    public static readonly List<Door> All = new List<Door>();

    /// <summary>Open enough to walk through (or blasted open).</summary>
    public bool IsOpen => blastedOpen || heldOpen || Mathf.Abs(angle) > 15f;
    /// <summary>Opened by a Keypad and staying open (no rubber band).</summary>
    public bool IsHeldOpen => heldOpen;
    /// <summary>Bottom centre of the closed doorway.</summary>
    public Vector3 Center { get; private set; }
    public Vector3 Forward { get; private set; }
    public Vector3 Right { get; private set; }
    public float Width { get; private set; }
    /// <summary>World height of the top of the doorway.</summary>
    public float TopY { get; private set; }

    private Transform hinge;
    private Quaternion hingeBaseRotation;
    private Vector3 leafDirLocal;      // hinge -> free edge, in hinge space
    private float angle, angularVelocity;
    private bool blastedOpen;
    private bool heldOpen;
    private bool drifting;
    private float blastTimer;
    private bool wasTouchingLocked;
    private float nextLockedFeedback;

    private Collider[] colliders;
    private Transform player;
    private CharacterController playerController;
    private PlayerMotor playerMotor;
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
        }
        agents = FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None);
    }

    // First contact: a kick away from the pusher. pushDirection = the way they face/move.
    public void Open(Vector3 pushDirection, float strength = 1f)
    {
        if (IsOpen || locked) return;
        Kick(pushDirection, pushSpeed * strength);
        if (openSound) AudioSource.PlayClipAtPoint(openSound, Center, volume);
    }

    // Violent open: slams to the stop and bounces.
    public void Blast(Vector3 pushDirection)
    {
        if (locked)
        {
            if (!creatureBreaksLock) return;
            locked = false; // smashed through the lock
        }
        Kick(pushDirection, blastSpeed);
        blastedOpen = !bandAfterBlast;
        blastTimer = 0f;
        if (blastSound) AudioSource.PlayClipAtPoint(blastSound, Center, volume);
    }

    public void Lock() => locked = true;
    public void Unlock() => locked = false;

    // Unlock, swing wide open away from 'pushDirection', and stay open (used by Keypad).
    public void OpenAndHold(Vector3 pushDirection)
    {
        locked = false;
        bool wasOpen = IsOpen;
        heldOpen = true;
        if (Mathf.Abs(angle) < 2f) Kick(pushDirection, pushSpeed);
        if (!wasOpen && openSound) AudioSource.PlayClipAtPoint(openSound, Center, volume);
    }

    // Let a held-open door go: the rubber band swings it shut again.
    public void ReleaseHold() => heldOpen = false;

    // Snap shut (used on respawn).
    public void ResetClosed()
    {
        angle = angularVelocity = 0f;
        blastedOpen = false;
        heldOpen = false;
        drifting = false;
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
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        bool playerTouching = PlayerTouching(out Vector3 awayFromPlayer, out Vector3 contact);
        bool creatureNear = CreatureNear();

        // locked: walking into it just rattles it, it won't move
        bool touchingLocked = locked && playerTouching;
        if (touchingLocked && !wasTouchingLocked && Time.time >= nextLockedFeedback)
        {
            nextLockedFeedback = Time.time + 1.5f;
            if (lockedSound) AudioSource.PlayClipAtPoint(lockedSound, Center, volume);
            if (!string.IsNullOrEmpty(lockedMessage)) HintToast.Show(lockedMessage, 2f);
        }
        wasTouchingLocked = touchingLocked;
        if (locked) playerTouching = false;

        if (heldOpen && !blastedOpen)
        {
            // opened by a keypad: swing out to the held angle and stay there
            float dir = Mathf.Abs(angle) > 0.5f ? Mathf.Sign(angle) : (angularVelocity != 0f ? Mathf.Sign(angularVelocity) : 1f);
            float target = dir * Mathf.Min(heldOpenAngle, maxSwing);
            angularVelocity += ((target - angle) * 20f - angularVelocity * 7f) * dt;
        }
        else if (blastedOpen)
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
        else if (playerTouching)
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
        else if (creatureNear && (Mathf.Abs(angle) > 2f || Mathf.Abs(angularVelocity) > 1f))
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

        if (Mathf.Abs(angle) > maxSwing)
        {
            angle = Mathf.Sign(angle) * maxSwing;
            angularVelocity = -angularVelocity * bounce;
        }

        // the frame stops it when snapping shut: no swinging through to the other side
        if (!blastedOpen && !heldOpen && before != 0f && Mathf.Sign(before) != Mathf.Sign(angle) && !playerTouching)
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

        hinge.localRotation = hingeBaseRotation * Quaternion.Euler(0f, angle, 0f);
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

    bool CreatureNear()
    {
        if (agents == null) return false;
        float reach = Width + creatureClearRadius;
        foreach (NavMeshAgent a in agents)
            if (a && a.isActiveAndEnabled && FlatDistance(a.transform.position, Center) < reach) return true;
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