using System.Collections;
using UnityEngine;
using UnityEngine.AI;

// The boss room intro. Walk in, and two heavy doors slide shut behind you. The ceiling rumbles,
// then the boss oozes out of a tube in the ceiling, drops into the water with a huge splash, roars,
// and the fight begins.
//
// Setup:
//   1. Put this on an empty object in the boss room.
//   2. Doors: add the two door panels, placed CLOSED in the scene, and set how far each slides open
//      (yellow lines). They open when the game starts and slam shut when you walk in.
//   3. Size the green Trigger box so it sits just inside the room, past the doors.
//   4. Boss: drag in the boss. Place him where he should land and switch his object OFF (untick it).
//   5. Tube Top: an empty object inside the tube, where he starts (his feet). The red line shows his drop.
public class BossArenaIntro : MonoBehaviour
{
    [Header("Doors")]
    public Elevator.DoorPanel[] doors = new Elevator.DoorPanel[0];
    [Tooltip("Seconds for the doors to slide shut.")]
    public float doorCloseTime = 1.2f;

    [Header("Trigger (green box)")]
    public Vector3 triggerCenter = new Vector3(0f, 1f, 2f);
    public Vector3 triggerSize = new Vector3(4f, 2.5f, 2f);

    [Header("Boss")]
    [Tooltip("The boss, placed where he lands, switched off in the scene.")]
    public BossAI boss;
    [Tooltip("Inside the tube, where his feet start.")]
    public Transform tubeTop;

    [Header("Timing")]
    [Tooltip("Seconds after the doors shut before the ceiling starts to rumble.")]
    public float pauseAfterDoors = 1.2f;
    [Tooltip("Seconds of rumbling before he comes out.")]
    public float rumbleTime = 2.5f;
    [Tooltip("Seconds he slowly oozes out of the tube.")]
    public float oozeTime = 3.5f;
    [Tooltip("How much of the way down he oozes slowly (the rest he falls).")]
    [Range(0.1f, 0.9f)] public float oozePortion = 0.45f;
    [Tooltip("Seconds after landing before he roars and attacks.")]
    public float pauseAfterLanding = 1.2f;

    [Header("Shake")]
    public float rumbleShake = 0.06f;
    public float landingShake = 0.9f;

    [Header("Sounds (empty = built-in)")]
    public AudioClip doorCloseSound, doorSlamSound, rumbleSound, oozeSound, landSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool Played { get; private set; }
    // the doors are shut (from the moment they start closing until a keycard reader opens them)
    public bool DoorsShut { get; private set; }

    private Transform player;
    private CharacterController cc;
    private PlayerLook look;
    private float doorT = 1f;   // 1 = open, 0 = shut

    void OnEnable() => PlayerDeath.Respawned += ResetArena;
    void OnDisable() => PlayerDeath.Respawned -= ResetArena;

    // The boss's fresh copy after a death (BossAI hands it over).
    public void BossReplaced(BossAI fresh)
    {
        boss = fresh;
    }

    // Player died before beating him: back to how it was before you walked in.
    // (Once he's beaten, nothing here resets.)
    void ResetArena()
    {
        if (!Played) return;
        if (boss && boss.gameObject.activeSelf && boss.Phase >= 3) return;   // beaten
        StopAllCoroutines();
        Played = false;
        DoorsShut = false;
        doorT = 1f;
        ApplyDoors();
        if (boss && boss.gameObject.activeSelf && boss.introOwner != this) boss.gameObject.SetActive(false);   // died before he even landed
        if (boss && boss.dropOnDeath) boss.dropOnDeath.SetActive(false);
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            cc = p.GetComponentInChildren<CharacterController>();
            player = cc ? cc.transform : p.transform;
            look = player.GetComponentInChildren<PlayerLook>();
            if (!look) look = player.GetComponentInParent<PlayerLook>();
        }

        foreach (Elevator.DoorPanel d in doors)
        {
            if (d == null || !d.door) continue;
            d.closedLocal = d.door.localPosition;
            Vector3 world = transform.TransformVector(d.openOffset);
            d.openLocal = d.closedLocal + (d.door.parent ? d.door.parent.InverseTransformVector(world) : world);
        }
        ApplyDoors();

