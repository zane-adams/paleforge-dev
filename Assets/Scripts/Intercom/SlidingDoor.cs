using System.Collections;
using UnityEngine;

// A heavy metal door that unlocks with a clunk and slides sideways.
// Put it on the door (the object holding the door's mesh and collider). Select it in the
// Scene view to see a yellow arrow and outline showing which way and how far it will slide.
// Call Open() (the Intercom does this) or tick 'Open On Start' for testing.
public class SlidingDoor : MonoBehaviour
{
    public enum Direction { Right, Left, Forward, Back, Up, Down }

    [Header("Movement")]
    [Tooltip("Which way it slides, using the door's own axes. Check the yellow arrow in the Scene view and change this if it's wrong.")]
    public Direction slideDirection = Direction.Forward;
    [Tooltip("How far it slides (metres). 0 = its own width, so it clears the doorway.")]
    public float slideDistance = 0f;
    [Tooltip("Seconds to slide fully open.")]
    public float openTime = 2.4f;
    [Tooltip("Pause between the unlock clunk and the door starting to move.")]
    public float unlockDelay = 0.5f;
    [Tooltip("How much it rattles as the lock lets go (metres).")]
    public float unlockRattle = 0.008f;
    [Tooltip("Small bounce back when it hits the end (metres).")]
    public float endBounce = 0.012f;
    public bool openOnStart = false;

    [Header("Sounds (optional)")]
    public AudioClip unlockSound;
    [Tooltip("Played as it starts moving (looped while moving if 'Loop Slide Sound' is on).")]
    public AudioClip slideSound;
    public bool loopSlideSound = false;
    [Tooltip("The heavy thud when it reaches the end.")]
    public AudioClip stopSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool IsOpen { get; private set; }
    public bool IsMoving { get; private set; }

    private Vector3 closedPos;
    private AudioSource source;
    private Coroutine running;

    void Awake()
    {
        closedPos = transform.position;
        source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.minDistance = 1.5f;
        source.maxDistance = 25f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.playOnAwake = false;
    }

    void Start()
    {
        if (openOnStart) Open();
    }

    public void Open()
    {
        if (IsOpen || IsMoving) return;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(Move(true));
    }

    public void Close()
    {
        if (!IsOpen || IsMoving) return;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(Move(false));
    }

    // Snap shut instantly (e.g. on respawn).
    public void ResetClosed()
    {
        if (running != null) StopCoroutine(running);
        transform.position = closedPos;
        IsOpen = IsMoving = false;
        source.Stop();
    }

    IEnumerator Move(bool opening)
    {
        IsMoving = true;
        Vector3 from = opening ? closedPos : OpenPosition();
        Vector3 to = opening ? OpenPosition() : closedPos;

        // the lock lets go: clunk and a short rattle
        if (opening)
        {
            Play(unlockSound, false);
            float t = 0f;
            while (t < unlockDelay)
            {
                t += Time.deltaTime;
                float fade = 1f - t / Mathf.Max(0.01f, unlockDelay);
                transform.position = from + Random.insideUnitSphere * unlockRattle * fade;
                yield return null;
            }
            transform.position = from;
        }

        // slide: slow to get going, steady, then eases into the frame
        Play(slideSound, loopSlideSound);
        float time = 0f, dur = Mathf.Max(0.05f, openTime);
        while (time < dur)
        {
            time += Time.deltaTime;
            float k = Mathf.Clamp01(time / dur);
            float eased = k * k * (3f - 2f * k);
            eased = Mathf.Lerp(eased, k, 0.35f); // keep some momentum through the middle
            transform.position = Vector3.Lerp(from, to, eased);
            yield return null;
        }
        transform.position = to;

        if (loopSlideSound) source.Stop();
        Play(stopSound, false);

        // heavy door hits the end and settles back a touch
        Vector3 dir = (to - from).normalized;
        float b = 0f;
        while (b < 0.25f)
        {
            b += Time.deltaTime;
            float s = Mathf.Sin(b / 0.25f * Mathf.PI) * endBounce;
            transform.position = to - dir * s;
            yield return null;
        }
        transform.position = to;

        IsOpen = opening;
        IsMoving = false;
        running = null;
    }

    void Play(AudioClip clip, bool loop)
    {
        if (!clip || !source) return;
        if (loop)
        {
            source.clip = clip;
            source.loop = true;
            source.volume = volume;
            source.Play();
        }
        else source.PlayOneShot(clip, volume);
    }

    Vector3 Axis()
    {
        switch (slideDirection)
        {
            case Direction.Left: return -transform.right;
            case Direction.Forward: return transform.forward;
            case Direction.Back: return -transform.forward;
            case Direction.Up: return transform.up;
            case Direction.Down: return -transform.up;
            default: return transform.right;
        }
    }

    float Distance()
    {
        if (slideDistance > 0f) return slideDistance;
        // the door's width along the slide direction, plus a little so it fully clears
        Vector3 axis = Axis();
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        if (!any) return 1f;
        Vector3 e = b.extents;
        float width = 2f * (Mathf.Abs(axis.x) * e.x + Mathf.Abs(axis.y) * e.y + Mathf.Abs(axis.z) * e.z);
        return width * 0.95f + 0.05f;
    }

    Vector3 OpenPosition()
    {
        Vector3 basePos = Application.isPlaying ? closedPos : transform.position;
        return basePos + Axis() * Distance();
    }

    void OnDrawGizmosSelected()
    {
        Vector3 from = Application.isPlaying ? closedPos : transform.position;
        Vector3 to = OpenPosition();
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(from, to);
        Vector3 dir = (to - from).normalized;
        Vector3 side = Vector3.Cross(dir, Vector3.up).normalized * 0.12f;
        if (side.sqrMagnitude < 0.0001f) side = Vector3.Cross(dir, Vector3.forward).normalized * 0.12f;
        Gizmos.DrawLine(to, to - dir * 0.25f + side);
        Gizmos.DrawLine(to, to - dir * 0.25f - side);

        // where it ends up
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            Bounds b = r.bounds;
            Gizmos.DrawWireCube(b.center + (to - transform.position), b.size);
        }
    }
}
