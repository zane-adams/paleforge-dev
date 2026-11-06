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
    [Tooltip("Optional texture for the chunks (e.g. broken brick or plaster inside). Empty = the wall's own material.")]
    public Texture chunkTexture;
    [Tooltip("How many times the chunk texture repeats across each chunk.")]
    public Vector2 chunkTextureTiling = Vector2.one;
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

    // Set by other scripts (BossPillar): even cubes of this size instead of the Chunks grid (0 = use the grid),
    // and whether the pieces can bump into the player.
    [HideInInspector] public float cubeChunkSize = 0f;
    [HideInInspector] public bool chunksHitPlayer = true;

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
        if (!chunksHitPlayer)
        {
            Collider[] playerCols = PlayerColliders();
            foreach (Collider c in broken.GetComponentsInChildren<Collider>())
                foreach (Collider pc in playerCols) if (pc) Physics.IgnoreCollision(c, pc);
        }
        foreach (Rigidbody rb in broken.GetComponentsInChildren<Rigidbody>())
        {
            Push(rb, from);
            debris.Add(rb.gameObject);
        }
        debris.Add(broken);
    }

    // Every collider on the player (the CharacterController and anything else on it).
    static Collider[] PlayerColliders()
    {
        GameObject pl = GameObject.FindGameObjectWithTag("Player");
        if (!pl) return new Collider[0];
        Transform root = pl.transform.root;
        return root.GetComponentsInChildren<Collider>(true);
    }

    void SpawnChunks(Vector3 from)
    {
        Bounds local = LocalBounds();
        Material mat = ChunkMaterial(renderers.Length > 0 ? renderers[0].sharedMaterial : null);

        Vector3Int n = new Vector3Int(Mathf.Max(1, chunks.x), Mathf.Max(1, chunks.y), Mathf.Max(1, chunks.z));
        Vector3 world = Vector3.Scale(local.size, transform.lossyScale);
        if (cubeChunkSize > 0f)   // as many even cubes as fit
            n = new Vector3Int(Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(world.x) / cubeChunkSize)),
                               Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(world.y) / cubeChunkSize)),
                               Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(world.z) / cubeChunkSize)));
        Vector3 cell = new Vector3(local.size.x / n.x, local.size.y / n.y, local.size.z / n.z);
        Collider[] playerCols = chunksHitPlayer ? null : PlayerColliders();

        for (int x = 0; x < n.x; x++)
            for (int y = 0; y < n.y; y++)
                for (int z = 0; z < n.z; z++)
                {
                    Vector3 lp = local.min + Vector3.Scale(cell, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));

                    GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    chunk.name = name + " Debris";
                    chunk.transform.SetPositionAndRotation(transform.TransformPoint(lp), transform.rotation);
                    chunk.transform.localScale = cubeChunkSize > 0f
                        ? Vector3.one * cubeChunkSize * Random.Range(0.75f, 1f)                  // cubes
                        : Vector3.Scale(cell, transform.lossyScale) * Random.Range(0.8f, 1f);
                    if (cubeChunkSize > 0f) chunk.transform.rotation = transform.rotation * Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 90f), Random.Range(-15f, 15f));
                    if (mat) chunk.GetComponent<Renderer>().sharedMaterial = mat;
                    if (playerCols != null)   // the player walks through them
                        foreach (Collider pc in playerCols) if (pc) Physics.IgnoreCollision(chunk.GetComponent<Collider>(), pc);

                    Rigidbody rb = chunk.AddComponent<Rigidbody>();
                    rb.mass = 2f;
                    Push(rb, from);
                    debris.Add(chunk);
                }
    }

    // The chunks' material: the wall's own, or a copy of it with Chunk Texture swapped in (made once).
    private Material chunkMat;
    private Texture chunkMatTexture;
    private Vector2 chunkMatTiling;

    Material ChunkMaterial(Material wallMat)
    {
        if (!chunkTexture) return wallMat;
        if (chunkMat && chunkMatTexture == chunkTexture && chunkMatTiling == chunkTextureTiling) return chunkMat;

        if (wallMat) chunkMat = new Material(wallMat);
        else
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            chunkMat = new Material(sh);
        }
        chunkMat.name = name + " Chunks";
        foreach (string prop in new[] { "_BaseMap", "_MainTex" })
            if (chunkMat.HasProperty(prop))
            {
                chunkMat.SetTexture(prop, chunkTexture);
                chunkMat.SetTextureScale(prop, chunkTextureTiling);
                chunkMat.SetTextureOffset(prop, Vector2.zero);
            }
        chunkMatTexture = chunkTexture;
        chunkMatTiling = chunkTextureTiling;
        return chunkMat;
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