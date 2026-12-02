using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A zombie asleep sitting on a bench: slumped, chin on its chest, breathing slowly.
// Get close and it wakes: its head snaps up, it stares at you, stands up and comes for you.
// Gunshots nearby and getting shot wake it too. Crouch to sneak past closer.
//
// Setup:
//   1. Put this on a zombie (the object with ZombieAI). It needs a Humanoid rig.
//   2. Stand it on the floor right in front of the bench, facing the way it should face when sitting.
//      It finds the bench behind it and sits down on it.
//      Or make an empty object on the bench seat (where its backside goes), blue arrow facing out,
//      and drag it into Seat.
[RequireComponent(typeof(ZombieAI))]
[DefaultExecutionOrder(1000)]   // after animation, so the sitting pose sticks
public class SittingZombie : MonoBehaviour
{
    public static readonly List<SittingZombie> All = new List<SittingZombie>();

    [Header("Seat")]
    [Tooltip("Optional. Where its backside sits, blue arrow facing out. Empty = finds the bench behind it.")]
    public Transform seat;
    [Tooltip("When finding the bench: how far behind it to look (metres).")]
    public float searchBehind = 0.7f;

    [Header("Waking Up")]
    [Tooltip("Wakes when you get this close (metres).")]
    public float wakeDistance = 3f;
    [Tooltip("This close while you're crouched (sneak right past). 0 = crouching never wakes it.")]
    public float crouchWakeDistance = 0.75f;
    [Tooltip("You also have to be in plain view (nothing solid in between).")]
    public bool needsLineOfSight = true;
    [Tooltip("Wakes to gunshots this close (metres), and only with nothing solid in between (no hearing through walls). 0 = shots never wake it.")]
    public float gunshotHearing = 6f;
    [Tooltip("Seconds from noticing you to its head snapping up.")]
    public float wakeDelay = 0.25f;
    [Tooltip("Seconds it stares at you before standing.")]
    public float stareTime = 0.6f;
    [Tooltip("Seconds to stand up.")]
    public float standTime = 1.1f;
    [Tooltip("Its chase speed right after (normal zombies are about 1). 0 = normal.")]
    public float rushSpeed = 1.6f;
    public float rushTime = 3f;

    [Header("Pose")]
    [Tooltip("How far its back slumps forward (degrees).")]
    [Range(0f, 60f)] public float slump = 28f;
    [Tooltip("How far its head hangs (degrees).")]
    [Range(0f, 80f)] public float headDroop = 45f;
    [Tooltip("How far its arms come forward to rest on its lap (degrees).")]
    [Range(0f, 60f)] public float armsForward = 25f;
    [Tooltip("How far its lower legs stick out in front (degrees from straight down).")]
    [Range(0f, 60f)] public float legsOut = 25f;
    [Tooltip("Hip joint height above the seat (metres).")]
    public float hipAboveSeat = 0.1f;
    [Tooltip("How much it breathes while asleep.")]
    [Range(0f, 3f)] public float breathing = 1f;

    public bool Asleep => mode == Mode.Asleep;
    public bool IsAwake => mode == Mode.Awake;

    enum Mode { Starting, Asleep, Waking, Awake }
    Mode mode = Mode.Starting;

    ZombieAI zombie;
    Animator anim;
    NavMeshAgent agent;
    ZombieFootsteps steps;
    Transform player;
    PlayerMotor motor;
    bool rootMotionWas;
    float normalChase = -1f;

    // pose
    Transform hips, spine, chest, neck, head;
    readonly Transform[] upperLeg = new Transform[2], lowerLeg = new Transform[2], foot = new Transform[2], upperArm = new Transform[2];
    Transform[] poseBones;
    Quaternion[] poseRot;
    Vector3 hipsBase;            // hips local position standing
    Vector3 seatHips;            // where the hips go when sitting (world)
    Vector3 rootPos;
    Quaternion rootRot;
    float thighAngle;            // degrees forward from straight down
    float shinAngle;             // the same, for the lower legs
    Collider seatCollider;       // what it sits on (not the floor)
    float sitK = 1f;             // 1 sitting .. 0 standing
    float headUp;                // 0 drooped .. 1 head up
    float lean;                  // extra lean while getting up
    float breathT;

    void OnEnable() { All.Add(this); PlayerDeath.Respawned += Resit; }
    void OnDisable() { All.Remove(this); PlayerDeath.Respawned -= Resit; }

