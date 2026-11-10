using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

// The laser hallway (Resident Evil 4 style, no button prompts). Walk in and the door slams shut behind you.
// Then walls of red lasers come down the hall at you, one after another. Little laser disks slide along the
// walls, floor and (curved) ceiling into place for each wall, then the beams switch on and the whole wall moves.
//   Duck:          beams from head height up. Crouch under them.
//   Dodge Left/Right: upright beams across the hall with a gap on that side. Step into the gap.
//   Duck And Dodge:   both at once: crouch, in the gap.
//   Grid:          a full grid that stops near the door. Back up behind where it stops.
// Touching a beam is instant death. Dying puts you back at the start (Respawn Point) with everything reset.
//
// Setup:
//   1. Put this on an empty object on the floor at the hallway entrance, in the middle, with its blue arrow
//      pointing down the hall. Select it: cyan outlines show the walls and ceiling it found.
//   2. Entrance Doors: the door panels you came through (placed closed). Exit Doors: optional, open at the end.
//   3. Respawn Point: where you come back after dying (e.g. outside the lab door).
//   4. The default sequence is filled in for you. Change, add or remove walls in Sequence.
public class LaserHallway : MonoBehaviour
{
    public enum WallType { Duck, DodgeLeft, DodgeRight, DuckAndDodgeLeft, DuckAndDodgeRight, Grid }

    [System.Serializable]
    public class LaserWall
    {
        public WallType type = WallType.Duck;
        [Tooltip("How fast it comes at you (metres per second).")]
        public float speed = 4f;
        [Tooltip("Seconds of quiet before this one starts.")]
        public float delayBefore = 1.5f;
        [Tooltip("Grid only: where it stops, in metres from the end it's heading for. Get past that point (towards that end) or you're cut.")]
        public float gridStopsAt = 1.3f;
        [Tooltip("Comes from the entrance behind you (towards the far end) instead of from the far end.")]
        public bool fromBehind = false;
        [Tooltip("Starts together with the wall above it instead of waiting for it to finish (several walls at once).")]
        public bool withPrevious = false;
        [Tooltip("With Previous: seconds after the wall above it starts.")]
        public float startOffset = 0f;

        public LaserWall() { }
        public LaserWall(WallType t, float s, float d = 1.5f, bool behind = false, bool together = false, float offset = 0f)
        {
            type = t; speed = s; delayBefore = d; fromBehind = behind; withPrevious = together; startOffset = offset;
        }
    }

    [Header("Hallway")]
    [Tooltip("Length of the hall from this object (metres). 0 = find the far wall.")]
    public float length = 0f;
    [Tooltip("Height the walls and ceiling are measured from (metres).")]
    public float measureHeight = 1.2f;
    [Tooltip("What counts as walls, floor and ceiling.")]
    public LayerMask wallMask = ~0;
    [Tooltip("It starts once you're this far in (metres from the entrance).")]
    public float triggerDistance = 1.5f;

    [Header("Doors")]
    [Tooltip("The door panels you came in through, placed closed. They slam shut when it starts.")]
    public Elevator.DoorPanel[] entranceDoors = new Elevator.DoorPanel[0];
    [Tooltip("Optional. A Sliding Door at the entrance (closed when it starts).")]
    public SlidingDoor entranceSlidingDoor;
    [Tooltip("Seconds for the entrance to slam shut.")]
    public float slamTime = 0.12f;
    [Tooltip("Optional. Door panels at the far end that slide open when you've made it (Open Offset in each panel's own space).")]
    public Elevator.DoorPanel[] exitDoors = new Elevator.DoorPanel[0];
    public float exitOpenTime = 1.5f;
    [Tooltip("Anything else to do when you've made it through.")]
    public UnityEvent onComplete;

    [Header("Opening Gag")]
    [Tooltip("Optional. A zombie placed down the hall. It stands there (seen through the door) until the door slams, then shambles towards you and the first laser wall dices it.")]
    public ZombieAI introZombie;
    [Tooltip("The wall that gets the zombie. It stops a couple of metres in front of you, then switches off.")]
    public WallType introWall = WallType.Grid;
    public float introSpeed = 3.5f;
    [Tooltip("Seconds the zombie walks at you before the lasers start.")]
    public float introZombieTime = 2f;

    [Header("Respawn")]
    [Tooltip("Where you come back after dying in here (e.g. outside the lab door). Empty = the normal respawn point.")]
    public Transform respawnPoint;

    [Header("Lasers")]
    [Tooltip("The laser walls, in order. Tick With Previous to run a wall at the same time as the one above it.")]
    public List<LaserWall> sequence = DefaultWalls();
    public Color laserColor = new Color(1f, 0.08f, 0.05f, 1f);
    public float laserWidth = 0.02f;
    [Tooltip("Space between beams in a wall (metres).")]
    public float beamSpacing = 0.28f;
    [Tooltip("Width of the gap you dodge into (metres).")]
    public float gapWidth = 1.1f;
    [Tooltip("Height of the lowest beam you duck under (metres). 0 = worked out from the player's crouch.")]
    public float duckHeight = 0f;
    [Tooltip("When worked out: how far above a crouched head the lowest duck beam is (metres).")]
    public float duckGap = 0.06f;
    [Tooltip("Seconds the disks take to slide into place.")]
    public float armTime = 1f;
    [Tooltip("Seconds the beams flicker before the wall moves.")]
    public float chargeTime = 0.6f;
    [Tooltip("A beam has to get this far into you to count (metres). A little forgiveness.")]
    public float forgiveness = 0.04f;

