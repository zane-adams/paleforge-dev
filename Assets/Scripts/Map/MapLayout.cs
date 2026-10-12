using UnityEngine;

// Put this on the parent of your floorplan: one child object per room, sized to the room's floor.
// When the game starts every child becomes a map room named after the child (e.g. "Guard Station"),
// and the layout objects are hidden and made non-solid so they don't get in the way.
// For a second floor or the basement, make another parent with its own MapLayout.
public class MapLayout : MonoBehaviour
{
    [Tooltip("The map these rooms belong to. A Map pickup with the same Map Area reveals them.")]
    public string area = "Patient Wing";
    [Tooltip("0 = ground floor, -1 = basement, 1 = upstairs.")]
    public int floor = 0;
    [Tooltip("How tall each room is above its floor (metres).")]
    public float roomHeight = 4f;
    [Tooltip("Turns the map (degrees). 180 flips it so north/south and east/west swap. Try 90 or 270 if it's sideways.")]
    public float mapTurn = 0f;
    [Tooltip("Hide the layout objects and switch off their colliders when the game starts.")]
    public bool hideInGame = true;

    void Awake()
    {
        foreach (Transform child in transform)
        {
            if (child.GetComponent<MapLayout>()) continue;   // a nested layout handles its own rooms
            MapRoom room = child.GetComponent<MapRoom>();
            if (!room)
            {
                room = child.gameObject.AddComponent<MapRoom>();
                room.roomName = CleanName(child.name);
                room.area = area;
                room.floor = floor;
                room.height = roomHeight;
            }
            room.mapTurn = mapTurn;
            if (hideInGame)
            {
                foreach (Renderer r in child.GetComponentsInChildren<Renderer>()) r.enabled = false;
                foreach (Collider c in child.GetComponentsInChildren<Collider>()) c.enabled = false;
            }
        }
    }

    // "Cell (3)" -> "Cell", "Guard_Station" -> "Guard Station"
    static string CleanName(string n)
    {
        int bracket = n.IndexOf(" (");
        if (bracket > 0) n = n.Substring(0, bracket);
        return n.Replace('_', ' ').Trim();
    }

    // Shows the room outlines in the Scene view before you press Play.
    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.5f);
        foreach (Transform child in transform)
        {
            if (child.GetComponent<MapRoom>() || child.GetComponent<MapLayout>()) continue;
            Gizmos.matrix = child.localToWorldMatrix;
            MeshFilter mf = child.GetComponent<MeshFilter>();
            Bounds b = mf && mf.sharedMesh ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one);
            Gizmos.DrawWireCube(b.center, b.size);
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}
