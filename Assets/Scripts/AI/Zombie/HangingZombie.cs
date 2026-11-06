using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// An unconscious zombie hanging by the neck from the ceiling straight above it.
// Put this on a zombie (the object with ZombieAI) and place it anywhere under the ceiling.
// On play it's moved up to hang on a rope, limp, swaying slowly. No physics while hanging, so it stays put.
// The boss can rip it down with a tentacle and throw it at the player. It wakes up where it lands and attacks.
[RequireComponent(typeof(ZombieAI))]
public class HangingZombie : MonoBehaviour
{
    public static readonly List<HangingZombie> All = new List<HangingZombie>();

    [Tooltip("Rope between the ceiling and its neck (metres). Shortened if its feet would touch the floor.")]
    public float ropeLength = 1.2f;
    [Tooltip("Gap kept between its feet and the floor.")]
    public float footClearance = 0.3f;
    [Tooltip("Seconds after landing before it starts coming round (it twitches, then gets up).")]
    public float wakeDelay = 0.8f;
    public Color ropeColor = new Color(0.35f, 0.27f, 0.18f);
    public float ropeWidth = 0.03f;
    [Tooltip("How far it sways on the rope (degrees).")]
    public float sway = 4f;
    [Tooltip("How far its head hangs forward (degrees).")]
    public float headDroop = 45f;

    enum Mode { Starting, Hanging, Carried, Flying, Awake }
    private Mode mode = Mode.Starting;

    private ZombieAI zombie;
    private Animator anim;
    private NavMeshAgent agent;
    private ZombieFootsteps steps;
    private Transform neck, player;
    private Vector3 ceilingPoint, rootFromPivot, carryAt;
    private Quaternion hangRotation;
    private LineRenderer line;
    private float seed, flyTime;
    private Vector2 bump, bumpVel;   // extra swing from being brushed past (degrees)
    private bool reserved, hitDone;
    private BossAI thrower;
    private readonly List<Transform[]> limbs = new List<Transform[]>();

    public bool Available => mode == Mode.Hanging && !reserved;
    public bool IsHanging => mode == Mode.Hanging;
    public Vector3 GrabPoint => neck ? neck.position : transform.position;
    public Vector3 FeetPoint
    {
        get
        {
            Transform h = anim ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
            Vector3 hips = h ? h.position : transform.position;
            return hips + (hips - GrabPoint) * 0.9f;   // roughly down to the feet
        }
    }

    void OnEnable()
    {
        All.Add(this);
        PlayerDeath.Respawned += Rehang;
    }

    void OnDisable()
    {
        All.Remove(this);
        PlayerDeath.Respawned -= Rehang;
    }

    // Player died: back up on its rope as if nothing happened.
    void Rehang()
    {
        if (!zombie) return;
        StopAllCoroutines();
        reserved = false;
        thrower = null;
        hitDone = false;
        if (line) Destroy(line.gameObject);
        if (!zombie.enabled) zombie.enabled = true;
        zombie.ResetToHome();   // on its feet where it was placed
        mode = Mode.Starting;
        StartCoroutine(Setup());
    }

