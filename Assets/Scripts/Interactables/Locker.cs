using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// A locker you can open and close with the interact button.
// Give it a zombie and it hides inside, hunched over to fit. Open the door and it bursts out
// at you (bang, camera jolt) and rushes you.
//
// Setup:
//   1. Put this on the locker's root object (the one holding the body and the door).
//   2. Door: drag in the door part. Pick which side its hinge is on (orange line when selected).
//      If the door swings into the locker, tick Flip Front.
//   3. Zombie (optional): drag in a zombie. Put it anywhere; it's moved inside and posed.
//      Zombie Chance lets only some lockers have one (the zombie is removed when it misses).
//   4. Sounds load by themselves from Resources/Locker (drag your own in to replace them).
[DefaultExecutionOrder(1000)]   // after animation, so the hiding pose sticks
public class Locker : Interactable
{
    public enum HingeSide { Left, Right }

    [Header("Door")]
    public Transform door;
    [Tooltip("Which edge of the door the hinge is on, as you face the locker (orange line).")]
    public HingeSide hingeSide = HingeSide.Left;
    [Tooltip("Tick if the door swings into the locker instead of out.")]
    public bool flipFront = false;
    [Tooltip("Moves the hinge back toward the locker's body (metres), from the back face of the door.")]
    public float hingeBack = 0.02f;
    [Tooltip("Moves the hinge in toward the middle of the door (metres). Negative moves it outward.")]
    public float hingeIn = 0f;
    [Tooltip("How far it swings open (degrees).")]
    public float openAngle = 110f;
    [Tooltip("Seconds to open or close.")]
    public float openTime = 0.6f;
    public bool canClose = true;
    public string openPrompt = "Open Locker";
    public string closePrompt = "Close Locker";

    [Header("Items Inside")]
    [Tooltip("Items that can only be picked up while the door is open. Empty = any item sitting inside the locker is found on its own.")]
    public System.Collections.Generic.List<ItemPickup> items = new System.Collections.Generic.List<ItemPickup>();

    [Header("Arrow")]
    [Tooltip("Optional. Where the floating arrow sits. Empty = just in front of the door.")]
    public Transform arrowPoint;
    [Tooltip("The arrow shows when you're this close (metres) and facing the locker.")]
    public float arrowDistance = 2.5f;
    public float arrowSize = 0.12f;
    [Tooltip("You can use it while looking within this distance (metres) of the arrow.")]
    public float aimZone = 0.8f;

    [Header("Zombie (optional)")]
    public ZombieAI zombie;
    [Tooltip("Chance the zombie is in this locker at all. 1 = always.")]
    [Range(0f, 1f)] public float zombieChance = 1f;
    [Tooltip("Optional: exactly where it stands inside (its feet). It always faces out. Empty = middle of the locker.")]
    public Transform zombieSpot;
    [Tooltip("How far its hips drop to fit (metres). Knees bend to match.")]
    [Range(0f, 0.5f)] public float crouch = 0.15f;
    [Tooltip("How far it hunches forward (degrees).")]
    [Range(0f, 50f)] public float hunch = 10f;
    [Tooltip("Head tipped down (degrees). Negative looks up.")]
    [Range(-30f, 40f)] public float headDown = 12f;
    [Tooltip("Crouches lower and steps back on its own if any part of it would stick out of the locker.")]
    public bool autoFit = true;
    [Tooltip("Moves it this much further back from the door (metres). Negative brings it forward.")]
    public float backFromDoor = 0.12f;

    [Header("Jump Scare")]
    [Tooltip("Seconds the door creaks open normally before it bursts out.")]
    public float burstDelay = 0.2f;
    [Tooltip("How far it lunges out of the locker (metres).")]
    public float popOutDistance = 0.9f;
    [Tooltip("Seconds the lunge takes.")]
    public float popOutTime = 0.35f;
    [Tooltip("How hard the camera jolts.")]
    public float scareShake = 1.2f;
    [Tooltip("Its chase speed right after (normal zombies are about 1).")]
    public float rushSpeed = 2.4f;
    [Tooltip("Seconds it keeps that speed before slowing to its normal chase.")]
    public float rushTime = 4f;