        if (boss && boss.gameObject.activeSelf)
            Debug.LogWarning($"BossArenaIntro: switch the boss '{boss.name}' off in the scene, so he only appears in the intro.", this);
        if (boss && boss.dropOnDeath) boss.dropOnDeath.SetActive(false);   // the keycard is hidden until he drops it
        if (!doorCloseSound) doorCloseSound = Resources.Load<AudioClip>("Elevator/elevator_door_close");
        if (!doorSlamSound) doorSlamSound = Resources.Load<AudioClip>("Elevator/elevator_start");
        if (!rumbleSound) rumbleSound = Resources.Load<AudioClip>("Growth/growth_throb");
        if (!oozeSound) oozeSound = Resources.Load<AudioClip>("Growth/growth_inject");
        if (!landSound) landSound = Resources.Load<AudioClip>("Growth/growth_burst");
    }

    void Update()
    {
        if (Played || !player) return;
        Vector3 l = transform.InverseTransformPoint(cc ? cc.bounds.center : player.position) - triggerCenter;
        Vector3 h = triggerSize * 0.5f;
        if (Mathf.Abs(l.x) <= h.x && Mathf.Abs(l.y) <= h.y && Mathf.Abs(l.z) <= h.z)
        {
            Played = true;
            StartCoroutine(Run());
        }
    }

    IEnumerator Run()
    {
        // ---- the doors slam shut behind you ----
        Vector3 doorMid = DoorsMiddle();
        DoorsShut = true;
        PlayAt(doorCloseSound, doorMid, 0.9f);
        float speed = 1f / Mathf.Max(0.05f, doorCloseTime);
        while (doorT > 0f)
        {
            doorT = Mathf.MoveTowards(doorT, 0f, speed * Time.deltaTime);
            ApplyDoors();
            yield return null;
        }
        PlayAt(doorSlamSound, doorMid, 1f);
        if (look) look.AddTremor(0.3f);

        yield return new WaitForSeconds(pauseAfterDoors);

        // ---- the ceiling rumbles, water drips from the tube ----
        Vector3 tubePos = tubeTop ? tubeTop.position : (boss ? boss.transform.position + Vector3.up * 6f : transform.position);
        Vector3 landPos = boss ? boss.transform.position : transform.position;
        PlayAt(rumbleSound, tubePos, 1f);
        float t = 0f, nextShake = 0f, nextDrip = 0f;
        while (t < rumbleTime)
        {
            t += Time.deltaTime;
            if (t >= nextShake) { nextShake = t + 0.15f; if (look) look.AddTremor(rumbleShake * Mathf.Lerp(0.5f, 1.5f, t / rumbleTime)); }
            if (t >= nextDrip)
            {
                nextDrip = t + Random.Range(0.15f, 0.4f);
                Vector3 under = new Vector3(tubePos.x, landPos.y, tubePos.z) + Random.insideUnitSphere.Flat() * 0.6f;
                ShallowWater w = ShallowWater.At(under, 1f);
                if (w) w.Splash(under, 1f, ShallowWater.Kind.Drip, 0.5f, false);
            }
            yield return null;
        }

        if (!boss) yield break;

        // ---- he comes out of the tube ----
        GameObject b = boss.gameObject;
        Quaternion faceYou = boss.transform.rotation;
        if (player)
        {
            Vector3 to = player.position - landPos;
            to.y = 0f;
            if (to.sqrMagnitude > 0.01f) faceYou = Quaternion.LookRotation(to);
        }
        boss.transform.SetPositionAndRotation(landPos, faceYou);
        b.SetActive(true);               // he wakes up where he lands (so his navigation starts there)...
        boss.introHold = true;           // ...held still with no AI and no music yet
        boss.introOwner = this;          // a death puts him back to wait for this intro
        NavMeshAgent agent = b.GetComponent<NavMeshAgent>();
        if (agent) { agent.updatePosition = false; agent.updateRotation = false; }
        boss.transform.position = tubePos;   // ...then up into the tube

        PlayAt(oozeSound, tubePos, 1f);
        Vector3 oozeEnd = Vector3.Lerp(tubePos, landPos, oozePortion);
        t = 0f;
        while (t < oozeTime)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / oozeTime);
            k = k * k * (3f - 2f * k);
            Vector3 wobble = new Vector3(Mathf.Sin(Time.time * 7f), 0f, Mathf.Cos(Time.time * 5.3f)) * 0.03f;   // squeezing out
            boss.transform.position = Vector3.Lerp(tubePos, oozeEnd, k) + wobble;
            if (look && Random.value < 0.08f) look.AddTremor(rumbleShake * 0.6f);
            yield return null;
        }

        // ---- the drop ----
        float v = 0f;
        Vector3 pos = oozeEnd;
        while (pos.y > landPos.y)
        {
            v += Physics.gravity.magnitude * 1.3f * Time.deltaTime;
            pos.y -= v * Time.deltaTime;
            boss.transform.position = new Vector3(landPos.x, Mathf.Max(pos.y, landPos.y), landPos.z);
            yield return null;
        }
        boss.transform.position = landPos;

        // ---- landing ----
        PlayAt(landSound, landPos, 1f);
        PlayAt(doorSlamSound, landPos, 1f);
        ShallowWater water = ShallowWater.At(landPos, 1f);
        if (water)
        {
            water.Splash(landPos, 2.6f, ShallowWater.Kind.Big, 1f, false);
            water.Splash(landPos + Random.insideUnitSphere.Flat() * 1.2f, 1.6f, ShallowWater.Kind.Big, 0.7f, false);
        }
        if (look) look.AddShake(landingShake, (player ? player.position - landPos : Vector3.forward), false);
        if (agent)
        {
            agent.Warp(landPos);
            agent.updatePosition = true;
        }

        yield return new WaitForSeconds(pauseAfterLanding);
        boss.BeginFight();
    }

    // ---------------- doors ----------------

    // Slides the doors back open (the keycard reader calls this).
    public void OpenDoors()
    {
        if (!DoorsShut) return;
        DoorsShut = false;
        StartCoroutine(OpenRoutine());
    }

    IEnumerator OpenRoutine()
    {
        yield return new WaitForSeconds(0.4f);
        PlayAt(doorSlamSound, DoorsMiddle(), 0.6f);   // the lock lets go
        yield return new WaitForSeconds(0.3f);
        PlayAt(Resources.Load<AudioClip>("Elevator/elevator_door_open"), DoorsMiddle(), 0.9f);
        float speed = 1f / Mathf.Max(0.05f, doorCloseTime * 1.5f);
        while (doorT < 1f)
        {
            doorT = Mathf.MoveTowards(doorT, 1f, speed * Time.deltaTime);
            ApplyDoors();
            yield return null;
        }
    }

    void ApplyDoors()
    {
        float e = doorT * doorT * (3f - 2f * doorT);
        foreach (Elevator.DoorPanel d in doors)
            if (d != null && d.door) d.door.localPosition = Vector3.Lerp(d.closedLocal, d.openLocal, e);
    }

    Vector3 DoorsMiddle()
    {
        Vector3 m = Vector3.zero;
        int n = 0;
        foreach (Elevator.DoorPanel d in doors)
            if (d != null && d.door) { m += d.door.position; n++; }
        return n > 0 ? m / n : transform.position;
    }

    void PlayAt(AudioClip c, Vector3 at, float vol)
    {
        if (!c) return;
        GameObject go = new GameObject("Intro Sound");
        go.transform.position = at;
        AudioSource a = go.AddComponent<AudioSource>();
        a.clip = c;
        a.spatialBlend = 1f;
        a.minDistance = 3f;
        a.maxDistance = 40f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.volume = vol * volume;
        a.Play();
        Destroy(go, c.length + 0.2f);
    }

    // ---------------- Scene view helpers ----------------

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.9f);
        Gizmos.DrawWireCube(triggerCenter, triggerSize);
        Gizmos.matrix = Matrix4x4.identity;

        Gizmos.color = Color.yellow;
        foreach (Elevator.DoorPanel d in doors)
        {
            if (d == null || !d.door) continue;
            Vector3 from = d.door.position;
            Gizmos.DrawLine(from, from + transform.TransformVector(d.openOffset));
            Gizmos.DrawWireSphere(from + transform.TransformVector(d.openOffset), 0.08f);
        }
        if (boss && tubeTop)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawLine(tubeTop.position, boss.transform.position);
            Gizmos.DrawWireSphere(tubeTop.position, 0.2f);
        }
    }
}
