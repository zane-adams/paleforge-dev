using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// A safe that opens with a code. Items placed inside can only be picked up once it's open.
//
// Setup:
//  1. Your safe model needs its door as a SEPARATE child object (the part that swings).
//  2. Put this Safe script on the safe (the parent object). Drag the door child into 'Safe Door'.
//     Select the safe: a yellow line shows the hinge, a cyan arc shows which way it swings.
//     Flip 'Hinge Side' / 'Swing Outward' if they're wrong.
//  3. Put item pickups (objects with ItemPickup, like the Flash Light prefab) inside the safe and make
//     them children of the safe (or drag them into 'Contents'). They can't be taken while it's locked.
//  4. Add a Keypad (on the safe itself or on a keypad panel model on it), drag the safe into the
//     Keypad's 'Door' slot and set the code. Right code -> the safe swings open.
public class Safe : MonoBehaviour
{
    public enum HingeSide { Left, Right }

    [Header("Safe Door")]
    [Tooltip("The part that swings open. Must be a child of the safe, not the safe itself.")]
    public Transform safeDoor;
    [Tooltip("Which edge of the door the hinge is on. Select the safe: the yellow line shows it. Flip if wrong.")]
    public HingeSide hingeSide = HingeSide.Left;
    [Tooltip("Swings toward the player (normal for a safe). Flip if it swings into the safe.")]
    public bool swingOutward = true;
    public float openAngle = 105f;
    public float openTime = 1.1f;
    [Tooltip("Pause after the lock clunks before the door starts to swing.")]
    public float unlockDelay = 0.35f;

    [Header("Contents")]
    [Tooltip("Items inside. Leave empty to use every ItemPickup that's a child of the safe.")]
    public List<ItemPickup> contents = new List<ItemPickup>();
    [Tooltip("Shown at the bottom of the screen when it opens and has nothing in it. Empty = nothing.")]
    public string emptyMessage = "It's empty.";

    [Header("Sounds (optional)")]
    public AudioClip unlockSound;
    public AudioClip openSound;
    public AudioClip closeSound;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool IsOpen { get; private set; }
    public bool IsMoving { get; private set; }

    private Transform hinge;
    private Quaternion hingeClosed;
    private float angle;          // current swing, degrees
    private float sign = 1f;      // which way "open" turns
    private Coroutine running;

    void Awake()
    {
        if (safeDoor == transform)
        {
            Debug.LogWarning($"Safe '{name}': 'Safe Door' must be a child object, not the safe itself.", this);
            safeDoor = null;
        }

        if (safeDoor && Measure(out Vector3 hingePos, out Vector3 swingSign))
        {
            // build an upright hinge at the door's edge and hang the door from it
            hinge = new GameObject(safeDoor.name + " Hinge").transform;
            hinge.SetPositionAndRotation(hingePos, safeDoor.parent ? safeDoor.parent.rotation : Quaternion.identity);
            hinge.SetParent(safeDoor.parent, true);
            safeDoor.SetParent(hinge, true);
            hingeClosed = hinge.localRotation;
            sign = swingSign.x;
        }

        if (contents.Count == 0) contents.AddRange(GetComponentsInChildren<ItemPickup>(true));
        contents.RemoveAll(c => !c);
        SetContentsReachable(false);
    }

    // again after every Awake has run: ItemPickup adds its own collider in its Awake
    void Start()
    {
        if (!IsOpen && !IsMoving) SetContentsReachable(false);
    }

    // ======================================================================
    // Opening (the Keypad calls these)
    // ======================================================================

    public void Open()
    {
        if (IsOpen || IsMoving) return;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(Swing(true));
    }

    public void Close()
    {
        if (!IsOpen || IsMoving) return;
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(Swing(false));
    }

    IEnumerator Swing(bool opening)
    {
        IsMoving = true;

        if (opening)
        {
            Play(unlockSound);
            yield return new WaitForSeconds(unlockDelay);
            Play(openSound);
            SetContentsReachable(true); // as soon as it starts opening
        }
        else Play(closeSound);

        float from = angle, to = opening ? openAngle : 0f;
        float t = 0f, dur = Mathf.Max(0.05f, openTime);
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            // heavy: slow to start, eases in at the end, tiny overshoot when opening
            float eased = k * k * (3f - 2f * k);
            if (opening) eased += Mathf.Sin(k * Mathf.PI) * 0.04f * k;
            SetAngle(Mathf.LerpUnclamped(from, to, eased));
            yield return null;
        }
        SetAngle(to);

        IsOpen = opening;
        IsMoving = false;
        running = null;