    [Header("Sounds (optional)")]
    public AudioClip openSound;
    public AudioClip closeSound;
    public AudioClip burstSound;
    [Tooltip("A scream when it comes out. Empty = one of the zombie's own attack sounds.")]
    public AudioClip scareScream;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool IsOpen => target > 0.5f;
    public bool Sprung { get; private set; }

    // ---------------------------------------------------------------------------------

    float amount, target;                  // 0 shut .. 1 open
    float speed;                           // how fast the door moves now
    bool busy;
    Vector3 outWorld;
    Vector3 doorClosedPos, hingePivotLocal, hingeAxisLocal;
    Quaternion doorClosedRot;
    AudioSource fx;
    PlayerLook look;
    Transform player;
    InteractArrow arrow;
    Transform arrowHost;
    Camera cam;

    // the hiding pose
    bool hiding, popping;
    float crouchK = 1f, extraLean;
    Vector3 hidePos;
    Quaternion hideRot;
    Animator anim;
    bool rootMotionWas, rootMotionSaved;
    float normalChaseSpeed = -1f;
    Transform hips, spine, chest, neck, head;
    Transform[] upperLeg = new Transform[2], lowerLeg = new Transform[2], foot = new Transform[2];
    Transform[] poseBones;
    Quaternion[] poseRot;
    Vector3 hipsBasePos;
    float fitCrouch, fitLean;
    Quaternion yawFix = Quaternion.identity;   // extra turn so the frozen pose faces out

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            look = p.GetComponentInChildren<PlayerLook>();
            input = p.GetComponentInChildren<InputManager>();
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;
        fx = gameObject.AddComponent<AudioSource>();
        fx.playOnAwake = false;
        fx.spatialBlend = 1f;
        fx.minDistance = 1.5f;
        fx.maxDistance = 25f;
        if (!openSound) openSound = Resources.Load<AudioClip>("Locker/locker_open");
        if (!closeSound) closeSound = Resources.Load<AudioClip>("Locker/locker_close");
        if (!burstSound) burstSound = Resources.Load<AudioClip>("Locker/locker_burst");

        outWorld = OutWorld();
        MakeInteractable(p);
        if (door)
        {
            doorClosedPos = door.localPosition;
            doorClosedRot = door.localRotation;
            Hinge(outWorld, out Vector3 pivot, out Vector3 axis);
            hingePivotLocal = door.parent ? door.parent.InverseTransformPoint(pivot) : pivot;
            hingeAxisLocal = door.parent ? door.parent.InverseTransformDirection(axis) : axis;
        }

        if (zombie)
        {
            normalChaseSpeed = zombie.chaseWalkSpeed;
            if (Random.value > zombieChance) { zombie.gameObject.SetActive(false); zombie = null; }
            else StartCoroutine(Hide());
        }
        if (items.Count == 0) FindItemsInside();
        UpdateItems();

        // the floating arrow
        arrowHost = new GameObject($"{name} Arrow").transform;
        if (arrowPoint) arrowHost.position = arrowPoint.position;
        else if (door)
        {
            Bounds db = WorldBox(door);
            arrowHost.position = db.center + outWorld * (HalfSize(db, outWorld) + 0.12f);
        }
        else arrowHost.position = BodyBox().center + outWorld * (HalfSize(BodyBox(), outWorld) + 0.12f);
        arrow = arrowHost.gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint ? arrowPoint : arrowHost;
        arrow.size = arrowSize;

