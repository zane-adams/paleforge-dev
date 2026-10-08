using System.Collections.Generic;
using UnityEngine;

// A patient still strapped into a straitjacket. Put this on a zombie next to ZombieAI.
// It runs at the player and throws itself at them, but it can't do any damage.
// Its arms are held crossed over its chest (done in code, on top of whatever animation is playing),
// they stay crossed when it dies and goes limp, and they can't be shot off.
//
// For running instead of walking, build its Animator with Tools > Zombie > Build Runner Animator.
// Tune the arm pose in Play mode: the changes show straight away. (Play mode changes are lost when you stop,
// so right-click the component > Copy Component first, then Paste Component Values after stopping.)
[DefaultExecutionOrder(50)] // after ZombieAI, so the arms go on last
[RequireComponent(typeof(ZombieAI))]
public class StraitjacketZombie : MonoBehaviour
{
    [Header("Behaviour")]
    [Tooltip("Off = its attacks never hurt. It still runs at you and tries.")]
    public bool canHurtPlayer = false;
    [Tooltip("How much a 'hit' still jolts your view (0 = not at all). It doesn't slow you down.")]
    [Range(0f, 1f)] public float bumpStrength = 0.3f;

    [Header("Running")]
    [Tooltip("Replace ZombieAI's Chase Walk Speed with Run Speed.")]
    public bool overrideChaseSpeed = true;
    [Tooltip("How fast it runs at you (metres per second).")]
    public float runSpeed = 2.6f;
    [Tooltip("The speed the run animation looks right at. Raise it if the legs look too fast, lower it if they slide.")]
    public float runAnimSpeed = 2.2f;

    [Header("Crossed Arms")]
    [Tooltip("Elbows raised forward from hanging straight down (degrees). Higher = arms sit higher on the chest.")]
    [Range(0f, 100f)] public float elbowLift = 45f;
    [Tooltip("Elbows pushed out to the sides (degrees).")]
    [Range(-20f, 40f)] public float elbowsOut = 12f;
    [Tooltip("Forearms tilted up from flat (degrees).")]
    [Range(-30f, 45f)] public float forearmLift = 12f;
    [Tooltip("Forearms wrapped back in toward the body (degrees).")]
    [Range(-20f, 60f)] public float forearmsWrap = 12f;
    [Tooltip("Hands bent further back around the sides (degrees).")]
    [Range(0f, 80f)] public float handsWrap = 35f;
    [Tooltip("Copy the right arm's pose onto the left arm as an exact mirror image. Tune the right arm and the left follows.")]
    public bool mirrorLeftFromRight = false;
    [Tooltip("Which forearm crosses over the other.")]
    public bool leftArmOnTop = true;
    [Tooltip("Swings the left arm in across the chest at the shoulder (degrees). Negative swings it out.")]
    [Range(-45f, 60f)] public float leftArmInward = 0f;
    [Tooltip("Swings the right arm in across the chest at the shoulder (degrees). Negative swings it out.")]
    [Range(-45f, 60f)] public float rightArmInward = 0f;
    [Tooltip("Extra spin of the left upper arm around its length (degrees). The elbow's bend is found automatically, so leave at 0 unless it still looks off.")]
    [Range(-180f, 180f)] public float leftElbowTwist = 0f;
    [Tooltip("Extra spin of the right upper arm around its length (degrees). Leave at 0 unless it still looks off.")]
    [Range(-180f, 180f)] public float rightElbowTwist = 0f;
    [Tooltip("How far apart the two forearms sit (degrees). Raise it if they poke through each other.")]
    [Range(0f, 30f)] public float armSeparation = 8f;

    [Header("Struggling")]
    [Tooltip("How much it writhes against the jacket while chasing.")]
    [Range(0f, 2f)] public float struggle = 1f;
    [Tooltip("Struggling while it's just standing around.")]
    [Range(0f, 2f)] public float idleStruggle = 0.35f;
    [Tooltip("How far it rears back before lunging, and throws itself forward on the 'hit' (degrees).")]
    public float headbuttLean = 22f;

    private ZombieAI zombie;
    private ZombieBody body;
    private Animator anim;

