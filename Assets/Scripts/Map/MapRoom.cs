using System;
using System.Collections.Generic;
using UnityEngine;

// ---------------------------------------------------------------------------------------------
// The map. Easiest setup: make a parent object with one child per room (plain objects or cubes
// sized to each room's floor, they don't need to render), and put a MapLayout on the parent.
// Every child becomes a room, named after the child. Or put a MapRoom on each room yourself.
//   MapDoor  on doors you want on the map (locked doors show red once the player has seen them).
//   Map item an Item Pickup with Kind = Map. Before you have it, only rooms you've been in show.
// Rooms you've walked into are blue. With the map, the rest show see-through.
// The map's "up" is world +Z. If it comes out the wrong way round, set Map Turn (on the MapLayout) to 90, 180 or 270.
// ---------------------------------------------------------------------------------------------
public class MapRoom : MonoBehaviour
{
    [Serializable]
    public struct Box
    {
        public Vector3 center;
        public Vector3 size;
    }

    public string roomName = "Room";
    [Tooltip("Rooms with the same area name show on the same map (e.g. Patient Wing, Basement).")]
    public string area = "Patient Wing";
    [Tooltip("0 = ground floor, -1 = basement, 1 = upstairs. The map shows one floor at a time.")]
    public int floor = 0;
    [Tooltip("How tall the room is above its floor (metres). You count as in the room anywhere in that space.")]
    public float height = 4f;
    [Tooltip("The room's shape, in this object's local space. Leave empty to fit it to this object " +
             "(its mesh, collider, or just its scale). Add more boxes for L-shaped rooms.")]
    public List<Box> boxes = new List<Box>();
    [Tooltip("Show the name on the map.")]
    public bool showName = true;
    [Tooltip("Turns the whole map of this area (degrees). 180 if north shows at the bottom and west on the right.")]
    public float mapTurn = 0f;

    public string Id
    {
        get
        {
            Vector3 p = transform.position;
            return area + "/" + floor + "/" + roomName + "/" + Mathf.RoundToInt(p.x) + "," + Mathf.RoundToInt(p.z);
        }
    }
    public bool Explored => MapSystem.IsExplored(this);

    void OnEnable() => MapSystem.Register(this);
    void OnDisable() => MapSystem.Unregister(this);

    void Awake()
    {
        if (boxes.Count == 0) FitToObject();
    }

    // Size from the object's mesh (even if it isn't rendered), else its box collider, else a 1x1x1 cube scaled by the object.
    [ContextMenu("Fit To Object")]
    public void FitToObject()
    {
        Bounds b = ModelUtil.LocalBounds(transform, transform);
        if (b.size.x * b.size.z < 0.0001f)
        {
            BoxCollider col = GetComponent<BoxCollider>();
            b = col ? new Bounds(col.center, col.size) : new Bounds(Vector3.zero, Vector3.one);
        }
        boxes.Clear();
        boxes.Add(new Box { center = b.center, size = b.size });
    }

    // Is this world point inside the room (from just under its floor up to 'height' above it)?
    public bool Contains(Vector3 world, float margin = 0f)
    {
        Vector3 p = transform.InverseTransformPoint(world);
        Vector3 s = transform.lossyScale;
        float mx = margin / Mathf.Max(0.0001f, Mathf.Abs(s.x));
        float mz = margin / Mathf.Max(0.0001f, Mathf.Abs(s.z));
        foreach (Box b in boxes)
        {
            if (Mathf.Abs(p.x - b.center.x) > b.size.x * 0.5f + mx) continue;
            if (Mathf.Abs(p.z - b.center.z) > b.size.z * 0.5f + mz) continue;
            // height is checked in metres, so a thin floor-sized object still makes a full room
            float y0 = transform.TransformPoint(b.center - Vector3.up * b.size.y * 0.5f).y;
            float y1 = transform.TransformPoint(b.center + Vector3.up * b.size.y * 0.5f).y;
            float bottom = Mathf.Min(y0, y1), top = Mathf.Max(y0, y1);
            if (world.y >= bottom - 1f && world.y <= top + height) return true;
        }
        return false;
    }

    // Each box as a flat rectangle on the map: centre (x, z), size, and turn (degrees).
    public void Rects(List<Vector4> centreSize, List<float> angles)
    {
        foreach (Box b in boxes)
        {
            Vector3 c = transform.TransformPoint(b.center);
            Vector3 right = transform.TransformVector(new Vector3(b.size.x, 0f, 0f));
            Vector3 fwd = transform.TransformVector(new Vector3(0f, 0f, b.size.z));
            float w = new Vector2(right.x, right.z).magnitude;
            float h = new Vector2(fwd.x, fwd.z).magnitude;
            float angle = Mathf.Atan2(right.z, right.x) * Mathf.Rad2Deg;
            centreSize.Add(new Vector4(c.x, c.z, w, h));
            angles.Add(angle);
        }
    }

    void OnDrawGizmos()
    {
        if (boxes.Count == 0) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        bool here = Application.isPlaying && MapSystem.CurrentRoom == this;
        Gizmos.color = here ? new Color(0.3f, 0.6f, 1f, 0.9f) : new Color(0.3f, 1f, 0.5f, 0.6f);
        foreach (Box b in boxes) Gizmos.DrawWireCube(b.center, b.size);
    }
}
