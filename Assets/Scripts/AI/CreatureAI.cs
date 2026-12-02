using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

// Wanders until it sees the player, then paths toward them while always facing them.
// In reach it plays an attack animation; if the hit lands the player is knocked
// down and it stands still staring until they get up, then resumes the chase.
[RequireComponent(typeof(NavMeshAgent))]
public class CreatureAI : MonoBehaviour
{
    public enum State { Wander, Chase, Attack, SmashWall, InspectWall, BlastDoor, Investigate, Search, WaitForPlayer, Stagger, Kneel }

    [Serializable]
    public class AttackMove
    {
        public string name = "Attack";
        [Tooltip("Seconds into the animation when the blow connects.")]
        public float hitTime = 0.4f;
        [Tooltip("Total length of the attack before it can move again (about the clip length).")]
        public float duration = 1.1f;
    }

    [Header("References")]
    [Tooltip("Left empty, it finds the object tagged 'Player'.")]
    public Transform player;
    public Animator animator;
    [Tooltip("Optional. A child at head height. Otherwise Eye Height is used.")]
    public Transform eyes;

    [Header("Senses")]
    public float sightRange = 20f;
    [Range(0f, 360f)] public float sightAngle = 120f;
    [Tooltip("Inside this radius the creature notices you even from behind (still needs line of sight).")]
    public float closeSenseRange = 4f;
    public float eyeHeight = 1.6f;
    [Tooltip("Height above the player's pivot to aim sight rays at.")]
    public float playerTargetHeight = 0.5f;
    [Tooltip("Layers that block sight. Exclude the creature's own layer.")]
    public LayerMask sightBlockers = ~0;
    [Tooltip("Keeps tracking the player this long after losing sight, so corners don't break a chase.")]
    public float loseSightDelay = 1.5f;

    [Header("Movement")]
    public float wanderSpeed = 1.5f;
    public float searchSpeed = 2f;
    public float chaseSpeed = 3.5f;
    public float turnSpeed = 360f;          // degrees per second
    public float repathInterval = 0.2f;

    [Header("Attack")]
    [Tooltip("Damage dealt to PlayerHealth when a hit lands.")]
    public float hitDamage = 25f;
    [Tooltip("Starts an attack when the player is this close.")]
    public float attackRange = 1.6f;
    [Tooltip("At the hit moment, the player must still be within this distance...")]
    public float hitReach = 2f;
    [Tooltip("...and inside this angle in front of the creature, or the attack misses.")]
    [Range(0f, 360f)] public float hitAngle = 120f;
    [Tooltip("Pause after a missed attack before it can try again.")]
    public float missCooldown = 0.5f;
    [Tooltip("One entry per attack clip, same order as in the animator builder. Empty = instant touch knockdown.")]
    public AttackMove[] attacks = { new AttackMove() };
    [Tooltip("Seconds it keeps staring after the player is fully up, before chasing again.")]
    public float resumeDelay = 1f;

    [Header("Confused (while searching)")]
    [Tooltip("Chance to play the confused animation each time it stops while searching.")]
    [Range(0f, 1f)] public float confusedChance = 0.7f;
    [Tooltip("Chance to play it on reaching the player's last known position and finding nothing.")]
    [Range(0f, 1f)] public float arrivalConfusedChance = 0.9f;
    [Tooltip("Confused length in seconds (about the clip length).")]
    public float confusedDuration = 2.5f;
    [Tooltip("Minimum seconds between confused animations.")]
    public float confusedCooldown = 2f;
    public AudioClip confusedSound;
    [Range(0f, 1f)] public float confusedVolume = 1f;

    [Header("Doors")]
    [Tooltip("How close a closed door ahead of it must be to open (or blast) it.")]
    public float doorReach = 1.6f;
    [Tooltip("Attack animation used to blast doors open while chasing (AttackIndex).")]
    public int doorBlastAttackIndex = 0;
    [Tooltip("Seconds into the blast animation when the door flies open.")]
    public float doorBlastHitTime = 0.3f;
    [Tooltip("Total length of the blast before it moves on.")]
    public float doorBlastDuration = 0.8f;

    [Header("Ducking (procedural)")]
    public bool duckUnderDoorways = true;
    [Tooltip("Height of the top of its head when standing, measured from its feet.")]
    public float creatureHeight = 2.4f;
    [Tooltip("Gap it wants between its head and the top of the doorway.")]
    public float headClearance = 0.1f;
    [Tooltip("How much height a full duck takes off. Deeper for lower doorways, none for tall ones.")]
    public float maxDuckDepth = 0.8f;
    [Tooltip("Any doorway that needs a duck at all gets at least this much, so it commits to it.")]
    [Range(0f, 1f)] public float minDuck = 0.6f;
    [Tooltip("Starts ducking this far before the doorway.")]
    public float duckStartDistance = 2f;
    public float duckBlendSpeed = 8f;
    [Tooltip("Speed multiplier at full duck.")]
    [Range(0.2f, 1f)] public float duckSpeedMultiplier = 0.6f;

    [Header("Stagger (shot in a WeakPoint)")]
    public float staggerDuration = 1.6f;
    [Tooltip("Can't be staggered again for this long after recovering, so he can't be stun-locked.")]
    public float staggerCooldown = 1.5f;
    [Tooltip("How far the hit shoves him back, in metres.")]
    public float staggerKnockback = 0.8f;
    [Tooltip("Degrees he lurches away from the shot. Works with or without a stagger animation.")]
    public float staggerLean = 18f;
    public AudioClip staggerSound;
    [Range(0f, 1f)] public float staggerVolume = 1f;

    [Header("Flinch and Kneel (shot in a WeakPoint)")]
    [Tooltip("How long the upper-body flinch lasts. He keeps coming the whole time.")]
    public float flinchDuration = 0.6f;
    [Tooltip("How far he's shoved back when he drops to a knee, in metres.")]
    public float flinchKnockback = 0.25f;
    [Tooltip("Once enough damage is done, he stays down on one knee this long.")]
    public float kneelDuration = 5f;
    [Tooltip("Seconds to sink down onto the knee.")]
    public float kneelDownTime = 0.8f;
    [Tooltip("Seconds to get back up.")]
    public float kneelRiseTime = 1.4f;
    public AudioClip kneelSound;
    public AudioClip riseSound;

