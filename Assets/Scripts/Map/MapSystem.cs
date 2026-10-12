using System;
using System.Collections.Generic;
using UnityEngine;

// Keeps track of where the player is, which rooms they've been in, which doors they've seen and which maps they have.
public static class MapSystem
{
    public static readonly List<MapRoom> Rooms = new List<MapRoom>();
    public static readonly List<MapDoor> Doors = new List<MapDoor>();
    static readonly HashSet<string> explored = new HashSet<string>();
    static readonly HashSet<string> maps = new HashSet<string>();

    public static MapRoom CurrentRoom { get; private set; }
    public static MapRoom LastRoom { get; private set; }
    public static Transform Player { get; private set; }
    public static event Action<MapRoom> EnteredRoom;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        Rooms.Clear(); Doors.Clear(); explored.Clear(); maps.Clear();
        CurrentRoom = LastRoom = null; Player = null; EnteredRoom = null; watcher = null;
    }

    public static void Register(MapRoom r) { if (!Rooms.Contains(r)) Rooms.Add(r); EnsureWatcher(); }
    public static void Unregister(MapRoom r) => Rooms.Remove(r);
    public static void Register(MapDoor d) { if (!Doors.Contains(d)) Doors.Add(d); EnsureWatcher(); }
    public static void Unregister(MapDoor d) => Doors.Remove(d);

    public static bool IsExplored(MapRoom r) => r && explored.Contains(r.Id);
    public static void SetExplored(MapRoom r) { if (r) explored.Add(r.Id); }
    public static bool HasMap(string area) => maps.Contains(area ?? "");
    public static void AddMap(string area) => maps.Add(area ?? "");

    // The room a point is in (or the closest one within 'margin' metres).
    public static MapRoom RoomAt(Vector3 world, float margin = 0f)
    {
        if (CurrentRoom && CurrentRoom.isActiveAndEnabled && CurrentRoom.Contains(world, margin)) return CurrentRoom;
        foreach (MapRoom r in Rooms) if (r && r.Contains(world)) return r;
        if (margin > 0f) foreach (MapRoom r in Rooms) if (r && r.Contains(world, margin)) return r;
        return null;
    }

    // ---- runs in the background while playing ----
    static Watcher watcher;

    static void EnsureWatcher()
    {
        if (watcher || !Application.isPlaying) return;
        var go = new GameObject("Map System");
        go.hideFlags = HideFlags.HideInHierarchy;
        UnityEngine.Object.DontDestroyOnLoad(go);
        watcher = go.AddComponent<Watcher>();
    }

    class Watcher : MonoBehaviour
    {
        private float doorTimer;
        private readonly RaycastHit[] hits = new RaycastHit[8];

        void Update()
        {
            if (!Player)
            {
                GameObject p = GameObject.FindGameObjectWithTag("Player");
                if (!p) return;
                Player = p.transform;
            }

            // which room is the player in?
            MapRoom room = RoomAt(Player.position + Vector3.up * 0.5f);
            if (room != CurrentRoom)
            {
                CurrentRoom = room;
                if (room)
                {
                    LastRoom = room;
                    bool first = !IsExplored(room);
                    SetExplored(room);
                    if (first) EnteredRoom?.Invoke(room);
                }
            }

            // doors the player can see
            doorTimer -= Time.deltaTime;
            if (doorTimer > 0f) return;
            doorTimer = 0.25f;
            Camera cam = Camera.main;
            Vector3 eye = cam ? cam.transform.position : Player.position + Vector3.up * 1.6f;
            foreach (MapDoor d in Doors)
            {
                if (!d || d.Discovered) continue;
                Vector3 c = d.Centre;
                Vector3 to = c - eye;
                float dist = to.magnitude;
                if (dist > d.discoverDistance) continue;
                if (Visible(eye, to / dist, dist, d.transform)) d.Discover();
            }
        }

        bool Visible(Vector3 from, Vector3 dir, float dist, Transform target)
        {
            int n = Physics.RaycastNonAlloc(from, dir, hits, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Transform t = hits[i].collider.transform;
                if (t.IsChildOf(target) || target.IsChildOf(t)) continue;
                if (Player && t.IsChildOf(Player)) continue;
                if (hits[i].distance < dist - 0.3f) return false;
            }
            return true;
        }
    }
}