    void Start()
    {
        zombie = GetComponent<ZombieAI>();
        agent = GetComponent<NavMeshAgent>();
        steps = GetComponent<ZombieFootsteps>();
        anim = zombie.animator ? zombie.animator : GetComponentInChildren<Animator>();
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p) { player = p.transform; motor = p.GetComponentInChildren<PlayerMotor>(); }
        if (anim) rootMotionWas = anim.applyRootMotion;
        normalChase = zombie.chaseWalkSpeed;
        StartCoroutine(SitDown());
    }

    // Player died: back on the bench, asleep, as if nothing happened.
    void Resit()
    {
        if (!zombie) return;
        StopAllCoroutines();
        mode = Mode.Starting;
        if (normalChase > 0f) zombie.chaseWalkSpeed = normalChase;
        if (!zombie.enabled) zombie.enabled = true;
        zombie.ResetToHome();   // on its feet where it was placed
        StartCoroutine(SitDown());
    }

    // Wakes up normally (head up, stare, stand).
    public void Wake()
    {
        if (mode != Mode.Asleep) return;
        StartCoroutine(GetUp(false));
    }

    // Jolted awake (shot): straight onto its feet so the hit counts.
    public void WakeNow()
    {
        if (mode != Mode.Asleep && mode != Mode.Waking) return;
        StopAllCoroutines();
        sitK = 0f;
        headUp = 1f;
        lean = 0f;
        ApplyPose();
        StartCoroutine(Release());
    }

    public static void NoiseAt(Vector3 position, float radius)
    {
        foreach (SittingZombie s in All.ToArray())
        {
            if (!s || !s.Asleep) continue;
            if (s.HearsShot(position, radius)) s.Wake();
        }
    }

    // Close enough, and nothing solid between it and the shot.
    public bool HearsShot(Vector3 position, float radius)
    {
        if (gunshotHearing <= 0f) return false;
        float d = Vector3.Distance(transform.position, position);
        if (d > radius || d > gunshotHearing) return false;
        Vector3 from = head ? head.position : transform.position + Vector3.up * 1.2f;
        Vector3 to = position + Vector3.up * 0.3f;   // (some noises are at the player's feet)
        Vector3 dir = to - from;
        float len = dir.magnitude;
        if (len < 0.05f) return true;
        foreach (RaycastHit h in Physics.RaycastAll(from, dir / len, len, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || (player && t.IsChildOf(player))) continue;
            if (seatCollider && h.collider == seatCollider) continue;
            if (h.collider.GetComponentInParent<ZombieAI>() || h.collider.GetComponentInParent<CreatureAI>()) continue;
            if (h.distance > len - 0.15f) continue;   // right at the source (the gun itself, the floor under it)
            return false;   // a wall (or a shut door) muffles it
        }
        return true;
    }

    // ======================================================================

    IEnumerator SitDown()
    {
        yield return null;
        yield return null;   // let ZombieAI finish setting itself up
        if (!anim || !anim.isHuman) { Debug.LogWarning($"SittingZombie '{name}': needs a Humanoid zombie.", this); yield break; }

        if (zombie.Body && zombie.Body.IsRagdoll) zombie.ResetToHome();
        zombie.enabled = false;
        if (agent) agent.enabled = false;
        if (steps) steps.enabled = false;
        anim.applyRootMotion = false;
        anim.enabled = true;
        anim.Rebind();
        anim.Update(0f);
        yield return null;   // one normal standing pose

        FindBones();
        anim.enabled = false;   // frozen; the sitting is added on top every frame

        // the seat
        seatCollider = null;
        Vector3 fwd = transform.forward; fwd.y = 0f; fwd.Normalize();
        Vector3 seatPoint;
        if (seat)
        {
            Vector3 f = seat.forward; f.y = 0f;
            if (f.sqrMagnitude > 0.001f) fwd = f.normalized;
            seatPoint = seat.position;
            foreach (RaycastHit h in Physics.RaycastAll(seatPoint + Vector3.up * 0.1f, Vector3.down, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(transform)) { seatCollider = h.collider; break; }
        }
        else seatPoint = FindSeat(fwd);

        // leg angles so the feet stick out a bit and land flat on the floor
        float scale = Mathf.Max(0.3f, transform.lossyScale.y);
        Vector3 feetMid = foot[0] && foot[1] ? (foot[0].position + foot[1].position) * 0.5f : transform.position;
        float floorY = FloorUnder(feetMid, transform.position.y);   // the real floor (the object may not be exactly on it)
        float thigh = Vector3.Distance(upperLeg[0].position, lowerLeg[0].position);
        float shin = foot[0] ? Vector3.Distance(lowerLeg[0].position, foot[0].position) : thigh;
        float ankle = foot[0] ? Mathf.Clamp(foot[0].position.y - floorY, 0.04f * scale, 0.15f * scale) : 0.08f * scale;   // ankle height standing
        float hipY = seatPoint.y + hipAboveSeat * scale;
        shinAngle = legsOut;
        Vector3 fwd0 = fwd;
        rootRot = Quaternion.LookRotation(fwd0);
        Vector3 hipsFromRoot = hips.position - transform.position;   // standing
        hipsFromRoot.y = 0f;
        hipsFromRoot = Quaternion.FromToRotation(transform.forward, fwd0) * hipsFromRoot;
        seatHips = new Vector3(seatPoint.x, hipY, seatPoint.z);

        float drop = hipY - floorY - ankle;   // the height the legs have to cover
        for (int pass = 0; pass < 8; pass++)
        {
            float c = (drop - shin * Mathf.Cos(shinAngle * Mathf.Deg2Rad)) / Mathf.Max(0.05f, thigh);
            if (c > 1f) { shinAngle = Mathf.Max(0f, shinAngle - 5f); c = 1f; }   // too high a seat: legs straighter down
            thighAngle = Mathf.Clamp(Mathf.Acos(Mathf.Clamp(c, -1f, 1f)) * Mathf.Rad2Deg, 40f, 130f);
            float reach = thigh * Mathf.Sin(thighAngle * Mathf.Deg2Rad) + shin * Mathf.Sin(shinAngle * Mathf.Deg2Rad);
            rootPos = new Vector3(seatPoint.x, floorY, seatPoint.z) + fwd0 * reach * 0.5f - hipsFromRoot;
            transform.SetPositionAndRotation(rootPos, rootRot);
            sitK = 1f; headUp = 0f; lean = 0f;
            mode = Mode.Starting;
            ApplyPose();

            // check: the feet should be right on the floor; nudge the legs until they are
            float err = float.MaxValue;
            for (int s = 0; s < 2; s++)
            {
                if (!foot[s]) continue;
                float e = foot[s].position.y - (FloorUnder(foot[s].position, floorY) + ankle);   // + floating, - in the floor
                if (e < err) err = e;
            }
            if (err == float.MaxValue) break;
            if (Mathf.Abs(err) < 0.01f) break;
            drop += err;
            // knees can't bend any further: tilt the lower legs instead
            if (thighAngle <= 40.01f && err > 0f) shinAngle = Mathf.Max(0f, shinAngle - 8f);
            if (thighAngle >= 129.99f && err < 0f) shinAngle = Mathf.Min(70f, shinAngle + 8f);
        }

        sitK = 1f;
        headUp = 0f;
        lean = 0f;
        breathT = Random.value * 10f;
        mode = Mode.Asleep;
        ApplyPose();
    }

    // The floor straight below a point: the highest solid thing under it that isn't this zombie, the player
    // or the seat it's sitting on.
    float FloorUnder(Vector3 p, float fallback)
    {
        float best = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 0.3f, Vector3.down, 2.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || (player && t.IsChildOf(player))) continue;
            if (seatCollider && h.collider == seatCollider) continue;
            if (h.collider.GetComponentInParent<ZombieAI>()) continue;
            if (h.point.y > best) best = h.point.y;
        }
        return best > float.MinValue ? best : fallback;
    }

    Vector3 FindSeat(Vector3 fwd)
    {
        float floorY = transform.position.y;
        float best = float.MinValue;
        Vector3 seatAt = transform.position - fwd * 0.35f + Vector3.up * 0.45f;   // a normal bench, if nothing's found
        for (float back = 0.1f; back <= searchBehind; back += 0.1f)
        {
            Vector3 from = transform.position - fwd * back + Vector3.up * 1.1f;
            foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, 1.1f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(transform)) continue;
                float y = h.point.y - floorY;
                if (y < 0.2f || y > 0.9f) continue;   // the floor, or too high to sit on
                if (h.point.y > best) { best = h.point.y; seatAt = h.point; seatCollider = h.collider; }
            }
            if (best > float.MinValue) { seatAt -= fwd * 0.05f; break; }   // a little way onto it
        }
        return seatAt;
    }

    void Update()
    {
        if (mode != Mode.Asleep || !player) return;
        Vector3 to = player.position - transform.position;
        to.y = 0f;
        bool crouched = motor && motor.IsCrouching;
        float range = crouched ? crouchWakeDistance : wakeDistance;
        if (range <= 0f || to.magnitude > range) return;
        if (needsLineOfSight && !ClearView()) return;
        Wake();
    }

    bool ClearView()
    {
        Vector3 from = head ? head.position : transform.position + Vector3.up * 1.2f;
        Vector3 to = player.position + Vector3.up * 1f;
        foreach (RaycastHit h in Physics.RaycastAll(from, (to - from).normalized, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore))
        {
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || t.IsChildOf(player)) continue;
            if (h.collider.GetComponentInParent<ZombieAI>()) continue;
            return false;
        }
        return true;
    }

    void LateUpdate()
    {
        if (mode != Mode.Asleep && mode != Mode.Waking) return;
        if (mode == Mode.Asleep) breathT += Time.deltaTime;
        ApplyPose();
    }

    IEnumerator GetUp(bool fast)
    {
        mode = Mode.Waking;
        yield return new WaitForSeconds(wakeDelay);

        // head snaps up and it looks at you
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.35f);
            headUp = 1f - (1f - t) * (1f - t);
            yield return null;
        }
        if (zombie.groans != null && zombie.groans.Length > 0)
            AudioSource.PlayClipAtPoint(zombie.groans[Random.Range(0, zombie.groans.Length)], head ? head.position : transform.position, zombie.volume);
        yield return new WaitForSeconds(stareTime);

        // stands up, leaning forward to get off the bench, turning to face you
        Quaternion r0 = transform.rotation;
        Vector3 toYou = player ? player.position - transform.position : transform.forward;
        toYou.y = 0f;
        Quaternion r1 = toYou.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toYou) : r0;
        t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.1f, standTime));
            float e = t * t * (3f - 2f * t);
            sitK = 1f - e;
            lean = Mathf.Sin(t * Mathf.PI) * 30f;
            transform.rotation = Quaternion.Slerp(r0, r1, Mathf.Clamp01((t - 0.5f) * 2f));
            yield return null;
        }
        sitK = 0f;
        lean = 0f;
        yield return Release();
        if (rushSpeed > 0f)
        {
            zombie.chaseWalkSpeed = rushSpeed;
            float until = Time.time + rushTime;
            while (Time.time < until && !zombie.IsDead) yield return null;
            zombie.chaseWalkSpeed = normalChase;
        }
    }

    // Back to a normal zombie, coming for you.
    // It has to get onto the NavMesh to walk. If the nearest bit is on the other side of something
    // solid (a shut stall door), it opens the door and steps through instead of popping straight out.
    IEnumerator Release()
    {
        mode = Mode.Awake;
        Vector3 standAt = transform.position;
        if (hips) { standAt = hips.position; standAt.y = transform.position.y; }   // where its body actually is
        Vector3 spot = standAt;
        NavMeshHit hit = default;
        bool onMesh = agent != null && NavMesh.SamplePosition(standAt, out hit, 1.5f, NavMesh.AllAreas);
        if (onMesh) spot = hit.position;

        if (onMesh && (spot - standAt).sqrMagnitude > 0.04f)
        {
            // something in the way? a door gets opened first
            float waited = 0f;
            while (waited < 3f && Blocked(standAt, spot, out Door door))
            {
                if (!door || door.Locked) break;   // a wall or a locked door: nothing it can do about it
                door.Open((spot - standAt).normalized, 0.7f);
                waited += Time.deltaTime;
                yield return null;
            }

            // walks the short way onto the NavMesh instead of jumping there
            if (anim) { anim.enabled = true; anim.applyRootMotion = false; }
            Vector3 p0 = transform.position;
            Vector3 p1 = spot;
            float time = Mathf.Clamp(Vector3.Distance(p0, p1) / 0.9f, 0.15f, 1.5f);
            Vector3 face = p1 - p0; face.y = 0f;
            Quaternion r0 = transform.rotation, r1 = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : r0;
            for (float t = 0f; t < 1f; )
            {
                t = Mathf.Min(1f, t + Time.deltaTime / time);
                transform.SetPositionAndRotation(Vector3.Lerp(p0, p1, t), Quaternion.Slerp(r0, r1, t * 3f));
                yield return null;
            }
        }
        else transform.position = spot;

        if (anim) { anim.enabled = true; anim.applyRootMotion = rootMotionWas; }
        if (agent) agent.enabled = true;
        if (steps) steps.enabled = true;
        zombie.enabled = true;
        zombie.Aggro();
    }

    bool Blocked(Vector3 from, Vector3 to, out Door door)
    {
        door = null;
        Vector3 a = from + Vector3.up * 0.6f, b = to + Vector3.up * 0.6f;
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return false;
        float best = float.MaxValue;
        bool blocked = false;
        foreach (RaycastHit h in Physics.RaycastAll(a, d / len, len, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.distance <= 0f) continue;   // started inside it (the toilet it was sitting on)
            Transform t = h.collider.transform;
            if (t.IsChildOf(transform) || (player && t.IsChildOf(player))) continue;
            if (h.collider.GetComponentInParent<ZombieAI>() || h.collider.GetComponentInParent<CreatureAI>()) continue;
            if (h.distance >= best) continue;
            best = h.distance;
            blocked = true;
            DoorInteract di = h.collider.GetComponent<DoorInteract>();
            door = di ? di.door : h.collider.GetComponentInParent<Door>();
        }
        return blocked;
    }

    // ======================================================================
    // The pose: its standing pose, folded into a sitting one by sitK
    // ======================================================================

    void FindBones()
    {
        hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        neck = anim.GetBoneTransform(HumanBodyBones.Neck);
        head = anim.GetBoneTransform(HumanBodyBones.Head);
        upperLeg[0] = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        upperLeg[1] = anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        lowerLeg[0] = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        lowerLeg[1] = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        foot[0] = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        foot[1] = anim.GetBoneTransform(HumanBodyBones.RightFoot);
        upperArm[0] = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        upperArm[1] = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        poseBones = new[] { hips, spine, chest, neck, head, upperLeg[0], upperLeg[1], lowerLeg[0], lowerLeg[1], foot[0], foot[1], upperArm[0], upperArm[1] };
        poseRot = new Quaternion[poseBones.Length];
        for (int i = 0; i < poseBones.Length; i++) if (poseBones[i]) poseRot[i] = poseBones[i].localRotation;
        hipsBase = hips.localPosition;
    }

    void ApplyPose()
    {
        if (poseBones == null || !hips || (anim && anim.enabled)) return;
        if (mode == Mode.Asleep) transform.SetPositionAndRotation(rootPos, rootRot);   // stays put on the bench

        for (int i = 0; i < poseBones.Length; i++) if (poseBones[i]) poseBones[i].localRotation = poseRot[i];
        hips.localPosition = hipsBase;

        // the body's own right, from hip to hip
        Vector3 right = transform.right;
        if (upperLeg[0] && upperLeg[1])
        {
            Vector3 line = upperLeg[1].position - upperLeg[0].position;
            line.y = 0f;
            if (line.sqrMagnitude > 0.0001f) right = line.normalized;
        }

        float k = sitK;
        if (k > 0.001f)
        {
            // hips down onto the seat (and back over it)
            Vector3 standing = hips.position;
            hips.position = Vector3.Lerp(standing, seatHips, k);
            for (int s = 0; s < 2; s++)
            {
                if (!upperLeg[s] || !lowerLeg[s]) continue;
                Turn(upperLeg[s], right, -thighAngle * k);                   // thighs forward
                Turn(lowerLeg[s], right, (thighAngle - shinAngle) * k);      // shins back down, sticking out a bit
                if (foot[s]) Turn(foot[s], right, shinAngle * k);            // soles flat on the floor
            }
            for (int s = 0; s < 2; s++)
                if (upperArm[s]) Turn(upperArm[s], right, -armsForward * k);   // hands toward the lap
        }

        float breath = mode == Mode.Asleep ? Mathf.Sin(breathT * 1.3f) * breathing : 0f;
        float back = slump * k * (1f - headUp * 0.6f) + lean;
        if (spine) Turn(spine, right, back * (chest ? 0.4f : 1f) + breath * 0.5f);
        if (chest) Turn(chest, right, back * 0.6f + breath);
        float headTurn = Mathf.Lerp(headDroop * k, -back * 0.8f, headUp) - breath * 0.5f;   // chin on chest, then up at you
        if (neck) Turn(neck, right, headTurn * 0.5f);
        if (head) Turn(head, right, headTurn * (neck ? 0.5f : 1f));
    }

    static void Turn(Transform bone, Vector3 axis, float degrees)
    {
        bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, wakeDistance);
        Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.5f);
        Gizmos.DrawWireSphere(transform.position, crouchWakeDistance);
        if (seat)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(seat.position, 0.1f);
            Gizmos.DrawLine(seat.position, seat.position + seat.forward * 0.4f);
        }
    }
}