    [Header("Laser Disks")]
    [Tooltip("Optional. Your own disk model (its up axis points out of the wall). Empty = a built-in one.")]
    public GameObject diskPrefab;
    public float diskSize = 0.14f;

    [Header("Sounds (empty = built-in)")]
    public AudioClip humLoop;
    public AudioClip onSound, offSound, diskMoveSound, zapSound, slamSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    public bool Started { get; private set; }
    public bool Completed { get; private set; }

    // Where to respawn while a hallway is running (PlayerDeath asks).
    public static Transform ActiveRespawn
    {
        get
        {
            foreach (LaserHallway h in all) if (h && h.Started && !h.Completed && h.respawnPoint) return h.respawnPoint;
            return null;
        }
    }
    private static readonly List<LaserHallway> all = new List<LaserHallway>();

    // ---------------- runtime ----------------

    struct BeamSpec { public bool horizontal; public float v; public float cap; }   // horizontal: v = height. upright: v = sideways, cap = top (0 = ceiling)

    class Beam
    {
        public BeamSpec spec;
        public LineRenderer core, glow;
        public Transform diskA, diskB;   // diskB is null when the beam ends in the air (capped)
        public float angA, angB;
    }

    class Wall
    {
        public GameObject root;
        public List<Beam> beams = new List<Beam>();
        public AudioSource hum;
    }

    private Transform player;
    private CharacterController cc;
    private PlayerHealth health;
    private PlayerLook look;
    private PlayerMotor motor;
    private float hallLength, autoDuck;
    private Vector3[] entranceOpenLocal;   // where each entrance panel was when it slammed
    private Vector3[] entranceMostOpen;    // the furthest open each panel has been (put back there after a death)
    private float slamT = -1f;             // -1 = the hall isn't holding the entrance; 0..1 slamming; 1 = held shut
    private readonly List<Wall> active = new List<Wall>();
    private int running;
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private static Material beamMat, diskMat, lensMat;

    // Simple to start with, then several at once and some from behind.
    static List<LaserWall> DefaultWalls() => new List<LaserWall>
    {
        // learn each one
        new LaserWall(WallType.Duck, 3f, 2f),
        new LaserWall(WallType.DodgeRight, 3f),
        new LaserWall(WallType.DodgeLeft, 3.5f),
        new LaserWall(WallType.Grid, 3f),                                    // back up to the door
        new LaserWall(WallType.DuckAndDodgeRight, 3.5f),
        // now from behind
        new LaserWall(WallType.Duck, 3.5f, 1.5f, true),
        new LaserWall(WallType.DodgeLeft, 3.5f, 1.2f, true),
        // two in a row
        new LaserWall(WallType.Duck, 4f, 1.5f),
        new LaserWall(WallType.DodgeLeft, 4f, 0f, false, true, 1.1f),
        // both ends at once: crouch in the right-hand gap
        new LaserWall(WallType.DodgeRight, 3.5f, 1.5f),
        new LaserWall(WallType.Duck, 3.5f, 0f, true, true, 0f),
        // a grid from behind: run for the far end
        new LaserWall(WallType.Grid, 3.5f, 1.5f, true),
        // three in a row from behind
        new LaserWall(WallType.Duck, 4f, 1.5f, true),
        new LaserWall(WallType.DodgeRight, 4f, 0f, true, true, 1.1f),
        new LaserWall(WallType.DodgeLeft, 4f, 0f, true, true, 1.1f),
        // both ends at once: crouch in the left-hand gap
        new LaserWall(WallType.DuckAndDodgeLeft, 4f, 1.5f),
        new LaserWall(WallType.DodgeLeft, 4f, 0f, true, true, 0.3f),
        // the last one
        new LaserWall(WallType.Grid, 4.5f, 1.5f),
    };

    void Reset() => sequence = DefaultWalls();

    // ======================================================================
    // Setup
    // ======================================================================

    void OnEnable()
    {
        all.Add(this);
        PlayerDeath.Respawned += ResetHall;
    }

    void OnDisable()
    {
        all.Remove(this);
        PlayerDeath.Respawned -= ResetHall;
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            cc = p.GetComponentInChildren<CharacterController>();
            player = cc ? cc.transform : p.transform;
            health = p.GetComponentInChildren<PlayerHealth>();
            look = p.GetComponentInChildren<PlayerLook>();
            motor = p.GetComponentInChildren<PlayerMotor>();
        }
        hallLength = length > 0f ? length : FindLength();
        float stand = cc ? cc.height : 1.8f;
        float crouch = motor ? motor.crouchHeight : 1f;
        autoDuck = Mathf.Min(crouch + duckGap, stand - 0.3f);   // just over a crouched head