        PlayerDeath.Respawned += ResetLocker;
        UpdatePrompt();
    }

    void OnDestroy()
    {
        PlayerDeath.Respawned -= ResetLocker;
        if (arrowHost) Destroy(arrowHost.gameObject);
    }

    bool aimed;   // the locker you're looking at (only ever one): the only time it can be used

    public static readonly System.Collections.Generic.List<Locker> All = new System.Collections.Generic.List<Locker>();
    static Locker focused;
    static int focusFrame = -1;
    void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    void OnDisable() { All.Remove(this); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); focused = null; focusFrame = -1; }

    // Of all the lockers you could use right now, the one whose arrow is nearest the middle of the screen.
    public static Locker Focused
    {
        get
        {
            if (focusFrame != Time.frameCount)
            {
                focusFrame = Time.frameCount;
                focused = null;
                float best = float.MaxValue;
                foreach (Locker l in All)
                {
                    if (!l || !l.Candidate(out float off)) continue;
                    if (off < best) { best = off; focused = l; }
                }
            }
            return focused;
        }
    }

    // Close, in front, and looking within the aim zone of its arrow. 'off' = how far the view misses the arrow.
    bool Candidate(out float off)
    {
        off = float.MaxValue;
        if (!cam || !arrowHost || GameMenu.Open || busy || (IsOpen && !canClose)) return false;
        Vector3 at = arrowPoint ? arrowPoint.position : arrowHost.position;
        Vector3 to = at - cam.transform.position;
        Vector3 fwd = cam.transform.forward;
        float along = Vector3.Dot(fwd, to);
        if (to.sqrMagnitude >= arrowDistance * arrowDistance || along <= 0f) return false;
        if (Vector3.Dot(fwd, to.normalized) <= 0.5f) return false;    // facing it
        if (Vector3.Dot(outWorld, -to) <= 0f) return false;           // standing in front of it
        off = (to - fwd * along).magnitude;
        if (off > aimZone) return false;
        // an item inside that you're looking right at comes first: grab that, don't shut the door on it
        ItemPickup f = ItemPickup.Focused;
        if (f && f.isActiveAndEnabled && items.Contains(f) && f.LookedAtDirectly()) return false;
        return true;
    }

    void UpdateArrow()
    {
        aimed = Focused == this;
        if (arrow) arrow.visible = aimed;   // only the one you're looking at
        UpdatePrompt();
    }

    int usedFrame = -1;
    InputManager input;

    protected override void Interact()
    {
        UpdateArrow();   // (in case this runs before this frame's Update)
        if (busy || !aimed || usedFrame == Time.frameCount) return;
        usedFrame = Time.frameCount;
        if (zombie && hiding && !Sprung) { StartCoroutine(Burst()); return; }
        if (IsOpen && !canClose) return;
        target = IsOpen ? 0f : 1f;
        speed = 1f / Mathf.Max(0.05f, openTime);
        Play(target > 0.5f ? openSound : closeSound, 1f);
        UpdatePrompt();
    }

    void UpdatePrompt()
    {
        if (busy || !aimed || (IsOpen && !canClose)) promptMessage = "";
        else promptMessage = IsOpen ? closePrompt : openPrompt;
    }

    void Update()
    {
        UpdateItems();
        UpdateArrow();
        // the zone round the arrow can be wider than the locker itself, so the press is picked up here too
        // (not just when the interact ray happens to land on the locker)
        if (aimed && input && input.enabled && input.onFoot.enabled && input.onFoot.Interact.WasPressedThisFrame()
            && usedFrame != Time.frameCount && GameMenu.PlayerCanOpen())
            Interact();
        if (Mathf.Approximately(amount, target)) return;
        amount = Mathf.MoveTowards(amount, target, speed * Time.deltaTime);
        Apply();
    }

    void LateUpdate()
    {
        if (!zombie || !(hiding || popping)) return;
        Transform zt = zombie.transform;
        if (hiding) zt.SetPositionAndRotation(hidePos, hideRot);   // stays put, whatever else tries to move it
        Pose(crouchK, extraLean);
    }

    // ======================================================================
    // The scare
    // ======================================================================

    IEnumerator Burst()
    {
        busy = true;
        Sprung = true;
        UpdatePrompt();
        if (arrow) arrow.HideNow();

        // the door starts to creak open like normal...
        target = 1f;
        speed = 1f / Mathf.Max(0.05f, openTime);
        Play(openSound, 1f);
        yield return new WaitForSeconds(burstDelay);

        // ...then it's slammed open from inside
        fx.Stop();
        Play(burstSound, 1f);
        AudioClip scream = scareScream;
        if (!scream && zombie.attackSounds != null && zombie.attackSounds.Length > 0) scream = zombie.attackSounds[Random.Range(0, zombie.attackSounds.Length)];
        if (!scream && zombie.groans != null && zombie.groans.Length > 0) scream = zombie.groans[Random.Range(0, zombie.groans.Length)];
        Play(scream, 1f);
        StartCoroutine(SlamDoor());
        if (look && player && (player.position - transform.position).sqrMagnitude < 36f)
            look.AddShake(scareShake, (player.position - transform.position).normalized, false);

        // it lunges out, straightening up as it comes
        hiding = false;
        popping = true;
        Transform zt = zombie.transform;
        Vector3 from = zt.position;
        Vector3 to = from + outWorld * popOutDistance;
        if (NavMesh.SamplePosition(to, out NavMeshHit hit, 1f, NavMesh.AllAreas)) to = hit.position;
        Quaternion r0 = zt.rotation;
        Vector3 toYou = player ? player.position - to : outWorld;
        toYou.y = 0f;
        Quaternion faceYou = toYou.sqrMagnitude > 0.001f ? Quaternion.LookRotation(toYou) : Quaternion.LookRotation(outWorld);
        Quaternion r1 = yawFix * faceYou;   // the frozen body faces you
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, popOutTime));
            float e = 1f - (1f - t) * (1f - t);   // fast out, eases in at the end
            zt.SetPositionAndRotation(Vector3.Lerp(from, to, e), Quaternion.Slerp(r0, r1, e));
            crouchK = 1f - e;
            extraLean = Mathf.Sin(t * Mathf.PI) * 18f;   // lunges forward mid-way
            yield return null;
        }
        popping = false;
        crouchK = 1f;
        extraLean = 0f;
        zt.rotation = faceYou;   // the animation takes over from here, the normal way round

        // and it's a zombie again: straight for you, fast
        Release();
        zombie.chaseWalkSpeed = rushSpeed;
        zombie.Aggro();
        busy = false;
        UpdatePrompt();

        float until = Time.time + rushTime;
        while (Time.time < until && zombie && !zombie.IsDead) yield return null;
        if (zombie) zombie.chaseWalkSpeed = normalChaseSpeed;
    }

    IEnumerator SlamDoor()
    {
        // bangs fully open, then bounces back a little
        float a0 = amount;
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.12f);
            amount = Mathf.Lerp(a0, 1.08f, t);
            target = amount;
            Apply();
            yield return null;
        }
        t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.35f);
            amount = Mathf.Lerp(1.08f, 0.94f, Mathf.Sin(t * Mathf.PI * 0.5f));
            target = amount;
            Apply();
            yield return null;
        }
    }

    // Hands the body back to its normal AI.
    void Release()
    {
        if (anim)
        {
            anim.enabled = true;
            if (rootMotionSaved) anim.applyRootMotion = rootMotionWas;
        }
        NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
        if (agent)
        {
            if (NavMesh.SamplePosition(zombie.transform.position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) zombie.transform.position = hit.position;
            agent.enabled = true;
        }
        ZombieFootsteps steps = zombie.GetComponent<ZombieFootsteps>();
        if (steps) steps.enabled = true;
        zombie.enabled = true;
    }

    // ======================================================================
    // Hiding inside
    // ======================================================================

    IEnumerator Hide()
    {
        yield return null;
        yield return null;   // let the zombie finish setting itself up
        if (!zombie) yield break;
        hiding = false;

        if (zombie.Body && zombie.Body.IsRagdoll) zombie.ResetToHome();   // back together first
        zombie.enabled = false;
        NavMeshAgent agent = zombie.GetComponent<NavMeshAgent>();
        if (agent) agent.enabled = false;
        ZombieFootsteps steps = zombie.GetComponent<ZombieFootsteps>();
        if (steps) steps.enabled = false;

        anim = zombie.GetComponentInChildren<Animator>();
        if (anim)
        {
            if (!rootMotionSaved) { rootMotionWas = anim.applyRootMotion; rootMotionSaved = true; }
            anim.applyRootMotion = false;
            anim.enabled = true;
        }

        // inside, facing out
        if (zombieSpot)
        {
            hidePos = zombieSpot.position;
            hideRot = Quaternion.LookRotation(outWorld);   // always facing out at you
        }
        else
        {
            Bounds b = BodyBox();
            hidePos = new Vector3(b.center.x, b.min.y + 0.02f, b.center.z);
            hideRot = Quaternion.LookRotation(outWorld);
        }
        zombie.transform.SetPositionAndRotation(hidePos, hideRot);
        if (anim) { anim.Rebind(); anim.Update(0f); }   // its normal starting pose (not mid-turn or mid-attack)
        yield return null;   // one standing pose from its idle animation

        FindBones();

        // which way the body in that pose really faces (from the hips): if it's turned away from the door,
        // spin the whole thing round so it faces out
        yawFix = Quaternion.identity;
        if (upperLeg[0] && upperLeg[1])
        {
            Vector3 bodyFwd = Vector3.Cross(upperLeg[1].position - upperLeg[0].position, Vector3.up);
            bodyFwd.y = 0f;
            if (bodyFwd.sqrMagnitude > 0.0001f)
            {
                float off = Vector3.SignedAngle(outWorld, bodyFwd.normalized, Vector3.up);
                if (Mathf.Abs(off) > 30f)
                {
                    yawFix = Quaternion.Euler(0f, -off, 0f);
                    hideRot = yawFix * hideRot;
                }
            }
        }

        if (anim) anim.enabled = false;   // frozen in that pose; the crouch is added on top every frame
        crouchK = 1f;
        extraLean = 0f;
        fitCrouch = crouch;
        fitLean = 0f;
        if (autoFit) FitInside();
        hidePos -= outWorld * backFromDoor;
        zombie.transform.SetPositionAndRotation(hidePos, hideRot);
        Pose(1f, 0f);
        hiding = true;
    }

    // Lower, further back and more upright until no part of its mesh pokes out of the top or the front.
    // Measured on the actual posed mesh, so big heads, hair and hunched idles are all caught.
    void FitInside()
    {
        if (poseBones == null || !hips) return;
        Bounds box = BodyBox();
        Transform zt = zombie.transform;
        float frontLimit = Vector3.Dot(box.center, outWorld) + HalfSize(box, outWorld) - 0.05f;
        float backLimit = Vector3.Dot(box.center, outWorld) - HalfSize(box, outWorld) + 0.03f;
        float roof = box.max.y - 0.03f;
        float legs = upperLeg[0] && lowerLeg[0] && foot[0]
            ? Vector3.Distance(upperLeg[0].position, lowerLeg[0].position) + Vector3.Distance(lowerLeg[0].position, foot[0].position)
            : 0.9f * zt.lossyScale.y;
        float maxCrouch = legs * 0.65f;
        Mesh baked = new Mesh();

        for (int i = 0; i < 12; i++)
        {
            zt.SetPositionAndRotation(hidePos, hideRot);
            Pose(1f, 0f);
            if (!Measure(baked, out float mostOut, out float leastOut, out float top)) break;
            float over = mostOut - frontLimit, room = leastOut - backLimit, tall = top - roof;
            bool changed = false;
            if (tall > 0.005f && fitCrouch < maxCrouch)
            {
                fitCrouch = Mathf.Min(maxCrouch, fitCrouch + tall + 0.01f);
                changed = true;
            }
            if (over > 0.005f)
            {
                if (room > 0.005f) { hidePos -= outWorld * Mathf.Min(over + 0.01f, room); changed = true; }
                else if (hunch + fitLean > -25f) { fitLean -= Mathf.Clamp(over * 80f, 3f, 12f); changed = true; }   // stand it up straighter
            }
            if (!changed) break;
        }
        Destroy(baked);
    }

    // How far its mesh reaches out of the locker (front and back) and up.
    bool Measure(Mesh baked, out float mostOut, out float leastOut, out float top)
    {
        mostOut = top = float.MinValue;
        leastOut = float.MaxValue;
        bool any = false;
        foreach (Renderer r in zombie.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            Vector3[] verts;
            Transform t = r.transform;
            if (r is SkinnedMeshRenderer smr)
            {
                smr.BakeMesh(baked, true);
                verts = baked.vertices;
                for (int v = 0; v < verts.Length; v++) verts[v] = t.position + t.rotation * verts[v];
            }
            else
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh || !mf.sharedMesh.isReadable) continue;
                verts = mf.sharedMesh.vertices;
                for (int v = 0; v < verts.Length; v++) verts[v] = t.TransformPoint(verts[v]);
            }
            for (int v = 0; v < verts.Length; v++)
            {
                float d = Vector3.Dot(verts[v], outWorld);
                if (d > mostOut) mostOut = d;
                if (d < leastOut) leastOut = d;
                if (verts[v].y > top) top = verts[v].y;
                any = true;
            }
        }
        return any;
    }

    static float HalfSize(Bounds b, Vector3 dir)
    {
        return Mathf.Abs(dir.x) * b.extents.x + Mathf.Abs(dir.y) * b.extents.y + Mathf.Abs(dir.z) * b.extents.z;
    }

    // Items inside can't be reached through the shut door.
    void UpdateItems()
    {
        bool reachable = amount >= 0.5f;
        foreach (ItemPickup it in items)
        {
            if (!it || it.enabled == reachable) continue;
            it.enabled = reachable;
            if (!reachable) { InteractArrow a = it.GetComponent<InteractArrow>(); if (a) a.HideNow(); }
        }
    }

    void FindItemsInside()
    {
        Bounds box = BodyBox();
        box.Expand(0.02f);
        foreach (ItemPickup it in FindObjectsByType<ItemPickup>(FindObjectsSortMode.None))
        {
            bool any = false;
            Bounds b = new Bounds(it.transform.position, Vector3.zero);
            foreach (Renderer r in it.GetComponentsInChildren<Renderer>())
            {
                if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (box.Contains(any ? b.center : it.transform.position)) items.Add(it);
        }
    }

    // The player's interact ray only sees colliders on certain layers. Make sure the locker has
    // colliders (body and door) and that they're on a layer it sees.
    void MakeInteractable(GameObject playerObj)
    {
        int layer = -1;
        PlayerInteract pi = playerObj ? playerObj.GetComponentInChildren<PlayerInteract>() : null;
        if (pi)
        {
            int m = pi.Mask.value;
            if ((m & (1 << gameObject.layer)) != 0) layer = gameObject.layer;
            else for (int i = 0; i < 32; i++) if ((m & (1 << i)) != 0) { layer = i; break; }
        }

        bool bodyHas = false, doorHas = false;
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (zombie && c.transform.IsChildOf(zombie.transform)) continue;
            if (door && c.transform.IsChildOf(door)) doorHas = true; else bodyHas = true;
        }
        if (door && !doorHas)
        {
            Bounds lb = ModelUtil.LocalBounds(door, door);
            BoxCollider bc = door.gameObject.AddComponent<BoxCollider>();
            bc.center = lb.center;
            bc.size = lb.size;
        }
        if (!bodyHas)
        {
            // just the back and sides would be best, but a box of the body is enough to aim at
            Bounds wb = BodyBox();
            BoxCollider bc = gameObject.AddComponent<BoxCollider>();
            bc.isTrigger = true;   // the zombie has to get out through it
            bc.center = transform.InverseTransformPoint(wb.center);
            Vector3 sz = transform.InverseTransformVector(wb.size);
            bc.size = new Vector3(Mathf.Abs(sz.x), Mathf.Abs(sz.y), Mathf.Abs(sz.z));
        }
        if (layer < 0) return;
        foreach (Collider c in GetComponentsInChildren<Collider>())
        {
            if (zombie && c.transform.IsChildOf(zombie.transform)) continue;
            if (((1 << c.gameObject.layer) & (pi ? pi.Mask.value : 0)) == 0) c.gameObject.layer = layer;
        }
    }

    void FindBones()
    {
        hips = spine = chest = neck = head = null;
        poseBones = null;
        if (!anim || !anim.isHuman) return;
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
        poseBones = new[] { hips, spine, chest, neck, head, upperLeg[0], upperLeg[1], lowerLeg[0], lowerLeg[1], foot[0], foot[1] };
        poseRot = new Quaternion[poseBones.Length];
        for (int i = 0; i < poseBones.Length; i++) if (poseBones[i]) poseRot[i] = poseBones[i].localRotation;
        if (hips) hipsBasePos = hips.localPosition;
    }

    // The standing pose, bent down by k (1 = fully crouched, 0 = standing).
    void Pose(float k, float lean)
    {
        if (poseBones == null || !hips) return;
        if (anim && anim.enabled) return;   // the animation owns it now
        for (int i = 0; i < poseBones.Length; i++) if (poseBones[i]) poseBones[i].localRotation = poseRot[i];
        hips.localPosition = hipsBasePos;

        Transform zt = zombie.transform;
        Vector3 right = zt.right;
        if (upperLeg[0] && upperLeg[1])
        {
            // the body's own right (from hip to hip), in case the pose doesn't face the same way as the object
            Vector3 hipLine = upperLeg[1].position - upperLeg[0].position;
            hipLine.y = 0f;
            if (hipLine.sqrMagnitude > 0.0001f) right = hipLine.normalized;
        }
        float drop = fitCrouch * k;
        if (drop > 0.001f)
        {
            for (int s = 0; s < 2; s++)
            {
                if (!upperLeg[s] || !lowerLeg[s] || !foot[s]) continue;
                float legLen = Vector3.Distance(upperLeg[s].position, lowerLeg[s].position) + Vector3.Distance(lowerLeg[s].position, foot[s].position);
                float a = Mathf.Acos(Mathf.Clamp(1f - drop / Mathf.Max(0.1f, legLen), -1f, 1f)) * Mathf.Rad2Deg;
                Turn(upperLeg[s], right, -a);      // thigh forward
                Turn(lowerLeg[s], right, 2f * a);  // shin back
                Turn(foot[s], right, -a);          // foot flat again
            }
            hips.position -= Vector3.up * drop;
        }
        float bend = (hunch + fitLean) * k + lean;
        if (spine) Turn(spine, right, bend * (chest ? 0.5f : 1f));
        if (chest) Turn(chest, right, bend * 0.5f);
        float headTurn = headDown * k - bend * 0.6f;   // keeps looking ahead, a bit down
        if (neck) Turn(neck, right, headTurn * 0.5f);
        if (head) Turn(head, right, headTurn * (neck ? 0.5f : 1f));
    }

    static void Turn(Transform bone, Vector3 axis, float degrees)
    {
        bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }

    void ResetLocker()
    {
        StopAllCoroutines();
        busy = false;
        popping = false;
        hiding = false;
        amount = target = 0f;
        Apply();
        if (zombie)
        {
            if (normalChaseSpeed > 0f) zombie.chaseWalkSpeed = normalChaseSpeed;
            Sprung = false;
            StartCoroutine(Hide());
        }
        UpdatePrompt();
    }

    // ======================================================================
    // Door
    // ======================================================================

    void Apply()
    {
        if (!door) return;
        Quaternion q = Quaternion.AngleAxis(Mathf.Abs(openAngle) * Ease(amount), hingeAxisLocal);
        door.localRotation = q * doorClosedRot;
        door.localPosition = hingePivotLocal + q * (doorClosedPos - hingePivotLocal);
    }

    static float Ease(float t)
    {
        if (t > 1f) return t;   // the slam overshoots
        return t * t * (3f - 2f * t);
    }

    // The locker's body (everything but the door and the zombie) as a world box.
    Bounds BodyBox()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (door && r.transform.IsChildOf(door)) continue;
            if (zombie && r.transform.IsChildOf(zombie.transform)) continue;
            if (r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // Out of the locker, level.
    // The door is a flat panel, so its thinnest side points straight out; which way along that line
    // is towards the door from the body. (The Arrow Point, if set, sits in front and settles it.)
    Vector3 OutWorld()
    {
        Vector3 o = Vector3.zero;
        Vector3 bodyCentre = BodyBox().center;
        if (door)
        {
            Bounds lb = ModelUtil.LocalBounds(door, door);
            Vector3 size = Vector3.Scale(lb.size, door.lossyScale);
            size = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
            Vector3 thin = size.x <= size.y && size.x <= size.z ? door.right : (size.y <= size.z ? door.up : door.forward);
            thin.y = 0f;
            Vector3 towardDoor = door.TransformPoint(lb.center) - bodyCentre;
            towardDoor.y = 0f;
            if (thin.sqrMagnitude > 0.01f)
            {
                o = thin.normalized;
                if (Vector3.Dot(o, towardDoor) < 0f) o = -o;
            }
            else o = towardDoor;
        }
        if (arrowPoint)
        {
            Vector3 toArrow = arrowPoint.position - bodyCentre;
            toArrow.y = 0f;
            if (toArrow.sqrMagnitude > 0.0004f)
            {
                if (o.sqrMagnitude < 0.0001f) o = toArrow;
                else if (Vector3.Dot(o, toArrow) < 0f) o = -o;   // the arrow is always out front
            }
        }
        if (o.sqrMagnitude < 0.0004f) { o = transform.forward; o.y = 0f; }
        if (o.sqrMagnitude < 0.0001f) o = Vector3.forward;
        o.Normalize();
        return flipFront ? -o : o;
    }

    void Hinge(Vector3 outDir, out Vector3 pivot, out Vector3 axis)
    {
        Bounds b = WorldBox(door);
        Vector3 right = Vector3.Cross(Vector3.up, -outDir).normalized;   // your right as you face the locker
        float halfW = Extent(door, right);
        Vector3 sideDir = hingeSide == HingeSide.Left ? -right : right;
        pivot = b.center + sideDir * (halfW - hingeIn);
        pivot -= outDir * (Extent(door, outDir) + hingeBack);   // on the back face of the door, against the body
        pivot.y = b.center.y;
        axis = Vector3.up;
        Vector3 r = b.center - pivot;
        if (Vector3.Dot(Vector3.Cross(axis, r), outDir) < 0f) axis = -axis;   // swing out, towards you
    }

    static Bounds WorldBox(Transform part)
    {
        Bounds lb = ModelUtil.LocalBounds(part, part);
        Bounds b = new Bounds(part.TransformPoint(lb.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(part.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
        return b;
    }

    static float Extent(Transform part, Vector3 dir)
    {
        Bounds lb = ModelUtil.LocalBounds(part, part);
        float lo = float.MaxValue, hi = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 w = part.TransformPoint(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
            float d = Vector3.Dot(w, dir);
            lo = Mathf.Min(lo, d);
            hi = Mathf.Max(hi, d);
        }
        return hi > lo ? (hi - lo) * 0.5f : 0.3f;
    }

    void Play(AudioClip clip, float vol)
    {
        if (clip && fx) fx.PlayOneShot(clip, vol * volume);
    }

    void OnDrawGizmosSelected()
    {
        if (Application.isPlaying || !door) return;
        Vector3 o = OutWorld();
        Hinge(o, out Vector3 p, out Vector3 a);
        float h = Extent(door, Vector3.up);
        Gizmos.color = new Color(1f, 0.55f, 0.1f);
        Gizmos.DrawLine(p - Vector3.up * h, p + Vector3.up * h);
        Gizmos.color = Color.cyan;
        Vector3 c = BodyBox().center;
        Gizmos.DrawLine(c, c + o * 0.8f);   // out of the locker
        if (zombieSpot)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(zombieSpot.position, 0.15f);
        }
        if (arrowPoint)
        {
            Gizmos.color = Color.white;
            Gizmos.DrawWireSphere(arrowPoint.position, aimZone);   // look inside this to use it
        }
    }
}
