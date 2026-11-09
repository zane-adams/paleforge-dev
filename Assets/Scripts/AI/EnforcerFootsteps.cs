using UnityEngine;

// Heavy, slow footsteps for the Enforcer (think Mr. X): a big boot heel and a deep thump you feel more than hear.
// Real recordings (CC0) from Audio/Resources/Enforcer.
//   - In the open: full, punchy, with a bit of hallway echo.
//   - Through walls or closed doors: muffled and quieter, more like a dull thud in the next room.
//   - Far away: fades to nothing (Hearing Distance), so you only hear him when he's close.
// Each step plays when a foot lands in the walk animation (humanoid rigs), otherwise once per stride.
// Added to the Enforcer automatically by CreatureAI; nothing to set up.
public class EnforcerFootsteps : MonoBehaviour
{
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("Past this distance (metres) the steps can't be heard at all.")]
    public float hearingDistance = 22f;
    [Tooltip("Inside this distance the steps are at full volume.")]
    public float fullVolumeDistance = 3f;

    [Header("Through Walls")]
    [Tooltip("How loud the steps are with a wall in the way (1 = no change).")]
    [Range(0f, 1f)] public float wallVolume = 0.45f;
    [Tooltip("How muffled the steps are through one wall (lower = more muffled).")]
    public float wallMuffle = 550f;
    [Tooltip("What counts as a wall for muffling.")]
    public LayerMask wallMask = ~0;

    [Header("Feel")]
    [Tooltip("Random pitch for each step. Lower = heavier.")]
    public Vector2 pitch = new Vector2(0.88f, 1f);
    [Tooltip("Hallway echo in the open (0 = none).")]
    [Range(0f, 1f)] public float echo = 0.35f;
    [Tooltip("Slower than this (m/s) and no steps play.")]
    public float minSpeed = 0.2f;
    [Tooltip("Used when the model isn't a humanoid rig: metres between steps.")]
    public float strideLength = 1.2f;
    [Tooltip("Your own step sounds (empty = the built-in ones).")]
    public AudioClip[] steps;

    // built-in sounds, loaded once per folder (the zombies use their own folder)
    private static readonly System.Collections.Generic.Dictionary<string, AudioClip[]> defaults =
        new System.Collections.Generic.Dictionary<string, AudioClip[]>();
    protected virtual string SoundFolder => "Enforcer";
    // true = no steps right now (e.g. a zombie that's dead)
    protected virtual bool Silent() => false;
    // how big the splash is when stepping in shallow water
    protected virtual float SplashSize => 1.3f;
    private AudioSource source;
    private AudioLowPassFilter muffle;
    private AudioReverbFilter reverb;
    private AudioListener listener;
    private Transform leftFoot, rightFoot;
    private float leftPrev, rightPrev, leftLow = 999f, rightLow = 999f, leftCool, rightCool;
    private bool leftFalling, rightFalling;
    private Vector3 lastPos;
    private float speed, travelled;
    private AudioClip lastClip;
    private readonly RaycastHit[] hits = new RaycastHit[8];

    protected virtual void Start()
    {
        if (steps == null || steps.Length == 0)
        {
            if (!defaults.TryGetValue(SoundFolder, out AudioClip[] set))
            {
                set = Resources.LoadAll<AudioClip>(SoundFolder);
                defaults[SoundFolder] = set;
            }
            steps = set;
        }

        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.spread = 40f;   // a big body, not a pin-point
        source.minDistance = fullVolumeDistance;
        source.maxDistance = hearingDistance;
        // fades smoothly to silence at Hearing Distance (Unity's default curve never quite reaches zero)
        source.rolloffMode = AudioRolloffMode.Custom;
        source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(fullVolumeDistance / Mathf.Max(1f, hearingDistance), 1f),
            new Keyframe(0.55f, 0.35f), new Keyframe(0.85f, 0.08f), new Keyframe(1f, 0f)));

        muffle = gameObject.AddComponent<AudioLowPassFilter>();
        muffle.cutoffFrequency = 22000f;
        reverb = gameObject.AddComponent<AudioReverbFilter>();
        reverb.reverbPreset = AudioReverbPreset.User;   // a long concrete hallway
        reverb.dryLevel = 0f;
        reverb.roomHF = -400f;
        reverb.decayTime = 1.6f;
        reverb.decayHFRatio = 0.5f;
        reverb.reflectionsLevel = -800f;
        reverb.reflectionsDelay = 0.02f;
        reverb.reverbLevel = -200f;
        reverb.reverbDelay = 0.03f;
        SetEcho(echo);

        Animator a = GetComponentInChildren<Animator>();
        if (a && a.isHuman)
        {
            leftFoot = a.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = a.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        lastPos = transform.position;
    }

    protected virtual void LateUpdate()   // after the animation has moved the feet
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || steps == null || steps.Length == 0) return;
        if (Silent()) { lastPos = transform.position; travelled = 0f; return; }

        Vector3 p = transform.position;
        Vector3 d = p - lastPos; d.y = 0f;
        lastPos = p;
        if (d.magnitude > 2f) return;   // teleported
        speed = Mathf.Lerp(speed, d.magnitude / dt, dt * 8f);
        bool moving = speed > minSpeed;

        if (leftFoot && rightFoot)
        {
            float scale = Mathf.Max(0.3f, transform.lossyScale.y);
            CheckFoot(leftFoot, ref leftPrev, ref leftLow, ref leftFalling, ref leftCool, moving, scale, dt);
            CheckFoot(rightFoot, ref rightPrev, ref rightLow, ref rightFalling, ref rightCool, moving, scale, dt);
            return;
        }

        if (!moving) { travelled = 0f; return; }
        travelled += d.magnitude;
        if (travelled >= strideLength * Mathf.Max(0.5f, transform.lossyScale.y)) { travelled = 0f; Step(transform.position); }
    }

    // A step lands when a foot stops coming down near the lowest it gets.
    void CheckFoot(Transform foot, ref float prev, ref float low, ref bool falling, ref float cool, bool moving, float scale, float dt)
    {
        float h = foot.position.y - transform.position.y;
        low = Mathf.Min(low + dt * 0.05f, h);
        cool -= dt;
        bool goingDown = h < prev - 0.0005f;
        if (falling && !goingDown && moving && cool <= 0f && h < low + 0.06f * scale)
        {
            cool = 0.3f;
            Step(foot.position);
        }
        falling = goingDown;
        prev = h;
    }

    void Step(Vector3 at)
    {
        // shallow water: a splash you can see from anywhere, and the dry step goes quieter
        float scale = Mathf.Max(0.5f, transform.lossyScale.y);
        float dry = ShallowWater.FootDown(at, SplashSize * scale, Mathf.Clamp01(volume * 1.1f), false) ? 0.3f : 1f;

        if (!listener || !listener.isActiveAndEnabled) listener = FindFirstObjectByType<AudioListener>();
        if (listener && Vector3.Distance(listener.transform.position, transform.position) > hearingDistance) return;   // too far to hear

        // walls between him and you: muffled and quieter (more walls, more muffled)
        int walls = listener ? WallsBetween(listener.transform) : 0;
        muffle.cutoffFrequency = walls == 0 ? 22000f : Mathf.Max(200f, wallMuffle / walls);
        SetEcho(walls == 0 ? echo : echo * 0.3f);
        float loud = walls == 0 ? 1f : Mathf.Pow(wallVolume, walls);

        AudioClip c = steps[Random.Range(0, steps.Length)];
        if (c == lastClip && steps.Length > 1) c = steps[(System.Array.IndexOf(steps, c) + 1) % steps.Length];
        lastClip = c;
        source.pitch = Random.Range(pitch.x, Mathf.Max(pitch.x, pitch.y));
        source.PlayOneShot(c, volume * loud * dry * Mathf.Clamp(0.85f + speed * 0.1f, 0.85f, 1.15f));
    }

    // How many solid things (walls, closed doors) are between the Enforcer's chest and the listener. Up to 3.
    int WallsBetween(Transform ear)
    {
        Vector3 from = transform.position + Vector3.up * 1.4f * Mathf.Max(0.5f, transform.lossyScale.y);
        Vector3 to = ear.position;
        Vector3 dir = to - from;
        float dist = dir.magnitude;
        if (dist < 0.01f) return 0;
        int n = Physics.RaycastNonAlloc(from, dir / dist, hits, dist, wallMask, QueryTriggerInteraction.Ignore);
        int walls = 0;
        Transform earRoot = ear.root;
        for (int i = 0; i < n; i++)
        {
            Collider col = hits[i].collider;
            if (!col || col.attachedRigidbody && !col.attachedRigidbody.isKinematic) continue;   // loose props and gibs
            if (col.transform.IsChildOf(transform) || col.transform.IsChildOf(earRoot)) continue;   // him, or the player
            if (col is CharacterController) continue;
            if (col.GetComponentInParent<ZombieAI>()) continue;                                      // zombies aren't walls
            walls++;
        }
        return Mathf.Min(walls, 3);
    }

    void SetEcho(float amount)
    {
        if (!reverb) return;
        // more echo = louder echo; at 0 it's completely dry
        reverb.room = amount <= 0.001f ? -10000f : Mathf.Lerp(-3000f, -600f, amount);
    }
}
