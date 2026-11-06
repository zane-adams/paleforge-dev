using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// The zombie's physical body. Builds a ragdoll from the humanoid skeleton (no Ragdoll Wizard needed),
// gives every part a hitbox, and handles: ragdoll on/off, the procedural lean when shoved or shot,
// severing limbs, and blending from a ragdoll back into an animation when it gets up.
// Added and driven by ZombieAI. You don't need to add it yourself.
public class ZombieBody : MonoBehaviour
{
    class Part
    {
        public HumanBodyBones bone;
        public HumanBodyBones parent;
        public Transform t;
        public Rigidbody rb;
        public CharacterJoint joint;
        public readonly List<Collider> colliders = new List<Collider>();
        public float mass;
        public Vector3 lastPos, velocity;
    }

    public bool IsRagdoll { get; private set; }
    public bool IsFrozen { get; private set; }
    public bool HeadDestroyed => severed.Contains(HumanBodyBones.Head);
    public float Scale { get; private set; } = 1f;
    public Transform Hips => B(HumanBodyBones.Hips);
    public Transform Head => B(HumanBodyBones.Head);
    public bool TrackVelocity { get; set; }

    private Animator anim;
    private ZombieAI ai;
    private SkinnedMeshRenderer[] renderers;
    private readonly Dictionary<HumanBodyBones, Part> parts = new Dictionary<HumanBodyBones, Part>();
    private readonly List<Part> order = new List<Part>();
    private readonly Dictionary<HumanBodyBones, Vector3> originalScale = new Dictionary<HumanBodyBones, Vector3>();
    private readonly HashSet<HumanBodyBones> severed = new HashSet<HumanBodyBones>();
    private readonly List<GameObject> attachments = new List<GameObject>(); // stumps, wounds
    private Vector3 worldRight, worldUp, worldForward;
    private Vector3 hipsLocalFront, hipsLocalUp;
    private int zombieLayer = -1;
    private Collider playerCollider;
    private bool playerCollision = true;   // can the player bump into this body?

    // lean spring (degrees) around a world axis
    private float lean, leanVel;
    private Vector3 leanAxis = Vector3.right;
    public float leanStiffness = 90f;
    public float leanDamping = 11f;

    // head tracking (set by ZombieAI)
    [HideInInspector] public bool lookActive;
    [HideInInspector] public Vector3 lookTarget;
    [HideInInspector] public float lookStrength = 0.85f;  // 1 = locked on, lower keeps some of the animation's sway
    [HideInInspector] public float lookMaxYaw = 75f;      // how far it can turn its head left/right
    [HideInInspector] public float lookMaxPitch = 40f;    // and up/down
    [HideInInspector] public float lookSpeed = 5f;
    private float lookWeight, lookYaw, lookPitch;

    // getting up
    private Transform[] skeleton;
    private Quaternion[] savedLocalRot;
    private Vector3 savedHipsPos;
    private Quaternion savedHipsRot;
    private float blendTime, blendDuration;
    private bool blending, blendAligned;

    private float restTimer;

    public void Init(Animator animator, ZombieAI owner)
    {
        anim = animator;
        ai = owner;
        renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        zombieLayer = LayerMask.NameToLayer("Zombie");

        worldRight = transform.right;
        worldUp = transform.up;
        worldForward = transform.forward;

        Transform hips = B(HumanBodyBones.Hips);
        if (hips)
        {
            hipsLocalFront = hips.InverseTransformDirection(transform.forward);
            hipsLocalUp = hips.InverseTransformDirection(transform.up);
            skeleton = hips.GetComponentsInChildren<Transform>(true);
            savedLocalRot = new Quaternion[skeleton.Length];
        }

        Transform head = B(HumanBodyBones.Head), foot = B(HumanBodyBones.LeftFoot);
        if (head && foot) Scale = Mathf.Max(0.2f, Vector3.Distance(head.position, foot.position) / 1.55f);

        foreach (HumanBodyBones b in new[] { HumanBodyBones.Head, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm,
                                             HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm })
            if (B(b)) originalScale[b] = B(b).localScale;

        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p) playerCollider = p.GetComponent<CharacterController>();