        if (opening && !string.IsNullOrEmpty(emptyMessage) && !HasContents())
            HintToast.Show(emptyMessage, 2.5f);
    }

    void SetAngle(float a)
    {
        angle = a;
        if (hinge) hinge.localRotation = hingeClosed * Quaternion.Euler(0f, a * sign, 0f);
    }

    // Items inside can't be seen as usable (no arrow) or picked up until the safe opens.
    void SetContentsReachable(bool on)
    {
        foreach (ItemPickup item in contents)
        {
            if (!item) continue;
            item.enabled = on;
            InteractArrow arrow = item.GetComponent<InteractArrow>();
            if (arrow) arrow.visible = false;
            foreach (Collider c in item.GetComponentsInChildren<Collider>()) c.enabled = on;
        }
    }

    bool HasContents()
    {
        foreach (ItemPickup item in contents) if (item) return true;
        return false;
    }

    void Play(AudioClip clip)
    {
        if (clip) AudioSource.PlayClipAtPoint(clip, safeDoor ? safeDoor.position : transform.position, volume);
    }

    // ======================================================================
    // Working out the hinge from the door's mesh
    // ======================================================================

    // Finds the hinge edge of the door and which way it should turn to swing away from the safe.
    bool Measure(out Vector3 hingePos, out Vector3 swingSign)
    {
        hingePos = Vector3.zero;
        swingSign = Vector3.one;

        Bounds safeBounds = WorldBounds(transform, safeDoor);
        Bounds doorBounds = WorldBounds(safeDoor, null);
        if (doorBounds.size == Vector3.zero) return false;

        // "out" = from the middle of the safe toward the door, flattened
        Vector3 outDir = doorBounds.center - safeBounds.center;
        outDir.y = 0f;
        if (outDir.sqrMagnitude < 0.0001f) outDir = Flat(safeDoor.forward);
        outDir.Normalize();
        Vector3 across = Vector3.Cross(Vector3.up, outDir); // along the door face, to the right when facing it

        // door's extent across its face
        float min = float.MaxValue, max = float.MinValue, minY = float.MaxValue;
        foreach (Vector3 p in Corners(safeDoor))
        {
            float d = Vector3.Dot(p, across);
            min = Mathf.Min(min, d);
            max = Mathf.Max(max, d);
            minY = Mathf.Min(minY, p.y);
        }

        // when facing the safe, the player's left is -across... seen from the front, "Left" hinge is on the
        // viewer's left, which is the safe's +across side
        float edge = hingeSide == HingeSide.Left ? max : min;
        Vector3 c = doorBounds.center;
        hingePos = c + across * (edge - Vector3.Dot(c, across));
        hingePos.y = minY;

        // turning +Y moves the free edge one way; pick the sign that moves it outward (toward the player)
        Vector3 leaf = across * ((hingeSide == HingeSide.Left ? min : max) - edge); // hinge -> free edge
        Vector3 edgeMotion = Vector3.Cross(Vector3.up, leaf);
        float s = Vector3.Dot(edgeMotion, outDir) >= 0f ? 1f : -1f;
        if (!swingOutward) s = -s;

        // the hinge's local Y is the parent's up; convert our world sign if the parent is upside down
        Vector3 parentUp = safeDoor.parent ? safeDoor.parent.up : Vector3.up;
        if (Vector3.Dot(parentUp, Vector3.up) < 0f) s = -s;
        swingSign = new Vector3(s, 1f, 1f);
        return true;
    }

    static IEnumerable<Vector3> Corners(Transform t)
    {
        foreach (MeshFilter mf in t.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            Bounds b = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
                yield return mf.transform.TransformPoint(new Vector3(
                    (i & 1) == 0 ? b.min.x : b.max.x,
                    (i & 2) == 0 ? b.min.y : b.max.y,
                    (i & 4) == 0 ? b.min.z : b.max.z));
        }
    }

    static Bounds WorldBounds(Transform t, Transform skip)
    {
        bool any = false;
        Bounds b = new Bounds(t.position, Vector3.zero);
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            if (skip && r.transform.IsChildOf(skip)) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }

    void OnDrawGizmosSelected()
    {
        if (!safeDoor || safeDoor == transform) return;
        Vector3 hingePos;
        if (Application.isPlaying && hinge) hingePos = hinge.position;
        else if (!Measure(out hingePos, out _)) return;

        Bounds db = WorldBounds(safeDoor, null);
        float height = Mathf.Max(db.size.y, 0.1f);

        Gizmos.color = Color.yellow; // hinge
        Gizmos.DrawLine(hingePos, hingePos + Vector3.up * height);
        Gizmos.DrawSphere(hingePos, 0.03f);

        // which way it swings: arc traced by the free edge at mid-height
        if (Application.isPlaying) return;
        if (!Measure(out _, out Vector3 s)) return;
        Vector3 mid = hingePos + Vector3.up * height * 0.5f;
        Vector3 leaf = db.center - hingePos; leaf.y = 0f;
        Gizmos.color = Color.cyan;
        Vector3 prev = mid + leaf;
        for (int i = 1; i <= 12; i++)
        {
            float a = openAngle * i / 12f * s.x;
            Vector3 p = mid + Quaternion.AngleAxis(a, Vector3.up) * leaf;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
    }
}
