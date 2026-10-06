using UnityEditor;
using UnityEngine;

// Tools > Fit Object To Target
// Scales, rotates and moves an object (e.g. a door model) so it exactly fills another object
// (e.g. a scaled Cube you've placed in the doorway as a placeholder).
// Works with any model, whatever its import scale. Undo with Ctrl+Z.
public class FitToTarget : EditorWindow
{
    public Transform objectToFit;
    public Transform target;

    public bool matchRotation = true;
    [Tooltip("Keep the object's proportions (no stretching). It's sized by its height and centred in the space.")]
    public bool keepProportions = false;
    public bool fitWidth = true, fitHeight = true, fitDepth = true;
    [Tooltip("Sit the object's bottom on the target's bottom instead of centring it (handy for doors).")]
    public bool alignBottom = true;
    [Tooltip("Turn off the target's renderer afterwards (keeps the object, just hides it).")]
    public bool hideTarget = false;

    [MenuItem("Tools/Fit Object To Target")]
    static void Open()
    {
        var w = GetWindow<FitToTarget>("Fit To Target");
        w.minSize = new Vector2(300f, 260f);
        w.FromSelection();
    }

    // Two objects selected: the one clicked last is the target, the other is fitted.
    void FromSelection()
    {
        Transform[] sel = Selection.transforms;
        if (sel.Length != 2) return;
        target = Selection.activeTransform;
        objectToFit = sel[0] == target ? sel[1] : sel[0];
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox("Select your door, then Ctrl+click the object it should fill (last clicked = target), " +
                                "and press 'Use Selection'. Or drag them into the fields.", MessageType.Info);
        if (GUILayout.Button("Use Selection")) FromSelection();

        objectToFit = (Transform)EditorGUILayout.ObjectField("Object To Fit (door)", objectToFit, typeof(Transform), true);
        target = (Transform)EditorGUILayout.ObjectField("Target (space to fill)", target, typeof(Transform), true);

        EditorGUILayout.Space();
        matchRotation = EditorGUILayout.Toggle("Match Rotation", matchRotation);
        keepProportions = EditorGUILayout.Toggle(new GUIContent("Keep Proportions", "No stretching: sized by height and centred."), keepProportions);
        using (new EditorGUI.DisabledScope(keepProportions))
        {
            EditorGUILayout.BeginHorizontal();
            fitWidth = EditorGUILayout.ToggleLeft("Width (X)", fitWidth, GUILayout.Width(90));
            fitHeight = EditorGUILayout.ToggleLeft("Height (Y)", fitHeight, GUILayout.Width(90));
            fitDepth = EditorGUILayout.ToggleLeft("Depth (Z)", fitDepth, GUILayout.Width(90));
            EditorGUILayout.EndHorizontal();
        }
        alignBottom = EditorGUILayout.Toggle("Align Bottoms", alignBottom);
        hideTarget = EditorGUILayout.Toggle("Hide Target After", hideTarget);

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(!objectToFit || !target || objectToFit == target))
        {
            if (GUILayout.Button("Fit", GUILayout.Height(30))) Fit();
        }
    }

    void Fit()
    {
        if (!BoundsIn(target, target.rotation, out Bounds tgt, true))
        {
            EditorUtility.DisplayDialog("Fit To Target", $"'{target.name}' has no meshes to measure.", "OK");
            return;
        }
        if (!BoundsIn(objectToFit, target.rotation, out _, false))
        {
            EditorUtility.DisplayDialog("Fit To Target", $"'{objectToFit.name}' has no meshes to measure.", "OK");
            return;
        }

        Undo.RecordObject(objectToFit, "Fit Object To Target");

        // Turn it to face the same way as the target, using whichever of the model's own axes
        // currently point up and forward (Blender models often have Z as up, which is fine).
        if (matchRotation)
        {
            Vector3 up = ClosestAxis(objectToFit, Vector3.up, null);
            Vector3 fwd = ClosestAxis(objectToFit, target.forward, up);
            Quaternion frame = Quaternion.LookRotation(fwd, up);
            Quaternion want = Quaternion.LookRotation(target.forward, target.up);
            objectToFit.rotation = want * Quaternion.Inverse(frame) * objectToFit.rotation;
        }

        // sizes measured along the TARGET's axes (right = width, up = height, forward = depth)
        BoundsIn(objectToFit, target.rotation, out Bounds obj, false);
        Vector3 have = obj.size, need = tgt.size;
        Vector3 ratio = new Vector3(
            need.x / Mathf.Max(have.x, 0.0001f),
            need.y / Mathf.Max(have.y, 0.0001f),
            need.z / Mathf.Max(have.z, 0.0001f));

        if (keepProportions) ratio = Vector3.one * ratio.y;
        else
        {
            if (!fitWidth) ratio.x = 1f;
            if (!fitHeight) ratio.y = 1f;
            if (!fitDepth) ratio.z = 1f;
        }

        // apply each ratio to whichever of the object's own axes lines up with that target axis
        Vector3 scale = objectToFit.localScale;
        Vector3[] tAxes = { target.right, target.up, target.forward };
        bool[] used = new bool[3];
        for (int i = 0; i < 3; i++)
        {
            int k = -1; float best = -1f;
            for (int a = 0; a < 3; a++)
            {
                if (used[a]) continue;
                float d = Mathf.Abs(Vector3.Dot(Axis(objectToFit, a), tAxes[i]));
                if (d > best) { best = d; k = a; }
            }
            used[k] = true;
            scale[k] *= ratio[i];
        }
        objectToFit.localScale = scale;

        // move it so it sits in the target (centred, or bottoms lined up)
        BoundsIn(objectToFit, target.rotation, out obj, false);
        Vector3 objPoint = alignBottom ? new Vector3(obj.center.x, obj.min.y, obj.center.z) : obj.center;
        Vector3 tgtPoint = alignBottom ? new Vector3(tgt.center.x, tgt.min.y, tgt.center.z) : tgt.center;
        objectToFit.position += target.rotation * (tgtPoint - objPoint);

        if (hideTarget)
            foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
            {
                Undo.RecordObject(r, "Hide Target");
                r.enabled = false;
            }

        EditorUtility.SetDirty(objectToFit);
        Debug.Log($"Fitted '{objectToFit.name}' to '{target.name}': scale {scale}.", objectToFit);
    }

    static Vector3 Axis(Transform t, int i) => i == 0 ? t.right : i == 1 ? t.up : t.forward;

    // The object's own axis (+/- right, up or forward) that points closest to 'dir',
    // optionally skipping one that's parallel to 'exclude'.
    static Vector3 ClosestAxis(Transform t, Vector3 dir, Vector3? exclude)
    {
        Vector3 best = t.forward; float bestDot = -2f;
        for (int i = 0; i < 3; i++)
        {
            Vector3 a = Axis(t, i);
            if (exclude.HasValue && Mathf.Abs(Vector3.Dot(a, exclude.Value)) > 0.7f) continue;
            float d = Vector3.Dot(a, dir);
            if (d > bestDot) { bestDot = d; best = a; }
            if (-d > bestDot) { bestDot = -d; best = -a; }
        }
        return best;
    }

    // Combined mesh bounds of a transform and its children, measured in world units along
    // the axes of 'frame' (a rotation), with positions relative to the world origin.
    static bool BoundsIn(Transform root, Quaternion frame, out Bounds bounds, bool _)
    {
        bounds = default;
        bool any = false;
        Quaternion inv = Quaternion.Inverse(frame);

        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf) mesh = mf.sharedMesh;
            }
            if (!mesh) continue;

            Bounds b = mesh.bounds;
            Matrix4x4 m = r.transform.localToWorldMatrix;
            Vector3 c = b.center, e = b.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                Vector3 p = inv * m.MultiplyPoint3x4(corner);
                if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                else bounds.Encapsulate(p);
            }
        }
        return any;
    }

    static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
}
