using System.Text;
using UnityEngine;
using UnityEngine.AI;

// Drop this on any empty GameObject. It checks every NavMeshAgent in the scene
// (zombies, the big guy, anything else) and logs why one can't move.
// Click a log line in the Console to highlight the object it's about.
public class NavMeshDiagnostics : MonoBehaviour
{
    [Tooltip("Seconds to wait after Play before the first check (lets other scripts finish their setup).")]
    public float startDelay = 1f;
    [Tooltip("Repeat the check every this many seconds. 0 = check once.")]
    public float repeatEvery = 0f;
    [Tooltip("Also print a line for agents that are fine.")]
    public bool logHealthyAgents = true;
    [Tooltip("If an agent is off the NavMesh, try to move it to the nearest NavMesh point (for its own Agent Type).")]
    public bool tryAutoFix = false;
    [Tooltip("How far to look for a NavMesh point when auto-fixing / measuring (metres).")]
    public float searchRadius = 10f;

    float nextCheck;

    void Start() => nextCheck = Time.time + startDelay;

    void Update()
    {
        if (Time.time < nextCheck) return;
        nextCheck = repeatEvery > 0f ? Time.time + repeatEvery : float.MaxValue;
        Run();
    }

    [ContextMenu("Run Check Now")]
    public void Run()
    {
        // 1. is there any NavMesh at all?
        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        if (tri.vertices == null || tri.vertices.Length == 0)
        {
            Debug.LogError("[NavMeshDiagnostics] NO NavMesh exists in the scene. Select your NavMeshSurface and click Bake " +
                           "(and check its Use Geometry / Collect Objects settings so the floors are included).", this);
        }
        else
        {
            Debug.Log($"[NavMeshDiagnostics] NavMesh found ({tri.vertices.Length} vertices, {tri.indices.Length / 3} triangles).", this);
        }

        // 2. check every agent
        NavMeshAgent[] agents = FindObjectsByType<NavMeshAgent>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int bad = 0;
        foreach (NavMeshAgent a in agents)
            if (!CheckAgent(a)) bad++;

        Debug.Log($"[NavMeshDiagnostics] Checked {agents.Length} agents: {agents.Length - bad} OK, {bad} with problems.", this);
    }

    bool CheckAgent(NavMeshAgent a)
    {
        var problems = new StringBuilder();
        string type = NavMesh.GetSettingsNameFromID(a.agentTypeID);
        string kind = a.GetComponent<CreatureAI>() ? "CreatureAI" : a.GetComponent<ZombieAI>() ? "ZombieAI" : "other";

        if (!a.gameObject.activeInHierarchy) problems.Append("\n  - GameObject is inactive.");
        if (!a.enabled) problems.Append("\n  - NavMeshAgent component is disabled.");

        if (a.isActiveAndEnabled && !a.isOnNavMesh)
        {
            problems.Append("\n  - NOT on a NavMesh (this freezes the AI).");

            // is there a NavMesh near it for ITS agent type?
            var filter = new NavMeshQueryFilter { agentTypeID = a.agentTypeID, areaMask = NavMesh.AllAreas };
            if (NavMesh.SamplePosition(a.transform.position, out NavMeshHit hit, searchRadius, filter))
            {
                float d = Vector3.Distance(a.transform.position, hit.position);
                problems.Append($"\n  - Nearest NavMesh for Agent Type '{type}' is {d:F1} m away. Move it onto the blue area" +
                                (d > 3f ? " (the AI scripts only snap to the mesh within 2-3 m)." : "."));
                if (tryAutoFix && a.Warp(hit.position))
                    problems.Append($"\n  - AUTO-FIX: warped to {hit.position}.");
            }
            else
            {
                problems.Append($"\n  - No NavMesh for Agent Type '{type}' within {searchRadius} m. " +
                                "Bake a surface for that Agent Type (Window > AI > Navigation), and check the agent's radius/height fit your corridors.");
            }
        }

        if (a.isActiveAndEnabled && a.isOnNavMesh)
        {
            if (a.speed <= 0.001f) problems.Append("\n  - Agent speed is 0 (the AI scripts set it when they move, so check their speed fields).");
            if (a.acceleration <= 0.001f) problems.Append("\n  - Agent acceleration is 0.");
            if (a.isStopped && !a.hasPath) { /* normal when idle */ }
        }

        bool ok = problems.Length == 0;
        if (!ok)
        {
            Debug.LogError($"[NavMeshDiagnostics] {a.name} ({kind}, Agent Type '{type}') has problems:{problems}", a);
        }
        else if (logHealthyAgents)
        {
            Debug.Log($"[NavMeshDiagnostics] {a.name} ({kind}, Agent Type '{type}') OK: onNavMesh={a.isOnNavMesh} " +
                      $"speed={a.speed:F2} hasPath={a.hasPath} status={a.pathStatus}", a);
        }
        return ok;
    }
}