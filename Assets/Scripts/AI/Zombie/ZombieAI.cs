using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

// A slow, shambling zombie.
// - Wanders and idles around where it was placed, groaning now and then.
// - Chases the player when it sees or hears them. Usually gives up at the edge of its area,
//   but some will follow the player anywhere, through doors.
// - Joins in when it sees another zombie chasing.
// - Groups take turns attacking; the rest crowd round and wait.
// - Hit reactions for head, arms and legs; gore (severed arms, chunks, head blown off).
// - Dies with its death animation, goes limp midway, and may get back up later
//   (unless its head was destroyed).
// - Gets shoved aside by the Enforcer.
//
// Setup: put it on the zombie (the object with the Animator), add a NavMeshAgent, and use
// Tools > Zombie > Build Zombie Animator to make the controller. The ragdoll and hitboxes
// are built automatically from the humanoid rig when the game starts.
[RequireComponent(typeof(NavMeshAgent))]
public class ZombieAI : MonoBehaviour
{
    public enum State { Idle, Wander, Chase, Attack, HitReact, GiveUp, ReturnHome, Investigate, Search, Shoved, Eat, Dying, Dead, Reviving, GettingUp }

    [System.Serializable]
    public class AttackMove
    {
        public string stateName = "Attack1";
        [Tooltip("When the hit lands, as a fraction of the animation (0 to 1).")]
        [Range(0f, 1f)] public float hitTime = 0.45f;
        public float damage = 12f;
    }

    [Header("References")]
    [Tooltip("Left empty, it finds the object tagged Player.")]
    public Transform player;
    [Tooltip("Left empty, it finds the Animator on this object or its children.")]
    public Animator animator;

    [Header("Movement (zombies are slow)")]
    public float wanderSpeed = 0.35f;
    public float chaseWalkSpeed = 1f;
    [Tooltip("Each zombie gets a slightly different speed so groups don't move in step.")]
    [Range(0f, 0.5f)] public float speedVariation = 0.15f;
    public float turnSpeed = 120f;
    [Tooltip("The speed (m/s) the walk animation was made for. If the feet slide forward, raise it; if they moonwalk, lower it.")]
    public float animWalkSpeed = 0.9f;
    [Tooltip("Plays the walk animations faster or slower on top of the automatic matching (1 = normal, 2 = twice as fast).")]
    [Range(0.25f, 4f)] public float walkAnimSpeedMultiplier = 1f;

    // Set by variants such as StraitjacketZombie (not shown in the Inspector).
    [HideInInspector] public float runAnimSpeed = 0f;     // above 0: the Animator also has run clips; this is the speed they look right at
    [HideInInspector] public bool harmless;               // its attacks never do damage
    [HideInInspector] public float harmlessBump = 0.3f;   // how much a harmless hit still jolts the view
    [HideInInspector] public bool armsBound;              // its arms can't be shot off
    public event System.Action Swung;                     // the moment each attack would land

    [Header("Home Area")]
    [Tooltip("How far from its spawn point it wanders.")]
    public float wanderRadius = 5f;
    [Tooltip("How far from its spawn point it will chase before (usually) giving up.")]
    public float homeLeash = 12f;
    [Tooltip("Chance a chase continues past the leash, following the player into other areas.")]
    [Range(0f, 1f)] public float followOutsideAreaChance = 0.5f;
    public float idleTimeMin = 4f;
    public float idleTimeMax = 12f;
    [Tooltip("Chance it just keeps standing instead of wandering after an idle.")]
    [Range(0f, 1f)] public float standStillChance = 0.35f;
    [Tooltip("How long it stares after the player when it gives up, before heading home.")]
    public float giveUpStareTime = 3f;

    [Header("Player Out Of Reach")]
    [Tooltip("If you're somewhere it can't walk to (off the NavMesh), it gives up and wanders home instead of waiting at the edge.")]
    public bool leaveWhenUnreachable = true;
    [Tooltip("Seconds of not being able to reach you before it leaves.")]
    public float giveUpAfter = 2.5f;

    [Header("Senses")]
    public float sightDistance = 18f;
    [Range(0f, 360f)] public float sightAngle = 140f;
    [Tooltip("Notices the player this close even from behind.")]
    public float closeSenseRange = 2.5f;
    [Tooltip("After losing you, it stays on edge this long (seconds): it spots you from any direction, even walking home with its back to you.")]
    public float stayAlertTime = 30f;
    public float eyeHeight = 1.6f;
    public LayerMask sightBlockers = ~0;
    [Tooltip("Gives up the chase after not seeing the player for this long, and searches.")]
    public float giveUpChaseTime = 12f;
    [Tooltip("Hears gunshots within this distance if nothing solid is in the way.")]
    public float hearingRange = 12f;
    [Tooltip("Hears gunshots through walls and doors only this close.")]
    public float hearingThroughWalls = 4f;
    [Tooltip("Joins in when it sees another zombie chasing within this distance.")]
    public float joinRadius = 12f;
    public float searchTime = 5f;

    [Header("Attacks")]
    public float attackStartDistance = 1.7f;
    [Tooltip("How far a swing reaches when it lands.")]
    public float swingReach = 2.3f;
    [Range(0f, 360f)] public float swingAngle = 140f;
    [Tooltip("A different one is picked each time (never the same twice in a row).")]
    public AttackMove[] attacks =
    {
        new AttackMove { stateName = "Attack1", hitTime = 0.42f, damage = 12f },
        new AttackMove { stateName = "Attack2", hitTime = 0.45f, damage = 12f },
        new AttackMove { stateName = "Attack3", hitTime = 0.45f, damage = 12f },
        new AttackMove { stateName = "Attack4", hitTime = 0.5f, damage = 10f },
        new AttackMove { stateName = "Attack5", hitTime = 0.5f, damage = 10f },
    };
    [Tooltip("Plays the attack animations faster (1 = normal).")]
    public float attackAnimSpeed = 1.5f;
    [Tooltip("Speeds up for the last few metres when it's its turn to attack.")]
    public float lungeSpeedMultiplier = 1.4f;
    [Tooltip("Rest between this zombie's own attacks.")]
    public float attackRest = 0.6f;
    [Tooltip("How many zombies can attack at the same time. The others wait their turn.")]
    public int maxAttackersAtOnce = 2;
    [Tooltip("Zombies waiting their turn press in to about this distance (they never back off).")]
    public float crowdDistance = 1.1f;
    [Tooltip("Camera shake when a hit lands.")]
    public float hitCameraShake = 1f;

    [Header("Spacing")]
    [Tooltip("Zombies keep at least this far apart when closing in, spreading round the player instead of bunching up.")]
    public float personalSpace = 1.1f;
    [Tooltip("Spacing kicks in within this distance of the player.")]
    public float spreadDistance = 6f;

    [Header("Flanking (groups only)")]
    [Tooltip("Chance a zombie is a flanker. In a group, flankers circle round to your side or back instead of queuing in front.")]
    [Range(0f, 1f)] public float flankerChance = 0.25f;
    [Tooltip("How far from the player flankers circle.")]
    public float flankDistance = 1.3f;
    [Tooltip("Flankers start circling once they're this close.")]
    public float flankStartDistance = 7f;
    [Tooltip("A flanker behind you can attack even while another zombie is attacking from the front.")]
    public bool flankersCanJoinAttack = true;
    [Tooltip("Zombies chasing within this distance of the player count as a group.")]
    public float groupRadius = 8f;

    [Header("Head Look")]
    [Tooltip("Turns its head to stare at the player while chasing.")]
    public bool headLook = true;
    [Tooltip("1 = locked on. Lower lets more of the animation's head sway through.")]
    [Range(0f, 1f)] public float headLookStrength = 0.85f;
    [Tooltip("How far it can turn its head to the side (degrees).")]
    public float headLookMaxAngle = 75f;

    [Header("Health")]
    public float maxHealth = 100f;
    public float headMultiplier = 2.5f;
    public float torsoMultiplier = 1f;
    public float limbMultiplier = 0.6f;
    [Tooltip("A new hit reaction can't start until this long after the last.")]
    public float flinchCooldown = 1f;
    [Tooltip("Speeds up the hit reaction animations.")]
    public float hitReactSpeed = 1.3f;
    [Tooltip("Body shots rock the upper body back this many degrees.")]
    public float torsoFlinch = 12f;

    [Header("Gore")]
    [Tooltip("Total damage to an arm that blows it off.")]
    public float armSeverDamage = 45f;
    [Tooltip("Damage in one shot (all pellets together) that always blows chunks out.")]
    public float chunkDamage = 30f;
    [Tooltip("Chance a smaller hit still blows a chunk out.")]
    [Range(0f, 1f)] public float chunkChance = 0.35f;
    [Tooltip("Damage to the head in one shot that blows it apart.")]
    public float headExplodeDamage = 45f;
    [Tooltip("Chance a killing headshot blows the head apart anyway.")]
    [Range(0f, 1f)] public float headExplodeOnKillChance = 0.25f;

