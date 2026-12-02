using System.Collections;
using UnityEngine;

// One of a pair of identical elevators: one on the ground floor, one in the basement.
// The car never really moves. When you ride it the doors close, it rumbles and shakes, and you're
// moved to the exact same spot in the other elevator, whose doors then open. Built identically, you can't tell.
//
// AUTO RIDE: tick "Auto Ride", drag any object into "Destination". When the player steps inside the car
// the doors close behind them, the car rumbles, and they're moved to the Destination (position + facing).
//
// Setup:
//   1. Put Elevator on the root of each elevator (same model, same layout on both floors).
//   2. Set Floor on each (Ground / Basement) and drag the other one into Other Elevator.
//   3. Drag the door panels into Doors and set how far each slides open (yellow lines in the Scene view).
//   4. Size the green Inside box to fit inside the car.
//   5. Put ElevatorButton on each button (inside: Go Ground / Go Basement, outside: Call).
//   6. Tick Starts Here on the elevator where the car waits at the start.
public class Elevator : MonoBehaviour
{
    public enum Floor { Ground, Basement }

    [System.Serializable]
    public class DoorPanel
    {
        public Transform door;
        [Tooltip("How far it slides open, in the elevator's own space (x = sideways). Check the yellow line.")]
        public Vector3 openOffset = new Vector3(0.5f, 0f, 0f);
        [System.NonSerialized] public Vector3 closedLocal, openLocal;
    }

    [Header("Setup")]
    public Floor floor = Floor.Ground;
    [Tooltip("The matching elevator on the other floor.")]
    public Elevator otherElevator;
    [Tooltip("The car starts at this floor (tick it on one of the two).")]
    public bool startsHere = false;

    [Header("Auto Ride (doors close behind you, then you're taken somewhere)")]
    [Tooltip("On: walking into the car closes the doors and sends you to the Destination.")]
    public bool autoRide = false;
    [Tooltip("Where the player ends up. Create an empty object, place it where you want them to stand, " +
             "and rotate it (blue arrow) to the way they should face. Put it where the player's feet are.")]
    public Transform destination;
    [Tooltip("Seconds after stepping inside before the doors close.")]
    public float enterDelay = 0.8f;
    [Tooltip("If the destination is inside another Elevator, its doors open with a ding when you arrive.")]
    public bool openDestinationDoors = true;
    [Tooltip("Seconds after you leave before this car's doors reopen, ready for next time.")]
    public float reopenAfterRide = 3f;

    [Header("Doors")]
    public DoorPanel[] doors = new DoorPanel[0];
    [Tooltip("Seconds to open or close.")]
    public float doorTime = 1.4f;
    [Tooltip("Seconds the doors stay open once you're out of the car, before they close.")]
    public float closeDelay = 4f;
    [Tooltip("The doors won't close while you're this close to the doorway (metres).")]
    public float doorwayClearance = 0.7f;

    [Header("Inside (green box)")]
    public Vector3 insideCenter = new Vector3(0f, 1.1f, 0f);
    public Vector3 insideSize = new Vector3(1.8f, 2.2f, 1.8f);

    [Header("Ride")]
    [Tooltip("Seconds between the doors closing and opening on the other floor.")]
    public float rideTime = 10f;
    [Tooltip("Seconds the car takes to arrive when called from the other floor.")]
    public float arriveTime = 9f;
    [Tooltip("How much the screen shakes while moving.")]
    public float rideShake = 0.06f;
    [Tooltip("The jolt when it starts and stops.")]
    public float joltShake = 0.35f;

    [Header("Sounds (empty = built-in ones in Audio/Resources/Elevator)")]
    public AudioClip motorLoop;
    public AudioClip startSound, stopSound, dingSound, doorOpenSound, doorCloseSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    public bool CarHere { get; private set; }
    public bool Busy { get; private set; }          // coming, riding or doors moving
    public bool Coming { get; private set; }        // called, on its way here
    public bool DoorsOpen => doorT > 0.99f;

    private float doorT;            // 0 = closed, 1 = open
    private float doorTarget;
    private float outsideTime;
    private float enteredTime;
    private Transform player;
    private CharacterController cc;
    private PlayerLook look;
    private AudioSource worldSource, rideSource, motorSource;
    private Coroutine motorFade;
    private Coroutine doorRoutine;

