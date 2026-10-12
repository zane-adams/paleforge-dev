using UnityEngine;

// A door on the map. Locked doors show red once the player has seen them. See MapRoom for how the map works.
public class MapDoor : MonoBehaviour
{
    [Tooltip("Locked doors show red on the map once the player has seen them.")]
    public bool locked = true;
    [Tooltip("How wide it's drawn on the map (metres).")]
    public float width = 1.2f;
    [Tooltip("The door's width runs along its local X axis. Tick this if it's drawn the wrong way round on the map.")]
    public bool widthAlongZ = false;
    [Tooltip("The player has seen it when they're this close and nothing's in the way.")]
    public float discoverDistance = 3.5f;
    [Tooltip("Show it on the map from the start.")]
    public bool startDiscovered = false;

    public bool Discovered { get; private set; }
    private bool shaped;
    private Vector3 shapeCentre, shapeAlong;

    // Used by Door: draws it at this spot, along this direction, this wide (e.g. both halves of a double door).
    public void SetShape(Vector3 centre, Vector3 along, float w)
    {
        shaped = true;
        shapeCentre = centre;
        along.y = 0f;
        shapeAlong = along.sqrMagnitude > 0.0001f ? along.normalized : Vector3.right;
        width = w;
    }

    void OnEnable() => MapSystem.Register(this);
    void OnDisable() => MapSystem.Unregister(this);
    void Start() { if (startDiscovered) Discovered = true; }

    // Call these from your own door / key scripts.
    public void Discover() => Discovered = true;
    public void SetLocked(bool isLocked) { locked = isLocked; Discovered = true; }

    public Vector3 Centre
    {
        get
        {
            if (shaped) return shapeCentre;
            Renderer r = GetComponentInChildren<Renderer>();
            return r ? r.bounds.center : transform.position + Vector3.up;
        }
    }

    // Direction the door's width runs along (flat).
    public Vector3 Along
    {
        get
        {
            if (shaped) return shapeAlong;
            Vector3 v = widthAlongZ ? transform.forward : transform.right;
            v.y = 0f;
            return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.right;
        }
    }
}