    [Header("Death")]
    [Tooltip("Goes limp somewhere between these points of the death animation (0 to 1).")]
    [Range(0f, 1f)] public float ragdollAtMin = 0.35f;
    [Range(0f, 1f)] public float ragdollAtMax = 0.6f;
    [Tooltip("Killed by this much damage in one shot (a close shotgun blast) = thrown straight into a ragdoll.")]
    public float blowbackDamage = 50f;
    public float deathImpulse = 25f;

    [Header("Getting Back Up")]
    [Range(0f, 1f)] public float reviveChance = 0.35f;
    public float reviveDelayMin = 6f;
    public float reviveDelayMax = 15f;
    [Tooltip("Health when it gets up, as a fraction of max.")]
    [Range(0.05f, 1f)] public float reviveHealth = 0.4f;
    public int maxRevives = 1;
    [Tooltip("Twitches for this long before getting up.")]
    public float twitchTime = 2.5f;
    public float twitchStrength = 6f;
    [Tooltip("Where to start in the get-up animation (0 to 1). Raise it to skip the start.")]
    [Range(0f, 0.9f)] public float getUpStartTime = 0f;
    [Tooltip("How long the body blends from where it lies into the get-up animation.")]
    public float getUpBlendTime = 0.6f;

    [Header("Enforcer Shove")]
    public float shoveRadius = 1.2f;
    public float shoveDistance = 1.2f;
    public float shoveLean = 35f;
    public float shoveTime = 0.8f;

    [Header("Player Collision")]
    [Tooltip("The player can walk through a zombie when it's this close to a wall (stops them jamming together).")]
    public float wallClearance = 0.6f;

    [Header("Doors")]
    public float doorPushReach = 1f;
    [Range(0.1f, 1f)] public float doorPushStrength = 0.45f;

    [Header("Audio (optional)")]
    public AudioClip[] groans;
    public AudioClip[] attackSounds;
    public AudioClip[] hurtSounds;
    public AudioClip[] deathSounds;
    public AudioClip goreSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    // ---------------- Runtime ----------------

    public static readonly List<ZombieAI> All = new List<ZombieAI>();
    static readonly List<ZombieAI> attackers = new List<ZombieAI>();
    static CreatureAI[] enforcers = new CreatureAI[0];
    static NavMeshAgent[] enforcerAgents = new NavMeshAgent[0];
    static float nextEnforcerScan;

    public State CurrentState => state;
    public bool IsDead => state == State.Dying || state == State.Dead || state == State.Reviving || state == State.GettingUp;
    public float Health => health;

    private State state = State.Idle;
    private NavMeshAgent agent;
    private ZombieBody body;
    private AudioSource audioSource;
    private PlayerHealth playerHealth;
    private PlayerLook playerLook;
    private CharacterController playerController;

    private Vector3 home;
    private Quaternion homeRotation;
    private float health;
    private float speedFactor = 1f;
    private float stateTimer, timer;
    private float nextSenseTime, nextGroanTime, nextDoorCheck, nextRepath;
    private float lastSeenTime = -99f;
    private Vector3 lastKnownPos;
    private bool seesPlayer;
    private bool persistent;           // follows outside its home area
    private float alertUntil = -1f;    // on edge after a chase: sees all round until then
    private float reachCheckTimer, unreachableTime, ignoreUntil = -1f;
    private bool playerReachable = true, rawReachable = true;
    private float reachFlipTime;
    private NavMeshPath reachPath;
    private bool Ignoring => Time.time < ignoreUntil && !playerReachable;   // gave up: you're where it can't go
    private float lastAttackEnd = -99f, waitingSince = -1f, tokenSince;
    private float rollUntil;
    private bool isFlanker, inGroup, holding;
    private static bool feederChosen;
    private float flankAngle, nextFlankPick;
    private int lastAttack = -1, currentAttack;
    private bool attackLanded;
    private float hitReactStart = -99f;
    private Vector3 noisePos;
    private Vector3 shoveVelocity;
    private float shoveCooldown;
    private Vector3 lastPos, smoothVel;
    private float idleVariant, idleTarget, nextIdleChange;
    private int revives;
    private bool canRevive;
    private bool freeGetUp;   // getting up without having been killed (woken off a rope, knocked over): not a revive
    private float reviveAt, nextTwitch;
    private int rollAttempts;
    private float ragdollAt, deathTimer;
    private bool headDestroyed;
    private readonly float[] limbDamage = new float[6];

    // hits collected during a frame (all shotgun pellets count as one blast)
    private readonly float[] burst = new float[6];
    private ZombieHitbox burstBox;
    private Vector3 burstPoint, burstDir;
    private float burstTotal, burstBiggest;
    private bool hasBurst;

    private readonly RaycastHit[] rayBuffer = new RaycastHit[16];
    private readonly Collider[] overlapBuffer = new Collider[16];
    private float nextCollisionCheck;

    static readonly int MoveXId = Animator.StringToHash("MoveX");
    static readonly int MoveZId = Animator.StringToHash("MoveZ");
    static readonly int LocoSpeedId = Animator.StringToHash("LocoSpeed");
    static readonly int IdleVariantId = Animator.StringToHash("IdleVariant");
    static readonly int HitSpeedId = Animator.StringToHash("HitSpeed");
    static readonly int AttackSpeedId = Animator.StringToHash("AttackSpeed");

    void Reset()
    {
        // keep the zombie's ragdoll colliders out of the NavMesh bake
        NavMeshModifier mod = GetComponent<NavMeshModifier>();
        if (!mod) mod = gameObject.AddComponent<NavMeshModifier>();
        mod.ignoreFromBuild = true;
    }

    void OnEnable() => All.Add(this);

    void OnDisable()
    {
        All.Remove(this);
        attackers.Remove(this);
    }

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (!animator) animator = GetComponentInChildren<Animator>();
        if (animator)
        {
            animator.applyRootMotion = false;
            if (!animator.isHuman) Debug.LogWarning($"Zombie '{name}': the model's Rig isn't Humanoid, so the ragdoll and gore can't be built.", this);
        }

        body = GetComponent<ZombieBody>();
        if (!body) body = gameObject.AddComponent<ZombieBody>();
        body.Init(animator, this);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.spatialBlend = 1f;
        audioSource.minDistance = 1.5f;
        audioSource.maxDistance = 25f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.playOnAwake = false;
        if (!GetComponent<ZombieFootsteps>()) gameObject.AddComponent<ZombieFootsteps>();   // footsteps