    [Header("Wall Smashing")]
    [Tooltip("Smash BreakableWalls between it and a visible player when there's no reasonable way around.")]
    public bool canSmashWalls = true;
    [Tooltip("Which attack animation to use for smashing (AttackIndex in the Animator).")]
    public int smashAttackIndex = 0;
    [Tooltip("Seconds into the smash animation when the wall breaks.")]
    public float smashHitTime = 0.4f;
    [Tooltip("Total length of the smash before it moves again.")]
    public float smashDuration = 1.1f;
    [Tooltip("Only smash through if it's at least this many metres shorter than walking around.")]
    public float minShortcutSaving = 2f;
    [Tooltip("Ignore breakables farther away than this.")]
    public float maxSmashDistance = 15f;
    [Tooltip("Breakables within this distance of the route (or of where a blocked path ends) count as in the way.")]
    public float routeWidth = 2f;

    [Header("Wall Inspection")]
    [Tooltip("While wandering or searching, sometimes walk to a wall near the player to check behind it.")]
    public bool canInspectWalls = true;
    [Tooltip("Seconds between chances to go inspect a wall.")]
    public float inspectCheckInterval = 4f;
    [Tooltip("Chance each check that it goes to inspect (0.35 = 35%).")]
    [Range(0f, 1f)] public float inspectChance = 0.35f;
    [Tooltip("Only walls this close to the player are interesting.")]
    public float wallInterestRadius = 6f;
    [Tooltip("Won't travel farther than this to inspect a wall.")]
    public float inspectMaxTravel = 25f;
    [Tooltip("How long it stands at the wall checking.")]
    public float inspectDuration = 2.5f;
    [Tooltip("While inspecting, senses a player this close to the far side of the wall.")]
    public float inspectSenseRadius = 5f;
    [Tooltip("Won't come back to the same wall for this many seconds.")]
    public float reinspectCooldown = 20f;

    [Header("Player Out Of Reach")]
    [Tooltip("When the player is somewhere it can't walk to (no NavMesh there), it gives up and walks away instead of pacing at the edge.")]
    public bool leaveWhenUnreachable = true;
    [Tooltip("Seconds of not being able to reach the player before it gives up.")]
    public float giveUpAfter = 2f;
    [Tooltip("How far away it heads when it gives up (metres).")]
    public float leaveDistance = 15f;

    [Header("Wander")]
    public float wanderRadius = 12f;
    public Vector2 wanderPause = new Vector2(2f, 5f);

    [Header("Search")]
    public float searchDuration = 8f;
    public float searchRadius = 5f;
    public Vector2 searchPause = new Vector2(0.5f, 1.5f);

    [Header("Animation")]
    [Tooltip("Speed (m/s) at which the walk clips look correct at 1x playback.")]
    public float animWalkSpeed = 1.5f;
    public float maxAnimSpeed = 2.5f;
    public float animDamp = 0.1f;

    public State CurrentState => state;

    private NavMeshAgent agent;
    private PlayerKnockdown knockdown;
    private PlayerHealth health;
    private State state;
    private Vector3 home;
    private Quaternion homeRotation;
    private Vector3 lastKnownPos;
    private float lastSeenTime = -999f;
    private bool playerReachable = true;
    private bool rawReachable = true;
    private float reachFlipTime;
    private float reachCheckTimer, unreachableTime, ignoreUntil;
    private NavMeshPath reachPath;
    private float stateTimer, waitTimer, repathTimer;
    private bool canSee;

    private Door targetDoor;
    private ProceduralDuck duck;
    private float duckAmount;
    private float baseSpeed = 1.5f;

    private BreakableWall targetWall;
    private bool smashing;
    private NavMeshPath pathBuffer;
    private bool lastPathPartial;
    private Vector3 lastPathEnd;
    private float lastPathLength;

    private bool inspecting;
    private float inspectCheckTimer;
    private State inspectReturnState;
    private readonly Dictionary<BreakableWall, float> lastInspected = new Dictionary<BreakableWall, float>();

    private float confusedUntil, nextConfusedTime;
    private float nextStaggerTime, staggerWeight;
    private Vector3 staggerDir;
    private Quaternion modelBaseRotation = Quaternion.identity;
    private bool hasStagger;
    private ProceduralKneel kneel;
    private bool risePlayed;
    private float flinchTime = -99f;
    private bool hasHitLayer;
    private static readonly int HitHash = Animator.StringToHash("Hit");
    private bool hasConfused, hasInterrupt;

    private AttackMove currentAttack;
    private float nextAttackTime;
    private bool hitDone, hitLanded;

    private static readonly int MoveXHash = Animator.StringToHash("MoveX");
    private static readonly int MoveZHash = Animator.StringToHash("MoveZ");
    private static readonly int AnimSpeedHash = Animator.StringToHash("AnimSpeed");
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private static readonly int AttackIndexHash = Animator.StringToHash("AttackIndex");
    private static readonly int ConfusedHash = Animator.StringToHash("Confused");
    private static readonly int StaggerHash = Animator.StringToHash("Stagger");
    private static readonly int InterruptHash = Animator.StringToHash("Interrupt");

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = false; // we rotate manually so it can face the player while moving sideways

        if (!animator) animator = GetComponentInChildren<Animator>();
        if (animator) animator.applyRootMotion = false; // the agent moves the creature
        if (animator && animator.transform != transform) modelBaseRotation = animator.transform.localRotation;

        if (animator && animator.isHuman)
        {
            kneel = animator.GetComponent<ProceduralKneel>();
            if (!kneel) kneel = animator.gameObject.AddComponent<ProceduralKneel>();
        }