    private class Arm
    {
        public bool left;
        public Transform shoulder, upper, lower, hand, handTip;
        public Quaternion shoulderBind, upperBind, lowerBind, handBind;
        public Vector3 bendLocal;   // the way the elbow naturally bends, in the upper arm's own space
        public float bestBend;      // how bent the elbow was when bendLocal was learned
        public Quaternion shoulderRel, upperRel, lowerRel, handRel; // bind rotations relative to the zombie
        public Rigidbody[] bodies;
        public CharacterJoint[] joints;
    }
    private Arm leftArm, rightArm;
    private Transform chest;
    private Quaternion chestLocalFrame;   // the body's right/up/forward, stored in the chest bone's own space
    [SerializeField, HideInInspector] private int poseVersion;
    private bool ready, wasRagdoll, collisionsIgnored;
    private float struggleAmount, seed;
    private ZombieAI.State lastState;
    private float learnUntil;

    void Awake()
    {
        zombie = GetComponent<ZombieAI>();
        anim = zombie.animator ? zombie.animator : GetComponentInChildren<Animator>();
        seed = Random.value * 100f;

        zombie.harmless = !canHurtPlayer;
        zombie.harmlessBump = bumpStrength;
        zombie.armsBound = true;
        if (overrideChaseSpeed) zombie.chaseWalkSpeed = runSpeed;
        zombie.runAnimSpeed = runAnimSpeed;
        zombie.Swung += OnSwing;

        // remember the arms as they are before any animation runs (the model's own pose)
        if (!anim || !anim.isHuman)
        {
            Debug.LogWarning($"Straitjacket zombie '{name}': needs a Humanoid rig to cross its arms.", this);
            return;
        }
        chest = Bone(HumanBodyBones.UpperChest) ? Bone(HumanBodyBones.UpperChest) : Bone(HumanBodyBones.Chest);
        if (!chest) chest = Bone(HumanBodyBones.Spine);
        leftArm = MakeArm(true);
        rightArm = MakeArm(false);
        if (!chest || leftArm == null || rightArm == null) return;
        // the body's facing, worked out from the skeleton itself (shoulder to shoulder, hips to neck),
        // since the model's own pose may not face the same way as the zombie object
        Quaternion bindFrame = SkeletonFrame();
        chestLocalFrame = Quaternion.Inverse(chest.rotation) * bindFrame;
        Remember(leftArm, bindFrame);
        Remember(rightArm, bindFrame);
        ready = true;
    }

    void OnDestroy()
    {
        if (zombie) zombie.Swung -= OnSwing;
    }

    Transform Bone(HumanBodyBones b) => anim.GetBoneTransform(b);