    // ======================================================================
    // Setup
    // ======================================================================

    void Awake()
    {
        foreach (DoorPanel d in doors)
        {
            if (d == null || !d.door) continue;
            d.closedLocal = d.door.localPosition;
            Vector3 world = transform.TransformVector(d.openOffset);
            d.openLocal = d.closedLocal + (d.door.parent ? d.door.parent.InverseTransformVector(world) : world);
        }
        LoadSounds();

        worldSource = NewSource("Elevator Sound", 1f);
        rideSource = NewSource("Elevator Ride Sound", 0f);   // flat: it's the car you're in
        motorSource = NewSource("Elevator Motor", 0f);
        motorSource.loop = true;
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
        if (!otherElevator && !(autoRide && destination))
            Debug.LogWarning($"Elevator '{name}': drag the elevator on the other floor into Other Elevator.", this);
        if (autoRide && !destination)
            Debug.LogWarning($"Elevator '{name}': Auto Ride is on but no Destination is set.", this);

        CarHere = startsHere;
        // neither ticked: the car starts on the ground floor
        if (!startsHere && otherElevator && !otherElevator.startsHere && floor == Floor.Ground) CarHere = true;
        // an auto-ride car always waits where it is
        if (autoRide && destination) CarHere = true;
        doorT = doorTarget = 0f;
        ApplyDoors();
    }

    AudioSource NewSource(string n, float spatial)
    {
        GameObject go = new GameObject(n);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = insideCenter;
        AudioSource s = go.AddComponent<AudioSource>();
        s.playOnAwake = false;
        s.spatialBlend = spatial;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = 2f;
        s.maxDistance = 25f;
        s.dopplerLevel = 0f;
        return s;
    }

    void LoadSounds()
    {
        if (!motorLoop) motorLoop = Resources.Load<AudioClip>("Elevator/elevator_motor_loop");
        if (!startSound) startSound = Resources.Load<AudioClip>("Elevator/elevator_start");
        if (!stopSound) stopSound = Resources.Load<AudioClip>("Elevator/elevator_stop");
        if (!dingSound) dingSound = Resources.Load<AudioClip>("Elevator/elevator_ding");
        if (!doorOpenSound) doorOpenSound = Resources.Load<AudioClip>("Elevator/elevator_door_open");
        if (!doorCloseSound) doorCloseSound = Resources.Load<AudioClip>("Elevator/elevator_door_close");
    }

    // ======================================================================
    // Buttons call these
    // ======================================================================

    // Why a press won't do anything right now (shown in the Console). null = it will work.
    public string WhyNot(Floor? target)
    {
        if (Busy) return "busy (doors moving or on its way), wait a moment.";
        if (target == null)
        {
            if (CarHere && DoorsOpen) return "the car is here and the doors are already open.";
            if (!CarHere && !otherElevator) return "Other Elevator isn't set, so the car can't come here.";
            if (CarHere && doors.Length == 0) return "opened, but no door panels are set under Doors, so nothing moves.";
            return null;
        }
        if (target == floor) return DoorsOpen ? "already on this floor with the doors open." : null;
        if (!otherElevator) return "Other Elevator isn't set.";
        if (!PlayerInside()) return "(still going) you're not inside the green Inside box. Resize Inside to fit the car so the doors behave.";
        return null;
    }

    // Outside button.
    public void Call()
    {
        if (Busy) return;
        if (CarHere) { if (!DoorsOpen) StartDoorRoutine(OpenRoutine(true)); return; }
        if (otherElevator) StartCoroutine(ComeHere());
    }

    // Inside buttons.
    public void GoTo(Floor target)
    {
        if (Busy) return;
        // you're standing in this car, so this is where it is
        if (!CarHere && PlayerInside())
        {
            CarHere = true;
            if (otherElevator) otherElevator.CarHere = false;
        }
        if (!CarHere) return;
        if (target == floor) { if (!DoorsOpen) StartDoorRoutine(OpenRoutine(false)); return; }
        if (!otherElevator) return;
        pressedFrom = player ? player.position : Vector3.zero;
        StartCoroutine(Ride());
    }