        home = transform.position;
        homeRotation = transform.rotation;
        homeScale = transform.localScale;
        health = maxHealth;
        speedFactor = 1f + Random.Range(-speedVariation, speedVariation);
        isFlanker = Random.value < flankerChance;
        lastPos = transform.position;
    }

    void Start()
    {
        if (!player)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p) player = p.transform;
        }
        if (player)
        {
            playerHealth = player.GetComponentInParent<PlayerHealth>();
            playerLook = player.GetComponentInParent<PlayerLook>();
            playerController = player.GetComponentInParent<CharacterController>();
        }

        agent.updateRotation = false;
        agent.stoppingDistance = 0f;
        agent.acceleration = 3f;
        agent.autoBraking = true;
        agent.avoidancePriority = Random.Range(50, 70); // the Enforcer (priority 0) barges through
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
        if (agent.radius < 0.35f) agent.radius = 0.35f;

        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            agent.Warp(hit.position);
        home = transform.position; // the spot on the NavMesh it'll return to

        // don't let a group move in lockstep
        if (animator && animator.runtimeAnimatorController)
        {
            animator.Play("Locomotion", 0, Random.value);
            animator.SetFloat(LocoSpeedId, 1f);
            animator.SetFloat(HitSpeedId, hitReactSpeed);
        }

        idleVariant = idleTarget = Random.Range(0, 3);
        nextSenseTime = Time.time + Random.Range(0f, 0.25f);
        nextGroanTime = Time.time + Random.Range(2f, 10f);
        EnterIdle();
    }

    // ======================================================================
    // Update
    // ======================================================================

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        stateTimer += dt;

        if (Time.time >= nextEnforcerScan) ScanEnforcers();

        if (!IsDead && state != State.Shoved)
        {
            if (Time.time >= nextSenseTime)
            {
                nextSenseTime = Time.time + 0.2f;
                if (leaveWhenUnreachable) CheckReachable(0.2f);
                Sense();
            }
            CheckEnforcerShove();
        }

        switch (state)
        {
            case State.Idle: UpdateIdle(); break;
            case State.Wander: UpdateWander(); break;
            case State.Chase: UpdateChase(dt); break;
            case State.Attack: UpdateAttack(dt); break;
            case State.HitReact: UpdateHitReact(); break;
            case State.GiveUp: UpdateGiveUp(dt); break;
            case State.ReturnHome: UpdateReturnHome(); break;
            case State.Investigate: UpdateInvestigate(); break;
            case State.Search: UpdateSearch(dt); break;
            case State.Shoved: UpdateShoved(dt); break;
            case State.Eat: UpdateEat(dt); break;
            case State.Dying: UpdateDying(); break;
            case State.Dead: UpdateDead(dt); break;
            case State.Reviving: UpdateReviving(); break;
            case State.GettingUp: UpdateGettingUp(); break;
        }

        if (!IsDead)
        {
            UpdateFacing(dt);
            UpdateDoors();
            UpdateGroans();
            UpdateHeadLook();
        }
        UpdateAnimator(dt);
        UpdatePlayerCollision();
    }

    // Nothing collides once the player is dead. Otherwise the player passes through zombies that are dead (or dying), and through ones pressed
    // against a wall, where the two would otherwise squeeze and jitter against each other.
    void UpdatePlayerCollision()
    {
        if (Time.time < nextCollisionCheck) return;
        nextCollisionCheck = Time.time + 0.2f;
        bool playerDead = playerHealth && playerHealth.IsDead;
        body.SetPlayerCollision(!IsDead && !playerDead && !NearWall());
    }

    bool NearWall()
    {
        Vector3 c = transform.position + Vector3.up * 1f;
        int n = Physics.OverlapSphereNonAlloc(c, wallClearance, overlapBuffer, sightBlockers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider col = overlapBuffer[i];
            if (!col || col.attachedRigidbody) continue;               // moving things (bodies, gibs) don't count
            if (col is CharacterController) continue;                   // the player
            if (player && col.transform.IsChildOf(player.root)) continue;
            return true;
        }
        return false;
    }

    void LateUpdate()
    {
        if (hasBurst) ProcessBurst();
        body.LateTick(Time.deltaTime);
    }

    // ======================================================================
    // Senses
    // ======================================================================

    void Sense()
    {
        if (!player) return;
        bool playerDead = playerHealth && playerHealth.IsDead;
        seesPlayer = !playerDead && !Ignoring && CanSeePlayer();
        if (seesPlayer)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.position;
        }
        inGroup = CountChasersNearPlayer() >= 2;

        switch (state)
        {
            case State.Idle:
            case State.Wander:
            case State.ReturnHome:
            case State.Investigate:
            case State.Search:
                if (seesPlayer && (persistent || InHomeArea(player.position) || InHomeArea(transform.position)))
                    StartChase(false);
                else if (!playerDead) TryJoinOthers();
                break;
            case State.GiveUp:
                if (seesPlayer && (InHomeArea(player.position) || persistent)) StartChase(persistent);
                break;
        }
    }

    bool CanSeePlayer()
    {
        Vector3 eye = EyePosition();
        Vector3 target = PlayerCenter();
        Vector3 to = target - eye;
        float dist = to.magnitude;
        if (dist > sightDistance) return false;

        bool close = dist <= closeSenseRange || Time.time < alertUntil;
        Vector3 flat = to; flat.y = 0f;
        if (!close && Vector3.Angle(transform.forward, flat) > sightAngle * 0.5f) return false;

        return ClearLine(eye, target);
    }

    bool CanSee(Vector3 point, float range)
    {
        Vector3 eye = EyePosition();
        Vector3 to = point - eye;
        if (to.magnitude > range) return false;
        Vector3 flat = to; flat.y = 0f;
        if (Vector3.Angle(transform.forward, flat) > sightAngle * 0.5f) return false;
        return ClearLine(eye, point);
    }

    // True if nothing but zombies and the player is in the way.
    bool ClearLine(Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        float dist = d.magnitude;
        if (dist < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(from, d / dist, rayBuffer, dist, sightBlockers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = rayBuffer[i].collider;
            if (!c) continue;
            if (player && c.transform.IsChildOf(player.root)) continue;
            if (c.GetComponent<ZombieHitbox>() || c.GetComponentInParent<ZombieAI>()) continue;
            if (c.GetComponent<ImpactClink>()) continue;
            if (c.GetComponentInParent<CreatureAI>()) continue;
            return false;
        }
        return true;
    }

    Vector3 EyePosition()
    {
        Transform head = body ? body.Head : null;
        if (head && !body.HeadDestroyed && !body.IsRagdoll) return head.position;
        return transform.position + Vector3.up * eyeHeight;
    }

    Vector3 PlayerCenter()
    {
        if (playerController) return player.TransformPoint(playerController.center);
        return player.position + Vector3.up;
    }

    void TryJoinOthers()
    {
        if (Ignoring) return;
        foreach (ZombieAI other in All)
        {
            if (other == this || other.state != State.Chase) continue;
            if ((other.transform.position - transform.position).sqrMagnitude > joinRadius * joinRadius) continue;
            if (!CanSee(other.transform.position + Vector3.up * 1.2f, joinRadius)) continue;
            lastKnownPos = other.lastKnownPos;
            lastSeenTime = Mathf.Max(lastSeenTime, other.lastSeenTime);
            StartChase(other.persistent);
            return;
        }
    }

    // Can it actually walk up to you? Not if you're off the NavMesh (further than it can swing from the edge),
    // or the only route there is cut off.
    bool PlayerReachable()
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh || !player) return true;
        if (!NavMesh.SamplePosition(player.position, out NavMeshHit hit, 2f, agent.areaMask)) return false;
        Vector3 gap = hit.position - player.position;
        if (Mathf.Abs(gap.y) > 1.5f) return false;
        gap.y = 0f;
        if (gap.magnitude > Mathf.Max(0.5f, attackStartDistance * 0.8f)) return false;   // too far in to hit from the edge
        if (reachPath == null) reachPath = new NavMeshPath();
        if (!agent.CalculatePath(hit.position, reachPath)) return false;
        return reachPath.status == NavMeshPathStatus.PathComplete;
    }

    void CheckReachable(float dt)
    {
        if (!player || IsDead) return;
        bool pursuing = state == State.Chase || state == State.Attack || state == State.Investigate || state == State.Search;
        if (!pursuing && Time.time >= ignoreUntil) { playerReachable = rawReachable = true; unreachableTime = 0f; return; }   // not after you: no need to check
        reachCheckTimer -= dt;
        if (reachCheckTimer <= 0f)
        {
            reachCheckTimer = 0.4f;
            rawReachable = PlayerReachable();
        }
        // settle on an answer first (at the edge of a safe area it can flick back and forth)
        if (rawReachable == playerReachable) reachFlipTime = 0f;
        else
        {
            reachFlipTime += dt;
            if (reachFlipTime >= (rawReachable ? 1f : 0.6f)) { playerReachable = rawReachable; reachFlipTime = 0f; }
        }
        // while it still can't get to you, it keeps ignoring you (until you come back out)
        if (!playerReachable && Time.time < ignoreUntil) ignoreUntil = Mathf.Max(ignoreUntil, Time.time + 1f);

        if (!pursuing || playerReachable) { unreachableTime = 0f; return; }
        unreachableTime += dt;
        if (unreachableTime < giveUpAfter) return;

        // gives up and heads home
        unreachableTime = 0f;
        ignoreUntil = Time.time + 1f;
        attackers.Remove(this);
        ReturnHome();
    }

    bool InHomeArea(Vector3 p)
    {
        Vector3 d = p - home; d.y = 0f;
        return d.sqrMagnitude <= homeLeash * homeLeash;
    }

    // Rotting ears: only fairly close sounds, and walls muffle them a lot.
    bool CanHear(Vector3 position)
    {
        Vector3 d = position - transform.position; d.y = 0f;
        float dist = d.magnitude;
        if (dist > hearingRange) return false;
        if (dist <= hearingThroughWalls) return true;
        // further than that, it has to be in the same space (nothing solid in between)
        return ClearLine(EyePosition(), position + Vector3.up * 0.5f);
    }

    // Called by guns (and anything noisy). Zombies in range come to investigate.
    public static void AlertAll(Vector3 position, float radius)
    {
        float r2 = radius * radius;
        foreach (ZombieAI z in All)
            if ((z.transform.position - position).sqrMagnitude <= r2) z.HearNoise(position);
        SittingZombie.NoiseAt(position, radius);   // sleepers (switched off, so not in the list above)
    }

    // Straight into a chase after the player, wherever they are (jump scares, ambushes).
    public void Aggro()
    {
        if (IsDead) return;
        if (!enabled) enabled = true;
        lastSeenTime = Time.time;
        if (player) lastKnownPos = player.position;
        StartChase(true);
    }

    public void HearNoise(Vector3 position)
    {
        if (!enabled)
        {
            SittingZombie sz = GetComponent<SittingZombie>();
            if (sz && sz.Asleep && sz.HearsShot(position, sz.gunshotHearing)) sz.Wake();   // a gunshot close by (not through walls) wakes it
            return;
        }
        if (IsDead || Ignoring || !CanHear(position)) return;
        switch (state)
        {
            case State.Idle:
            case State.Wander:
            case State.ReturnHome:
            case State.Search:
            case State.Investigate:
                if (!persistent && !InHomeArea(position) && !InHomeArea(transform.position)) return;
                noisePos = position;
                SetState(State.Investigate);
                Go(noisePos, Mathf.Lerp(wanderSpeed, chaseWalkSpeed, 0.5f));
                break;
        }
    }

    // ======================================================================
    // States
    // ======================================================================

    void SetState(State s)
    {
        // a chase just ended (you got away, or left its area): it stays on edge for a while
        if ((state == State.Chase || state == State.Attack) && s != State.Chase && s != State.Attack && s != State.HitReact)
            alertUntil = Time.time + stayAlertTime;
        if (s != State.Attack && (state == State.Attack || s != State.Chase)) ReleaseToken();
        if (s != State.Chase) waitingSince = -1f;
        state = s;
        stateTimer = 0f;
    }

    void EnterIdle()
    {
        // anything that ends away from home (a chase, a search, a shove) heads back first
        if (!AtHome())
        {
            ReturnHome();
            return;
        }
        SetState(State.Idle);
        Stop();
        timer = Random.Range(idleTimeMin, idleTimeMax);
    }

    bool AtHome()
    {
        Vector3 d = transform.position - home; d.y = 0f;
        return d.magnitude <= wanderRadius + 1f;
    }

    void ReturnHome()
    {
        persistent = false;
        SetState(State.ReturnHome);
        nextRepath = 0f;
        Go(home, wanderSpeed);
    }

    void UpdateIdle()
    {
        if (stateTimer < timer) return;
        if (Random.value < standStillChance) { EnterIdle(); return; }

        Vector2 r = Random.insideUnitCircle * wanderRadius;
        if (NavMesh.SamplePosition(home + new Vector3(r.x, 0f, r.y), out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            SetState(State.Wander);
            Go(hit.position, wanderSpeed);
        }
        else EnterIdle();
    }

    void UpdateWander()
    {
        if (Arrived() || stateTimer > 30f) EnterIdle();
    }

    void StartChase(bool joinPersistent)
    {
        if (state == State.Chase || state == State.Attack) return;
        bool wasChasing = state == State.GiveUp;
        if (!wasChasing) persistent = joinPersistent || Random.value < followOutsideAreaChance;
        if (seesPlayer || lastSeenTime < 0f) { lastSeenTime = Time.time; if (player) lastKnownPos = player.position; }
        SetState(State.Chase);
        nextRepath = 0f;
        if (!wasChasing) Groan(1f);
    }

    void UpdateChase(float dt)
    {
        if (!player) { EnterIdle(); return; }

        if (playerHealth && playerHealth.IsDead)
        {
            SetState(State.Eat);
            return;
        }

        // lost them: go and look where they were last seen
        if (Time.time - lastSeenTime > giveUpChaseTime)
        {
            SetState(State.Investigate);
            noisePos = lastKnownPos;
            Go(noisePos, chaseWalkSpeed);
            return;
        }

        // not one of the followers: stop at the edge of home
        if (!persistent && !InHomeArea(player.position) && !InHomeArea(transform.position + (player.position - transform.position).normalized))
        {
            SetState(State.GiveUp);
            Stop();
            return;
        }

        Vector3 target = seesPlayer ? player.position : lastKnownPos;
        float dist = FlatDistance(transform.position, player.position);

        bool hasToken = attackers.Contains(this);
        bool close = dist <= attackStartDistance + 2.5f;

        // flankers in a group only go for the attack once they're off to the side or behind
        bool flanking = isFlanker && inGroup && seesPlayer;
        bool inPosition = !flanking || AngleFromPlayerView() > 70f;

        if (!hasToken && close && seesPlayer && inPosition && Time.time - lastAttackEnd >= attackRest)
        {
            if (waitingSince < 0f) waitingSince = Time.time;
            hasToken = RequestToken();
        }
        else if (!close) waitingSince = -1f;

        if (hasToken)
        {
            if (dist <= attackStartDistance && seesPlayer) { StartAttack(); return; }
            // can't reach them (stuck behind something?): let someone else have a go
            if (Time.time - tokenSince > 4f)
            {
                ReleaseToken();
                lastAttackEnd = Time.time;
                waitingSince = Time.time;
            }
            if (dist < 3.5f) Go(target, chaseWalkSpeed * lungeSpeedMultiplier); // lunge in
            else Chase(target);
        }
        else if (flanking && dist < flankStartDistance)
        {
            Flank(dt);
        }
        else if (dist < spreadDistance && seesPlayer && SpreadTarget(dist, out Vector3 spreadSpot))
        {
            // others are in the way: come in at a different angle instead of piling up behind them
            if (dist <= crowdDistance + 0.2f) { if (!holding) { holding = true; Stop(); } }
            else Chase(spreadSpot);
        }
        else if (dist <= crowdDistance && seesPlayer)
        {
            // as close as it can get without its turn: hold here, pressing in (never backs off)
            if (!holding) { holding = true; Stop(); }
        }
        else if (holding && dist <= crowdDistance + 0.5f && seesPlayer)
        {
            // still close enough: stay put rather than twitch back and forth
        }
        else Chase(target);
    }

    // ---------------- Spacing ----------------

    // If other zombies are crowding the same side of the player, pick a nearby angle that's free.
    // Returns false when there's room where it already is.
    bool SpreadTarget(float dist, out Vector3 spot)
    {
        spot = default;
        Vector3 from = transform.position - player.position; from.y = 0f;
        if (from.sqrMagnitude < 0.0001f) return false;
        float myAngle = Mathf.Atan2(from.x, from.z) * Mathf.Rad2Deg;
        float ring = Mathf.Max(crowdDistance, Mathf.Min(dist, spreadDistance) * 0.85f);

        // how wide a gap (in degrees) one zombie needs at this distance
        float need = Mathf.Rad2Deg * (personalSpace / Mathf.Max(0.5f, ring));
        float push = 0f;
        bool crowded = false;
        foreach (ZombieAI z in All)
        {
            if (z == this || z.IsDead || (z.state != State.Chase && z.state != State.Attack)) continue;
            Vector3 o = z.transform.position - player.position; o.y = 0f;
            if (o.magnitude > spreadDistance + 1f) continue;
            // only those nearer the player (or about level) are in our way
            if (o.magnitude > from.magnitude + 0.6f) continue;
            float gap = Mathf.DeltaAngle(Mathf.Atan2(o.x, o.z) * Mathf.Rad2Deg, myAngle);
            if (Mathf.Abs(gap) >= need) continue;
            crowded = true;
            float side = Mathf.Abs(gap) < 1f ? (GetInstanceID() > z.GetInstanceID() ? 1f : -1f) : Mathf.Sign(gap);
            push += side * (need - Mathf.Abs(gap));
        }
        if (!crowded) return false;

        float angle = (myAngle + Mathf.Clamp(push, -60f, 60f)) * Mathf.Deg2Rad;
        spot = player.position + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * ring;
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 1f, NavMesh.AllAreas)) spot = hit.position;
        return true;
    }

    // ---------------- Flanking ----------------

    // Circles round to a spot beside or behind the player (relative to where they're looking,
    // so turning to face it makes it keep going round).
    void Flank(float dt)
    {
        Vector3 fwd = player.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 from = transform.position - player.position; from.y = 0f;
        float myAngle = Vector3.SignedAngle(fwd, from, Vector3.up);

        if (Time.time >= nextFlankPick) PickFlankAngle(myAngle);

        // go round in steps, wider while it still has a long way to go
        float remaining = Mathf.DeltaAngle(myAngle, flankAngle);
        float step = myAngle + Mathf.Clamp(remaining, -70f, 70f);
        float radius = Mathf.Abs(remaining) > 30f ? flankDistance + 1f : flankDistance;
        Vector3 spot = player.position + Quaternion.Euler(0f, step, 0f) * fwd * radius;

        Vector3 d = spot - transform.position; d.y = 0f;
        if (holding && (Mathf.Abs(remaining) > 35f || d.magnitude > 1f)) holding = false;
        if (!holding && Mathf.Abs(remaining) < 20f && d.magnitude < 0.5f) { holding = true; Stop(); }
        if (holding) return; // in position: wait for an opening

        if (Time.time < nextRepath) return;
        nextRepath = Time.time + 0.35f;
        if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) spot = hit.position;
        else { nextFlankPick = 0f; return; } // blocked: try another side
        Go(spot, chaseWalkSpeed);
    }

    // Beside or behind the player, away from where other zombies already are.
    void PickFlankAngle(float myAngle)
    {
        nextFlankPick = Time.time + Random.Range(5f, 8f);
        float[] options = { 100f, -100f, 145f, -145f, 180f };
        Vector3 fwd = player.forward; fwd.y = 0f;
        float best = float.MaxValue;

        foreach (float option in options)
        {
            float score = Mathf.Abs(Mathf.DeltaAngle(myAngle, option)) * 0.01f + Random.value * 0.3f;
            foreach (ZombieAI z in All)
            {
                if (z == this || (z.state != State.Chase && z.state != State.Attack)) continue;
                Vector3 o = z.transform.position - player.position; o.y = 0f;
                if (o.magnitude > groupRadius) continue;
                float gap = Mathf.Abs(Mathf.DeltaAngle(Vector3.SignedAngle(fwd, o, Vector3.up), option));
                if (gap < 45f) score += (45f - gap) / 45f * 2f; // crowded
            }
            if (score < best) { best = score; flankAngle = option; }
        }
    }

    // 0 = right in front of where the player is looking, 180 = directly behind them.
    float AngleFromPlayerView()
    {
        if (!player) return 0f;
        Vector3 fwd = player.forward; fwd.y = 0f;
        Vector3 to = transform.position - player.position; to.y = 0f;
        if (to.sqrMagnitude < 0.0001f || fwd.sqrMagnitude < 0.0001f) return 0f;
        return Vector3.Angle(fwd, to);
    }

    int CountChasersNearPlayer()
    {
        if (!player) return 0;
        int n = 0;
        float r2 = groupRadius * groupRadius;
        foreach (ZombieAI z in All)
        {
            if (z.state != State.Chase && z.state != State.Attack) continue;
            Vector3 d = z.transform.position - player.position; d.y = 0f;
            if (d.sqrMagnitude <= r2) n++;
        }
        return n;
    }

    void Chase(Vector3 target)
    {
        if (Time.time < nextRepath) return;
        nextRepath = Time.time + 0.3f;
        Go(target, chaseWalkSpeed);
    }

    bool RequestToken()
    {
        if (attackers.Contains(this)) return true;
        attackers.RemoveAll(z => !z || z.state != State.Attack && z.state != State.Chase);

        // a flanker that's got round behind the player doesn't queue
        bool sneaky = isFlanker && AngleFromPlayerView() > 110f;
        int limit = Mathf.Max(1, maxAttackersAtOnce) + (sneaky && flankersCanJoinAttack ? 1 : 0);
        if (attackers.Count >= limit) return false;

        // the closest zombie that's ready goes first
        if (!sneaky)
        {
            float myDist = FlatDistance(transform.position, player.position);
            foreach (ZombieAI z in All)
            {
                if (z == this || z.state != State.Chase || attackers.Contains(z)) continue;
                if (!z.seesPlayer || Time.time - z.lastAttackEnd < z.attackRest) continue;
                if (FlatDistance(z.transform.position, player.position) < myDist - 0.1f) return false;
            }
        }

        attackers.Add(this);
        tokenSince = Time.time;
        return true;
    }

    void ReleaseToken()
    {
        attackers.Remove(this);
    }

    void StartAttack()
    {
        if (attacks == null || attacks.Length == 0) { lastAttackEnd = Time.time; return; }
        int i = Random.Range(0, attacks.Length);
        if (attacks.Length > 1 && i == lastAttack) i = (i + Random.Range(1, attacks.Length)) % attacks.Length;
        lastAttack = currentAttack = i;
        attackLanded = false;

        SetState(State.Attack);
        if (!attackers.Contains(this)) attackers.Add(this);
        Stop();
        CrossFade(attacks[i].stateName, 0.15f);
        Play(attackSounds, 1f);
    }

    void UpdateAttack(float dt)
    {
        AttackMove move = attacks[currentAttack];
        bool inState = InState(move.stateName, out float t);

        if (inState && !attackLanded && t >= move.hitTime)
        {
            attackLanded = true;
            Swung?.Invoke();
            TryHitPlayer(move.damage);
        }

        bool finished = (stateTimer > 0.3f && !inState) || (inState && t >= 0.95f) || stateTimer > 5f;
        if (finished)
        {
            lastAttackEnd = Time.time;
            ReleaseToken();
            SetState(State.Chase);
            nextRepath = 0f;
        }
    }

    void TryHitPlayer(float damage)
    {
        if (!player || (playerHealth && playerHealth.IsDead)) return;
        Vector3 to = player.position - transform.position; to.y = 0f;
        if (to.magnitude > swingReach) return;
        if (Vector3.Angle(transform.forward, to) > swingAngle * 0.5f) return;

        if (harmless)
        {
            if (playerLook && harmlessBump > 0f) playerLook.AddShake(harmlessBump, to.normalized, false);
            return;
        }
        if (playerHealth) playerHealth.TakeDamage(damage);
        if (playerLook) playerLook.AddShake(hitCameraShake, to.normalized);
    }

    void UpdateGiveUp(float dt)
    {
        Stop();
        if (stateTimer >= giveUpStareTime)
        {
            ReturnHome();
        }
    }

    void UpdateReturnHome()
    {
        Vector3 d = transform.position - home; d.y = 0f;
        if (d.magnitude <= Mathf.Max(1f, wanderRadius * 0.5f))
        {
            SetState(State.Idle);
            Stop();
            timer = Random.Range(idleTimeMin, idleTimeMax);
            return;
        }
        // keep heading home (re-asks for a path now and then in case it got stuck or pushed off course)
        if (Time.time >= nextRepath || Arrived())
        {
            nextRepath = Time.time + 2f;
            Go(home, wanderSpeed);
        }
    }

    void UpdateInvestigate()
    {
        if (Arrived() || stateTimer > 25f)
        {
            SetState(State.Search);
            Stop();
            idleTarget = 3f; // the searching idle
        }
    }

    void UpdateSearch(float dt)
    {
        if (stateTimer >= searchTime)
        {
            idleTarget = Random.Range(0, 3);
            EnterIdle(); // heads home if it isn't there
        }
    }

    void UpdateEat(float dt)
    {
        if (!player) return;
        if (playerHealth && !playerHealth.IsDead) { EnterIdle(); return; }

        float dist = FlatDistance(transform.position, player.position);
        bool eating = InState("Eat", out _) || InState("EatLoop", out _);
        if (!eating && dist > 0.75f && stateTimer < 5f)
        {
            if (Time.time >= nextRepath) { nextRepath = Time.time + 0.4f; Go(player.position, chaseWalkSpeed); }
            return;
        }
        if (!eating)
        {
            Stop();
            CrossFade("Eat", 0.3f);
            // the first one to feed: turn the dead player's view toward it
            if (playerLook && !feederChosen) { feederChosen = true; playerLook.FaceTowards(transform.position); }
        }
    }

    // ======================================================================
    // Enforcer shove
    // ======================================================================

    static void ScanEnforcers()
    {
        nextEnforcerScan = Time.time + 2f;
        enforcers = FindObjectsByType<CreatureAI>(FindObjectsSortMode.None);
        enforcerAgents = new NavMeshAgent[enforcers.Length];
        for (int i = 0; i < enforcers.Length; i++)
        {
            enforcerAgents[i] = enforcers[i].GetComponent<NavMeshAgent>();
            if (enforcerAgents[i]) enforcerAgents[i].avoidancePriority = 0; // zombies get out of his way
        }
    }

    void CheckEnforcerShove()
    {
        if (Time.time < shoveCooldown) return;
        for (int i = 0; i < enforcers.Length; i++)
        {
            CreatureAI e = enforcers[i];
            NavMeshAgent ea = enforcerAgents[i];
            if (!e || !ea || !ea.isActiveAndEnabled) continue;

            Vector3 v = ea.velocity; v.y = 0f;
            if (v.sqrMagnitude < 0.6f * 0.6f) continue;

            Vector3 to = transform.position - e.transform.position; to.y = 0f;
            if (to.magnitude > shoveRadius) continue;
            if (Vector3.Dot(v.normalized, to.normalized) < 0.1f) continue; // he's not heading into us

            // knocked forward and off to the side of his path
            Vector3 side = Vector3.Cross(Vector3.up, v.normalized);
            if (Vector3.Dot(side, to) < 0f) side = -side;
            Vector3 dir = (side * 0.75f + v.normalized * 0.55f).normalized;
            Shove(dir);
            return;
        }
    }

    public void Shove(Vector3 direction)
    {
        if (IsDead) return;
        if (state == State.Attack) { lastAttackEnd = Time.time; ReleaseToken(); }
        shoveCooldown = Time.time + shoveTime + 0.4f;
        shoveVelocity = direction.normalized * shoveDistance * 6f; // eases out over the shove
        body.AddLean(direction, shoveLean * Random.Range(0.8f, 1.2f));
        SetState(State.Shoved);
        Stop();
        Play(hurtSounds, 0.8f);
    }

    void UpdateShoved(float dt)
    {
        if (agent.isOnNavMesh) agent.Move(shoveVelocity * dt);
        shoveVelocity *= Mathf.Exp(-6f * dt);

        if (stateTimer >= shoveTime)
        {
            // annoyed, and probably now aware of the player
            if (player && (seesPlayer || Time.time - lastSeenTime < giveUpChaseTime)) { SetState(State.Idle); StartChase(persistent); }
            else EnterIdle();
        }
    }

    // ======================================================================
    // Getting hit
    // ======================================================================

    // Called by ZombieHitbox for every bullet or pellet.
    // Knife hits: hurt and bleed, but never cut off limbs or blow the head apart.
    private bool meleeHit, burstNoDismember;
    public void TakeMeleeHit(ZombieHitbox box, Vector3 point, Vector3 direction, float damage)
    {
        if (!enabled)
        {
            HangingZombie hz = GetComponent<HangingZombie>();
            if (hz) { hz.ShotDown(direction); return; }   // hanging out cold: a shot knocks it off the rope
            SittingZombie sz = GetComponent<SittingZombie>();
            if (sz && sz.Asleep) sz.WakeNow();               // asleep on a bench: jolted awake, and the hit still lands
            if (!enabled) return;
        }
        if (eaten) return;   // being absorbed by the boss
        meleeHit = true;
        burstNoDismember = true;
        TakeHit(box, point, direction, damage);
        meleeHit = false;
    }

    public void TakeHit(ZombieHitbox box, Vector3 point, Vector3 direction, float damage)
    {
        if (!enabled)
        {
            HangingZombie hz = GetComponent<HangingZombie>();
            if (hz) { hz.ShotDown(direction); return; }   // hanging out cold: a shot knocks it off the rope
            SittingZombie sz = GetComponent<SittingZombie>();
            if (sz && sz.Asleep) sz.WakeNow();               // asleep on a bench: jolted awake, and the hit still lands
            if (!enabled) return;
        }
        if (eaten) return;   // being absorbed by the boss
        int r = (int)box.region;
        float mult = box.region == ZombieHitbox.Region.Head ? headMultiplier
                   : box.region == ZombieHitbox.Region.Torso ? torsoMultiplier : limbMultiplier;
        float dmg = damage * mult;

        burst[r] += damage; // gore uses the raw weapon damage
        burstTotal += dmg;
        if (damage >= burstBiggest || !hasBurst)
        {
            burstBiggest = damage;
            burstBox = box;
            burstPoint = point;
            burstDir = direction;
        }
        hasBurst = true;

        if (body.IsRagdoll) body.Unfreeze(); // so the bullet's push moves the corpse
        if (state == State.Dying || state == State.Dead || state == State.Reviving || state == State.GettingUp) return;

        health -= dmg;
        if (!meleeHit) limbDamage[r] += damage;   // knife cuts don't build up toward losing a limb
    }

    // All the hits from this frame together (a shotgun's pellets count as one blast).
    void ProcessBurst()
    {
        hasBurst = false;
        bool noDismember = burstNoDismember;
        burstNoDismember = false;
        ZombieHitbox box = burstBox;
        Vector3 point = burstPoint, dir = burstDir.normalized;
        float total = burstTotal;
        burstTotal = burstBiggest = 0f;

        bool corpse = IsDead;
        bool killing = !corpse && health <= 0f;
        bool gore = false;

        for (int r = 0; r < 6; r++)
        {
            float d = burst[r];
            burst[r] = 0f;
            if (d <= 0f) continue;
            var region = (ZombieHitbox.Region)r;
            HumanBodyBones bone = box && box.region == region ? box.bone : DefaultBone(region);
            Vector3 at = box && box.region == region ? point : BonePosition(bone, point);

            switch (region)
            {
                case ZombieHitbox.Region.Head:
                    limbDamage[r] += corpse ? d : 0f;
                    bool explode = !noDismember && !headDestroyed && (d >= headExplodeDamage
                                   || (killing && Random.value < headExplodeOnKillChance)
                                   || (corpse && limbDamage[r] >= headExplodeDamage * 1.5f));
                    if (explode) { ExplodeHead(dir); gore = true; }
                    else if (!headDestroyed && (d >= chunkDamage || Random.value < chunkChance))
                    {
                        ZombieGore.Chunks(at, dir, 2, 0.04f * body.Scale);
                        body.AddWound(HumanBodyBones.Head, at, -dir);
                        gore = true;
                    }
                    else ZombieGore.Blood(at, -dir + dir * 0.5f, 10);
                    break;

                case ZombieHitbox.Region.LeftArm:
                case ZombieHitbox.Region.RightArm:
                    if (corpse) limbDamage[r] += d;
                    if (!armsBound && !noDismember && limbDamage[r] >= armSeverDamage)
                    {
                        bool left = region == ZombieHitbox.Region.LeftArm;
                        bool lower = bone == HumanBodyBones.LeftLowerArm || bone == HumanBodyBones.RightLowerArm
                                  || bone == HumanBodyBones.LeftHand || bone == HumanBodyBones.RightHand;
                        HumanBodyBones cut = left ? (lower ? HumanBodyBones.LeftLowerArm : HumanBodyBones.LeftUpperArm)
                                                  : (lower ? HumanBodyBones.RightLowerArm : HumanBodyBones.RightUpperArm);
                        if (body.Sever(cut, dir))
                        {
                            ZombieGore.Chunks(at, dir, 3, 0.04f * body.Scale);
                            gore = true;
                        }
                    }
                    else ZombieGore.Blood(at, dir, 8);
                    break;

                default: // torso and legs: chunks blown out the back
                    if (d >= chunkDamage || Random.value < chunkChance)
                    {
                        float size = (region == ZombieHitbox.Region.Torso ? 0.05f : 0.04f) * body.Scale;
                        ZombieGore.Chunks(at + dir * 0.1f, dir, region == ZombieHitbox.Region.Torso ? 4 : 3, size);
                        body.AddWound(bone, at, -dir);
                        gore = true;
                    }
                    else ZombieGore.Blood(at, dir, 8);
                    break;
            }
        }

        if (gore && goreSound) audioSource.PlayOneShot(goreSound, volume);
        if (corpse)
        {
            // head gone while it was getting back up: down for good
            if (headDestroyed && (state == State.GettingUp || state == State.Reviving))
            {
                canRevive = false;
                body.TrackVelocity = false;
                GoLimp(1f);
            }
            return;
        }

        if (health <= 0f || headDestroyed)
        {
            Die(box, point, dir, total);
            return;
        }

        // being shot always gets its attention
        lastSeenTime = Time.time;
        if (player) lastKnownPos = player.position;
        if (persistent == false && Random.value < 0.5f) persistent = true;

        HitReaction(box, dir, total);
    }

    HumanBodyBones DefaultBone(ZombieHitbox.Region r)
    {
        switch (r)
        {
            case ZombieHitbox.Region.Head: return HumanBodyBones.Head;
            case ZombieHitbox.Region.LeftArm: return HumanBodyBones.LeftLowerArm;
            case ZombieHitbox.Region.RightArm: return HumanBodyBones.RightLowerArm;
            case ZombieHitbox.Region.LeftLeg: return HumanBodyBones.LeftUpperLeg;
            case ZombieHitbox.Region.RightLeg: return HumanBodyBones.RightUpperLeg;
            default: return HumanBodyBones.Chest;
        }
    }

    Vector3 BonePosition(HumanBodyBones b, Vector3 fallback)
    {
        Transform t = animator && animator.isHuman ? animator.GetBoneTransform(b) : null;
        return t ? t.position : fallback;
    }

    void ExplodeHead(Vector3 dir)
    {
        Transform head = animator ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        Vector3 at = head ? head.position + Vector3.up * 0.08f * body.Scale : transform.position + Vector3.up * 1.6f;
        if (!body.Sever(HumanBodyBones.Head, dir, false)) return;
        headDestroyed = true;
        canRevive = false;
        ZombieGore.Chunks(at, dir + Vector3.up * 0.4f, 12, 0.05f * body.Scale, 4f);
        ZombieGore.Blood(at, Vector3.up, 40, 3f, 1f);
    }

    void HitReaction(ZombieHitbox box, Vector3 dir, float total)
    {
        body.AddLean(dir, torsoFlinch * Mathf.Clamp(total / 25f, 0.5f, 2f));
        Play(hurtSounds, 0.7f);

        if (Time.time - hitReactStart < flinchCooldown) return;
        if (state == State.Shoved || state == State.Eat) return;

        string anim = null;
        switch (box ? box.region : ZombieHitbox.Region.Torso)
        {
            case ZombieHitbox.Region.Head: anim = "HitHead"; break;
            case ZombieHitbox.Region.LeftArm: anim = "HitLeftArm"; break;
            case ZombieHitbox.Region.RightArm: anim = "HitRightArm"; break;
            case ZombieHitbox.Region.LeftLeg: anim = "HitLeftLeg"; break;
            case ZombieHitbox.Region.RightLeg: anim = "HitRightLeg"; break;
            default: if (total >= chunkDamage) anim = "HitHead"; break; // a big body blast rocks the head back
        }

        if (anim == null)
        {
            // a body shot with no animation: wake up and keep coming
            if (state != State.Chase && state != State.Attack) { SetState(State.Idle); StartChase(persistent); }
            return;
        }

        hitReactStart = Time.time;
        if (state == State.Attack) { lastAttackEnd = Time.time; ReleaseToken(); }
        SetState(State.HitReact);
        Stop();
        CrossFade(anim, 0.08f);
    }

    void UpdateHitReact()
    {
        bool inHit = animator && CurrentTagIs("Hit");
        if ((stateTimer > 0.3f && !inHit) || stateTimer > 4f)
        {
            SetState(State.Idle);
            StartChase(persistent);
        }
    }

    // ======================================================================
    // Death and getting back up
    // ======================================================================

    void Die(ZombieHitbox box, Vector3 point, Vector3 dir, float total)
    {
        ReleaseToken();
        SetState(State.Dying);
        Stop();
        Play(deathSounds, 1f);

        freeGetUp = false;
        canRevive = !headDestroyed && revives < maxRevives && Random.value < reviveChance;
        deathTimer = 0f;
        body.ResetVelocityTracking();
        body.TrackVelocity = true;

        // remember what killed it for the fall
        burstBox = box;
        burstPoint = point;
        burstDir = dir;

        if (total >= blowbackDamage || headDestroyed)
        {
            ragdollAt = headDestroyed ? 0.08f : 0f;
            if (ragdollAt <= 0f) { GoLimp(total / 10f); return; }
        }
        else ragdollAt = Random.Range(ragdollAtMin, Mathf.Max(ragdollAtMin, ragdollAtMax));

        CrossFade("Death", 0.1f);
    }

    void UpdateDying()
    {
        deathTimer += Time.deltaTime;
        bool inDeath = InState("Death", out float t);
        if ((inDeath && t >= ragdollAt) || deathTimer > 3f) GoLimp(1f);
    }

    void GoLimp(float force)
    {
        if (agent.enabled) agent.enabled = false;
        Rigidbody hitBody = burstBox ? body.BodyOf(burstBox.bone) : null;
        Vector3 impulse = burstDir.normalized * deathImpulse * Mathf.Clamp(force, 0.5f, 3f);
        body.EnableRagdoll(hitBody, impulse, burstPoint);

        SetState(State.Dead);
        reviveAt = Time.time + Random.Range(reviveDelayMin, reviveDelayMax);
        rollAttempts = 0;
    }

    void UpdateDead(float dt)
    {
        PushCorpseAside();
        if (!hanging) body.UpdateRest(dt);   // a hanging body keeps simulating, so it never pops when it's moved
        if (!canRevive || headDestroyed) return;

        if (Time.time >= reviveAt - twitchTime)
        {
            SetState(State.Reviving);
            nextTwitch = 0f;
        }
    }

    // The Enforcer kicks bodies out of his way.
    void PushCorpseAside()
    {
        Transform hips = body.Hips;
        if (!hips || !body.IsRagdoll) return;
        for (int i = 0; i < enforcers.Length; i++)
        {
            NavMeshAgent ea = enforcerAgents[i];
            if (!ea || !ea.isActiveAndEnabled) continue;
            Vector3 v = ea.velocity; v.y = 0f;
            if (v.sqrMagnitude < 0.36f) continue;
            Vector3 to = hips.position - ea.transform.position; to.y = 0f;
            if (to.magnitude > shoveRadius * 0.9f || Vector3.Dot(v, to) <= 0f) continue;
            if (Time.time < shoveCooldown) continue;
            shoveCooldown = Time.time + 0.5f;
            Vector3 side = Vector3.Cross(Vector3.up, v.normalized);
            if (Vector3.Dot(side, to) < 0f) side = -side;
            body.Push((side + v.normalized * 0.5f).normalized * 2.5f + Vector3.up * 0.8f);
        }
    }

    void UpdateReviving()
    {
        PushCorpseAside();
        if (headDestroyed) { SetState(State.Dead); canRevive = false; return; }

        if (Time.time < reviveAt)
        {
            if (Time.time >= nextTwitch)
            {
                nextTwitch = Time.time + Random.Range(0.25f, 0.7f);
                body.Twitch(twitchStrength * Mathf.Lerp(0.5f, 1.2f, stateTimer / Mathf.Max(0.1f, twitchTime)));
                if (Random.value < 0.3f) Play(groans, 0.6f);
            }
            return;
        }

        // the get-up animation starts face down: roll over first
        if (Time.time < rollUntil) return; // let the last roll settle
        if (body.IsFaceUp && rollAttempts < 3)
        {
            rollAttempts++;
            body.RollOver(5f);
            rollUntil = Time.time + 1.2f;
            return;
        }

        body.BeginGetUp("GetUp", getUpStartTime, getUpBlendTime);
        SetState(State.GettingUp);
        Play(groans, 1f);
    }

    void UpdateGettingUp()
    {
        bool inGetUp = InState("GetUp", out float t);
        if ((stateTimer > 0.5f && !inGetUp && !body.IsBlending) || (inGetUp && t >= 0.97f) || stateTimer > 8f)
        {
            if (freeGetUp) freeGetUp = false;   // wasn't dead: keeps its health and its revive
            else
            {
                revives++;
                health = maxHealth * reviveHealth;
            }
            for (int i = 0; i < limbDamage.Length; i++) limbDamage[i] = 0f;

            agent.enabled = true;
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas)) agent.Warp(hit.position);
            lastPos = transform.position;

            if (!InState("Locomotion", out _)) CrossFade("Locomotion", 0.25f);
            SetState(State.Idle);
            lastSeenTime = Time.time;
            if (player) lastKnownPos = player.position;
            StartChase(true);
        }
    }

    // ======================================================================
    // Reset (player respawn)
    // ======================================================================

    public static void ResetAll()
    {
        // gore lying around (chunks, cut-off limbs) is cleared away
        ZombieGore.ClearAll();
        // any body whose brain got switched off (and isn't out cold on a rope) is switched back on, so it resets too
        foreach (ZombieAI z in FindObjectsByType<ZombieAI>(FindObjectsSortMode.None))
            if (z && !z.enabled && !z.GetComponent<HangingZombie>()) z.enabled = true;

        // bodies the boss ate come back
        foreach (ZombieAI z in Consumed.ToArray()) if (z) z.gameObject.SetActive(true);
        Consumed.Clear();
        attackers.Clear();
        feederChosen = false;
        foreach (ZombieAI z in All.ToArray()) z.ResetToHome();
    }

    public void ResetToHome()
    {
        eaten = false;
        hanging = false;
        transform.localScale = homeScale;
        body.RestoreAll();
        headDestroyed = false;
        canRevive = false;
        freeGetUp = false;
        revives = 0;
        health = maxHealth;
        persistent = false;
        alertUntil = -1f;
        ignoreUntil = -1f;
        unreachableTime = 0f;
        playerReachable = rawReachable = true;
        hasBurst = false;
        burstTotal = burstBiggest = 0f;
        for (int i = 0; i < 6; i++) { limbDamage[i] = 0f; burst[i] = 0f; }
        lastSeenTime = -99f;
        lastAttackEnd = -99f;
        ReleaseToken();

        agent.enabled = true;
        agent.Warp(home);
        transform.rotation = homeRotation;
        lastPos = transform.position;
        smoothVel = Vector3.zero;

        if (animator && animator.runtimeAnimatorController)
        {
            animator.enabled = true;
            animator.Play("Locomotion", 0, Random.value);
        }
        EnterIdle();
    }

    // ======================================================================
    // Movement, facing, doors
    // ======================================================================

    void Go(Vector3 target, float speed)
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        agent.speed = speed * speedFactor;
        agent.isStopped = false;
        holding = false;
        agent.SetDestination(target);
    }

    // ======================================================================
    // Hanging (HangingZombie): out cold on a rope, a limp ragdoll, until something wakes it
    // ======================================================================

    private bool hanging;
    public bool IsHanging => hanging;

    // Bowled over (the boss's rolling ball): goes ragdoll, flies, and gets back up a few seconds later.
    public void KnockFlying(Vector3 velocity)
    {
        if (!enabled || hanging || !body) return;
        bool down = state == State.Dead || state == State.Reviving || state == State.Dying;
        if (body.IsRagdoll && down)   // already lying there: just shove the body
        {
            body.Push(velocity * 0.5f);
            return;
        }
        // walking, attacking, mid death animation or getting up: all go flying
        bool wasDying = state == State.Dying;
        ReleaseToken();
        Stop();
        if (agent.enabled) agent.enabled = false;
        SetState(State.Dead);
        if (!wasDying) { canRevive = !headDestroyed && !eaten; freeGetUp = canRevive; }   // a dying one keeps whatever it had
        reviveAt = Time.time + (wasDying ? Random.Range(reviveDelayMin, reviveDelayMax) : Random.Range(1.5f, 3f));
        rollAttempts = 0;
        if (body.IsRagdoll) body.Unfreeze();
        else body.EnableRagdoll(null, Vector3.zero, transform.position);
        body.Launch(velocity);
    }

    // Caught in an explosion: head and limbs blown off, gore everywhere, and what's left flung away. It stays dead.
    public void BlowApart(Vector3 center, float force)
    {
        if (!body) return;
        if (!enabled)   // hanging out cold: knocked off the rope first
        {
            HangingZombie hz = GetComponent<HangingZombie>();
            if (hz) hz.ShotDown(Vector3.up);
            if (!enabled) return;
        }
        Vector3 hipsPos = body.Hips ? body.Hips.position : transform.position + Vector3.up;
        Vector3 away = hipsPos - center;
        away.y = 0f;
        away = away.sqrMagnitude > 0.0001f ? away.normalized : Random.onUnitSphere;
        away.y = 0f;
        away.Normalize();

        ReleaseToken();
        Stop();
        if (agent.enabled) agent.enabled = false;
        health = 0f;
        canRevive = false;
        hanging = false;
        SetState(State.Dead);
        if (!body.IsRagdoll) body.EnableRagdoll(null, Vector3.zero, transform.position);

        // everything comes off
        Vector3 up = Vector3.up;
        if (!headDestroyed) ExplodeHead((away + up).normalized);
        body.Sever(HumanBodyBones.LeftUpperArm, (away - transform.right + up).normalized);
        body.Sever(HumanBodyBones.RightUpperArm, (away + transform.right + up).normalized);
        body.Sever(HumanBodyBones.LeftUpperLeg, (away - transform.right).normalized);
        body.Sever(HumanBodyBones.RightUpperLeg, (away + transform.right).normalized);
        float s = body.Scale;
        ZombieGore.Chunks(hipsPos + up * 0.3f * s, away + up, 12, 0.06f * s, 6f);
        ZombieGore.Blood(hipsPos + up * 0.3f * s, up, 80, 6f, 1f);
        if (goreSound) audioSource.PlayOneShot(goreSound, volume);

        // and the torso goes flying
        body.Launch(away * force + up * force * 0.6f);
    }

    // A body lying dead on the floor (the boss eats these).
    public bool IsCorpse => state == State.Dead && !hanging && body && body.IsRagdoll && enabled;

    // Being eaten: it never gets back up.
    private bool eaten;
    private Vector3 homeScale = Vector3.one;
    public static readonly List<ZombieAI> Consumed = new List<ZombieAI>();

    // Eaten by the boss: switched off (not destroyed), so a respawn can bring it back.
    public void Consume()
    {
        if (!Consumed.Contains(this)) Consumed.Add(this);
        gameObject.SetActive(false);
    }

    public void MarkEaten()
    {
        eaten = true;
        canRevive = false;
        if (state == State.Reviving) SetState(State.Dead);
    }
    public ZombieBody Body => body;

    // raise: lifts it this far first (up to where the rope holds it).
    public void HangLimp(float raise)
    {
        hanging = true;
        ReleaseToken();
        Stop();
        if (agent.enabled) agent.enabled = false;
        transform.position += Vector3.up * raise;
        canRevive = false;          // stays out cold
        SetState(State.Dead);
        body.EnableRagdoll(null, Vector3.zero, transform.position);
    }

    // Comes round after 'delay' seconds (twitching meanwhile), gets up and goes for the player.
    public void WakeUp(float delay)
    {
        if (headDestroyed) return;
        hanging = false;
        canRevive = true;
        freeGetUp = true;   // waking up isn't coming back from the dead
        health = maxHealth;
        rollAttempts = 0;
        reviveAt = Time.time + Mathf.Max(0f, delay);
        if (state != State.Dead && state != State.Reviving) SetState(State.Dead);
    }

    void Stop()
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh) return;
        if (agent.isStopped && !agent.hasPath) return;
        agent.isStopped = true;
        agent.ResetPath();
    }

    bool Arrived()
    {
        if (!agent.isActiveAndEnabled || !agent.isOnNavMesh) return true;
        return !agent.pathPending && agent.remainingDistance <= 0.4f;
    }

    void UpdateFacing(float dt)
    {
        if (state == State.Shoved || state == State.HitReact) return;
        Vector3 look = Vector3.zero;

        // while hunting the player, the body always squares up to them (or where they were last seen);
        // the walk blends handle moving sideways and backwards
        bool facePlayer = player && (state == State.Chase || state == State.Attack || state == State.GiveUp || state == State.Eat);
        if (facePlayer)
        {
            bool known = Time.time - lastSeenTime < 1.5f || state == State.Eat;
            look = (known ? player.position : lastKnownPos) - transform.position;
            look.y = 0f;
            // nearly on top of the last known spot with no sight of them: face where it's walking instead
            if (!known && look.sqrMagnitude < 1f && agent.isActiveAndEnabled) look = agent.desiredVelocity;
        }
        else if (agent.isActiveAndEnabled && agent.desiredVelocity.sqrMagnitude > 0.01f) look = agent.desiredVelocity;

        look.y = 0f;
        if (look.sqrMagnitude < 0.0001f) return;
        float speed = state == State.Attack ? turnSpeed * 0.6f : turnSpeed;
        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), speed * dt);
    }

    void UpdateDoors()
    {
        if (Time.time < nextDoorCheck || !agent.isActiveAndEnabled) return;
        nextDoorCheck = Time.time + 0.25f;

        Vector3 heading = agent.desiredVelocity; heading.y = 0f;
        if (heading.sqrMagnitude < 0.01f) return;

        foreach (Door door in Door.All)
        {
            if (!door || door.IsOpen || door.Locked) continue;   // locked doors don't open
            Vector3 to = door.Center - transform.position; to.y = 0f;
            if (to.magnitude > doorPushReach + door.Width * 0.5f) continue;
            if (Vector3.Dot(heading, to) <= 0f) continue;
            if (!door.OnPathOf(agent, doorPushReach + door.Width)) continue;   // only doors it's actually going through
            door.Open(heading.normalized, doorPushStrength);
        }
    }

    // Stares at the player while chasing, attacking or watching them leave.
    void UpdateHeadLook()
    {
        bool look = player && (state == State.Chase || state == State.Attack || state == State.GiveUp || state == State.Eat)
                    && (seesPlayer || state == State.Eat || Time.time - lastSeenTime < 1.5f);
        body.lookActive = look && headLook;
        body.lookStrength = headLookStrength;
        body.lookMaxYaw = headLookMaxAngle;
        if (look) body.lookTarget = playerLook && playerLook.cam ? playerLook.cam.transform.position : PlayerCenter();
    }

    void UpdateGroans()
    {
        if (Time.time < nextGroanTime) return;
        bool active = state == State.Chase || state == State.Attack;
        nextGroanTime = Time.time + (active ? Random.Range(3f, 7f) : Random.Range(7f, 16f));
        Groan(active ? 1f : 0.6f);
    }

    void Groan(float vol) => Play(groans, vol);

    void Play(AudioClip[] clips, float vol)
    {
        if (clips == null || clips.Length == 0 || !audioSource) return;
        AudioClip c = clips[Random.Range(0, clips.Length)];
        if (!c) return;
        audioSource.pitch = Random.Range(0.9f, 1.1f);
        audioSource.PlayOneShot(c, vol * volume);
    }

    // ======================================================================
    // Animation
    // ======================================================================

    void UpdateAnimator(float dt)
    {
        if (!animator || !animator.enabled || !animator.runtimeAnimatorController) return;

        // real movement (includes shoves), smoothed
        Vector3 vel = (transform.position - lastPos) / dt;
        lastPos = transform.position;
        vel.y = 0f;
        smoothVel = Vector3.Lerp(smoothVel, vel, 1f - Mathf.Exp(-10f * dt));

        Vector3 local = transform.InverseTransformDirection(smoothVel);
        float speed = local.magnitude;
        Vector2 dir = speed > 0.03f ? new Vector2(local.x, local.z) / speed : Vector2.zero;
        float amount = Mathf.Clamp01(speed / 0.12f);

        // runners: past walking speed, blend out to the run clips (the outer ring of the blend tree)
        float clipSpeed = animWalkSpeed;
        if (runAnimSpeed > animWalkSpeed && speed > animWalkSpeed)
        {
            float run = Mathf.Clamp01((speed - animWalkSpeed) / (runAnimSpeed - animWalkSpeed));
            amount = 1f + run;
            clipSpeed = Mathf.Lerp(animWalkSpeed, runAnimSpeed, run);
        }

        animator.SetFloat(MoveXId, dir.x * amount, 0.15f, dt);
        animator.SetFloat(MoveZId, dir.y * amount, 0.15f, dt);
        float loco = speed > 0.05f ? Mathf.Clamp(speed / Mathf.Max(0.1f, clipSpeed), 0.4f, 3f) : 1f;
        loco *= walkAnimSpeedMultiplier;
        animator.SetFloat(LocoSpeedId, loco, 0.2f, dt);
        animator.SetFloat(HitSpeedId, hitReactSpeed);
        animator.SetFloat(AttackSpeedId, attackAnimSpeed);

        // idles drift between variations now and then
        if (Time.time >= nextIdleChange && state != State.Search)
        {
            nextIdleChange = Time.time + Random.Range(8f, 16f);
            idleTarget = Random.Range(0, 3);
        }
        idleVariant = Mathf.MoveTowards(idleVariant, idleTarget, dt * 0.7f);
        animator.SetFloat(IdleVariantId, idleVariant);
    }

    void CrossFade(string stateName, float duration)
    {
        if (!animator || !animator.enabled || !animator.runtimeAnimatorController) return;
        int hash = Animator.StringToHash(stateName);
        if (!animator.HasState(0, hash))
        {
            Debug.LogWarning($"Zombie '{name}': the Animator has no state called '{stateName}'. Rebuild it with Tools > Zombie > Build Zombie Animator.", this);
            return;
        }
        animator.CrossFadeInFixedTime(hash, duration, 0, 0f);
    }

    // Is the Animator in (or heading into) this state? t = how far through it is (0 to 1, first loop).
    bool InState(string stateName, out float t)
    {
        t = 0f;
        if (!animator || !animator.enabled) return false;
        if (animator.IsInTransition(0))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            if (next.IsName(stateName)) { t = next.normalizedTime; return true; }
        }
        AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
        if (!cur.IsName(stateName)) return false;
        t = cur.normalizedTime;
        return true;
    }

    bool CurrentTagIs(string tag)
    {
        if (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsTag(tag)) return true;
        return animator.GetCurrentAnimatorStateInfo(0).IsTag(tag) && !animator.IsInTransition(0);
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 h = Application.isPlaying ? home : transform.position;
        Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.6f);
        DrawCircle(h, wanderRadius);
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.6f);
        DrawCircle(h, homeLeash);
    }

    static void DrawCircle(Vector3 c, float r)
    {
        Vector3 prev = c + new Vector3(r, 0.05f, 0f);
        for (int i = 1; i <= 40; i++)
        {
            float a = i / 40f * Mathf.PI * 2f;
            Vector3 p = c + new Vector3(Mathf.Cos(a) * r, 0.05f, Mathf.Sin(a) * r);
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