    Arm MakeArm(bool left)
    {
        var a = new Arm { left = left };
        a.shoulder = Bone(left ? HumanBodyBones.LeftShoulder : HumanBodyBones.RightShoulder);
        a.upper = Bone(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
        a.lower = Bone(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
        a.hand = Bone(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        if (!a.upper || !a.lower) return null;

        // something past the wrist to aim the hand with (middle finger, or the bone's end)
        a.handTip = a.hand ? Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) : null;
        if (a.hand && !a.handTip && a.hand.childCount > 0) a.handTip = a.hand.GetChild(0);

        if (a.shoulder) a.shoulderBind = a.shoulder.localRotation;
        a.upperBind = a.upper.localRotation;
        a.lowerBind = a.lower.localRotation;
        if (a.hand) a.handBind = a.hand.localRotation;

        return a;
    }

    void Remember(Arm a, Quaternion bindFrame)
    {
        Quaternion inv = Quaternion.Inverse(bindFrame);
        if (a.shoulder) a.shoulderRel = inv * a.shoulder.rotation;
        a.upperRel = inv * a.upper.rotation;
        a.lowerRel = inv * a.lower.rotation;
        if (a.hand) a.handRel = inv * a.hand.rotation;

        // which way the elbow bends: the model's own pose has the elbows slightly bent, so use that
        Vector3 upperDir = a.lower.position - a.upper.position;
        Vector3 foreDir = a.hand ? a.hand.position - a.lower.position : upperDir;
        Vector3 bend = Vector3.ProjectOnPlane(foreDir, upperDir);
        if (Vector3.Angle(upperDir, foreDir) > 4f && bend.sqrMagnitude > 1e-8f)
        {
            a.bendLocal = Quaternion.Inverse(a.upper.rotation) * bend.normalized;
            a.bestBend = Vector3.Angle(upperDir, foreDir);
        }
        else a.bendLocal = Quaternion.Inverse(a.upper.rotation) * (bindFrame * Vector3.forward);
    }

    // Right/up/forward of the body from the bones: across the shoulders, and from the hips up to the neck.
    Quaternion SkeletonFrame()
    {
        Vector3 l = leftArm.shoulder ? leftArm.shoulder.position : leftArm.upper.position;
        Vector3 r = rightArm.shoulder ? rightArm.shoulder.position : rightArm.upper.position;
        Transform top = Bone(HumanBodyBones.Neck) ? Bone(HumanBodyBones.Neck) : (Bone(HumanBodyBones.Head) ? Bone(HumanBodyBones.Head) : chest);
        Transform bottom = Bone(HumanBodyBones.Hips) ? Bone(HumanBodyBones.Hips) : Bone(HumanBodyBones.Spine);
        Vector3 right = (r - l).normalized;
        Vector3 up = bottom && top != bottom ? Vector3.ProjectOnPlane(top.position - bottom.position, right) : Vector3.ProjectOnPlane(transform.up, right);
        if (up.sqrMagnitude < 1e-8f) up = transform.up;
        up.Normalize();
        return Quaternion.LookRotation(Vector3.Cross(right, up), up);
    }

    void OnValidate()
    {
        if (poseVersion < 2) { ResetArmPose(); poseVersion = 2; }
    }

    void Start()
    {
        if (!zombie) return;
        body = GetComponent<ZombieBody>();
        lastState = zombie.CurrentState;
        learnUntil = Time.time + 2f;
    }

    // ======================================================================
    // Every frame, after the animation, the ragdoll and ZombieAI's own touches
    // ======================================================================

    void LateUpdate()
    {
        if (!ready || !body) return;
        float dt = Time.deltaTime;

        bool ragdoll = body.IsRagdoll;
        if (ragdoll && !wasRagdoll) BindArmsForRagdoll();
        wasRagdoll = ragdoll;
        if (ragdoll) KeepArmsKinematic();

        // how much it's fighting the jacket
        ZombieAI.State s = zombie.CurrentState;
        float want = zombie.IsDead ? 0f
                   : (s == ZombieAI.State.Chase || s == ZombieAI.State.Attack || s == ZombieAI.State.HitReact) ? struggle
                   : idleStruggle;
        struggleAmount = Mathf.MoveTowards(struggleAmount, want, dt * 2f);

        // rearing back as an attack starts
        if (s == ZombieAI.State.Attack && lastState != ZombieAI.State.Attack && headbuttLean > 0f)
            body.AddLean(-transform.forward, headbuttLean * 0.35f);
        lastState = s;

        // watch the animation for a moment to learn which way each elbow really bends on this rig
        if (!ragdoll && !body.IsBlending && Time.time < learnUntil)
        {
            LearnElbow(leftArm);
            LearnElbow(rightArm);
        }

        if (!ragdoll && struggleAmount > 0.001f) Writhe();
        PoseArm(rightArm);
        if (mirrorLeftFromRight) MirrorLeftArm();
        else PoseArm(leftArm);
    }

    // Called before the arms are posed, while the bones still hold the animation's pose.
    // The walk and idle clips bend the elbows the natural way, so that's the direction to use.
    void LearnElbow(Arm a)
    {
        if (!a.hand) return;
        Vector3 upperDir = a.lower.position - a.upper.position;
        Vector3 foreDir = a.hand.position - a.lower.position;
        float angle = Vector3.Angle(upperDir, foreDir);
        if (angle < 15f || angle <= a.bestBend) return;
        Vector3 bend = Vector3.ProjectOnPlane(foreDir, upperDir);
        if (bend.sqrMagnitude < 1e-8f) return;
        a.bestBend = angle;
        a.bendLocal = Quaternion.Inverse(a.upper.rotation) * bend.normalized;
    }

    // The 'hit' moment of an attack: it throws its whole upper body at you.
    void OnSwing()
    {
        if (body && headbuttLean > 0f) body.AddLean(transform.forward, headbuttLean);
    }

    // Twisting and shrugging against the straps.
    void Writhe()
    {
        float t = Time.time * 2.3f + seed;
        float twist = (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f;
        float jerk = Mathf.PerlinNoise(t * 2.7f, 5.1f);
        jerk = jerk > 0.72f ? (jerk - 0.72f) * 3.5f : 0f; // a sudden tug now and then

        Quaternion frame = ChestFrame();
        Vector3 up = frame * Vector3.up, fwd = frame * Vector3.forward;
        chest.rotation = Quaternion.AngleAxis(twist * 9f * struggleAmount, up)
                       * Quaternion.AngleAxis(jerk * 10f * struggleAmount, fwd * (Mathf.Sin(t * 0.7f) > 0f ? 1f : -1f))
                       * chest.rotation;
    }

    // The chest's own frame, lined up so right/up/forward match the zombie's when it stands in its bind pose.
    Quaternion ChestFrame() => chest.rotation * chestLocalFrame;

    void PoseArm(Arm a)
    {
        Quaternion frame = ChestFrame();
        Vector3 r = frame * Vector3.right, u = frame * Vector3.up, f = frame * Vector3.forward;
        float side = a.left ? -1f : 1f;               // which way is 'out' for this arm
        bool onTop = a.left == leftArmOnTop;
        float sep = onTop ? armSeparation * 0.5f : -armSeparation * 0.5f;

        // shoulders: back to the model's own pose, plus a little shrug when it struggles
        if (a.shoulder)
        {
            a.shoulder.localRotation = a.shoulderBind;
            float t = Time.time * 3.1f + seed + (a.left ? 0f : 1.7f);
            float shrug = (Mathf.PerlinNoise(t, 2.2f) - 0.35f) * 10f * struggleAmount;
            a.shoulder.rotation = Quaternion.AngleAxis(-shrug * side, f) * a.shoulder.rotation;
        }

        // upper arm: down by the ribs, elbow forward and a little out
        float fwdA = (elbowLift + sep) * Mathf.Deg2Rad, outA = (elbowsOut - (a.left ? leftArmInward : rightArmInward)) * Mathf.Deg2Rad;
        Vector3 upperDir = -u * Mathf.Cos(fwdA) + f * Mathf.Sin(fwdA);
        upperDir = upperDir * Mathf.Cos(outA) + r * side * Mathf.Sin(outA);
        // forearm: straight across the front toward the other side, wrapping in a little
        float upA = (forearmLift + sep) * Mathf.Deg2Rad, wrapA = forearmsWrap * Mathf.Deg2Rad;
        Vector3 across = -r * side;
        Vector3 foreDir = (across * Mathf.Cos(wrapA) - f * Mathf.Sin(wrapA)) * Mathf.Cos(upA) + u * Mathf.Sin(upA);

        a.upper.localRotation = a.upperBind;
        Aim(a.upper, a.lower.position - a.upper.position, upperDir);

        // roll the upper arm so the elbow's hinge faces the right way (otherwise it can bend backwards)
        Vector3 axis = upperDir.normalized;
        Vector3 bend = Vector3.ProjectOnPlane(a.upper.rotation * a.bendLocal, axis);
        Vector3 wantBend = Vector3.ProjectOnPlane(foreDir, axis);
        if (bend.sqrMagnitude > 1e-6f && wantBend.sqrMagnitude > 1e-6f)
            a.upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(bend, wantBend, axis), axis) * a.upper.rotation;

        // per-arm flip, for rigs where one arm's bones face the other way
        float roll = a.left ? leftElbowTwist : rightElbowTwist;
        if (Mathf.Abs(roll) > 0.01f) a.upper.rotation = Quaternion.AngleAxis(roll, axis) * a.upper.rotation;
        a.lower.localRotation = a.lowerBind;
        if (a.hand) Aim(a.lower, a.hand.position - a.lower.position, foreDir);

        // hand: tucked round the far side, strapped down
        if (a.hand)
        {
            a.hand.localRotation = a.handBind;
            if (a.handTip)
            {
                float handA = (forearmsWrap + handsWrap) * Mathf.Deg2Rad;
                Vector3 handDir = (across * Mathf.Cos(handA) - f * Mathf.Sin(handA)) * Mathf.Cos(upA) + u * Mathf.Sin(upA);
                Aim(a.hand, a.handTip.position - a.hand.position, handDir);
            }
        }
    }

    [ContextMenu("Reset Arm Pose")]
    void ResetArmPose()
    {
        leftArmInward = 0f; rightArmInward = 0f; leftElbowTwist = 0f; rightElbowTwist = 0f; elbowLift = 45f; elbowsOut = 10f;
        forearmLift = 10f; forearmsWrap = 15f; handsWrap = 30f; armSeparation = 8f; leftArmOnTop = true; mirrorLeftFromRight = false;
    }

    // Makes the left arm an exact mirror image of the right one, across the middle of the chest.
    void MirrorLeftArm()
    {
        Quaternion frame = ChestFrame();
        Quaternion inv = Quaternion.Inverse(frame);
        if (leftArm.shoulder && rightArm.shoulder) MirrorBone(leftArm.shoulder, leftArm.shoulderRel, rightArm.shoulder, rightArm.shoulderRel, frame, inv);
        MirrorBone(leftArm.upper, leftArm.upperRel, rightArm.upper, rightArm.upperRel, frame, inv);

        // keep the forearms from passing through each other: lift whichever is on top
        float sep = leftArmOnTop ? armSeparation : -armSeparation;
        if (Mathf.Abs(sep) > 0.01f) leftArm.upper.rotation = Quaternion.AngleAxis(-sep, frame * Vector3.right) * leftArm.upper.rotation;

        MirrorBone(leftArm.lower, leftArm.lowerRel, rightArm.lower, rightArm.lowerRel, frame, inv);
        if (leftArm.hand && rightArm.hand) MirrorBone(leftArm.hand, leftArm.handRel, rightArm.hand, rightArm.handRel, frame, inv);
    }

    // left = mirror(right), corrected for the two bones having their own axes pointing different ways
    static void MirrorBone(Transform left, Quaternion leftBind, Transform right, Quaternion rightBind, Quaternion frame, Quaternion inv)
    {
        Quaternion fix = Quaternion.Inverse(MirrorX(rightBind)) * leftBind;
        left.rotation = frame * MirrorX(inv * right.rotation) * fix;
    }

    // A rotation reflected left-to-right (across the zombie's middle).
    static Quaternion MirrorX(Quaternion q) => new Quaternion(q.x, -q.y, -q.z, q.w);

    // Turns 'bone' the shortest way so that 'current' (a direction it points along) ends up along 'target'.
    static void Aim(Transform bone, Vector3 current, Vector3 target)
    {
        if (current.sqrMagnitude < 1e-8f || target.sqrMagnitude < 1e-8f) return;
        bone.rotation = Quaternion.FromToRotation(current, target) * bone.rotation;
    }

    // ======================================================================
    // Dead: the arms stay strapped to the body instead of flopping about
    // ======================================================================

    void BindArmsForRagdoll()
    {
        foreach (Arm a in new[] { leftArm, rightArm })
        {
            a.bodies = a.upper.GetComponentsInChildren<Rigidbody>(true);
            a.joints = a.upper.GetComponentsInChildren<CharacterJoint>(true);
            foreach (CharacterJoint j in a.joints) if (j) Destroy(j); // the arms just ride along with the chest
        }
        KeepArmsKinematic();

        if (collisionsIgnored) return;
        collisionsIgnored = true;
        var armCols = new List<Collider>();
        armCols.AddRange(leftArm.upper.GetComponentsInChildren<Collider>(true));
        armCols.AddRange(rightArm.upper.GetComponentsInChildren<Collider>(true));
        foreach (Collider other in GetComponentsInChildren<Collider>(true))
        {
            if (armCols.Contains(other)) continue;
            foreach (Collider c in armCols) if (c && other) Physics.IgnoreCollision(c, other, true);
        }
    }

    void KeepArmsKinematic()
    {
        foreach (Arm a in new[] { leftArm, rightArm })
        {
            if (a.bodies == null) continue;
            foreach (Rigidbody rb in a.bodies)
            {
                if (!rb || rb.isKinematic) continue;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
            }
        }
    }
}