    private Vector3 pressedFrom;

    // Riding with it: inside the car, or still standing where you pressed the button.
    bool Rider()
    {
        if (!player) return false;
        if (PlayerInside()) return true;
        Vector3 d = player.position - pressedFrom;
        d.y = 0f;
        return d.magnitude < 1f;
    }

    // ======================================================================
    // Every frame: auto ride, and doors close on their own once you've left
    // ======================================================================

    void Update()
    {
        // Auto Ride: step inside and the doors shut behind you
        if (autoRide && destination && CarHere && !Busy && PlayerInside())
        {
            enteredTime += Time.deltaTime;
            if (enteredTime >= enterDelay)
            {
                enteredTime = 0f;
                StartCoroutine(AutoRide());
                return;
            }
        }
        else enteredTime = 0f;

        if (!CarHere || Busy || doorRoutine != null || doorT <= 0f) { outsideTime = 0f; return; }
        if (PlayerInside() || PlayerInDoorway()) outsideTime = 0f;
        else outsideTime += Time.deltaTime;
        if (outsideTime >= closeDelay) StartDoorRoutine(CloseRoutine());
    }

    public bool PlayerInside()
    {
        if (!player) return false;
        Vector3 p = transform.InverseTransformPoint(cc ? cc.bounds.center : player.position) - insideCenter;
        Vector3 h = insideSize * 0.5f;
        return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;
    }

    bool PlayerInDoorway()
    {
        if (!player || doors.Length == 0) return false;
        Vector3 mid = Vector3.zero;
        int n = 0;
        foreach (DoorPanel d in doors)
        {
            if (d == null || !d.door) continue;
            mid += d.door.parent ? d.door.parent.TransformPoint(d.closedLocal) : d.closedLocal;
            n++;
        }
        if (n == 0) return false;
        mid /= n;
        Vector3 p = cc ? cc.bounds.center : player.position;
        Vector3 flat = p - mid;
        flat.y = 0f;
        return flat.magnitude < doorwayClearance;
    }

    // ======================================================================
    // Doors
    // ======================================================================

    void StartDoorRoutine(IEnumerator routine)
    {
        if (doorRoutine != null) StopCoroutine(doorRoutine);
        doorRoutine = StartCoroutine(RunDoorRoutine(routine));
    }

    IEnumerator RunDoorRoutine(IEnumerator routine)
    {
        yield return routine;
        doorRoutine = null;
    }

    IEnumerator OpenRoutine(bool ding)
    {
        Busy = true;
        if (ding) Play(worldSource, dingSound, 0.8f);
        yield return MoveDoors(1f);
        outsideTime = 0f;
        Busy = false;
    }

    IEnumerator CloseRoutine()
    {
        Busy = true;
        yield return MoveDoors(0f);
        Busy = false;
    }

    // Slides the doors. Closing stops and opens again if you step into the doorway.
    IEnumerator MoveDoors(float target)
    {
        doorTarget = target;
        Play(worldSource, target > 0.5f ? doorOpenSound : doorCloseSound, 0.7f);
        float speed = 1f / Mathf.Max(0.05f, doorTime);
        while (!Mathf.Approximately(doorT, doorTarget))
        {
            if (doorTarget < 0.5f && (PlayerInDoorway() && !PlayerInside()))
            {
                doorTarget = 1f;   // something's in the way: back open
                Play(worldSource, doorOpenSound, 0.7f);
            }
            doorT = Mathf.MoveTowards(doorT, doorTarget, speed * Time.deltaTime);
            ApplyDoors();
            yield return null;
        }
        if (doorTarget < 0.5f) Play(worldSource, stopSound, 0.35f);   // a soft thunk as they meet
    }

    void ApplyDoors()
    {
        float e = doorT * doorT * (3f - 2f * doorT);   // ease in and out
        foreach (DoorPanel d in doors)
            if (d != null && d.door) d.door.localPosition = Vector3.Lerp(d.closedLocal, d.openLocal, e);
    }