        if (animator && duckUnderDoorways)
        {
            duck = animator.GetComponent<ProceduralDuck>();
            if (!duck) duck = animator.gameObject.AddComponent<ProceduralDuck>();
        }
    }

    void Start()
    {
        if (!GetComponent<EnforcerFootsteps>()) gameObject.AddComponent<EnforcerFootsteps>();   // heavy footsteps
        if (!player)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p) player = p.transform;
        }
        if (player)
        {
            knockdown = player.GetComponentInParent<PlayerKnockdown>();
            health = player.GetComponentInParent<PlayerHealth>();
        }

        if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            agent.Warp(hit.position);

        if (!agent.isOnNavMesh)
            Debug.LogWarning($"{name} is not near a NavMesh. Bake one under it.", this);

        // only use reactions the Animator actually has
        if (animator)
        {
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.nameHash == ConfusedHash) hasConfused = true;
                if (p.nameHash == StaggerHash) hasStagger = true;
                if (p.nameHash == HitHash) hasHitLayer = true;
                if (p.nameHash == InterruptHash) hasInterrupt = true;
            }
        }

        home = transform.position;
        homeRotation = transform.rotation;
        EnterState(State.Wander);
    }

    // Back to its spawn point, calm and wandering (used when the player respawns).
    public void ResetToHome()
    {
        if (agent.isOnNavMesh) agent.Warp(home);
        else transform.position = home;
        transform.rotation = homeRotation;

        lastSeenTime = -999f;
        nextAttackTime = 0f;
        ignoreUntil = 0f;
        unreachableTime = 0f;
        playerReachable = rawReachable = true;
        canSee = false;
        targetWall = null;
        targetDoor = null;
        duckAmount = 0f;
        nextStaggerTime = 0f;
        staggerWeight = 0f;
        if (kneel) kneel.amount = 0f;
        if (animator && animator.transform != transform) animator.transform.localRotation = modelBaseRotation;

        confusedUntil = 0f;
        if (animator)
        {
            animator.ResetTrigger(AttackHash);
            if (hasConfused) animator.ResetTrigger(ConfusedHash);
            animator.SetFloat(MoveXHash, 0f);
            animator.SetFloat(MoveZHash, 0f);
        }

        EnterState(State.Wander);
    }

    void Update()
    {
        if (!agent.isOnNavMesh) return;
        float dt = Time.deltaTime;

        canSee = player && CanSeePlayer();
        if (canSee)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.position;
            bool ignoring = Time.time < ignoreUntil && !playerReachable;   // gave up: it can't get to you there
            if (!ignoring && (state == State.Wander || state == State.Investigate || state == State.Search || state == State.InspectWall))
                EnterState(State.Chase);
        }

        if (leaveWhenUnreachable && player) CheckReachable(dt);

        // now and then, go check a wall near the player
        if (canInspectWalls && (state == State.Wander || state == State.Search) && Time.time >= confusedUntil)
        {
            inspectCheckTimer -= dt;
            if (inspectCheckTimer <= 0f)
            {
                inspectCheckTimer = inspectCheckInterval;
                if (Random.value < inspectChance)
                {
                    BreakableWall wall = ChooseWallToInspect();
                    if (wall)
                    {
                        inspectReturnState = state;
                        targetWall = wall;
                        EnterState(State.InspectWall);
                    }
                }
            }
        }

        // closed door right ahead: blast it while pursuing, otherwise just push it open
        bool busy = state == State.BlastDoor || state == State.Attack || state == State.WaitForPlayer || state == State.Stagger || state == State.Kneel
                    || (state == State.SmashWall && smashing);
        if (!busy)
        {
            Door door = FindClosedDoorAhead();
            if (door)
            {
                bool pursuing = state == State.Chase
                                || (state == State.Investigate && Time.time - lastSeenTime < 10f);
                if (pursuing)
                {
                    targetDoor = door;
                    EnterState(State.BlastDoor);
                }
                else
                {
                    door.Open(door.Center - transform.position, 1f);   // a firm shove: wide enough for him to get through
                }
            }
        }

        switch (state)
        {
            case State.Chase: UpdateChase(dt); break;
            case State.BlastDoor: UpdateBlastDoor(dt); break;
            case State.Attack: UpdateAttack(dt); break;
            case State.SmashWall: UpdateSmashWall(dt); break;
            case State.InspectWall: UpdateInspectWall(dt); break;
            case State.WaitForPlayer: UpdateWait(dt); break;
            case State.Stagger: UpdateStagger(dt); break;
            case State.Kneel: UpdateKneel(dt); break;
            case State.Investigate: UpdateInvestigate(dt); break;
            case State.Search: UpdateSearch(dt); break;
            case State.Wander: Roam(home, wanderRadius, wanderPause, dt); break;
        }

        UpdateDuck(dt);
        UpdateRotation(dt);
        UpdateAnimator(dt);
    }

    // Call this from gunshots, footsteps, thrown objects, etc.
    // He knows exactly where you are and comes straight for you (an ambush): smashes any shut door
    // in the way instead of politely pushing it, and doesn't give up straight away.
    public void Hunt(Vector3 position)
    {
        ignoreUntil = 0f;
        unreachableTime = 0f;
        playerReachable = rawReachable = true;
        reachFlipTime = 0f;
        lastKnownPos = position;
        lastSeenTime = Time.time;   // counts as having just seen you, so doors get kicked in
        EnterState(State.Investigate);
    }

    public void HearNoise(Vector3 position)
    {
        if (Time.time < ignoreUntil && !playerReachable) return;   // gave up on you for now
        if (state != State.Wander && state != State.Search && state != State.Investigate) return;
        lastKnownPos = position;
        EnterState(State.Investigate);
    }

    // ---------------- Player out of reach ----------------

    // Can it walk to the player? (The player is standing on the NavMesh, and there's a full path there.)
    private bool PlayerReachable()
    {
        if (!agent.isOnNavMesh) return true;
        if (!NavMesh.SamplePosition(player.position, out NavMeshHit hit, 1.5f, agent.areaMask)) return false;   // off the NavMesh
        Vector3 gap = hit.position - player.position;
        if (Mathf.Abs(gap.y) > 1.5f) return false;
        if (reachPath == null) reachPath = new NavMeshPath();
        if (!agent.CalculatePath(hit.position, reachPath)) return false;
        return reachPath.status == NavMeshPathStatus.PathComplete;
    }

    private void CheckReachable(float dt)
    {
        reachCheckTimer -= dt;
        if (reachCheckTimer <= 0f)
        {
            reachCheckTimer = 0.3f;
            rawReachable = PlayerReachable();
        }
        // settle on an answer before acting on it: right at the edge of a safe area the raw answer can
        // flick back and forth every check, which had him switching between chasing and leaving
        if (rawReachable == playerReachable) reachFlipTime = 0f;
        else
        {
            reachFlipTime += dt;
            if (reachFlipTime >= (rawReachable ? 1f : 0.6f)) { playerReachable = rawReachable; reachFlipTime = 0f; }
        }
        // while it can't get to you, it keeps ignoring you (until you come back out)
        if (!playerReachable && Time.time < ignoreUntil) ignoreUntil = Mathf.Max(ignoreUntil, Time.time + 1f);

        bool pursuing = state == State.Chase || state == State.Investigate;
        if (!pursuing || playerReachable || canSmashWalls && TrySmashPossible())
        {
            unreachableTime = 0f;
            return;
        }
        unreachableTime += dt;
        if (unreachableTime >= giveUpAfter) GiveUp();
    }

    // (a breakable wall in the way still counts as a way through)
    private bool TrySmashPossible() => state == State.SmashWall;

    // Turns away and walks off somewhere far from the player.
    private void GiveUp()
    {
        unreachableTime = 0f;
        ignoreUntil = Time.time + 1f;
        EnterState(State.Wander);
        if (!agent.isOnNavMesh) return;
        Vector3 away = home;
        float best = (home - player.position).sqrMagnitude;
        for (int i = 0; i < 12; i++)
        {
            if (!RandomNavPoint(transform.position, leaveDistance, out Vector3 p)) continue;
            float d = (p - player.position).sqrMagnitude;
            if (d > best) { best = d; away = p; }
        }
        agent.SetDestination(away);
    }

    // ---------------- States ----------------

    private void EnterState(State next)
    {
        // leaving mid-confusion (spotted the player): cut the animation short
        if (confusedUntil > Time.time && next != State.Search)
        {
            confusedUntil = 0f;
            if (animator && hasInterrupt) animator.SetTrigger(InterruptHash);
        }

        state = next;
        waitTimer = 0f;
        repathTimer = 0f;

        if (!agent.isOnNavMesh) return;

        switch (next)
        {
            case State.Wander:
                baseSpeed = wanderSpeed;
                agent.stoppingDistance = 0.3f;
                agent.ResetPath();
                break;

            case State.Chase:
                baseSpeed = chaseSpeed;
                agent.stoppingDistance = attackRange * 0.6f; // get inside attack range
                break;

            case State.Attack:
                agent.ResetPath();
                agent.velocity = Vector3.zero;
                stateTimer = 0f;
                hitDone = hitLanded = false;
                int index = Random.Range(0, attacks.Length);
                currentAttack = attacks[index];
                if (animator)
                {
                    animator.SetInteger(AttackIndexHash, index);
                    animator.SetTrigger(AttackHash);
                }
                break;

            case State.SmashWall:
                baseSpeed = chaseSpeed;
                agent.stoppingDistance = 0.2f;
                smashing = false;
                hitDone = false;
                stateTimer = 0f;
                if (targetWall) agent.SetDestination(targetWall.GetSmashPosition(transform.position));
                break;

            case State.BlastDoor:
                agent.ResetPath();
                agent.velocity = Vector3.zero;
                stateTimer = 0f;
                hitDone = false;
                if (animator)
                {
                    animator.SetInteger(AttackIndexHash, doorBlastAttackIndex);
                    animator.SetTrigger(AttackHash);
                }
                break;

            case State.InspectWall:
                baseSpeed = searchSpeed;
                agent.stoppingDistance = 0.2f;
                inspecting = false;
                stateTimer = 0f;
                if (targetWall)
                {
                    lastInspected[targetWall] = Time.time;
                    agent.SetDestination(targetWall.GetSmashPosition(transform.position));
                }
                break;

            case State.WaitForPlayer:
                agent.ResetPath();
                agent.velocity = Vector3.zero;
                stateTimer = resumeDelay;
                break;

            case State.Stagger:
                agent.ResetPath();
                agent.velocity = Vector3.zero;
                stateTimer = 0f;
                smashing = false;
                targetDoor = null;
                targetWall = null;
                if (animator)
                {
                    animator.ResetTrigger(AttackHash);
                    // replay the hit animation unless it's already playing (avoids queueing a second one)
                    bool playing = animator.GetCurrentAnimatorStateInfo(0).IsName("Stagger")
                                   || (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Stagger"));
                    if (hasStagger && !playing) animator.SetTrigger(StaggerHash);
                }
                if (staggerSound) AudioSource.PlayClipAtPoint(staggerSound, transform.position + Vector3.up * eyeHeight, staggerVolume);
                break;

            case State.Kneel:
                agent.ResetPath();
                agent.velocity = Vector3.zero;
                stateTimer = 0f;
                smashing = false;
                targetDoor = null;
                targetWall = null;
                risePlayed = false;
                if (animator)
                {
                    animator.ResetTrigger(AttackHash);
                    if (hasStagger) animator.ResetTrigger(StaggerHash);
                }
                if (kneelSound) AudioSource.PlayClipAtPoint(kneelSound, transform.position + Vector3.up * eyeHeight, staggerVolume);
                break;

            case State.Investigate:
                baseSpeed = searchSpeed;
                agent.stoppingDistance = 0.5f;
                agent.SetDestination(lastKnownPos);
                break;

            case State.Search:
                baseSpeed = searchSpeed;
                agent.stoppingDistance = 0.5f;
                stateTimer = searchDuration;
                agent.ResetPath();
                break;
        }
    }

    private void UpdateChase(float dt)
    {
        bool tracking = Time.time - lastSeenTime < loseSightDelay;
        if (!tracking)
        {
            EnterState(State.Investigate); // walk to where it last saw you
            return;
        }

        lastKnownPos = player.position;

        repathTimer -= dt;
        if (repathTimer <= 0f)
        {
            repathTimer = repathInterval;

            // no good way to the player: smash whatever is in the way
            if (TrySmashToward(lastKnownPos)) return;

            agent.SetDestination(lastKnownPos);
        }

        if (!knockdown || !knockdown.CanBeKnockedDown || Time.time < nextAttackTime) return;
        if (!PlayerInReach(attackRange, 360f)) return;

        if (attacks != null && attacks.Length > 0)
            EnterState(State.Attack);
        else if (knockdown.TryKnockDown(transform.position))
        {
            if (health) health.TakeDamage(hitDamage);
            EnterState(State.WaitForPlayer); // no attack clips: instant touch knockdown
        }
    }

    // Stand and swing. The knockdown happens at the hit moment, only if the player is still in reach.
    private void UpdateAttack(float dt)
    {
        stateTimer += dt;

        if (!hitDone && stateTimer >= currentAttack.hitTime)
        {
            hitDone = true;
            hitLanded = PlayerInReach(hitReach, hitAngle) && knockdown && knockdown.TryKnockDown(transform.position);
            if (hitLanded && health) health.TakeDamage(hitDamage);
        }

        if (stateTimer >= currentAttack.duration)
        {
            if (hitLanded)
            {
                EnterState(State.WaitForPlayer);
            }
            else
            {
                nextAttackTime = Time.time + missCooldown;
                lastSeenTime = Time.time;
                EnterState(State.Chase);
            }
        }
    }

    // Walk up to the wall, turn to it, swing, and break it at the hit moment.
    private void UpdateSmashWall(float dt)
    {
        if (!targetWall || (targetWall.IsBroken && !smashing))
        {
            ResumeChase();
            return;
        }

        stateTimer += dt;

        if (!smashing)
        {
            Vector3 wallPoint = targetWall.ClosestPoint(transform.position);
            Vector3 toWall = wallPoint - transform.position;
            toWall.y = 0f;
            bool close = toWall.magnitude <= targetWall.smashStandOff + 0.6f;

            if (!close && !Arrived())
            {
                if (stateTimer > 6f) EnterState(State.Investigate); // couldn't reach it
                return;
            }

            // wait until turned to face it (UpdateRotation does the turning)
            if (toWall.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, toWall) > 15f) return;

            smashing = true;
            stateTimer = 0f;
            agent.ResetPath();
            agent.velocity = Vector3.zero;
            if (animator)
            {
                animator.SetInteger(AttackIndexHash, smashAttackIndex);
                animator.SetTrigger(AttackHash);
            }
            return;
        }

        if (!hitDone && stateTimer >= smashHitTime)
        {
            hitDone = true;
            targetWall.Break(transform.position);
        }

        if (stateTimer >= smashDuration) ResumeChase();
    }

    // Walk to a wall near the player, stand and check it, and break it if the player is behind it.
    private void UpdateInspectWall(float dt)
    {
        if (!targetWall || targetWall.IsBroken)
        {
            FinishInspect();
            return;
        }

        stateTimer += dt;
        Vector3 toWall = targetWall.ClosestPoint(transform.position) - transform.position;
        toWall.y = 0f;

        if (!inspecting)
        {
            bool close = toWall.magnitude <= targetWall.smashStandOff + 0.6f;
            if (!close && !Arrived())
            {
                if (stateTimer > 12f) FinishInspect(); // couldn't get there
                return;
            }

            inspecting = true;
            stateTimer = 0f;
            agent.ResetPath();
            agent.velocity = Vector3.zero;
            return;
        }

        // judge only once it's actually facing the wall
        bool facing = toWall.sqrMagnitude < 0.01f || Vector3.Angle(transform.forward, toWall) < 25f;

        if (facing && PlayerBehindWall(targetWall))
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.position;

            if (ShouldSmashThrough(targetWall, player.position))
            {
                EnterState(State.SmashWall); // quicker (or only) way to the player
            }
            else
            {
                targetWall = null;
                EnterState(State.Chase);     // easy way around: take it
            }
            return;
        }

        if (stateTimer >= inspectDuration) FinishInspect();
    }

    private void FinishInspect()
    {
        if (targetWall) lastInspected[targetWall] = Time.time;
        targetWall = null;
        EnterState(inspectReturnState == State.Search ? State.Search : State.Wander);
    }

    // Closest unbroken wall (not crate) to the player that it hasn't checked recently.
    private BreakableWall ChooseWallToInspect()
    {
        if (!player || (health && health.IsDead)) return null;

        BreakableWall best = null;
        float bestDist = float.MaxValue;

        foreach (BreakableWall w in BreakableWall.All)
        {
            if (!w || w.IsBroken || w.kind != BreakableWall.Kind.Wall) continue;
            if (lastInspected.TryGetValue(w, out float t) && Time.time - t < reinspectCooldown) continue;

            float toPlayer = FlatDistance(w.ClosestPoint(player.position), player.position);
            if (toPlayer > wallInterestRadius) continue;
            if (FlatDistance(transform.position, w.ClosestPoint(transform.position)) > inspectMaxTravel) continue;

            if (toPlayer < bestDist)
            {
                best = w;
                bestDist = toPlayer;
            }
        }
        return best;
    }

    // Player close to the wall and on the opposite side from the creature.
    private bool PlayerBehindWall(BreakableWall wall)
    {
        if (!player || (health && health.IsDead)) return false;

        Vector3 nearPlayer = wall.ClosestPoint(player.position);
        if (FlatDistance(nearPlayer, player.position) > inspectSenseRadius) return false;

        Vector3 wallPoint = wall.ClosestPoint(transform.position);
        Vector3 toMe = transform.position - wallPoint;
        Vector3 toPlayer = player.position - wallPoint;
        toMe.y = toPlayer.y = 0f;
        return Vector3.Dot(toMe, toPlayer) < 0f;
    }

    // Investigating is not pursuit, so no smashing here: blocked routes just end the walk.
    private void UpdateInvestigate(float dt)
    {
        if (Arrived())
        {
            EnterState(State.Search);
            TryConfused(arrivalConfusedChance); // got there and the player's gone
        }
    }

    // After a smash: keep chasing if the player was seen recently, otherwise go check the last known spot.
    // Stop, wind up, and blow the door open away from itself, then carry on the chase.
    private void UpdateBlastDoor(float dt)
    {
        stateTimer += dt;

        if (!hitDone && targetDoor && stateTimer >= doorBlastHitTime)
        {
            hitDone = true;
            targetDoor.Blast(targetDoor.Center - transform.position);
        }

        if (stateTimer >= doorBlastDuration || !targetDoor)
        {
            targetDoor = null;
            ResumeChase();
        }
    }

    // Nearest closed door just ahead in the direction it's heading.
    private Door FindClosedDoorAhead()
    {
        Vector3 heading = agent.desiredVelocity;
        heading.y = 0f;
        if (heading.sqrMagnitude < 0.04f) return null;

        Door best = null;
        float bestDist = doorReach;
        foreach (Door d in Door.All)
        {
            if (!d || d.IsOpen || d.Locked) continue;   // locked doors can't be blasted

            Vector3 to = d.Center - transform.position;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist > bestDist) continue;
            if (dist > 0.3f && Vector3.Angle(heading, to) > 60f) continue;
            if (!d.OnPathOf(agent, doorReach + d.Width)) continue;   // only doors his route goes through

            best = d;
            bestDist = dist;
        }
        return best;
    }

    // Duck by however much the nearest doorway needs, fading in as it approaches.
    private void UpdateDuck(float dt)
    {
        float target = 0f;

        if (duckUnderDoorways && duck)
        {
            foreach (Door d in Door.All)
            {
                if (!d) continue;

                Vector3 off = transform.position - d.Center;
                float across = Mathf.Abs(Vector3.Dot(off, d.Right));
                if (across > d.Width * 0.5f + 0.6f) continue; // not lined up with this doorway

                float along = Mathf.Abs(Vector3.Dot(off, d.Forward));
                float t = Mathf.Clamp01((along - 0.3f) / Mathf.Max(duckStartDistance - 0.3f, 0.01f));
                float proximity = 1f - t * t * (3f - 2f * t);
                if (proximity <= 0f) continue;

                float opening = d.TopY - transform.position.y;
                float need = Mathf.Clamp01((creatureHeight + headClearance - opening) / Mathf.Max(maxDuckDepth, 0.01f));
                if (need > 0f) need = Mathf.Max(need, minDuck);
                target = Mathf.Max(target, need * proximity);
            }
        }

        duckAmount = Mathf.Lerp(duckAmount, target, 1f - Mathf.Exp(-duckBlendSpeed * dt));
        if (duck) duck.amount = duckAmount;

        agent.speed = baseSpeed * Mathf.Lerp(1f, duckSpeedMultiplier, duckAmount);
    }

    private void ResumeChase()
    {
        targetWall = null;

        if (Time.time - lastSeenTime < loseSightDelay || canSee)
        {
            lastSeenTime = Time.time;
            EnterState(State.Chase);
        }
        else
        {
            EnterState(State.Investigate);
        }
    }

    // Only while actively pursuing the player.
    private bool TrySmashToward(Vector3 target)
    {
        if (!canSmashWalls || state != State.Chase) return false;

        BreakableWall wall = FindWallToSmash(target);
        if (!wall) return false;

        targetWall = wall;
        EnterState(State.SmashWall);
        return true;
    }

    // Picks the breakable that gives the shortest way to target, counting the time spent smashing.
    // Returns null if walking around is already about as quick.
    private BreakableWall FindWallToSmash(Vector3 target)
    {
        if (BreakableWall.All.Count == 0) return null;

        Vector3 from = transform.position;
        bool blocked = IsPathBlocked(target);
        float current = blocked ? float.PositiveInfinity : lastPathLength;
        float smashCost = SmashCostMetres();

        // 1. shortest route through any single breakable
        BreakableWall best = null;
        float bestTotal = current - minShortcutSaving;

        foreach (BreakableWall w in BreakableWall.All)
        {
            if (!w || w.IsBroken) continue;

            Vector3 wp = w.ClosestPoint(from);
            float toWall = FlatDistance(from, wp);
            if (toWall > maxSmashDistance) continue;

            // even a straight line through it can't beat the current route: skip the path maths
            if (toWall + FlatDistance(wp, target) + smashCost >= bestTotal) continue;

            if (ShortcutLength(w, from, target, out float via) && via + smashCost < bestTotal)
            {
                best = w;
                bestTotal = via + smashCost;
            }
        }
        if (best) return best;
        if (!blocked) return null;

        // 2. no route at all (the player squeezed somewhere it can't follow):
        //    smash what it sees them through, or whatever sits on the way
        if (canSee)
        {
            BreakableWall seen = FindBlockingWall();
            if (seen && FlatDistance(from, seen.ClosestPoint(from)) <= maxSmashDistance)
                return seen;
        }

        float bestDist = float.MaxValue;
        foreach (BreakableWall w in BreakableWall.All)
        {
            if (!w || w.IsBroken) continue;

            Vector3 p = w.ClosestPoint(from);
            float dist = FlatDistance(from, p);
            if (dist > maxSmashDistance) continue;

            bool onRoute = DistanceToSegmentFlat(p, from, target) <= routeWidth;
            bool atBlockage = lastPathPartial && FlatDistance(p, lastPathEnd) <= routeWidth;
            if (!onRoute && !atBlockage) continue;

            if (dist < bestDist)
            {
                best = w;
                bestDist = dist;
            }
        }
        return best;
    }

    // Used when inspecting: smash this wall if it's the quicker (or only) way to target.
    private bool ShouldSmashThrough(BreakableWall wall, Vector3 target)
    {
        bool blocked = IsPathBlocked(target);
        if (blocked) return true;

        float current = lastPathLength;
        return ShortcutLength(wall, transform.position, target, out float via)
               && via + SmashCostMetres() < current - minShortcutSaving;
    }

    // Walking distance: here -> this side of the wall -> through -> far side -> target.
    private bool ShortcutLength(BreakableWall wall, Vector3 from, Vector3 target, out float total)
    {
        total = float.PositiveInfinity;

        Vector3 near = wall.GetSmashPosition(from);
        Vector3 far = wall.GetSmashPosition(target);
        if (FlatDistance(near, far) < 0.5f) return false; // wall isn't between us and the target

        float a = PathLength(from, near);
        if (float.IsInfinity(a)) return false;
        float b = PathLength(far, target);
        if (float.IsInfinity(b)) return false;

        total = a + FlatDistance(near, far) + b;
        return true;
    }

    // Length of a complete NavMesh path, or infinity if there isn't one.
    private float PathLength(Vector3 a, Vector3 b)
    {
        if (pathBuffer == null) pathBuffer = new NavMeshPath();
        if (!NavMesh.SamplePosition(b, out NavMeshHit hit, 2.5f, agent.areaMask)) return float.PositiveInfinity;
        if (!NavMesh.CalculatePath(a, hit.position, agent.areaMask, pathBuffer)) return float.PositiveInfinity;
        if (pathBuffer.status != NavMeshPathStatus.PathComplete) return float.PositiveInfinity;

        float length = 0f;
        Vector3[] corners = pathBuffer.corners;
        for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        return length;
    }

    // Time spent smashing, expressed as the distance it could have run instead.
    private float SmashCostMetres() => smashDuration * chaseSpeed;

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    static float DistanceToSegmentFlat(Vector3 p, Vector3 a, Vector3 b)
    {
        p.y = a.y = b.y = 0f;
        Vector3 ab = b - a;
        float len = ab.sqrMagnitude;
        if (len < 0.0001f) return Vector3.Distance(p, a);
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len);
        return Vector3.Distance(p, a + ab * t);
    }

    // First unbroken BreakableWall on the line from the eyes to the player.
    private BreakableWall FindBlockingWall()
    {
        Vector3 eye = eyes ? eyes.position : transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * playerTargetHeight;
        Vector3 dir = target - eye;
        float dist = dir.magnitude;
        if (dist < 0.01f) return null;

        RaycastHit[] hits = Physics.RaycastAll(eye, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
        BreakableWall best = null;
        float bestDist = float.MaxValue;
        foreach (RaycastHit h in hits)
        {
            BreakableWall w = h.collider.GetComponentInParent<BreakableWall>();
            if (w && !w.IsBroken && w.kind == BreakableWall.Kind.Wall && h.distance < bestDist)
            {
                best = w;
                bestDist = h.distance;
            }
        }
        return best;
    }

    // True if there's no complete path to target. Records the path length when there is one,
    // and where a partial path gives out (usually right at the blockage) when there isn't.
    private bool IsPathBlocked(Vector3 target)
    {
        lastPathPartial = false;
        lastPathLength = float.PositiveInfinity;
        if (pathBuffer == null) pathBuffer = new NavMeshPath();

        // the player can stand where the creature's NavMesh doesn't reach, so search wide
        if (!NavMesh.SamplePosition(target, out NavMeshHit hit, 2.5f, agent.areaMask)) return true;
        if (!NavMesh.CalculatePath(transform.position, hit.position, agent.areaMask, pathBuffer)) return true;

        Vector3[] corners = pathBuffer.corners;
        if (pathBuffer.status != NavMeshPathStatus.PathComplete)
        {
            lastPathPartial = true;
            lastPathEnd = corners.Length > 0 ? corners[corners.Length - 1] : transform.position;
            return true;
        }

        float length = 0f;
        for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        lastPathLength = length;
        return false;
    }

    private bool PlayerInReach(float range, float angle)
    {
        Vector3 toPlayer = player.position - transform.position;
        if (Mathf.Abs(toPlayer.y) > 2f) return false;
        toPlayer.y = 0f;
        if (toPlayer.magnitude > range) return false;
        return angle >= 360f || Vector3.Angle(transform.forward, toPlayer) <= angle * 0.5f;
    }

    // Stand still and stare until the player is back on their feet.
    private void UpdateWait(float dt)
    {
        if (knockdown && knockdown.IsKnockedDown) return;

        stateTimer -= dt;
        if (stateTimer <= 0f)
        {
            lastSeenTime = Time.time;
            lastKnownPos = player.position;
            EnterState(State.Chase);
        }
    }

    private void UpdateSearch(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0f && Time.time >= confusedUntil) // let the confused animation finish
        {
            EnterState(State.Wander);
            return;
        }
        Roam(lastKnownPos, searchRadius, searchPause, dt);
    }

    // Walk to random points around a center, pausing at each one.
    private void Roam(Vector3 center, float radius, Vector2 pause, float dt)
    {
        if (!Arrived()) return;

        if (waitTimer > 0f)
        {
            waitTimer -= dt;
            if (waitTimer <= 0f && RandomNavPoint(center, radius, out Vector3 point))
                agent.SetDestination(point);
        }
        else
        {
            waitTimer = Random.Range(pause.x, pause.y);
            if (state == State.Search) TryConfused(confusedChance);
        }
    }

    // Sometimes, when it stops while searching, it looks around confused.
    private void TryConfused(float chance)
    {
        if (Time.time < nextConfusedTime || Random.value >= chance) return;
        if (!(animator && hasConfused) && !confusedSound) return;

        confusedUntil = Time.time + confusedDuration;
        nextConfusedTime = Time.time + confusedCooldown;
        waitTimer = Mathf.Max(waitTimer, confusedDuration); // stay put for the whole animation

        if (animator && hasConfused) animator.SetTrigger(ConfusedHash);
        if (confusedSound) AudioSource.PlayClipAtPoint(confusedSound, transform.position + Vector3.up * eyeHeight, confusedVolume);
    }

    // ---------------- Senses ----------------

    private bool CanSeePlayer()
    {
        Vector3 eye = eyes ? eyes.position : transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * playerTargetHeight;
        Vector3 toPlayer = target - eye;
        float dist = toPlayer.magnitude;

        if (dist > sightRange) return false;

        if (dist > closeSenseRange)
        {
            Vector3 flat = new Vector3(toPlayer.x, 0f, toPlayer.z);
            if (Vector3.Angle(transform.forward, flat) > sightAngle * 0.5f) return false;
        }

        // Eyes sit above waist-high objects, so they don't block sight, only walls do.
        // Breakable walls are see-through: the ray continues past them.
        Vector3 dir = toPlayer / dist;
        Vector3 origin = eye;
        float remaining = dist;

        for (int i = 0; i < 4; i++)
        {
            if (!Physics.Raycast(origin, dir, out RaycastHit hit, remaining, sightBlockers, QueryTriggerInteraction.Ignore))
                return true;
            if (hit.transform == player || hit.transform.IsChildOf(player))
                return true;

            BreakableWall wall = hit.collider.GetComponentInParent<BreakableWall>();
            if (!wall || wall.IsBroken || wall.kind != BreakableWall.Kind.Wall) return false; // crates block sight

            float step = hit.distance + 0.01f; // continue from just inside the wall
            origin += dir * step;
            remaining -= step;
            if (remaining <= 0f) return true;
        }
        return false;
    }

    // ---------------- Rotation & Animation ----------------

    // Called by a WeakPoint. Interrupts whatever he's doing (even mid-attack).
    // Returns false if he's already staggering or still in the cooldown.
    // A shot to the weak point: he flinches (upper-body hit animation and a lurch) but keeps coming.
    // Returns false while he's down on a knee.
    public bool Stagger(Vector3 hitDirection)
    {
        if (state == State.Kneel) return false;

        hitDirection.y = 0f;
        staggerDir = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : -transform.forward;
        flinchTime = Time.time;

        if (animator)
        {
            if (hasHitLayer) animator.SetTrigger(HitHash);   // upper body only, legs keep walking
            else if (!loggedNoHitLayer)
            {
                loggedNoHitLayer = true;
                Debug.LogWarning($"{name}: no 'Hit' layer in the Animator, so no hit animation plays. " +
                                 "Use Tools > Creature > Add Upper-Body Hit Layer.", this);
            }
        }
        if (staggerSound) AudioSource.PlayClipAtPoint(staggerSound, transform.position + Vector3.up * eyeHeight, staggerVolume);
        return true;
    }
    private bool loggedNoHitLayer;

    public bool IsStaggered => Time.time - flinchTime < flinchDuration;
    public bool IsKneeling => state == State.Kneel;
    public float KneelTotalTime => kneelDownTime + kneelDuration + kneelRiseTime;

    // Drops him to one knee for a while (called by a WeakPoint once it has taken enough damage).
    public bool Kneel(Vector3 hitDirection)
    {
        if (state == State.Kneel || !agent.isOnNavMesh || !kneel) return false;
        hitDirection.y = 0f;
        staggerDir = hitDirection.sqrMagnitude > 0.001f ? hitDirection.normalized : -transform.forward;
        EnterState(State.Kneel);
        return true;
    }

    private void UpdateKneel(float dt)
    {
        stateTimer += dt;
        float down = Mathf.Max(0.05f, kneelDownTime), rise = Mathf.Max(0.05f, kneelRiseTime);

        // knocked back a little as he buckles
        if (stateTimer < 0.25f) agent.Move(staggerDir * flinchKnockback * 3f * (1f - stateTimer / 0.25f) * dt);

        float amount;
        if (stateTimer < down)
        {
            // sinks fast, overshoots a touch, then settles (a heavy slump)
            float t = stateTimer / down;
            amount = 1f + Mathf.Sin(t * Mathf.PI) * 0.08f - Mathf.Pow(1f - t, 3f);
        }
        else if (stateTimer < down + kneelDuration)
        {
            amount = 1f;
        }
        else
        {
            if (!risePlayed)
            {
                risePlayed = true;
                if (riseSound) AudioSource.PlayClipAtPoint(riseSound, transform.position + Vector3.up * eyeHeight, staggerVolume);
            }
            // pushes up slowly at first, then stands
            float t = Mathf.Clamp01((stateTimer - down - kneelDuration) / rise);
            amount = 1f - t * t * (3f - 2f * t);
        }
        if (kneel) kneel.amount = Mathf.Clamp01(amount);

        if (stateTimer >= down + kneelDuration + rise)
        {
            if (kneel) kneel.amount = 0f;
            lastSeenTime = Time.time; // furious: straight back to the chase
            if (player) lastKnownPos = player.position;
            EnterState(knockdown && knockdown.IsKnockedDown ? State.WaitForPlayer : State.Chase);
        }
    }

    private void UpdateStagger(float dt)
    {
        stateTimer += dt;

        // shoved back over the first 0.3 s, fastest at the moment of impact
        const float pushTime = 0.2f;
        if (stateTimer < pushTime)
            agent.Move(staggerDir * (flinchKnockback / pushTime) * 2f * (1f - stateTimer / pushTime) * dt);

        if (stateTimer >= flinchDuration)
        {
            nextStaggerTime = Time.time + staggerCooldown;
            lastSeenTime = Time.time; // he's angry now: straight back to the chase
            if (player) lastKnownPos = player.position;
            EnterState(knockdown && knockdown.IsKnockedDown ? State.WaitForPlayer : State.Chase);
        }
    }

    // Procedural stumble: the model lurches away from the shot and wobbles, on top of any stagger clip.
    void LateUpdate()
    {
        if (!animator || animator.transform == transform) return;

        float target = 0f;
        float since = Time.time - flinchTime;
        if (since < flinchDuration && state != State.Kneel)
        {
            float t = since / Mathf.Max(flinchDuration, 0.01f);
            target = t < 0.12f ? t / 0.12f : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.12f) / 0.88f);
        }
        staggerWeight = Mathf.MoveTowards(staggerWeight, target, Time.deltaTime * 12f);
        if (staggerWeight <= 0f && target <= 0f) return;

        Vector3 localDir = transform.InverseTransformDirection(staggerDir);
        Vector3 axis = Vector3.Cross(Vector3.up, localDir);
        if (axis.sqrMagnitude < 0.0001f) axis = Vector3.right;
        float wobble = Mathf.Sin(Time.time * 13f) * 5f * staggerWeight;

        animator.transform.localRotation = modelBaseRotation
            * Quaternion.AngleAxis(staggerLean * staggerWeight, axis.normalized)
            * Quaternion.AngleAxis(wobble, Vector3.forward);
    }

    private void UpdateRotation(float dt)
    {
        if (state == State.Stagger || state == State.Kneel) return; // down, not turning
        Vector3 lookDir;

        bool nearWall = !agent.hasPath || agent.remainingDistance < 1.5f;
        if (state == State.BlastDoor && targetDoor)
        {
            Vector3 toDoor = targetDoor.Center - transform.position;
            toDoor.y = 0f;
            if (toDoor.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(toDoor), turnSpeed * dt);
            return;
        }

        if (targetWall && ((state == State.SmashWall && (smashing || nearWall)) ||
                           (state == State.InspectWall && (inspecting || nearWall))))
            lookDir = targetWall.ClosestPoint(transform.position) - transform.position; // square up to the wall
        else if ((state == State.Chase || state == State.Attack || state == State.WaitForPlayer || state == State.SmashWall) && player)
            lookDir = player.position - transform.position;   // stare at the player
        else
            lookDir = agent.velocity;                         // otherwise face where it's walking

        lookDir.y = 0f;
        if (lookDir.sqrMagnitude < 0.01f) return;

        Quaternion target = Quaternion.LookRotation(lookDir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
    }

    private void UpdateAnimator(float dt)
    {
        if (!animator) return;

        // movement direction relative to where the body faces
        Vector3 local = transform.InverseTransformDirection(agent.velocity);
        local.y = 0f;
        float speed = local.magnitude;

        Vector2 dir = speed > 0.01f ? new Vector2(local.x, local.z) / speed : Vector2.zero;
        float amount = Mathf.Clamp01(speed / animWalkSpeed); // 0 = idle, 1 = full walk

        animator.SetFloat(MoveXHash, dir.x * amount, animDamp, dt);
        animator.SetFloat(MoveZHash, dir.y * amount, animDamp, dt);

        // play walks faster when chasing so feet don't slide
        float playback = speed > animWalkSpeed ? Mathf.Min(speed / animWalkSpeed, maxAnimSpeed) : 1f;
        animator.SetFloat(AnimSpeedHash, playback);
    }

    // ---------------- Helpers ----------------

    private bool Arrived()
    {
        if (agent.pathPending) return false;
        return !agent.hasPath || agent.remainingDistance <= agent.stoppingDistance + 0.05f;
    }

    private static bool RandomNavPoint(Vector3 center, float radius, out Vector3 result)
    {
        for (int i = 0; i < 10; i++)
        {
            Vector3 random = center + Random.insideUnitSphere * radius;
            if (NavMesh.SamplePosition(random, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                result = hit.position;
                return true;
            }
        }
        result = center;
        return false;
    }

    void OnDrawGizmosSelected()
    {
        Vector3 eye = eyes ? eyes.position : transform.position + Vector3.up * eyeHeight;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, sightRange);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, closeSenseRange);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, attackRange);

        Vector3 left = Quaternion.Euler(0f, -sightAngle * 0.5f, 0f) * transform.forward;
        Vector3 right = Quaternion.Euler(0f, sightAngle * 0.5f, 0f) * transform.forward;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(eye, eye + left * sightRange);
        Gizmos.DrawLine(eye, eye + right * sightRange);

        if (Application.isPlaying && state != State.Wander)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(lastKnownPos, 0.25f);
        }
    }
}