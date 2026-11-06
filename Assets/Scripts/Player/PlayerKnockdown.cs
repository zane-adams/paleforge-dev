using System;
using UnityEngine;

// First-person knockdown with several styles. Each style is a set of keyframed
// AnimationCurves plus a pose, all editable in the Inspector.
public class PlayerKnockdown : MonoBehaviour
{
    public enum Phase { None, Falling, Down, GettingUp }
    public enum HitFrom { Front, Side, Behind }
    public enum SelectionMode { ByHitDirection, Random, AlwaysFirst }

    [Serializable]
    public class KnockdownType
    {
        public string name = "Knockdown";
        [Tooltip("Used by ByHitDirection: which side the attacker has to be on.")]
        public HitFrom hitFrom = HitFrom.Front;

        [Header("Timing (seconds)")]
        public float fallDuration = 0.55f;
        public float downDuration = 1.5f;
        public float getUpDuration = 1.6f;

        [Header("Down Pose")]
        [Tooltip("How far the camera drops. Standing eye height minus lying eye height.")]
        public float dropDistance = 1.3f;
        [Tooltip("Negative looks up, positive looks at the floor.")]
        public float downPitch = -40f;
        [Tooltip("Side roll in degrees. Direction flips to match the side you were hit from.")]
        public float downRoll = 12f;

        [Header("Behaviour")]
        public float knockbackSpeed = 5f;
        public float impactShake = 4f;
        public bool faceAttackerOnHit = true;
        public bool faceAttackerOnGetUp = false;

        [Header("Curves (0 = standing, 1 = fully down)")]
        public AnimationCurve fallCurve;
        public AnimationCurve getUpHeight;
        public AnimationCurve getUpPitch;
        public AnimationCurve getUpRoll;
    }

    [Header("References")]
    public PlayerLook look;
    [Tooltip("Scripts turned off while knocked down. Left empty, it finds your InputManager automatically.")]
    public MonoBehaviour[] disableWhileDown;

    [Header("Selection")]
    public SelectionMode selection = SelectionMode.ByHitDirection;
    [Tooltip("Can't be knocked down again for this long after standing up.")]
    public float graceAfterGetUp = 1f;

    [Header("Physics")]
    public float knockbackDrag = 6f;
    public float gravity = -20f;

    [Header("Impact Shake")]
    public float shakeDecay = 5f;
    public float shakeFrequency = 25f;

    public KnockdownType[] types = { Backward(), Sideways(), FaceFirst() };

    public Phase CurrentPhase => phase;
    public bool IsKnockedDown => phase != Phase.None || IsHeld;
    public bool CanBeKnockedDown => phase == Phase.None && !IsHeld && Time.time >= graceEnd;
    // Grabbed by something (the boss's tentacle). Whatever is holding the player moves them and the view.
    public bool IsHeld { get; private set; }
    public KnockdownType CurrentType => current;

    public event Action<KnockdownType> KnockedDown;
    public event Action Recovered;

    private CharacterController controller;
    private PlayerHealth health;
    private bool dead;
    private KnockdownType current;
    private Phase phase;
    private float phaseTime, graceEnd, shake, rollSign = 1f;
    private Vector3 knockVel, attackerPos;
    private float verticalVel;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (!look) look = GetComponent<PlayerLook>();
        health = GetComponent<PlayerHealth>();
        if (health) health.Died += OnDied;