    // Shuts the doors straight away (the car is being sent somewhere else).
    void SnapClosed()
    {
        if (doorRoutine != null) { StopCoroutine(doorRoutine); doorRoutine = null; }
        doorT = doorTarget = 0f;
        ApplyDoors();
        Busy = false;
    }

    // ======================================================================
    // Called from the other floor: the car comes here
    // ======================================================================

    IEnumerator ComeHere()
    {
        Busy = true;
        Coming = true;
        Elevator other = otherElevator;

        // the car leaves the other floor (closing its doors first)
        if (other.CarHere && other.doorT > 0f)
        {
            other.Busy = true;
            yield return other.StartCoroutine(other.CloseRoutine());
        }
        other.Busy = false;
        other.CarHere = false;

        // a distant hum while it comes
        motorSource.spatialBlend = 1f;
        StartMotor(0.5f);
        yield return new WaitForSeconds(Mathf.Max(0f, arriveTime - 0.5f));
        StopMotor();
        Play(worldSource, stopSound, 0.6f);
        yield return new WaitForSeconds(0.5f);

        CarHere = true;
        Coming = false;
        Play(worldSource, dingSound, 0.8f);
        yield return MoveDoors(1f);
        outsideTime = 0f;
        Busy = false;
    }

    // ======================================================================
    // Auto Ride: doors close behind the player, then they're taken to the Destination
    // ======================================================================

    IEnumerator AutoRide()
    {
        Busy = true;
        yield return MoveDoors(0f);

        // stepped back out before the doors shut: cancel
        if (!PlayerInside())
        {
            Busy = false;
            yield break;
        }

        // lurch, then the motor rumbles and the car shakes
        yield return new WaitForSeconds(0.35f);
        Play(rideSource, startSound, 0.9f);
        Jolt();
        motorSource.spatialBlend = 0f;
        StartMotor(1f);

        float t = 0f, nextShake = 0f;
        bool moved = false;
        while (t < rideTime)
        {
            t += Time.deltaTime;
            if (t >= nextShake)
            {
                nextShake = t + 0.12f;
                if (look) look.AddTremor(rideShake);
            }
            // halfway, with the doors shut: move the player to the destination
            if (!moved && t >= rideTime * 0.5f)
            {
                moved = true;
                MovePlayerToDestination();
            }
            yield return null;
        }
        if (!moved) MovePlayerToDestination();

        StopMotor();
        Play(rideSource, stopSound, 0.9f);
        Jolt();
        yield return new WaitForSeconds(0.6f);

        // if the destination is inside another elevator, open its doors
        if (openDestinationDoors && destination)
        {
            Elevator destElevator = destination.GetComponentInParent<Elevator>();
            if (!destElevator && otherElevator) destElevator = otherElevator;
            if (destElevator && destElevator != this)
            {
                destElevator.CarHere = true;
                destElevator.Busy = true;
                yield return destElevator.StartCoroutine(destElevator.OpenRoutine(true));
            }
        }

        // this car resets, doors reopen, ready for the next rider
        yield return new WaitForSeconds(reopenAfterRide);
        yield return MoveDoors(1f);
        outsideTime = 0f;
        Busy = false;
    }

    void MovePlayerToDestination()
    {
        if (!player || !destination) return;
        float pitch = look ? look.Pitch : 0f;

        if (cc) cc.enabled = false;   // a CharacterController blocks teleporting while it's on
        player.position = destination.position;
        if (cc) cc.enabled = true;

        float yaw = destination.eulerAngles.y;
        if (look) look.SnapRotation(yaw, pitch);
        else player.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (look) look.AddTremor(rideShake * 2f);   // keep it shaking through the swap
    }

    // ======================================================================
    // Riding to the other floor
    // ======================================================================

