using System.Collections.Generic;
using UnityEngine;

// Footstep sounds for the player, timed to the head bob so each step lands with the camera dip.
// The sounds are real recordings (Kenney's Impact Sounds, CC0) in Assets/Audio/Resources/Footsteps.
// Added to the player automatically; nothing to set up.
// Floors: concrete by default. Wood and carpet are picked from a Footstep Surface component on the floor,
// or from the floor material's name (anything with "wood"/"plank" or "carpet"/"rug" in it).
public class PlayerFootsteps : MonoBehaviour
{
    [Range(0f, 1f)] public float volume = 0.55f;
    [Tooltip("Volume while sprinting, compared to walking.")]
    public float sprintVolume = 1.35f;
    [Tooltip("Volume while crouching, compared to walking.")]
    public float crouchVolume = 0.4f;
    [Tooltip("Random pitch change on each step, so they don't all sound the same.")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.08f;
    [Tooltip("Slower than this (m/s) and no steps play.")]
    public float minSpeed = 0.4f;

    private static Dictionary<FootstepSurface.Kind, AudioClip[]> clips;
    private PlayerMotor motor;
    private PlayerLook look;
    private CharacterController controller;
    private AudioSource source;
    private int lastStep = int.MinValue;
    private float lastPhase;
    private bool wasGrounded = true;
    private float airTime;
    private AudioClip lastClip;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoAdd()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (!p) return;
        PlayerMotor m = p.GetComponentInChildren<PlayerMotor>();
        GameObject host = m ? m.gameObject : p;
        if (!host.GetComponent<PlayerFootsteps>()) host.AddComponent<PlayerFootsteps>();
    }

    void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        look = GetComponentInChildren<PlayerLook>();
        if (!look) look = GetComponentInParent<PlayerLook>();
        controller = GetComponent<CharacterController>();
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;   // it's you, so it's not placed in 3D
        LoadClips();
    }

    static void LoadClips()
    {
        if (clips != null) return;
        clips = new Dictionary<FootstepSurface.Kind, AudioClip[]>();
        AudioClip[] all = Resources.LoadAll<AudioClip>("Footsteps");
        foreach (FootstepSurface.Kind k in System.Enum.GetValues(typeof(FootstepSurface.Kind)))
        {
            var list = new List<AudioClip>();
            string key = "footstep_" + k.ToString().ToLowerInvariant();
            foreach (AudioClip c in all) if (c.name.ToLowerInvariant().StartsWith(key)) list.Add(c);
            clips[k] = list.ToArray();
        }
        if (all.Length == 0) Debug.LogWarning("PlayerFootsteps: no sounds found in a Resources/Footsteps folder.");
    }

    void Update()
    {
        if (Time.timeScale <= 0f || !look) return;
        bool grounded = !controller || controller.isGrounded;

        // landing after a jump or fall: a heavier double step
        if (grounded && !wasGrounded && airTime > 0.25f) Step(1.3f);
        airTime = grounded ? 0f : airTime + Time.deltaTime;
        wasGrounded = grounded;

        // one step per head-bob cycle, at the bottom of the dip
        float phase = look.BobPhase;
        if (phase < lastPhase) lastStep = int.MinValue;   // the bob restarted (stopped walking)
        lastPhase = phase;
        float speed = motor ? motor.ActualSpeed : 0f;
        if (!grounded || speed < minSpeed) return;

        int step = Mathf.FloorToInt((phase - Mathf.PI * 1.5f) / (Mathf.PI * 2f));
        if (lastStep == int.MinValue) { lastStep = step; return; }   // wait for the next dip after starting
        if (step > lastStep)
        {
            lastStep = step;
            float v = 1f;
            if (motor && motor.IsSprinting) v *= sprintVolume;
            if (motor && motor.IsCrouching) v *= crouchVolume;
            Step(v);
        }
    }

    void Step(float loudness)
    {
        // in shallow water: a splash (a little ahead, so you can see it), and the dry step goes quiet
        Vector3 feet = transform.position;
        if (controller) feet.y = controller.bounds.min.y;
        bool wet = ShallowWater.FootDown(feet + transform.forward * 0.3f, 0.55f * Mathf.Clamp(loudness, 0.6f, 1.4f),
                                         Mathf.Clamp01(0.6f * loudness), true);
        if (wet) loudness *= 0.25f;

        AudioClip[] set = clips[Surface()];
        if (set.Length == 0) set = clips[FootstepSurface.Kind.Concrete];
        if (set.Length == 0) return;
        AudioClip c = set[Random.Range(0, set.Length)];
        if (c == lastClip && set.Length > 1) c = set[(System.Array.IndexOf(set, c) + 1) % set.Length];   // never the same one twice
        lastClip = c;
        source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        source.PlayOneShot(c, Mathf.Clamp01(volume * loudness));
    }

    // What's underfoot.
    FootstepSurface.Kind Surface()
    {
        Vector3 from = transform.position + Vector3.up * 0.5f;
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 2.5f, ~0, QueryTriggerInteraction.Ignore))
            return FootstepSurface.Kind.Concrete;
        FootstepSurface tag = hit.collider.GetComponentInParent<FootstepSurface>();
        if (tag) return tag.surface;
        Renderer r = hit.collider.GetComponent<Renderer>();
        if (r && r.sharedMaterial)
        {
            string n = r.sharedMaterial.name.ToLowerInvariant();
            if (n.Contains("wood") || n.Contains("plank") || n.Contains("board")) return FootstepSurface.Kind.Wood;
            if (n.Contains("carpet") || n.Contains("rug") || n.Contains("fabric") || n.Contains("mattress")) return FootstepSurface.Kind.Carpet;
        }
        return FootstepSurface.Kind.Concrete;
    }
}
