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
    public enum State { Wander, Chase, Attack, SmashWall, InspectWall, Investigate, Search, WaitForPlayer }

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

    [Header("Wall Smashing")]
    [Tooltip("Smash BreakableWalls between it and a visible player when there's no reasonable way around.")]
    public bool canSmashWalls = true;
    [Tooltip("Which attack animation to use for smashing (AttackIndex in the Animator).")]
    public int smashAttackIndex = 0;
    [Tooltip("Seconds into the smash animation when the wall breaks.")]
    public float smashHitTime = 0.4f;
    [Tooltip("Total length of the smash before it moves again.")]
    public float smashDuration = 1.1f;
    [Tooltip("Smash if the walk around is longer than the straight distance times this.")]
    public float detourFactor = 1.6f;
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
    private float stateTimer, waitTimer, repathTimer;
    private bool canSee;

    private BreakableWall targetWall;
    private bool smashing;
    private NavMeshPath pathBuffer;
    private bool lastPathPartial;
    private Vector3 lastPathEnd;

    private bool inspecting;
    private float inspectCheckTimer;
    private State inspectReturnState;
    private readonly Dictionary<BreakableWall, float> lastInspected = new Dictionary<BreakableWall, float>();

    private float confusedUntil, nextConfusedTime;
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
    private static readonly int InterruptHash = Animator.StringToHash("Interrupt");

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = false; // we rotate manually so it can face the player while moving sideways

        if (!animator) animator = GetComponentInChildren<Animator>();
        if (animator) animator.applyRootMotion = false; // the agent moves the creature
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
        canSee = false;
        targetWall = null;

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
            if (state == State.Wander || state == State.Investigate || state == State.Search || state == State.InspectWall)
                EnterState(State.Chase);
        }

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

        switch (state)
        {
            case State.Chase: UpdateChase(dt); break;
            case State.Attack: UpdateAttack(dt); break;
            case State.SmashWall: UpdateSmashWall(dt); break;
            case State.InspectWall: UpdateInspectWall(dt); break;
            case State.WaitForPlayer: UpdateWait(dt); break;
            case State.Investigate: UpdateInvestigate(dt); break;
            case State.Search: UpdateSearch(dt); break;
            case State.Wander: Roam(home, wanderRadius, wanderPause, dt); break;
        }

        UpdateRotation(dt);
        UpdateAnimator(dt);
    }

    // Call this from gunshots, footsteps, thrown objects, etc.
    public void HearNoise(Vector3 position)
    {
        if (state != State.Wander && state != State.Search && state != State.Investigate) return;
        lastKnownPos = position;
        EnterState(State.Investigate);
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
                agent.speed = wanderSpeed;
                agent.stoppingDistance = 0.3f;
                agent.ResetPath();
                break;

            case State.Chase:
                agent.speed = chaseSpeed;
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
                agent.speed = chaseSpeed;
                agent.stoppingDistance = 0.2f;
                smashing = false;
                hitDone = false;
                stateTimer = 0f;
                if (targetWall) agent.SetDestination(targetWall.GetSmashPosition(transform.position));
                break;

            case State.InspectWall:
                agent.speed = searchSpeed;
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

            case State.Investigate:
                agent.speed = searchSpeed;
                agent.stoppingDistance = 0.5f;
                agent.SetDestination(lastKnownPos);
                break;

            case State.Search:
                agent.speed = searchSpeed;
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

            if (IsPathBlocked(player.position))
            {
                EnterState(State.SmashWall); // no way around: through it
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

    // Returns the breakable to smash if the way to target is blocked or a long detour, else null.
    private BreakableWall FindWallToSmash(Vector3 target)
    {
        if (BreakableWall.All.Count == 0 || !IsPathBlocked(target)) return null;

        // 1. something it can see the player through
        if (canSee)
        {
            BreakableWall seen = FindBlockingWall();
            if (seen && FlatDistance(transform.position, seen.ClosestPoint(transform.position)) <= maxSmashDistance)
                return seen;
        }

        // 2. crates or walls sitting on the route, or where the blocked path gives out
        Vector3 from = transform.position;
        BreakableWall best = null;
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

    // True if there's no full path to target, or only a long detour.
    // Also records where a partial path gives out (usually right at the blockage).
    private bool IsPathBlocked(Vector3 target)
    {
        lastPathPartial = false;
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

        float direct = Vector3.Distance(transform.position, hit.position);
        return length > direct * detourFactor + 3f;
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

    private void UpdateRotation(float dt)
    {
        Vector3 lookDir;

        bool nearWall = !agent.hasPath || agent.remainingDistance < 1.5f;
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