        // find the InputManager if nothing was assigned
        if (disableWhileDown == null || disableWhileDown.Length == 0)
        {
            foreach (MonoBehaviour mb in GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb.GetType().Name == "InputManager")
                {
                    disableWhileDown = new[] { mb };
                    break;
                }
            }
            if (disableWhileDown == null || disableWhileDown.Length == 0)
                Debug.LogWarning("PlayerKnockdown: no InputManager found. Drag it into Disable While Down.", this);
        }
    }

    void OnDestroy()
    {
        if (health) health.Died -= OnDied;
    }

    // typeIndex -1 picks a type using the Selection mode.
    public bool TryKnockDown(Vector3 attackerPosition, int typeIndex = -1)
    {
        if (!CanBeKnockedDown || types == null || types.Length == 0) return false;
        Begin(attackerPosition, typeIndex);
        return true;
    }

    // Dead players fall (if they weren't already) and never get up until Revive().
    void OnDied()
    {
        dead = true;

        if (phase == Phase.None && types != null && types.Length > 0)
            Begin(transform.position + transform.forward, 0); // collapse backward
        else if (phase == Phase.GettingUp)
        {
            phase = Phase.Down;
            phaseTime = 0f;
        }
    }

    // Something grabbed the player: controls off, weapons lowered, view locked. The holder moves them.
    public void BeginHold()
    {
        IsHeld = true;
        SetControls(false);
        if (look)
        {
            look.bobSuppressed = true;
            look.lookLocked = true;
        }
    }

    // Let go. If a knockdown (or death) started meanwhile, it carries on from here.
    public void EndHold()
    {
        if (!IsHeld) return;
        IsHeld = false;
        if (phase != Phase.None) return;
        if (look)
        {
            look.externalPosOffset = Vector3.zero;
            look.externalRotOffset = Vector3.zero;
            look.bobSuppressed = false;
            look.lookLocked = false;
        }
        if (!dead) SetControls(true);
    }

    // Clears the knockdown and hands control back (used on respawn).
    public void Revive()
    {
        dead = false;
        IsHeld = false;
        phase = Phase.None;
        knockVel = Vector3.zero;
        verticalVel = 0f;
        shake = 0f;
        graceEnd = Time.time + graceAfterGetUp;

        if (look)
        {
            look.externalPosOffset = Vector3.zero;
            look.externalRotOffset = Vector3.zero;
            look.bobSuppressed = false;
            look.lookLocked = false;
        }

        SetControls(true);
    }

    private void Begin(Vector3 attackerPosition, int typeIndex)
    {
        attackerPos = attackerPosition;
        Vector3 toAttacker = attackerPosition - transform.position;
        toAttacker.y = 0f;
        if (toAttacker.sqrMagnitude < 0.001f) toAttacker = transform.forward;
        toAttacker.Normalize();

        current = typeIndex >= 0 && typeIndex < types.Length ? types[typeIndex] : PickType(toAttacker);

        // fall away from the attacker, rolling toward the side you were pushed
        Vector3 away = -toAttacker;
        float side = Vector3.Dot(away, transform.right);
        rollSign = Mathf.Abs(side) > 0.1f ? -Mathf.Sign(side) : (UnityEngine.Random.value < 0.5f ? 1f : -1f);

        knockVel = away * current.knockbackSpeed;
        verticalVel = 0f;

        SetControls(false);
        if (look)
        {
            if (current.faceAttackerOnHit) look.FaceTowards(attackerPosition);
            look.bobSuppressed = true;
            look.lookLocked = true;
        }

        phase = Phase.Falling;
        phaseTime = 0f;
        KnockedDown?.Invoke(current);
    }

    private KnockdownType PickType(Vector3 toAttacker)
    {
        if (selection == SelectionMode.AlwaysFirst) return types[0];
        if (selection == SelectionMode.Random) return types[UnityEngine.Random.Range(0, types.Length)];

        float angle = Vector3.Angle(transform.forward, toAttacker);
        HitFrom dir = angle < 60f ? HitFrom.Front : angle > 120f ? HitFrom.Behind : HitFrom.Side;

        int matches = 0;
        foreach (KnockdownType t in types) if (t.hitFrom == dir) matches++;
        if (matches == 0) return types[UnityEngine.Random.Range(0, types.Length)];

        int pick = UnityEngine.Random.Range(0, matches);
        foreach (KnockdownType t in types)
            if (t.hitFrom == dir && pick-- == 0) return t;

        return types[0];
    }

    void Update()
    {
        if (phase == Phase.None || IsHeld) return;   // while held, the holder moves the player

        float dt = Time.deltaTime;
        phaseTime += dt;
        MoveBody(dt);

        KnockdownType k = current;
        float height, pitch, roll;

        if (phase == Phase.Falling)
        {
            float t = Mathf.Clamp01(phaseTime / k.fallDuration);
            height = pitch = roll = k.fallCurve.Evaluate(t);
            if (t >= 1f)
            {
                phase = Phase.Down;
                phaseTime = 0f;
                shake = k.impactShake; // hit the floor
            }
        }
        else if (phase == Phase.Down)
        {
            height = pitch = roll = 1f;
            if (phaseTime >= k.downDuration && !dead) // the dead stay down
            {
                phase = Phase.GettingUp;
                phaseTime = 0f;
                if (k.faceAttackerOnGetUp && look) look.FaceTowards(attackerPos);
            }
        }
        else
        {
            float t = Mathf.Clamp01(phaseTime / k.getUpDuration);
            height = k.getUpHeight.Evaluate(t);
            pitch = k.getUpPitch.Evaluate(t);
            roll = k.getUpRoll.Evaluate(t);
            if (t >= 1f)
            {
                Finish();
                return;
            }
        }

        // decaying impact shake
        shake = Mathf.Lerp(shake, 0f, 1f - Mathf.Exp(-shakeDecay * dt));
        float n = Time.time * shakeFrequency;
        float shakePitch = (Mathf.PerlinNoise(n, 0f) - 0.5f) * 2f * shake;
        float shakeRoll = (Mathf.PerlinNoise(0f, n) - 0.5f) * 2f * shake;

        if (look)
        {
            look.externalPosOffset = Vector3.down * (k.dropDistance * height);
            look.externalRotOffset = new Vector3(
                k.downPitch * pitch + shakePitch,
                0f,
                k.downRoll * rollSign * roll + shakeRoll);
        }
    }

    // The only thing moving the player while down: the shove and gravity.
    private void MoveBody(float dt)
    {
        if (!controller) return;

        knockVel = Vector3.Lerp(knockVel, Vector3.zero, 1f - Mathf.Exp(-knockbackDrag * dt));

        if (controller.isGrounded && verticalVel < 0f) verticalVel = -2f;
        verticalVel += gravity * dt;

        controller.Move((knockVel + Vector3.up * verticalVel) * dt);
    }

    private void Finish()
    {
        phase = Phase.None;
        graceEnd = Time.time + graceAfterGetUp;

        if (look)
        {
            look.externalPosOffset = Vector3.zero;
            look.externalRotOffset = Vector3.zero;
            look.bobSuppressed = false;
            look.lookLocked = false;
        }

        SetControls(true);
        Recovered?.Invoke();
    }

    private void SetControls(bool on)
    {
        if (disableWhileDown == null) return;
        foreach (MonoBehaviour script in disableWhileDown)
            if (script) script.enabled = on;
    }

    // ---------------- Default styles ----------------

    // Shoved from the front: thrown onto your back, looking up at the creature.
    static KnockdownType Backward() => new KnockdownType
    {
        name = "Backward",
        hitFrom = HitFrom.Front,
        fallDuration = 0.55f,
        downDuration = 1.5f,
        getUpDuration = 1.6f,
        dropDistance = 1.3f,
        downPitch = -40f,
        downRoll = 12f,
        knockbackSpeed = 5f,
        impactShake = 4f,
        faceAttackerOnHit = true,
        faceAttackerOnGetUp = false,
        fallCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0.5f),
            new Keyframe(0.72f, 1.08f, 2.5f, 0f),
            new Keyframe(0.86f, 0.96f),
            new Keyframe(1f, 1f)),
        getUpPitch = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.45f, 0.1f), new Keyframe(1f, 0f)),
        getUpHeight = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.3f, 0.85f), new Keyframe(0.8f, 0.08f), new Keyframe(1f, 0f)),
        getUpRoll = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.3f, -0.6f), new Keyframe(0.7f, 0.3f), new Keyframe(1f, 0f)),
    };

    // Clipped from the side: slammed onto your side with the world tipped over.
    static KnockdownType Sideways() => new KnockdownType
    {
        name = "Sideways",
        hitFrom = HitFrom.Side,
        fallDuration = 0.45f,
        downDuration = 1.2f,
        getUpDuration = 1.5f,
        dropDistance = 1.35f,
        downPitch = -5f,
        downRoll = 75f,
        knockbackSpeed = 6f,
        impactShake = 5f,
        faceAttackerOnHit = false,
        faceAttackerOnGetUp = true,
        fallCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0.8f),
            new Keyframe(0.65f, 1.12f, 3f, 0f),
            new Keyframe(0.82f, 0.94f),
            new Keyframe(1f, 1f)),
        getUpPitch = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.5f, 0.3f), new Keyframe(1f, 0f)),
        getUpHeight = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.35f, 0.8f), new Keyframe(0.85f, 0.05f), new Keyframe(1f, 0f)),
        getUpRoll = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.4f, 0.25f), new Keyframe(0.7f, -0.1f), new Keyframe(1f, 0f)),
    };

    // Hit from behind: face-first into the floor, up to your knees, then you turn to find it.
    static KnockdownType FaceFirst() => new KnockdownType
    {
        name = "Face First",
        hitFrom = HitFrom.Behind,
        fallDuration = 0.6f,
        downDuration = 1.3f,
        getUpDuration = 1.8f,
        dropDistance = 1.25f,
        downPitch = 65f,
        downRoll = 6f,
        knockbackSpeed = 4.5f,
        impactShake = 6f,
        faceAttackerOnHit = false,
        faceAttackerOnGetUp = true,
        fallCurve = new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0.3f),
            new Keyframe(0.75f, 1.06f, 2.8f, 0f),
            new Keyframe(0.88f, 0.97f),
            new Keyframe(1f, 1f)),
        getUpPitch = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.3f, 0.9f), new Keyframe(0.6f, 0.2f), new Keyframe(1f, 0f)),
        getUpHeight = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.25f, 0.7f), new Keyframe(0.55f, 0.6f), new Keyframe(0.9f, 0.05f), new Keyframe(1f, 0f)),
        getUpRoll = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.4f, -0.4f), new Keyframe(0.75f, 0.2f), new Keyframe(1f, 0f)),
    };
}