        foreach (Elevator.DoorPanel d in entranceDoors) if (d != null && d.door) d.closedLocal = d.door.localPosition;
        entranceMostOpen = new Vector3[entranceDoors.Length];
        for (int i = 0; i < entranceDoors.Length; i++)
            if (entranceDoors[i] != null && entranceDoors[i].door) entranceMostOpen[i] = entranceDoors[i].closedLocal;
        foreach (Elevator.DoorPanel d in exitDoors)
        {
            if (d == null || !d.door) continue;
            d.closedLocal = d.door.localPosition;
            Vector3 world = d.door.rotation * d.openOffset;
            d.openLocal = d.closedLocal + (d.door.parent ? d.door.parent.InverseTransformVector(world) : world);
        }
        if (sequence == null || sequence.Count == 0) sequence = DefaultWalls();
        if (introZombie) introZombie.enabled = false;   // standing there, but no brain until the door slams
        ZombieGore.maxGibs = Mathf.Max(ZombieGore.maxGibs, 110);   // room for a diced zombie without the cut-off limbs being cleared away

        if (!humLoop) humLoop = Resources.Load<AudioClip>("Laser/laser_hum_loop");
        if (!onSound) onSound = Resources.Load<AudioClip>("Laser/laser_on");
        if (!offSound) offSound = Resources.Load<AudioClip>("Laser/laser_off");
        if (!diskMoveSound) diskMoveSound = Resources.Load<AudioClip>("Laser/laser_disk_move");
        if (!zapSound) zapSound = Resources.Load<AudioClip>("Laser/laser_zap");
        if (!slamSound) slamSound = Resources.Load<AudioClip>("Elevator/elevator_start");
    }

    float DuckY => duckHeight > 0f ? duckHeight : autoDuck;

    void Update()
    {
        // remember how far open the entrance gets (something else opens it, e.g. a keycard reader)
        if (slamT < 0f && entranceMostOpen != null)
            for (int i = 0; i < entranceDoors.Length && i < entranceMostOpen.Length; i++)
            {
                Elevator.DoorPanel d = entranceDoors[i];
                if (d == null || !d.door) continue;
                if ((d.door.localPosition - d.closedLocal).sqrMagnitude > (entranceMostOpen[i] - d.closedLocal).sqrMagnitude)
                    entranceMostOpen[i] = d.door.localPosition;
            }

        if (Started || Completed || !player || (health && health.IsDead)) return;
        Vector3 local = Local(player.position);
        if (local.z >= triggerDistance && local.z <= hallLength && Mathf.Abs(local.x) < 4f && local.y > -1f && local.y < 3f)
        {
            Started = true;
            StartCoroutine(Run());
        }
    }

    // ======================================================================
    // The sequence
    // ======================================================================

    IEnumerator Run()
    {
        // slam!
        if (entranceSlidingDoor) entranceSlidingDoor.Close();
        entranceOpenLocal = new Vector3[entranceDoors.Length];
        for (int i = 0; i < entranceDoors.Length; i++)
            if (entranceDoors[i] != null && entranceDoors[i].door) entranceOpenLocal[i] = entranceDoors[i].door.localPosition;
        PlayAt(slamSound, transform.position + Vector3.up, 1f);
        // the doors themselves are moved in LateUpdate, after anything else that's moving them (like the
        // keycard reader still sliding them open when you run in), so they always end up shut
        for (slamT = 0f; slamT < 1f; )
        {
            slamT = Mathf.Min(1f, slamT + Time.deltaTime / Mathf.Max(0.01f, slamTime));
            yield return null;
        }
        if (look) look.AddTremor(0.35f);

        // the gag: a zombie shambles at you... and the lasers dice it
        if (introZombie)
        {
            introZombie.gameObject.SetActive(true);
            introZombie.enabled = true;
            yield return null;
            if (player) ZombieAI.AlertAll(player.position, hallLength + 10f);
            yield return WaitAlive(introZombieTime);
            float stop = player ? Mathf.Clamp(Local(player.position).z + 2.5f, 0.3f, hallLength - 1f) : hallLength * 0.5f;
            yield return RunWall(new LaserWall(introWall, introSpeed, 0f), stop);
            yield return WaitAlive(1f);
        }

        // walls run in groups: one wall, plus any below it ticked With Previous (they run at the same time)
        int gi = 0;
        while (gi < sequence.Count)
        {
            if (sequence[gi] == null) { gi++; continue; }
            yield return WaitAlive(sequence[gi].delayBefore);
            running = 0;
            int gj = gi;
            do
            {
                if (gj > gi) yield return WaitAlive(sequence[gj].startOffset);
                if (sequence[gj] != null) { running++; StartCoroutine(RunWallCounted(sequence[gj])); }
                gj++;
            } while (gj < sequence.Count && sequence[gj] != null && sequence[gj].withPrevious);
            while (running > 0) yield return null;
            gi = gj;
        }

        // made it
        Completed = true;
        if (exitDoors.Length > 0) StartCoroutine(OpenExit());
        onComplete?.Invoke();
    }

    IEnumerator WaitAlive(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            if (!(health && health.IsDead)) t += Time.deltaTime;
            yield return null;
        }
    }

    IEnumerator RunWallCounted(LaserWall w)
    {
        yield return RunWall(w);
        running--;
    }

    // stopOverride: where it switches off (metres down the hall), instead of the usual end
    IEnumerator RunWall(LaserWall w, float stopOverride = -1f)
    {
        bool behind = w.fromBehind;
        float z = behind ? 0.25f : hallLength;

        // not on top of you: if you're standing where it starts, it waits a moment for you to move
        for (float waited = 0f; waited < 6f && PlayerNear(z, 1.2f); waited += Time.deltaTime) yield return null;

        Wall wall = Build(Specs(w.type, z), z);
        active.Add(wall);

        // the disks slide along the walls and ceiling into place
        PlayAt(diskMoveSound, Centre(z), 0.8f);
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, armTime));
            float k = t * t * (3f - 2f * t);
            foreach (Beam b in wall.beams)
            {
                PlaceOnSurface(b.diskA, z, Mathf.Lerp(90f, b.angA, k));
                if (b.diskB) PlaceOnSurface(b.diskB, z, Mathf.Lerp(90f, b.angB, k));
            }
            yield return null;
        }
        UpdateBeams(wall, z, false);

        // beams on: a flicker, then they hold
        PlayAt(onSound, Centre(z), 1f);
        if (humLoop)
        {
            wall.hum.clip = humLoop;
            wall.hum.loop = true;
            wall.hum.volume = 0.6f * volume;
            wall.hum.Play();
        }
        for (float t = 0f; t < chargeTime; t += Time.deltaTime)
        {
            bool on = t > chargeTime * 0.6f || Random.value > 0.5f;
            foreach (Beam b in wall.beams) { b.core.enabled = on; b.glow.enabled = on; }
            Check(wall, z, z);
            yield return null;
        }
        foreach (Beam b in wall.beams) { b.core.enabled = true; b.glow.enabled = true; }

        // here it comes
        float stopAt = w.type == WallType.Grid
            ? (behind ? hallLength - Mathf.Clamp(w.gridStopsAt, 0.3f, hallLength - 0.5f) : Mathf.Clamp(w.gridStopsAt, 0.3f, hallLength - 0.5f))
            : (behind ? hallLength - 0.25f : 0.25f);
        if (stopOverride >= 0f) stopAt = stopOverride;
        while (!Mathf.Approximately(z, stopAt))
        {
            // keeps going even after it's killed you (it slices on through); no new walls start while you're dead
            float prev = z;
            z = Mathf.MoveTowards(z, stopAt, Mathf.Max(0.2f, w.speed) * Time.deltaTime);
            UpdateBeams(wall, z, true);
            Check(wall, z, prev);
            CheckZombies(wall, z, prev);
            yield return null;
        }
        if (w.type == WallType.Grid)
            for (float t = 0f; t < 0.9f; t += Time.deltaTime) { Check(wall, z, z); yield return null; }

        // off, and the disks slide back into the walls
        PlayAt(offSound, Centre(z), 0.8f);
        wall.hum.Stop();
        foreach (Beam b in wall.beams) { b.core.enabled = false; b.glow.enabled = false; }
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / 0.3f);
            foreach (Beam b in wall.beams)
            {
                if (b.diskA) b.diskA.localScale = DiskScale() * (1f - t);
                if (b.diskB) b.diskB.localScale = DiskScale() * (1f - t);
            }
            yield return null;
        }
        Destroy(wall.root);
        active.Remove(wall);
    }

    IEnumerator OpenExit()
    {
        PlayAt(Resources.Load<AudioClip>("Elevator/elevator_door_open"), transform.position + Fwd * hallLength + Vector3.up, 1f);
        for (float t = 0f; t < 1f; )
        {
            t = Mathf.Min(1f, t + Time.deltaTime / Mathf.Max(0.05f, exitOpenTime));
            float e = t * t * (3f - 2f * t);
            foreach (Elevator.DoorPanel d in exitDoors)
                if (d != null && d.door) d.door.localPosition = Vector3.Lerp(d.closedLocal, d.openLocal, e);
            yield return null;
        }
    }

    // Holds the entrance shut once it's slammed (until you die in here).
    void LateUpdate()
    {
        if (slamT < 0f || entranceOpenLocal == null) return;
        float e = slamT * slamT;
        for (int i = 0; i < entranceDoors.Length && i < entranceOpenLocal.Length; i++)
            if (entranceDoors[i] != null && entranceDoors[i].door)
                entranceDoors[i].door.localPosition = Vector3.Lerp(entranceOpenLocal[i], entranceDoors[i].closedLocal, e);
    }

    // Player died in here: everything back to before you walked in.
    void ResetHall()
    {
        if (!Started || Completed) return;
        StopAllCoroutines();
        foreach (Wall w in active) if (w != null && w.root) Destroy(w.root);
        active.Clear();
        running = 0;
        diced.Clear();
        contained.Clear();
        if (introZombie) introZombie.enabled = false;   // standing still again (the respawn already put it back together and sent it home)
        Started = false;
        slamT = -1f;   // let go of the entrance, fully open again
        if (entranceMostOpen != null)
            for (int i = 0; i < entranceDoors.Length && i < entranceMostOpen.Length; i++)
                if (entranceDoors[i] != null && entranceDoors[i].door) entranceDoors[i].door.localPosition = entranceMostOpen[i];
        if (entranceSlidingDoor) entranceSlidingDoor.Open();
    }

    // ======================================================================
    // Walls of beams
    // ======================================================================

    List<BeamSpec> Specs(WallType type, float z)
    {
        var list = new List<BeamSpec>();
        Vector3 c = Centre(z);
        float baseY = FloorY(z);
        float ceiling = Hit(c, Vector3.up, out _).y - baseY - 0.15f;
        float left = Vector3.Distance(c, Hit(c, -Right, out _)) - 0.12f;
        float right = Vector3.Distance(c, Hit(c, Right, out _)) - 0.12f;
        float step = Mathf.Max(0.12f, beamSpacing);
        float duck = DuckY;

        bool duckPart = type == WallType.Duck || type == WallType.DuckAndDodgeLeft || type == WallType.DuckAndDodgeRight;
        bool dodgeLeft = type == WallType.DodgeLeft || type == WallType.DuckAndDodgeLeft;
        bool dodgeRight = type == WallType.DodgeRight || type == WallType.DuckAndDodgeRight;

        if (duckPart)
            for (float y = duck; y <= ceiling; y += step) list.Add(new BeamSpec { horizontal = true, v = y });

        if (dodgeLeft || dodgeRight)
        {
            float from = dodgeLeft ? -left + gapWidth : -left;   // the gap is on the side you dodge to
            float to = dodgeRight ? right - gapWidth : right;
            float cap = duckPart ? duck : 0f;                   // with ducking, the upright beams stop at the duck beam
            for (float x = from; x <= to + 0.001f; x += step) list.Add(new BeamSpec { horizontal = false, v = x, cap = cap });
        }

        if (type == WallType.Grid)
        {
            for (float y = 0.25f; y <= ceiling; y += step) list.Add(new BeamSpec { horizontal = true, v = y });
            for (float x = -left + 0.1f; x <= right - 0.1f + 0.001f; x += step) list.Add(new BeamSpec { horizontal = false, v = x });
        }

        if (list.Count > 48) list.RemoveRange(48, list.Count - 48);
        return list;
    }

    Wall Build(List<BeamSpec> specs, float z)
    {
        var wall = new Wall { root = new GameObject("Laser Wall") };
        wall.hum = wall.root.AddComponent<AudioSource>();
        wall.hum.playOnAwake = false;
        wall.hum.spatialBlend = 1f;
        wall.hum.rolloffMode = AudioRolloffMode.Linear;
        wall.hum.minDistance = 2f;
        wall.hum.maxDistance = 25f;
        wall.hum.dopplerLevel = 0f;
        wall.root.transform.position = Centre(z);

        foreach (BeamSpec s in specs)
        {
            var b = new Beam { spec = s };
            b.core = Line(wall.root.transform, laserWidth, laserColor);
            Color g = laserColor; g.a = 0.25f;
            b.glow = Line(wall.root.transform, laserWidth * 4f, g);
            b.core.enabled = b.glow.enabled = false;

            Endpoints(s, z, out Vector3 a, out _, out Vector3 e, out _, out bool eOnSurface);
            b.angA = Angle(a, z);
            b.diskA = Disk(wall.root.transform);
            if (eOnSurface) { b.angB = Angle(e, z); b.diskB = Disk(wall.root.transform); }
            PlaceOnSurface(b.diskA, z, 90f);
            if (b.diskB) PlaceOnSurface(b.diskB, z, 90f);
            wall.beams.Add(b);
        }
        return wall;
    }

    void UpdateBeams(Wall wall, float z, bool beams)
    {
        wall.root.transform.position = Centre(z);
        foreach (Beam b in wall.beams)
        {
            Endpoints(b.spec, z, out Vector3 a, out Vector3 na, out Vector3 e, out Vector3 ne, out bool eOnSurface);
            Place(b.diskA, a, na);
            if (b.diskB) Place(b.diskB, e, ne);
            b.core.SetPosition(0, a); b.core.SetPosition(1, e);
            b.glow.SetPosition(0, a); b.glow.SetPosition(1, e);
        }
    }

    // Where a beam starts and ends at this point down the hall (worked out from the real walls each time).
    void Endpoints(BeamSpec s, float z, out Vector3 a, out Vector3 na, out Vector3 b, out Vector3 nb, out bool bOnSurface)
    {
        Vector3 bs = Base(z);
        bs.y = FloorY(z);   // heights are from the real floor, wherever this object sits
        if (s.horizontal)
        {
            Vector3 o = bs + Vector3.up * s.v;
            a = Hit(o, -Right, out na);
            b = Hit(o, Right, out nb);
            bOnSurface = true;
        }
        else
        {
            Vector3 o = bs + Right * s.v + Vector3.up * measureHeight;
            a = Hit(o, Vector3.down, out na);
            if (s.cap > 0f)
            {
                b = bs + Right * s.v + Vector3.up * s.cap;
                nb = Vector3.down;
                bOnSurface = false;
            }
            else
            {
                b = Hit(o, Vector3.up, out nb);
                bOnSurface = true;
            }
        }
    }

    bool PlayerNear(float z, float dist)
    {
        if (!player) return false;
        return Mathf.Abs(Local(player.position).z - z) < dist;
    }

    // ======================================================================
    // Instant death
    // ======================================================================

    // The wall moved from 'prev' to 'z' (metres down the hall) this frame: did a beam go through you?
    void Check(Wall wall, float z, float prev)
    {
        if (!player || !cc || (health && health.IsDead)) return;
        Vector3 p = Local(cc.bounds.center);
        float r = Mathf.Max(0.05f, cc.radius - forgiveness);
        if (p.z + r < Mathf.Min(z, prev) || p.z - r > Mathf.Max(z, prev)) return;   // not where the wall is

        float baseY = FloorY(p.z);
        float feet = cc.bounds.min.y - baseY, head = cc.bounds.max.y - baseY - forgiveness;
        foreach (Beam b in wall.beams)
        {
            if (!b.core.enabled) continue;
            BeamSpec s = b.spec;
            bool hit = s.horizontal
                ? s.v > feet + 0.05f && s.v < head
                : Mathf.Abs(p.x - s.v) < r + laserWidth && (s.cap <= 0f || feet < s.cap);
            if (hit) { Kill(); return; }
        }
    }

    // Zombies in the hall get diced too.
    private readonly HashSet<ZombieAI> diced = new HashSet<ZombieAI>();

    void CheckZombies(Wall wall, float z, float prev)
    {
        float travel = Mathf.Sign(z - prev);
        foreach (ZombieAI zb in ZombieAI.All.ToArray())
        {
            if (!zb || !zb.Body || zb.IsHanging || diced.Contains(zb)) continue;
            Transform hips = zb.Body.Hips;
            Vector3 centre = hips ? hips.position : zb.transform.position + Vector3.up;
            Vector3 p = Local(centre);
            if (p.z < -0.5f || p.z > hallLength + 0.5f || Mathf.Abs(p.x) > 6f) continue;   // not in this hall
            const float r = 0.3f;
            if (p.z + r < Mathf.Min(z, prev) || p.z - r > Mathf.Max(z, prev)) continue;
            float floorY = FloorY(p.z);
            float feet = zb.transform.position.y - floorY, top = feet + 1.75f * Mathf.Max(0.5f, zb.transform.lossyScale.y);
            foreach (Beam b in wall.beams)
            {
                if (!b.core.enabled) continue;
                bool hit = b.spec.horizontal ? b.spec.v > feet + 0.05f && b.spec.v < top : Mathf.Abs(p.x - b.spec.v) < r;
                if (!hit) continue;
                diced.Add(zb);
                PlayAt(zapSound, centre, 1f);
                // diced: blown apart from the side the beams came from (gently, so the pieces land nearby)...
                // the head comes off whole (blowing apart on its own would just burst it into chunks)
                zb.Body.Sever(HumanBodyBones.Head, Fwd * travel + Vector3.up, true);
                zb.BlowApart(centre - Fwd * travel * 0.4f - Vector3.up * 0.3f, 2f);
                // ...and chopped into lots of chunks, top to bottom
                float sc = Mathf.Max(0.5f, zb.transform.lossyScale.y);
                Vector3 flyDir = Fwd * travel + Vector3.up * 0.6f;
                Vector3 feetPos = zb.transform.position;
                for (int k = 0; k < 6; k++)
                {
                    Vector3 at = feetPos + Vector3.up * (0.2f + k * 0.28f) * sc;
                    ZombieGore.Chunks(at, flyDir + Random.insideUnitSphere * 0.5f, 5, Random.Range(0.06f, 0.11f) * sc, 2.5f);
                    ZombieGore.Blood(at, flyDir, 25, 3f, 0.9f);
                }
                StartCoroutine(GatherPieces(centre));
                break;
            }
        }
    }

    // ---------------- keeping the pieces in the hall ----------------
    // Thin walls let fast little pieces slip through, so for a few seconds after a dicing every loose piece
    // nearby is kept inside the walls, floor and ceiling the hallway found.

    private readonly Dictionary<Rigidbody, float> contained = new Dictionary<Rigidbody, float>();
    private readonly Collider[] near = new Collider[64];

    IEnumerator GatherPieces(Vector3 at)
    {
        for (int frame = 0; frame < 3; frame++)   // the limbs and chunks appear over the next moment
        {
            int n = Physics.OverlapSphereNonAlloc(at, 2.5f, near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Rigidbody rb = near[i] ? near[i].attachedRigidbody : null;
                if (!rb || rb.isKinematic || (player && rb.transform.IsChildOf(player))) continue;
                contained[rb] = Time.time + 6f;
            }
            yield return new WaitForFixedUpdate();
        }
    }

    void FixedUpdate()
    {
        if (contained.Count == 0) return;
        var done = new List<Rigidbody>();
        foreach (var kv in contained)
        {
            Rigidbody rb = kv.Key;
            if (!rb || rb.isKinematic || Time.time > kv.Value) { done.Add(rb); continue; }
            Contain(rb);
        }
        foreach (Rigidbody rb in done) contained.Remove(rb);
    }

    void Contain(Rigidbody rb)
    {
        Vector3 p = rb.position, v = rb.linearVelocity;
        Vector3 l = Local(p);

        // not past either end of the hall
        float zc = Mathf.Clamp(l.z, 0.15f, hallLength - 0.05f);
        if (!Mathf.Approximately(zc, l.z))
        {
            p += Fwd * (zc - l.z);
            float along = Vector3.Dot(v, Fwd);
            v -= Fwd * along * 1.3f;   // bounce back a little
        }

        // not through the walls, floor or ceiling
        Vector3 c = Centre(zc);
        Vector3 d = p - c;
        float dist = d.magnitude;
        if (dist > 0.01f && Cast(c, d / dist, dist + 0.05f, out RaycastHit hit) && hit.distance < dist)
        {
            p = hit.point + hit.normal * 0.08f;
            v = Vector3.Reflect(v, hit.normal) * 0.3f;
        }
        if (p != rb.position) { rb.position = p; rb.linearVelocity = v; }
    }

    void Kill()
    {
        if (!health || health.IsDead) return;
        PlayFlat(zapSound, 1f);
        if (look) look.AddShake(1f, Vector3.zero, false);
        health.TakeDamage(health.maxHealth * 100f + 9999f);
    }

    // ======================================================================
    // Hallway space and the walls
    // ======================================================================

    Vector3 Fwd
    {
        get
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }
    }
    Vector3 Right => Vector3.Cross(Vector3.up, Fwd).normalized;
    Vector3 Base(float z) => transform.position + Fwd * z;
    Vector3 Centre(float z) => Base(z) + Vector3.up * measureHeight;

    // The floor's height at this point down the hall.
    float FloorY(float z)
    {
        Vector3 c = Centre(z);
        return Cast(c, Vector3.down, measureHeight + 5f, out RaycastHit h) ? h.point.y : Base(z).y;
    }

    // x = sideways (right +), y = up from the entrance floor, z = down the hall
    Vector3 Local(Vector3 world)
    {
        Vector3 d = world - transform.position;
        return new Vector3(Vector3.Dot(d, Right), d.y, Vector3.Dot(d, Fwd));
    }

    float FindLength()
    {
        Vector3 c = transform.position + Vector3.up * measureHeight;
        return Cast(c + Fwd * 0.3f, Fwd, 200f, out RaycastHit h) ? Mathf.Max(2f, h.distance + 0.3f - 0.4f) : 20f;
    }

    // The nearest wall, floor or ceiling along a ray (not the player, loose objects or triggers).
    bool Cast(Vector3 from, Vector3 dir, float dist, out RaycastHit best)
    {
        best = default;
        int n = Physics.RaycastNonAlloc(from, dir, hits, dist, wallMask, QueryTriggerInteraction.Ignore);
        float bestD = float.MaxValue;
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (!c || c is CharacterController) continue;
            if (c.attachedRigidbody && !c.attachedRigidbody.isKinematic) continue;
            if (player && c.transform.IsChildOf(player)) continue;
            if (hits[i].distance < bestD) { bestD = hits[i].distance; best = hits[i]; }
        }
        return bestD < float.MaxValue;
    }

    Vector3 Hit(Vector3 from, Vector3 dir, out Vector3 normal)
    {
        if (Cast(from, dir, 30f, out RaycastHit h)) { normal = h.normal; return h.point; }
        normal = -dir;
        return from + dir * 3f;
    }

    // Angle round the hall's cross-section (0 = right wall, 90 = top of the ceiling, 180 = left wall, 270 = floor on the left).
    float Angle(Vector3 point, float z)
    {
        Vector3 d = point - Centre(z);
        float x = Vector3.Dot(d, Right), y = d.y;
        float a = Mathf.Atan2(y, x) * Mathf.Rad2Deg;
        if (x < 0f && a < 0f) a += 360f;   // the left side counts round past 180, so disks slide down the left wall
        return a;
    }

    void PlaceOnSurface(Transform disk, float z, float angle)
    {
        if (!disk) return;
        float r = angle * Mathf.Deg2Rad;
        Vector3 dir = Right * Mathf.Cos(r) + Vector3.up * Mathf.Sin(r);
        Vector3 p = Hit(Centre(z), dir, out Vector3 n);
        Place(disk, p, n);
    }

    void Place(Transform disk, Vector3 p, Vector3 n)
    {
        if (!disk) return;
        disk.SetPositionAndRotation(p + n * 0.01f, Quaternion.FromToRotation(Vector3.up, n));
    }

    // ======================================================================
    // Building bits
    // ======================================================================

    Vector3 DiskScale() => diskPrefab ? Vector3.one : new Vector3(diskSize, 0.02f, diskSize);

    Transform Disk(Transform parent)
    {
        if (diskPrefab)
        {
            GameObject g = Instantiate(diskPrefab, parent);
            foreach (Collider c in g.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);   // lasers are never solid
            return g.transform;
        }
        GameObject d = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        DestroyImmediate(d.GetComponent<Collider>());   // not even for a frame
        d.name = "Laser Disk";
        d.transform.SetParent(parent, false);
        d.transform.localScale = DiskScale();
        d.GetComponent<Renderer>().sharedMaterial = DiskMaterial();
        d.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        GameObject lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);   // the red eye in the middle
        DestroyImmediate(lens.GetComponent<Collider>());
        lens.transform.SetParent(d.transform, false);
        lens.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        lens.transform.localScale = new Vector3(0.35f, 0.5f, 0.35f);
        lens.GetComponent<Renderer>().sharedMaterial = LensMaterial();
        return d.transform;
    }

    LineRenderer Line(Transform parent, float width, Color c)
    {
        var go = new GameObject("Laser Beam");
        go.transform.SetParent(parent, false);
        LineRenderer l = go.AddComponent<LineRenderer>();
        l.useWorldSpace = true;
        l.positionCount = 2;
        l.startWidth = l.endWidth = width;
        l.sharedMaterial = BeamMaterial();
        l.startColor = l.endColor = c;
        l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        l.receiveShadows = false;
        l.numCapVertices = 0;
        return l;
    }

    static Material BeamMaterial()
    {
        if (!beamMat) beamMat = new Material(Shader.Find("Sprites/Default")) { name = "Laser Beam" };
        return beamMat;
    }

    static Material DiskMaterial()
    {
        if (diskMat) return diskMat;
        Shader s = Shader.Find("PS1/Lit");
        if (!s) s = Shader.Find("Universal Render Pipeline/Lit");
        diskMat = new Material(s) { name = "Laser Disk" };
        Color c = new Color(0.16f, 0.17f, 0.19f);
        if (diskMat.HasProperty("_BaseColor")) diskMat.SetColor("_BaseColor", c);
        if (diskMat.HasProperty("_Color")) diskMat.SetColor("_Color", c);
        return diskMat;
    }

    Material LensMaterial()
    {
        if (!lensMat) lensMat = new Material(Shader.Find("Sprites/Default")) { name = "Laser Lens", color = laserColor };
        return lensMat;
    }

    // ======================================================================
    // Sound
    // ======================================================================

    void PlayAt(AudioClip c, Vector3 at, float vol)
    {
        if (!c) return;
        var go = new GameObject("Laser Sound");
        go.transform.position = at;
        AudioSource a = go.AddComponent<AudioSource>();
        a.clip = c;
        a.spatialBlend = 1f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = 2f;
        a.maxDistance = 30f;
        a.volume = vol * volume;
        a.Play();
        Destroy(go, c.length + 0.2f);
    }

    void PlayFlat(AudioClip c, float vol)
    {
        if (!c) return;
        var go = new GameObject("Laser Zap");
        AudioSource a = go.AddComponent<AudioSource>();
        a.clip = c;
        a.spatialBlend = 0f;
        a.volume = vol * volume;
        a.Play();
        Destroy(go, c.length + 0.2f);
    }

    // ======================================================================
    // Scene view: shows what it found
    // ======================================================================

    void OnDrawGizmosSelected()
    {
        float len = Application.isPlaying ? hallLength : (length > 0f ? length : FindLength());
        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position, Base(len));
        Gizmos.DrawLine(Base(triggerDistance) - Right * 1.5f, Base(triggerDistance) + Right * 1.5f);   // where it starts

        // the walls and ceiling it detected, every 2 metres
        Gizmos.color = Color.cyan;
        for (float z = 1f; z <= len; z += 2f)
        {
            Vector3 c = Centre(z), last = Vector3.zero;
            for (int i = 0; i <= 32; i++)
            {
                float r = i / 32f * Mathf.PI * 2f;
                Vector3 pt = Hit(c, Right * Mathf.Cos(r) + Vector3.up * Mathf.Sin(r), out _);
                if (i > 0) Gizmos.DrawLine(last, pt);
                last = pt;
            }
        }

        Gizmos.color = Color.yellow;
        foreach (Elevator.DoorPanel d in exitDoors)
        {
            if (d == null || !d.door) continue;
            Vector3 to = d.door.position + d.door.rotation * d.openOffset;
            Gizmos.DrawLine(d.door.position, to);
        }
    }
}