    IEnumerator Ride()
    {
        Busy = true;
        Elevator to = otherElevator;
        yield return MoveDoors(0f);

        // stepped out before the doors shut: the car leaves without you
        if (!Rider())
        {
            CarHere = false;
            to.CarHere = true;
            Busy = false;
            yield break;
        }

        to.SnapClosed();
        to.Busy = true;

        // lurch, then the motor rumbles and the car shakes
        yield return new WaitForSeconds(0.35f);
        Play(rideSource, startSound, 0.9f);
        Jolt();
        motorSource.spatialBlend = 0f;
        StartMotor(1f);

        float t = 0f, nextShake = 0f;
        bool moved = false;
        while (t < rideTime)
        {
            t += Time.deltaTime;
            if (t >= nextShake)
            {
                nextShake = t + 0.12f;
                if (look) look.AddTremor(rideShake);
            }
            // halfway, with the doors shut: swap to the other car
            if (!moved && t >= rideTime * 0.5f)
            {
                moved = true;
                MovePlayerTo(to);
            }
            yield return null;
        }
        if (!moved) MovePlayerTo(to);

        StopMotor();
        Play(rideSource, stopSound, 0.9f);
        Jolt();
        yield return new WaitForSeconds(0.6f);

        CarHere = false;
        Busy = false;
        to.CarHere = true;
        to.Busy = true;
        yield return to.StartCoroutine(to.OpenRoutine(true));
    }

    void Jolt()
    {
        if (look) look.AddTremor(joltShake);
    }

    // Puts the player in the same spot, facing the same way, in the other car.
    void MovePlayerTo(Elevator to)
    {
        if (!player) return;
        Vector3 local = transform.InverseTransformPoint(player.position);
        Vector3 pos = to.transform.TransformPoint(local);
        float turn = to.transform.eulerAngles.y - transform.eulerAngles.y;
        float yaw = (look ? look.Yaw : player.eulerAngles.y) + turn;
        float pitch = look ? look.Pitch : 0f;

        if (cc) cc.enabled = false;   // a CharacterController blocks teleporting while it's on
        player.position = pos;
        if (cc) cc.enabled = true;
        if (look) look.SnapRotation(yaw, pitch);
        else player.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (look) look.AddTremor(rideShake * 2f);   // keep it shaking through the swap
    }

    // ======================================================================
    // Sound
    // ======================================================================

    void StartMotor(float vol)
    {
        if (!motorLoop) return;
        if (motorFade != null) StopCoroutine(motorFade);
        motorSource.clip = motorLoop;
        motorSource.pitch = 0.85f;
        motorSource.volume = 0f;
        motorSource.Play();
        motorFade = StartCoroutine(FadeMotor(vol * volume));
    }

    void StopMotor()
    {
        if (!motorSource.isPlaying) return;
        if (motorFade != null) StopCoroutine(motorFade);
        motorFade = StartCoroutine(FadeMotor(0f));
    }

    IEnumerator FadeMotor(float to)
    {
        float from = motorSource.volume;
        for (float t = 0f; t < 0.5f; t += Time.deltaTime)
        {
            motorSource.volume = Mathf.Lerp(from, to, t / 0.5f);
            yield return null;
        }
        motorSource.volume = to;
        if (to <= 0f) motorSource.Stop();
    }

    void Play(AudioSource s, AudioClip c, float v)
    {
        if (s && c) s.PlayOneShot(c, v * volume);
    }

    // ======================================================================
    // Scene view helpers
    // ======================================================================

    void OnDrawGizmosSelected()
    {
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.9f);
        Gizmos.DrawWireCube(insideCenter, insideSize);
        Gizmos.matrix = Matrix4x4.identity;

        Gizmos.color = Color.yellow;
        foreach (DoorPanel d in doors)
        {
            if (d == null || !d.door) continue;
            Vector3 from = Application.isPlaying && d.door.parent ? d.door.parent.TransformPoint(d.closedLocal) : d.door.position;
            Vector3 to = from + transform.TransformVector(d.openOffset);
            Gizmos.DrawLine(from, to);
            Gizmos.DrawWireSphere(to, 0.05f);
        }
        if (otherElevator)
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.6f);
            Gizmos.DrawLine(transform.position, otherElevator.transform.position);
        }
        if (autoRide && destination)
        {
            // magenta: where the player will be sent, and the way they'll face
            Gizmos.color = Color.magenta;
            Gizmos.DrawLine(transform.position, destination.position);
            Gizmos.DrawWireSphere(destination.position, 0.3f);
            Gizmos.DrawLine(destination.position, destination.position + destination.forward * 0.8f);
        }
    }
}