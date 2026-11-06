using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A pillar in the boss room. Put this on each pillar (it needs a collider).
// Phase 1: he walks around it, and his tentacles bend around it.
// Phase 2: the rolling ball smashes straight through it, which slows him down a bit.
// Uses BreakableWall for the break (added automatically), so you can set chunks, texture and sound there.
[RequireComponent(typeof(BreakableWall))]
public class BossPillar : MonoBehaviour
{
    public static readonly List<BossPillar> All = new List<BossPillar>();

    [Tooltip("How long the ball is slowed down after smashing through.")]
    public float slowTime = 0.8f;
    [Tooltip("Size of the cubes it breaks into (metres).")]
    public float chunkSize = 0.45f;
    [Tooltip("Can the broken pieces bump into the player?")]
    public bool chunksHitPlayer = false;
    [Tooltip("How much speed the ball keeps right after smashing through (0.4 = drops to 40%).")]
    [Range(0f, 1f)] public float slowTo = 0.4f;

    public Collider Col { get; private set; }
    public bool IsBroken => wall && wall.IsBroken;

    private BreakableWall wall;
    private NavMeshObstacle obstacle;

    void Reset()
    {
        BreakableWall w = GetComponent<BreakableWall>();
        if (w) w.kind = BreakableWall.Kind.Crate;   // solid, only smashed on purpose
    }

    void Awake()
    {
        wall = GetComponent<BreakableWall>();
        if (wall)
        {
            wall.cubeChunkSize = chunkSize;
            wall.chunksHitPlayer = chunksHitPlayer;
        }
        obstacle = GetComponent<NavMeshObstacle>();
        Col = GetComponentInChildren<Collider>();
        if (!Col) Debug.LogWarning($"BossPillar '{name}' has no collider.", this);

        // the nav blocker matches the pillar, whatever its collider shape
        if (obstacle && Col)
        {
            obstacle.shape = NavMeshObstacleShape.Box;
            Bounds b = Col.bounds;
            obstacle.center = transform.InverseTransformPoint(b.center);
            Vector3 s = transform.lossyScale;
            obstacle.size = new Vector3(b.size.x / Mathf.Max(0.0001f, Mathf.Abs(s.x)), b.size.y / Mathf.Max(0.0001f, Mathf.Abs(s.y)), b.size.z / Mathf.Max(0.0001f, Mathf.Abs(s.z)));
            obstacle.carving = true;
        }
    }

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    // Phase 2: the ball's path goes right through, so it can hit the pillars.
    public void SetBlocksPath(bool on)
    {
        if (obstacle && !IsBroken) obstacle.enabled = on;
    }

    public void Smash(Vector3 from)
    {
        if (!IsBroken && wall) wall.Break(from);
    }

    public Vector3 ClosestPoint(Vector3 p)
    {
        if (!Col || !Col.enabled) return transform.position;
        if (Col is MeshCollider mc && !mc.convex) return Col.bounds.ClosestPoint(p);
        return Col.ClosestPoint(p);
    }
}