    void Start()
    {
        zombie = GetComponent<ZombieAI>();
        agent = GetComponent<NavMeshAgent>();
        anim = GetComponentInChildren<Animator>();
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p) player = p.transform;
        seed = Random.value * 10f;
        StartCoroutine(Setup());
    }

    IEnumerator Setup()
    {
        yield return null;   // let ZombieAI finish its own setup first
        if (!anim || !anim.isHuman) { Debug.LogWarning($"HangingZombie '{name}': needs a Humanoid zombie.", this); yield break; }
        neck = anim.GetBoneTransform(HumanBodyBones.Neck);
        if (!neck) neck = anim.GetBoneTransform(HumanBodyBones.Head);

        // switch everything off: it's out cold
        zombie.enabled = false;
        if (agent) agent.enabled = false;
        steps = GetComponent<ZombieFootsteps>();
        if (steps) steps.enabled = false;
        anim.enabled = false;
        LimpPose();

        // straight up to the ceiling
        Vector3 up = neck.position + Vector3.up * 0.05f;
        float ceilingY = CeilingY(up, up.y + ropeLength);

        // keep its feet off the floor
        float floorY = FloorY(transform.position + Vector3.up * 0.5f, transform.position.y);
        float feet = LowestFoot();
        float neckToFeet = neck.position.y - feet;
        float length = ropeLength;
        float lowestNeck = floorY + footClearance + neckToFeet;
        if (ceilingY - length < lowestNeck) length = Mathf.Max(0.15f, ceilingY - lowestNeck);

        // hang it
        ceilingPoint = new Vector3(neck.position.x, ceilingY, neck.position.z);
        transform.position += (ceilingPoint + Vector3.down * length) - neck.position;
        rootFromPivot = transform.position - ceilingPoint;
        hangRotation = transform.rotation;

        line = new GameObject("Rope").AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.positionCount = 2;
        line.startWidth = line.endWidth = ropeWidth;
        line.useWorldSpace = true;
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (!sh) sh = Shader.Find("Sprites/Default");
        var mat = new Material(sh) { color = ropeColor };
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", ropeColor);
        line.sharedMaterial = mat;

        // the player brushes past instead of walking into it
        if (zombie.Body) zombie.Body.SetPlayerCollision(false);
        mode = Mode.Hanging;
    }

    float CeilingY(Vector3 from, float fallback)
    {
        float best = float.MaxValue;
        foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.up, 50f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && h.point.y < best) best = h.point.y;
        if (best == float.MaxValue) { Debug.LogWarning($"HangingZombie '{name}': no ceiling collider found above it.", this); return fallback; }
        return best;
    }

    float FloorY(Vector3 from, float fallback)
    {
        float best = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(transform) && h.point.y > best) best = h.point.y;
        return best == float.MinValue ? fallback : best;
    }

    float LowestFoot()
    {
        Transform lf = anim.GetBoneTransform(HumanBodyBones.LeftFoot), rf = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        float y = transform.position.y;
        if (lf) y = Mathf.Min(y, lf.position.y);
        if (rf) y = Mathf.Min(y, rf.position.y);
        return y;
    }

    // Arms and legs hanging straight down, head slumped forward.
    void LimpPose()
    {
        limbs.Clear();
        Add(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
        Add(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        Add(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
        Add(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
        Add(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg);
        Add(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
        Add(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
        Add(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
        Dangle(1f);
        Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
        if (head) head.rotation = Quaternion.AngleAxis(headDroop, transform.right) * head.rotation;
    }

    void Add(HumanBodyBones a, HumanBodyBones b)
    {
        Transform ta = anim.GetBoneTransform(a), tb = anim.GetBoneTransform(b);
        if (ta && tb) limbs.Add(new[] { ta, tb });
    }

    // Points each limb toward the floor (amount 1 = straight down).
    void Dangle(float amount)
    {
        foreach (Transform[] seg in limbs)
        {
            Vector3 cur = seg[1].position - seg[0].position;
            if (cur.sqrMagnitude < 0.000001f) continue;
            Vector3 next = Vector3.Slerp(cur.normalized, Vector3.down, amount);
            seg[0].rotation = Quaternion.FromToRotation(cur, next) * seg[0].rotation;
        }
    }

    void LateUpdate()
    {
        if (mode == Mode.Hanging)
        {
            // a slow swing and turn on the rope
            float t = Time.time * 0.6f + seed;
            Quaternion swing = Quaternion.AngleAxis(Mathf.Sin(t) * sway, Vector3.right)
                             * Quaternion.AngleAxis(Mathf.Sin(t * 0.7f + 1.3f) * sway * 0.6f, Vector3.forward)
                             * Quaternion.AngleAxis(Mathf.Sin(t * 0.3f) * 15f, Vector3.up);
            // knocked swinging when the player brushes past
            if (player && neck)
            {
                Vector3 hipsPos = FeetPoint;
                Vector3 ab = hipsPos - GrabPoint;
                Vector3 pc = player.position + Vector3.up * 1.2f;
                float k = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector3.Dot(pc - GrabPoint, ab) / ab.sqrMagnitude) : 0f;
                Vector3 off = (GrabPoint + ab * k) - pc;
                off.y = 0f;
                if (off.magnitude < 0.6f && off.sqrMagnitude > 0.0001f)
                {
                    Vector3 push = off.normalized * (0.6f - off.magnitude) * 120f * Time.deltaTime;
                    bumpVel += new Vector2(push.z, -push.x);
                }
            }
            bumpVel -= bump * 6f * Time.deltaTime;                    // swings back
            bumpVel *= Mathf.Exp(-1.5f * Time.deltaTime);             // and settles
            bump += bumpVel * Time.deltaTime;
            bump = Vector2.ClampMagnitude(bump, 35f);
            swing = Quaternion.AngleAxis(bump.x, Vector3.right) * Quaternion.AngleAxis(bump.y, Vector3.forward) * swing;
            transform.SetPositionAndRotation(ceilingPoint + swing * rootFromPivot, swing * hangRotation);
            Dangle(0.2f);   // limbs keep hanging toward the floor as it swings
            if (line)
            {
                line.SetPosition(0, ceilingPoint);
                line.SetPosition(1, GrabPoint);
            }
        }
        else if (mode == Mode.Carried)
        {
            // dangling from the tentacle by the neck
            transform.position += carryAt - GrabPoint;
            Dangle(0.25f);
        }
    }

    void Update()
    {
        if (mode != Mode.Flying || !zombie) return;
        flyTime += Time.deltaTime;
        Transform hips = zombie.Body ? zombie.Body.Hips : null;
        if (hips && player && !hitDone && thrower && (hips.position - (player.position + Vector3.up)).sqrMagnitude < 1.2f * 1.2f)
        {
            hitDone = true;
            thrower.ThrownZombieHit(hips.position);
        }
        Rigidbody hrb = hips ? hips.GetComponent<Rigidbody>() : null;
        bool settled = hrb && flyTime > 0.5f && hrb.linearVelocity.sqrMagnitude < 4f;
        if (settled || flyTime > 3f)
        {
            mode = Mode.Awake;
            zombie.WakeUp(wakeDelay);
        }
    }

    public void Reserve() => reserved = true;
    public void Unreserve() => reserved = false;

    // Ripped off the rope by a tentacle.
    public void Grab(IEnumerable<Collider> ignore)
    {
        if (mode != Mode.Hanging) return;
        mode = Mode.Carried;
        carryAt = GrabPoint;
        if (line) Destroy(line.gameObject);
    }

    // Where the tentacle is holding it this frame.
    public void Carry(Vector3 at) => carryAt = at;

    // Thrown: becomes a ragdoll, flies, hurts the player if it hits them, then wakes up where it lands.
    public void Throw(Vector3 velocity, BossAI by)
    {
        if (mode != Mode.Carried) return;
        if (zombie.Body) zombie.Body.SetPlayerCollision(true);
        zombie.enabled = true;
        if (steps) steps.enabled = true;
        zombie.HangLimp(0f);              // ragdoll on (agent stays off)
        if (by)
            foreach (Collider mine in zombie.Body.AllColliders())
                foreach (Collider c in by.GetComponentsInChildren<Collider>()) if (c) Physics.IgnoreCollision(mine, c);
        zombie.Body.Launch(velocity);
        thrower = by;
        hitDone = false;
        flyTime = 0f;
        mode = Mode.Flying;
    }

    // Shot while hanging: the rope gives, it drops to the floor, then wakes up and comes for the player.
    public void ShotDown(Vector3 direction)
    {
        if (mode != Mode.Hanging) return;
        if (line) Destroy(line.gameObject);
        mode = Mode.Carried;   // so Throw accepts it
        Throw(direction.normalized * 1.5f, null);
    }

    // Hit by the rolling ball: knocked off the rope and sent flying.
    public void KnockOff(Vector3 velocity)
    {
        if (mode != Mode.Hanging) return;
        if (line) Destroy(line.gameObject);
        mode = Mode.Carried;   // so Throw accepts it
        Throw(velocity, null);
    }

    // Let go without throwing (the boss was interrupted).
    public void Drop(BossAI by) => Throw(Vector3.zero, by);
}
