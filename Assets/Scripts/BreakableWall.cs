using System;
using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Random = UnityEngine.Random;

// Anything a creature can smash: walls it sees through, crates it can't squeeze past.
// Blocks pathfinding (NavMeshObstacle carve) until broken, then the path opens instantly.
[RequireComponent(typeof(NavMeshObstacle))]
public class BreakableWall : MonoBehaviour
{
    public enum Kind { Wall, Crate }

    [Tooltip("Wall: see-through, and creatures may come inspect it when you're nearby.\n" +
             "Crate: solid to sight, only smashed during a chase.")]
    public Kind kind = Kind.Wall;

    [Header("Break")]
    [Tooltip("Optional pre-fractured version of the wall. Empty = split into chunks automatically.")]
    public GameObject brokenPrefab;
    [Tooltip("Chunk grid for the automatic break (width, height, depth).")]
    public Vector3Int chunks = new Vector3Int(4, 3, 1);
    public float breakForce = 6f;
    public float upwardForce = 1.5f;
    [Tooltip("Seconds before debris shrinks away.")]
    public float debrisLifetime = 6f;
    public AudioClip breakSound;
    [Range(0f, 1f)] public float soundVolume = 1f;

    [Header("Creature")]
    [Tooltip("How far from the wall the creature stands to smash it.")]
    public float smashStandOff = 0.9f;

    public static readonly List<BreakableWall> All = new List<BreakableWall>();

    public bool IsBroken { get; private set; }
    public event Action<BreakableWall> Broken;

    private Renderer[] renderers;
    private Collider[] colliders;
    private NavMeshObstacle obstacle;
    private readonly List<GameObject> debris = new List<GameObject>();

    // Runs when the component is first added in the editor: sets up carving and
    // keeps the wall out of the NavMesh bake so the floor underneath still gets baked.
    void Reset()
    {
        NavMeshObstacle obs = GetComponent<NavMeshObstacle>();
        obs.carving = true;
        obs.shape = NavMeshObstacleShape.Box;

        BoxCollider box = GetComponent<BoxCollider>();
        if (box)
        {
            obs.center = box.center;
            obs.size = box.size;
        }

        NavMeshModifier mod = GetComponent<NavMeshModifier>();
        if (!mod) mod = gameObject.AddComponent<NavMeshModifier>();
        mod.ignoreFromBuild = true;
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>();
        colliders = GetComponentsInChildren<Collider>();
        obstacle = GetComponent<NavMeshObstacle>();
        obstacle.carving = true;
    }

    public Vector3 ClosestPoint(Vector3 from)
    {
        foreach (Collider c in colliders)
        {
            if (!c.enabled) continue;
            if (c is MeshCollider mc && !mc.convex) return c.bounds.ClosestPoint(from);
            return c.ClosestPoint(from);
        }
        return transform.position;
    }

    // A spot on the NavMesh in front of the wall, on the side facing 'from'.
    public Vector3 GetSmashPosition(Vector3 from)
    {
        Vector3 p = ClosestPoint(from);
        Vector3 dir = from - p;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : -transform.forward;

        Vector3 target = p + dir * smashStandOff;
        if (NavMesh.SamplePosition(target, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            return hit.position;
        return target;
    }

    public void Break(Vector3 breakerPosition)
    {
        if (IsBroken) return;
        IsBroken = true;

        foreach (Renderer r in renderers) r.enabled = false;
        foreach (Collider c in colliders) c.enabled = false;
        obstacle.enabled = false; // path opens right away

        if (brokenPrefab) SpawnPrefab(breakerPosition);
        else SpawnChunks(breakerPosition);

        if (breakSound) AudioSource.PlayClipAtPoint(breakSound, transform.position, soundVolume);

        StartCoroutine(CleanUpDebris());
        Broken?.Invoke(this);
    }

    // Puts the wall back (used when the player respawns).
    public void Restore()
    {
        StopAllCoroutines();
        foreach (GameObject d in debris) if (d) Destroy(d);
        debris.Clear();

        foreach (Renderer r in renderers) r.enabled = true;
        foreach (Collider c in colliders) c.enabled = true;
        obstacle.enabled = true;
        IsBroken = false;
    }

    // ---------------- Debris ----------------

    void SpawnPrefab(Vector3 from)
    {
        GameObject broken = Instantiate(brokenPrefab, transform.position, transform.rotation);
        foreach (Rigidbody rb in broken.GetComponentsInChildren<Rigidbody>())
        {
            Push(rb, from);
            debris.Add(rb.gameObject);
        }
        debris.Add(broken);
    }

    void SpawnChunks(Vector3 from)
    {
        Bounds local = LocalBounds();
        Material mat = renderers.Length > 0 ? renderers[0].sharedMaterial : null;

        Vector3Int n = new Vector3Int(Mathf.Max(1, chunks.x), Mathf.Max(1, chunks.y), Mathf.Max(1, chunks.z));
        Vector3 cell = new Vector3(local.size.x / n.x, local.size.y / n.y, local.size.z / n.z);

        for (int x = 0; x < n.x; x++)
            for (int y = 0; y < n.y; y++)
                for (int z = 0; z < n.z; z++)
                {
                    Vector3 lp = local.min + Vector3.Scale(cell, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));

                    GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    chunk.name = name + " Debris";
                    chunk.transform.SetPositionAndRotation(transform.TransformPoint(lp), transform.rotation);
                    chunk.transform.localScale = Vector3.Scale(cell, transform.lossyScale) * Random.Range(0.8f, 1f);
                    if (mat) chunk.GetComponent<Renderer>().sharedMaterial = mat;

                    Rigidbody rb = chunk.AddComponent<Rigidbody>();
                    rb.mass = 2f;
                    Push(rb, from);
                    debris.Add(chunk);
                }
    }

    void Push(Rigidbody rb, Vector3 from)
    {
        Vector3 dir = rb.position - from;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;

        float strength = Random.Range(0.7f, 1.3f);
        rb.AddForce((dir * breakForce + Vector3.up * upwardForce) * strength, ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * breakForce, ForceMode.VelocityChange);
    }

    Bounds LocalBounds()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box) return new Bounds(box.center, box.size);

        MeshFilter mf = GetComponent<MeshFilter>();
        if (mf && mf.sharedMesh) return mf.sharedMesh.bounds;

        Bounds world = renderers.Length > 0 ? renderers[0].bounds : new Bounds(transform.position, Vector3.one);
        Vector3 s = transform.lossyScale;
        return new Bounds(transform.InverseTransformPoint(world.center),
                          new Vector3(world.size.x / s.x, world.size.y / s.y, world.size.z / s.z));
    }

    IEnumerator CleanUpDebris()
    {
        yield return new WaitForSeconds(debrisLifetime);

        // shrink away over one second
        Dictionary<GameObject, Vector3> startScales = new Dictionary<GameObject, Vector3>();
        foreach (GameObject d in debris) if (d) startScales[d] = d.transform.localScale;

        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime;
            foreach (KeyValuePair<GameObject, Vector3> kv in startScales)
                if (kv.Key) kv.Key.transform.localScale = kv.Value * (1f - t);
            yield return null;
        }

        foreach (GameObject d in debris) if (d) Destroy(d);
        debris.Clear();
    }
}