        RemoveExistingRagdoll(hips);
        Build();
    }

    Transform B(HumanBodyBones b) => anim ? anim.GetBoneTransform(b) : null;

    // If the model already has a ragdoll (e.g. from Unity's Ragdoll Wizard), clear it so ours is built cleanly.
    static void RemoveExistingRagdoll(Transform hips)
    {
        if (!hips) return;
        foreach (Joint j in hips.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
        foreach (Rigidbody rb in hips.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(rb);
        foreach (Collider c in hips.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
    }

    // ======================================================================
    // Ragdoll building
    // ======================================================================

    // Creates any missing ragdoll parts (all of them the first time, severed ones on reset).
    void Build()
    {
        Transform hips = B(HumanBodyBones.Hips), spine = B(HumanBodyBones.Spine);
        Transform chestBone = B(HumanBodyBones.Chest) ? B(HumanBodyBones.Chest) : spine;
        Transform neck = B(HumanBodyBones.Neck), head = B(HumanBodyBones.Head);
        if (!hips || !spine || !head)
        {
            Debug.LogWarning($"Zombie '{name}': couldn't find hips/spine/head. Is the model's Rig set to Humanoid?", this);
            return;
        }
        HumanBodyBones chestId = B(HumanBodyBones.Chest) ? HumanBodyBones.Chest : HumanBodyBones.Spine;
        float s = Scale;

        Transform lua = B(HumanBodyBones.LeftUpperArm), rua = B(HumanBodyBones.RightUpperArm);
        Transform lul = B(HumanBodyBones.LeftUpperLeg), rul = B(HumanBodyBones.RightUpperLeg);
        Vector3 up = (head.position - hips.position).normalized;

        // ---- Hips (pelvis + belly) ----
        Part hipsPart = NewPart(HumanBodyBones.Hips, HumanBodyBones.LastBone, 12f);
        if (hipsPart != null)
        {
            Vector3 lift = (spine.position - hips.position) * 0.4f;
            if (lul && rul) AddCapsule(hipsPart, hips, lul.position + lift, rul.position + lift, 0.11f * s);
            else AddSphere(hipsPart, hips, hips.position, 0.15f * s);
            if (chestBone != spine) AddCapsule(hipsPart, spine, spine.position, chestBone.position, 0.13f * s);
        }

        // ---- Chest ----
        Part chestPart = NewPart(chestId, HumanBodyBones.Hips, 12f);
        if (chestPart != null)
        {
            Vector3 top = neck ? neck.position : (lua && rua ? (lua.position + rua.position) * 0.5f : head.position);
            AddCapsule(chestPart, chestBone, chestBone.position, top - up * 0.03f * s, 0.14f * s);
            if (lua && rua)
            {
                Vector3 inL = Vector3.Lerp(lua.position, rua.position, 0.12f) - up * 0.05f * s;
                Vector3 inR = Vector3.Lerp(rua.position, lua.position, 0.12f) - up * 0.05f * s;
                AddCapsule(chestPart, chestBone, inL, inR, 0.08f * s);
            }
            if (neck) AddCapsule(chestPart, neck, neck.position, head.position, 0.06f * s, ZombieHitbox.Region.Head, HumanBodyBones.Neck);
            Joint(chestPart, worldRight, worldForward, -20f, 40f, 15f);
        }

        // ---- Head ----
        Part headPart = NewPart(HumanBodyBones.Head, chestId, 5f);
        if (headPart != null)
        {
            Vector3 headUp = (head.position - (neck ? neck.position : chestBone.position)).normalized;
            AddSphere(headPart, head, head.position + headUp * 0.08f * s, 0.11f * s);
            Joint(headPart, worldRight, worldForward, -30f, 40f, 30f);
        }

        // ---- Arms ----
        BuildArm(true, chestId, s);
        BuildArm(false, chestId, s);

        // ---- Legs ----
        BuildLeg(true, s);
        BuildLeg(false, s);

        foreach (Part p in order) SetKinematic(p, !IsRagdoll);
    }

    void BuildArm(bool left, HumanBodyBones chestId, float s)
    {
        HumanBodyBones uaId = left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm;
        HumanBodyBones laId = left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm;
        Transform ua = B(uaId), la = B(laId), hand = B(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        if (!ua || !la) return;
        float mirror = left ? 1f : -1f;

        Part upper = NewPart(uaId, chestId, 2.5f);
        if (upper != null)
        {
            AddCapsule(upper, ua, ua.position, la.position, 0.05f * s);
            Joint(upper, worldForward * mirror, worldUp * mirror, -70f, 70f, 70f);
        }

        Part lower = NewPart(laId, uaId, 2f);
        if (lower != null)
        {
            Vector3 end = hand ? hand.position + (hand.position - la.position).normalized * 0.09f * s
                               : la.position + (la.position - ua.position);
            AddCapsule(lower, la, la.position, end, 0.045f * s);
            Joint(lower, worldUp * mirror, worldForward, -5f, 120f, 5f);
        }
    }

    void BuildLeg(bool left, float s)
    {
        HumanBodyBones ulId = left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg;
        HumanBodyBones llId = left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg;
        Transform ul = B(ulId), ll = B(llId);
        Transform foot = B(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
        Transform toes = B(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
        if (!ul || !ll) return;

        Part upper = NewPart(ulId, HumanBodyBones.Hips, 7f);
        if (upper != null)
        {
            AddCapsule(upper, ul, ul.position, ll.position, 0.075f * s);
            Joint(upper, worldRight, worldForward, -90f, 20f, 30f);
        }

        Part lower = NewPart(llId, ulId, 4f);
        if (lower != null)
        {
            AddCapsule(lower, ll, ll.position, foot ? foot.position : ll.position + (ll.position - ul.position), 0.055f * s);
            if (foot)
            {
                Vector3 tip = toes ? toes.position : foot.position + worldForward * 0.14f * s - worldUp * 0.05f * s;
                AddCapsule(lower, foot, foot.position, tip, 0.04f * s);
            }
            Joint(lower, worldRight, worldForward, -5f, 110f, 5f);
        }
    }

    // Returns null if the part already exists (nothing to build).
    Part NewPart(HumanBodyBones bone, HumanBodyBones parent, float mass)
    {
        Transform t = B(bone);
        if (!t) return null;
        if (parts.TryGetValue(bone, out Part existing) && existing.rb) return null;

        Part p = existing ?? new Part();
        p.bone = bone;
        p.parent = parent;
        p.t = t;
        p.mass = mass;
        p.colliders.Clear();
        p.rb = t.gameObject.AddComponent<Rigidbody>();
        p.rb.mass = mass;
        p.rb.isKinematic = true;
        p.rb.linearDamping = 0.05f;
        p.rb.angularDamping = 0.6f;
        p.rb.solverIterations = 12;
        p.rb.maxDepenetrationVelocity = 3f;
        p.lastPos = t.position;

        if (existing == null)
        {
            parts[bone] = p;
            order.Add(p);
        }
        if (zombieLayer >= 0) t.gameObject.layer = zombieLayer;
        return p;
    }

    void Joint(Part p, Vector3 twistWorld, Vector3 swingWorld, float low, float high, float swing)
    {
        if (!parts.TryGetValue(p.parent, out Part parent) || !parent.rb) return;

        CharacterJoint j = p.t.gameObject.AddComponent<CharacterJoint>();
        j.connectedBody = parent.rb;
        j.axis = SnapAxis(p.t, twistWorld);
        Vector3 sw = SnapAxis(p.t, swingWorld);
        if (Mathf.Abs(Vector3.Dot(sw, j.axis)) > 0.5f) sw = Vector3.Cross(j.axis, Vector3.Cross(j.axis, sw)).normalized;
        if (sw.sqrMagnitude < 0.5f) sw = Mathf.Abs(j.axis.x) < 0.5f ? Vector3.right : Vector3.up;
        j.swingAxis = sw;
        j.lowTwistLimit = new SoftJointLimit { limit = low };
        j.highTwistLimit = new SoftJointLimit { limit = high };
        j.swing1Limit = new SoftJointLimit { limit = swing };
        j.swing2Limit = new SoftJointLimit { limit = swing };
        j.enableProjection = true;
        j.enablePreprocessing = false;
        p.joint = j;
    }

    static Vector3 SnapAxis(Transform t, Vector3 worldDir)
    {
        Vector3 l = t.InverseTransformDirection(worldDir);
        Vector3 a = new Vector3(Mathf.Abs(l.x), Mathf.Abs(l.y), Mathf.Abs(l.z));
        if (a.x >= a.y && a.x >= a.z) return new Vector3(Mathf.Sign(l.x), 0f, 0f);
        if (a.y >= a.z) return new Vector3(0f, Mathf.Sign(l.y), 0f);
        return new Vector3(0f, 0f, Mathf.Sign(l.z));
    }

    // Capsule between two world points (sphere centres at each end).
    void AddCapsule(Part p, Transform on, Vector3 a, Vector3 b, float radius,
                    ZombieHitbox.Region? region = null, HumanBodyBones? boneId = null)
    {
        CapsuleCollider c = on.gameObject.AddComponent<CapsuleCollider>();
        float scale = Mathf.Max(Mathf.Abs(on.lossyScale.x), 0.0001f);
        Vector3 la = on.InverseTransformPoint(a), lb = on.InverseTransformPoint(b);
        Vector3 d = lb - la;
        Vector3 ad = new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z));
        c.direction = ad.x >= ad.y && ad.x >= ad.z ? 0 : (ad.y >= ad.z ? 1 : 2);
        c.center = (la + lb) * 0.5f;
        c.radius = radius / scale;
        c.height = d.magnitude + c.radius * 2f;
        Register(p, c, on, region, boneId);
    }

    void AddSphere(Part p, Transform on, Vector3 centre, float radius)
    {
        SphereCollider c = on.gameObject.AddComponent<SphereCollider>();
        c.center = on.InverseTransformPoint(centre);
        c.radius = radius / Mathf.Max(Mathf.Abs(on.lossyScale.x), 0.0001f);
        Register(p, c, on, null, null);
    }

    void Register(Part p, Collider c, Transform on, ZombieHitbox.Region? region, HumanBodyBones? boneId)
    {
        p.colliders.Add(c);
        if (zombieLayer >= 0) on.gameObject.layer = zombieLayer;

        // one hitbox per transform is enough
        ZombieHitbox hb = on.GetComponent<ZombieHitbox>();
        if (!hb) hb = on.gameObject.AddComponent<ZombieHitbox>();
        hb.zombie = ai;
        hb.bone = boneId ?? p.bone;
        hb.region = region ?? RegionOf(hb.bone);

        if (playerCollider && !playerCollision) Physics.IgnoreCollision(playerCollider, c, true);
    }

    public static ZombieHitbox.Region RegionOf(HumanBodyBones b)
    {
        switch (b)
        {
            case HumanBodyBones.Head:
            case HumanBodyBones.Neck: return ZombieHitbox.Region.Head;
            case HumanBodyBones.LeftUpperArm:
            case HumanBodyBones.LeftLowerArm:
            case HumanBodyBones.LeftHand: return ZombieHitbox.Region.LeftArm;
            case HumanBodyBones.RightUpperArm:
            case HumanBodyBones.RightLowerArm:
            case HumanBodyBones.RightHand: return ZombieHitbox.Region.RightArm;
            case HumanBodyBones.LeftUpperLeg:
            case HumanBodyBones.LeftLowerLeg:
            case HumanBodyBones.LeftFoot: return ZombieHitbox.Region.LeftLeg;
            case HumanBodyBones.RightUpperLeg:
            case HumanBodyBones.RightLowerLeg:
            case HumanBodyBones.RightFoot: return ZombieHitbox.Region.RightLeg;
            default: return ZombieHitbox.Region.Torso;
        }
    }

    public Rigidbody BodyOf(HumanBodyBones b)
    {
        // walk up to the nearest bone that has a rigidbody
        Transform t = B(b);
        while (t && t != transform)
        {
            Rigidbody rb = t.GetComponent<Rigidbody>();
            if (rb) return rb;
            t = t.parent;
        }
        return parts.TryGetValue(HumanBodyBones.Hips, out Part h) ? h.rb : null;
    }

    // ======================================================================
    // Ragdoll on / off
    // ======================================================================

    void SetKinematic(Part p, bool kinematic)
    {
        if (!p.rb) return;
        p.rb.isKinematic = kinematic;
        p.rb.interpolation = kinematic ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
        p.rb.collisionDetectionMode = kinematic ? CollisionDetectionMode.Discrete : CollisionDetectionMode.ContinuousSpeculative;
    }

    // Goes limp, carrying on with the speed the animation was moving each part at.
    public void EnableRagdoll(Rigidbody hitBody, Vector3 impulse, Vector3 point)
    {
        if (IsRagdoll) return;
        IsRagdoll = true;
        IsFrozen = false;
        restTimer = 0f;
        blending = false;
        if (anim) anim.enabled = false;
        foreach (SkinnedMeshRenderer r in renderers) if (r) r.updateWhenOffscreen = true;

        foreach (Part p in order)
        {
            if (!p.rb) continue;
            SetKinematic(p, false);
            p.rb.linearVelocity = TrackVelocity ? Vector3.ClampMagnitude(p.velocity, 6f) : Vector3.zero;
            p.rb.angularVelocity = Vector3.zero;
        }
        TrackVelocity = false;

        if (hitBody && !hitBody.isKinematic && impulse.sqrMagnitude > 0f)
            hitBody.AddForceAtPosition(impulse, point, ForceMode.Impulse);
        if (parts.TryGetValue(HumanBodyBones.Hips, out Part hips) && hips.rb && hips.rb != hitBody)
            hips.rb.AddForce(impulse * 0.35f, ForceMode.Impulse);
    }

    // Back under animation control (kinematic parts follow the bones).
    void DisableRagdoll()
    {
        IsRagdoll = false;
        IsFrozen = false;
        foreach (Part p in order)
        {
            SetKinematic(p, true);
        }
        foreach (SkinnedMeshRenderer r in renderers) if (r) r.updateWhenOffscreen = false;
    }

    // Turns bumping into the player on or off for the whole body (ZombieAI decides when).
    public void SetPlayerCollision(bool collide)
    {
        if (collide == playerCollision) return;
        playerCollision = collide;
        foreach (Part p in order) IgnorePlayer(p, !collide);
    }

    void IgnorePlayer(Part p, bool ignore)
    {
        if (!playerCollider) return;
        foreach (Collider c in p.colliders) if (c) Physics.IgnoreCollision(playerCollider, c, ignore);
    }

    // Stops simulating a corpse once it has settled (saves performance). Shooting it wakes it up.
    public void UpdateRest(float dt)
    {
        if (!IsRagdoll || IsFrozen) return;
        bool still = true;
        foreach (Part p in order)
            if (p.rb && p.rb.linearVelocity.sqrMagnitude > 0.01f) { still = false; break; }
        restTimer = still ? restTimer + dt : 0f;
        if (restTimer > 2f)
        {
            IsFrozen = true;
            foreach (Part p in order) if (p.rb) p.rb.isKinematic = true;
        }
    }

    // Holds the ragdoll exactly where it is (kinematic), so the whole body can be moved by hand.
    public void Freeze()
    {
        if (!IsRagdoll) return;
        IsFrozen = true;
        foreach (Part p in order) if (p.rb) { p.rb.linearVelocity = Vector3.zero; p.rb.isKinematic = true; }
    }

    public void Unfreeze()
    {
        if (!IsRagdoll || !IsFrozen) return;
        IsFrozen = false;
        restTimer = 0f;
        foreach (Part p in order) if (p.rb) SetKinematic(p, false);
    }

    // A random jerk of one limb (corpse twitching before it gets back up).
    public void Twitch(float strength)
    {
        if (!IsRagdoll) return;
        Unfreeze();
        var live = new List<Part>();
        foreach (Part p in order) if (p.rb && p.bone != HumanBodyBones.Hips) live.Add(p);
        if (live.Count == 0) return;

        Part pick = live[Random.Range(0, live.Count)];
        pick.rb.AddTorque(Random.onUnitSphere * strength, ForceMode.VelocityChange);
        pick.rb.AddForce((Vector3.up + Random.insideUnitSphere * 0.5f) * strength * 0.15f, ForceMode.VelocityChange);
        if (parts.TryGetValue(HumanBodyBones.Hips, out Part hips) && hips.rb)
            hips.rb.AddForce(Vector3.up * strength * 0.08f, ForceMode.VelocityChange);
    }

    // Lying on its back?
    public bool IsFaceUp
    {
        get
        {
            Transform hips = Hips;
            if (!hips) return false;
            return Vector3.Dot(hips.TransformDirection(hipsLocalFront), Vector3.up) > 0f;
        }
    }

    // Rolls the corpse over onto its front with a twist through the hips and chest.
    public void RollOver(float strength)
    {
        if (!IsRagdoll) return;
        Unfreeze();
        Transform hips = Hips, head = Head;
        if (!hips || !head) return;
        Vector3 axis = head.position - hips.position;
        axis.y = 0f;
        if (axis.sqrMagnitude < 0.0001f) axis = transform.forward;
        axis.Normalize();
        float side = Random.value < 0.5f ? 1f : -1f;

        foreach (Part p in order)
        {
            if (!p.rb) continue;
            bool core = p.bone == HumanBodyBones.Hips || p.bone == HumanBodyBones.Chest || p.bone == HumanBodyBones.Spine;
            p.rb.AddTorque(axis * side * strength * (core ? 1f : 0.5f), ForceMode.VelocityChange);
            if (core) p.rb.AddForce(Vector3.up * strength * 0.2f, ForceMode.VelocityChange);
        }
    }

    // Sets the whole limp body flying at this velocity (thrown).
    public void Launch(Vector3 velocity)
    {
        if (!IsRagdoll) return;
        Unfreeze();
        foreach (Part p in order)
        {
            if (!p.rb) continue;
            p.rb.linearVelocity = velocity;
            p.rb.angularVelocity = Random.insideUnitSphere * 3f;
        }
    }

    // Calmer, steadier physics for a body hanging on a rope (no jitter in the joints).
    public void SetHanging(bool on)
    {
        foreach (Part p in order)
        {
            if (!p.rb) continue;
            p.rb.linearDamping = on ? 0.6f : 0f;
            p.rb.angularDamping = on ? 3f : 0.05f;
            p.rb.solverIterations = on ? 30 : Physics.defaultSolverIterations;
            p.rb.solverVelocityIterations = on ? 12 : Physics.defaultSolverVelocityIterations;
            p.rb.maxDepenetrationVelocity = on ? 1f : 10f;
        }
    }

    // Every collider in the ragdoll (for ignoring collisions).
    public List<Collider> AllColliders()
    {
        var list = new List<Collider>();
        foreach (Part p in order) foreach (Collider c in p.colliders) if (c) list.Add(c);
        return list;
    }

    public void Push(Vector3 velocityChange)
    {
        if (!IsRagdoll) return;
        Unfreeze();
        foreach (Part p in order)
            if (p.rb) p.rb.AddForce(velocityChange * (p.bone == HumanBodyBones.Hips ? 1f : 0.6f), ForceMode.VelocityChange);
    }

    // ======================================================================
    // Getting up: blend from the ragdoll pose into an animation
    // ======================================================================

    // Stops the ragdoll, moves the zombie's root under the body (facing the way the head points),
    // and starts blending the bones from where they lie into the animation.
    public void BeginGetUp(string stateName, float startTime, float duration)
    {
        Transform hips = Hips, head = Head ? Head : B(HumanBodyBones.Neck);
        if (!hips || skeleton == null) { DisableRagdoll(); if (anim) anim.enabled = true; return; }

        // freeze the pose where it lies
        foreach (Part p in order) if (p.rb) { p.rb.isKinematic = true; }
        for (int i = 0; i < skeleton.Length; i++) savedLocalRot[i] = skeleton[i].localRotation;
        savedHipsPos = hips.position;
        savedHipsRot = hips.rotation;

        // put the root on the floor under the hips, facing along the body (head first)
        Vector3 facing = head ? head.position - hips.position : transform.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude < 0.0001f) facing = transform.forward;
        Vector3 ground = hips.position;
        if (NavMesh.SamplePosition(hips.position, out NavMeshHit nh, 2f, NavMesh.AllAreas)) ground = nh.position;
        else ground.y -= 0.15f * Scale;

        transform.SetPositionAndRotation(ground, Quaternion.LookRotation(facing.normalized, Vector3.up));
        hips.SetPositionAndRotation(savedHipsPos, savedHipsRot);
        for (int i = 0; i < skeleton.Length; i++) if (skeleton[i] != hips) skeleton[i].localRotation = savedLocalRot[i];

        DisableRagdoll();
        foreach (SkinnedMeshRenderer r in renderers) if (r) r.updateWhenOffscreen = true; // until the blend is done
        if (anim)
        {
            anim.enabled = true;
            anim.Play(stateName, 0, startTime);
        }

        blending = true;
        blendAligned = false;
        blendTime = 0f;
        blendDuration = Mathf.Max(0.05f, duration);
    }

    public bool IsBlending => blending;

    // Call in LateUpdate (after the Animator has posed the bones).
    void UpdateBlend(float dt)
    {
        if (!blending || skeleton == null) return;
        Transform hips = Hips;

        if (!blendAligned)
        {
            // slide the root so the animated hips start right where the body lies
            Vector3 diff = savedHipsPos - hips.position;
            diff.y = 0f;
            transform.position += diff;
            blendAligned = true;
        }

        blendTime += dt;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(blendTime / blendDuration));

        Vector3 animHipsPos = hips.position;
        Quaternion animHipsRot = hips.rotation;
        for (int i = 0; i < skeleton.Length; i++)
            if (skeleton[i] != hips)
                skeleton[i].localRotation = Quaternion.Slerp(savedLocalRot[i], skeleton[i].localRotation, t);
        hips.SetPositionAndRotation(Vector3.Lerp(savedHipsPos, animHipsPos, t), Quaternion.Slerp(savedHipsRot, animHipsRot, t));

        if (t >= 1f)
        {
            blending = false;
            foreach (SkinnedMeshRenderer r in renderers) if (r) r.updateWhenOffscreen = false;
        }
    }

    // ======================================================================
    // Procedural lean (shoves and body shots)
    // ======================================================================

    // Rocks the upper body back away from 'pushDirection' by about 'degrees', springing back.
    public void AddLean(Vector3 pushDirection, float degrees)
    {
        pushDirection.y = 0f;
        if (pushDirection.sqrMagnitude < 0.0001f) return;
        Vector3 axis = Vector3.Cross(Vector3.up, pushDirection.normalized);

        // blend the new push into whatever lean is already happening
        if (Mathf.Abs(lean) < 1f) leanAxis = axis;
        else leanAxis = (leanAxis * Mathf.Abs(lean) + axis * degrees).normalized;
        leanVel += degrees * 14f;
    }

    void ApplyLean(float dt)
    {
        float sdt = Mathf.Min(dt, 0.05f);
        leanVel += (-lean * leanStiffness - leanVel * leanDamping) * sdt;
        lean += leanVel * sdt;
        if (Mathf.Abs(lean) < 0.05f && Mathf.Abs(leanVel) < 0.5f) { lean = leanVel = 0f; return; }
        if (IsRagdoll || blending) return;

        Rotate(HumanBodyBones.Spine, lean * 0.35f);
        Rotate(HumanBodyBones.Chest, lean * 0.4f);
        Rotate(HumanBodyBones.Neck, lean * 0.15f);
        Rotate(HumanBodyBones.Head, lean * 0.25f);

        // arms lag behind and swing forward as the body goes back
        Rotate(HumanBodyBones.LeftUpperArm, -lean * 0.6f);
        Rotate(HumanBodyBones.RightUpperArm, -lean * 0.6f);
        Rotate(HumanBodyBones.LeftLowerArm, -lean * 0.3f);
        Rotate(HumanBodyBones.RightLowerArm, -lean * 0.3f);
    }

    // Turns the neck and head toward lookTarget, on top of whatever the animation is doing.
    // Works purely in the zombie's own left/right and up/down, so it doesn't depend on how
    // the model's head bone happens to be oriented.
    void ApplyLook(float dt)
    {
        lookWeight = Mathf.MoveTowards(lookWeight, lookActive ? 1f : 0f, dt * 2f);
        Transform head = B(HumanBodyBones.Head);
        if (!head || IsRagdoll || blending || HeadDestroyed) { lookYaw = lookPitch = 0f; return; }

        float wantYaw = 0f, wantPitch = 0f;
        if (lookActive)
        {
            Vector3 local = transform.InverseTransformDirection(lookTarget - head.position);
            float flat = Mathf.Sqrt(local.x * local.x + local.z * local.z);
            wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -lookMaxYaw, lookMaxYaw);
            wantPitch = Mathf.Clamp(-Mathf.Atan2(local.y, flat) * Mathf.Rad2Deg, -lookMaxPitch, lookMaxPitch);
        }

        // eases round rather than snapping
        float k = 1f - Mathf.Exp(-lookSpeed * dt);
        lookYaw = Mathf.Lerp(lookYaw, wantYaw, k);
        lookPitch = Mathf.Lerp(lookPitch, wantPitch, k);

        float w = lookWeight * lookStrength;
        if (w <= 0.001f) return;

        // the neck does some of the turn, the head the rest
        Transform neck = B(HumanBodyBones.Neck);
        float neckShare = neck ? 0.4f : 0f;
        if (neck) TurnBone(neck, lookYaw * neckShare * w, lookPitch * neckShare * w);
        TurnBone(head, lookYaw * (1f - neckShare) * w, lookPitch * (1f - neckShare) * w);
    }

    // Yaw around the zombie's up axis, pitch around its right axis (world-space, applied after the animation).
    void TurnBone(Transform bone, float yaw, float pitch)
    {
        Quaternion turn = Quaternion.AngleAxis(yaw, transform.up) * Quaternion.AngleAxis(pitch, transform.right);
        bone.rotation = turn * bone.rotation;
    }

    void Rotate(HumanBodyBones b, float degrees)
    {
        Transform t = B(b);
        if (t) t.rotation = Quaternion.AngleAxis(degrees, leanAxis) * t.rotation;
    }

    // ======================================================================
    // Severing & gore attachments
    // ======================================================================

    public bool IsSevered(HumanBodyBones b) => severed.Contains(b);

    // Cuts off a limb at 'bone' (an upper/lower arm, or the head). The cut-off part flies off
    // as its own object (unless spawnLimb is false, used when the head is blown apart).
    public bool Sever(HumanBodyBones bone, Vector3 flyDirection, bool spawnLimb = true)
    {
        Transform t = B(bone);
        if (!t || severed.Contains(bone)) return false;
        // already gone with a bigger cut (e.g. the forearm after the whole arm)
        if (bone == HumanBodyBones.LeftLowerArm && severed.Contains(HumanBodyBones.LeftUpperArm)) return false;
        if (bone == HumanBodyBones.RightLowerArm && severed.Contains(HumanBodyBones.RightUpperArm)) return false;

        var chain = new HashSet<Transform>(t.GetComponentsInChildren<Transform>(true));

        if (spawnLimb)
        {
            Vector3 v = (flyDirection.normalized * 3f + Vector3.up * 1.5f + Random.insideUnitSphere);
            ZombieGore.SeveredLimb(renderers, chain, v, Random.insideUnitSphere * 10f);
        }

        // remove the physics for everything below the cut
        foreach (Part p in order)
        {
            if (!p.rb || !chain.Contains(p.t)) continue;
            if (p.joint) Destroy(p.joint);
            foreach (Collider c in p.colliders)
            {
                if (!c) continue;
                ZombieHitbox hb = c.GetComponent<ZombieHitbox>();
                if (hb) Destroy(hb);
                Destroy(c);
            }
            p.colliders.Clear();
            Destroy(p.rb);
            p.rb = null;
            p.joint = null;
        }
        // compound colliders sitting on bones below the cut (e.g. the neck when the head goes)
        foreach (Collider c in t.GetComponentsInChildren<Collider>(true)) Destroy(c);

        severed.Add(bone);
        if (!originalScale.ContainsKey(bone)) originalScale[bone] = t.localScale;
        t.localScale = Vector3.one * 0.0001f;

        Transform parent = t.parent;
        Vector3 outward = parent ? (t.position - parent.position) : flyDirection;
        attachments.Add(ZombieGore.Stump(parent ? parent : transform, t.position, outward, (bone == HumanBodyBones.Head ? 0.12f : 0.07f) * Scale));
        return true;
    }

    public void AddWound(HumanBodyBones bone, Vector3 point, Vector3 normal)
    {
        Transform t = B(bone);
        if (!t) return;
        // keep the count sensible
        int wounds = 0;
        foreach (GameObject g in attachments) if (g && g.name == "Wound") wounds++;
        if (wounds >= 12) return;
        attachments.Add(ZombieGore.Wound(t, point, normal, Random.Range(0.05f, 0.08f) * Scale));
    }

    // Everything back to new (used on player respawn).
    public void RestoreAll()
    {
        blending = false;
        lean = leanVel = 0f;
        if (IsRagdoll) DisableRagdoll();

        foreach (HumanBodyBones b in severed)
        {
            Transform t = B(b);
            if (t && originalScale.TryGetValue(b, out Vector3 sc)) t.localScale = sc;
        }
        severed.Clear();

        foreach (GameObject g in attachments) if (g) Destroy(g);
        attachments.Clear();

        Build();
        if (anim) anim.enabled = true;
    }

    // ======================================================================
    // Per-frame (called from ZombieAI.LateUpdate)
    // ======================================================================

    public void LateTick(float dt)
    {
        UpdateBlend(dt);
        ApplyLean(dt);
        ApplyLook(dt);

        // keep cut-off parts hidden (in case anything animates scale)
        foreach (HumanBodyBones b in severed)
        {
            Transform t = B(b);
            if (t) t.localScale = Vector3.one * 0.0001f;
        }

        if (TrackVelocity && dt > 0f)
        {
            foreach (Part p in order)
            {
                if (!p.t) continue;
                p.velocity = (p.t.position - p.lastPos) / dt;
                p.lastPos = p.t.position;
            }
        }
    }

    public void ResetVelocityTracking()
    {
        foreach (Part p in order)
            if (p.t) { p.lastPos = p.t.position; p.velocity = Vector3.zero; }
    }

    // Is this collider part of this zombie's body?
    public bool Owns(Collider c) => c && c.transform.IsChildOf(transform);
}
