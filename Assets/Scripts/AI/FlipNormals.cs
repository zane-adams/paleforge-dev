using System.Collections.Generic;
using UnityEngine;

// Fixes a model whose normals point inward (it looks fine but lights in front of it, like the
// flashlight, don't light it up). Put this on the model's root, e.g. the Enforcer.
// When the game starts it makes a copy of each mesh with the normals turned around.
// Needs Read/Write ticked in the model's import settings (Model tab).
// The real fix is in Blender: select the mesh, Ctrl+A > Scale, then Mesh > Normals > Recalculate Outside,
// and export again. Then you can remove this.
public class FlipNormals : MonoBehaviour
{
    [Tooltip("Turn this off to compare with the original lighting.")]
    public bool flip = true;

    // one flipped copy per original mesh, shared by every model that uses it
    private static readonly Dictionary<Mesh, Mesh> flipped = new Dictionary<Mesh, Mesh>();
    private class Swap { public Component target; public Mesh original; }
    private readonly List<Swap> changed = new List<Swap>();

    void Awake()
    {
        if (flip) Apply();
    }

    void OnValidate()
    {
        if (!Application.isPlaying || changed == null) return;
        if (flip && changed.Count == 0) Apply();
        else if (!flip && changed.Count > 0) Restore();
    }

    void Apply()
    {
        foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!smr.sharedMesh) continue;
            changed.Add(new Swap { target = smr, original = smr.sharedMesh });
            smr.sharedMesh = Flipped(smr.sharedMesh);
        }
        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            changed.Add(new Swap { target = mf, original = mf.sharedMesh });
            mf.sharedMesh = Flipped(mf.sharedMesh);
        }
    }

    void Restore()
    {
        foreach (Swap s in changed)
        {
            if (s.target is SkinnedMeshRenderer smr) smr.sharedMesh = s.original;
            else if (s.target is MeshFilter mf) mf.sharedMesh = s.original;
        }
        changed.Clear();
    }

    static Mesh Flipped(Mesh source)
    {
        if (flipped.TryGetValue(source, out Mesh m) && m) return m;
        if (!source.isReadable)
        {
            Debug.LogWarning($"FlipNormals: can't change '{source.name}'. Select its model file, tick Read/Write in the Model tab of the import settings, and press Apply.");
            return source;
        }
        m = Instantiate(source);
        m.name = source.name + " (Flipped Normals)";

        Vector3[] normals = m.normals;
        for (int i = 0; i < normals.Length; i++) normals[i] = -normals[i];
        m.normals = normals;

        Vector4[] tangents = m.tangents;
        for (int i = 0; i < tangents.Length; i++)
            tangents[i] = new Vector4(-tangents[i].x, -tangents[i].y, -tangents[i].z, tangents[i].w);
        if (tangents.Length > 0) m.tangents = tangents;

        flipped[source] = m;
        return m;
    }
}
