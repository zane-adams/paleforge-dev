using UnityEngine;

// Keeps a texture (bricks, tiles, planks...) the same size on every wall, however
// big or small the wall is scaled. Also lines the pattern up across walls that touch.
// Put it on any wall or floor that has a MeshFilter (a scaled Cube works great).
// It updates live in the editor when you move or scale the object.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter))]
public class WorldScaleUVs : MonoBehaviour
{
    [Tooltip("How many metres one copy of the texture covers. Bigger = bigger bricks.")]
    public float tileSize = 1f;
    [Tooltip("Slide the pattern if the bricks don't line up where you want.")]
    public Vector2 offset;
    [Tooltip("On: uses world position, so bricks line up across neighbouring walls. " +
             "Off: pattern starts at each wall's own corner.")]
    public bool alignToWorld = true;

    [SerializeField, HideInInspector] private Mesh sourceMesh;
    [SerializeField, HideInInspector] private Mesh generated;
    [SerializeField, HideInInspector] private int ownerId;

    private bool dirty = true;

    void OnEnable() { dirty = true; Rebuild(); }
    void OnValidate() { dirty = true; }

    void Update()
    {
        // Walls don't move during the game, so only watch for changes in the editor.
        if (Application.isPlaying) return;
        if (transform.hasChanged || dirty) Rebuild();
    }

    void Rebuild()
    {
        dirty = false;
        transform.hasChanged = false;

        MeshFilter mf = GetComponent<MeshFilter>();

        // Remember the original mesh (and pick up a new one if you swap it).
        if (mf.sharedMesh != null && mf.sharedMesh != generated) sourceMesh = mf.sharedMesh;
        if (sourceMesh == null) return;

        // A duplicated wall (Ctrl+D) would share our mesh, so give it its own.
        if (generated == null || ownerId != GetInstanceID())
        {
            generated = new Mesh { name = sourceMesh.name + " (World UVs)" };
            ownerId = GetInstanceID();
        }

        generated.Clear();
        generated.vertices = sourceMesh.vertices;
        generated.normals = sourceMesh.normals;
        generated.tangents = sourceMesh.tangents;
        generated.subMeshCount = sourceMesh.subMeshCount;
        for (int s = 0; s < sourceMesh.subMeshCount; s++)
            generated.SetTriangles(sourceMesh.GetTriangles(s), s);
        if (generated.normals == null || generated.normals.Length == 0) generated.RecalculateNormals();

        Vector3[] verts = generated.vertices;
        Vector3[] norms = generated.normals;
        Vector2[] uvs = new Vector2[verts.Length];
        float size = Mathf.Max(0.01f, tileSize);
        Vector3 scale = transform.lossyScale;

        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 p, n;
            if (alignToWorld)
            {
                p = transform.TransformPoint(verts[i]);
                n = transform.TransformDirection(norms[i]);
            }
            else
            {
                p = Vector3.Scale(verts[i], scale);
                n = Vector3.Scale(norms[i], new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z));
            }

            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            Vector2 uv;
            if (ax >= ay && ax >= az) uv = new Vector2(n.x > 0 ? p.z : -p.z, p.y); // side facing X
            else if (az >= ay)        uv = new Vector2(n.z > 0 ? -p.x : p.x, p.y); // side facing Z
            else                      uv = new Vector2(p.x, p.z);                   // top / bottom

            uvs[i] = uv / size + offset;
        }

        generated.uv = uvs;
        generated.RecalculateBounds();
        mf.sharedMesh = generated;
    }
}
