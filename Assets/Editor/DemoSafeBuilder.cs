using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools > Safe > Create Demo Safe
// Builds a working test safe out of cubes in front of the Scene view camera: hollow body, swinging door
// with a handle and status light, a Keypad (code 1234) and a test item inside to pick up.
// Undo (Ctrl+Z) removes it. Swap the cubes for real models later; the scripts stay the same.
public static class DemoSafeBuilder
{
    const float W = 0.8f, H = 0.8f, D = 0.6f, T = 0.04f; // width, height, depth, wall thickness

    [MenuItem("Tools/Safe/Create Demo Safe")]
    static void Create()
    {
        // put it on the ground in front of the Scene view, facing the camera
        Vector3 pos = Vector3.zero;
        Quaternion rot = Quaternion.identity;
        SceneView sv = SceneView.lastActiveSceneView;
        if (sv)
        {
            pos = sv.pivot;
            if (Physics.Raycast(pos + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f)) pos = hit.point;
            Vector3 toCam = sv.camera.transform.position - pos;
            toCam.y = 0f;
            if (toCam.sqrMagnitude > 0.001f) rot = Quaternion.LookRotation(toCam.normalized);
        }

        GameObject root = new GameObject("Demo Safe");
        root.transform.SetPositionAndRotation(pos, rot);

        Material steel = Mat(new Color(0.32f, 0.34f, 0.33f));
        Material dark = Mat(new Color(0.12f, 0.12f, 0.12f));
        Material brass = Mat(new Color(0.7f, 0.58f, 0.3f));
        Material red = Mat(new Color(0.75f, 0.1f, 0.08f));

        // hollow body: bottom, top, sides, back
        Box("Bottom", root.transform, new Vector3(0f, T / 2f, 0f), new Vector3(W, T, D), steel);
        Box("Top", root.transform, new Vector3(0f, H - T / 2f, 0f), new Vector3(W, T, D), steel);
        Box("Left Wall", root.transform, new Vector3(-W / 2f + T / 2f, H / 2f, 0f), new Vector3(T, H, D), steel);
        Box("Right Wall", root.transform, new Vector3(W / 2f - T / 2f, H / 2f, 0f), new Vector3(T, H, D), steel);
        Box("Back Wall", root.transform, new Vector3(0f, H / 2f, -D / 2f + T / 2f), new Vector3(W, H, T), steel);
        Box("Inside", root.transform, new Vector3(0f, H / 2f, -D / 2f + T + 0.002f), new Vector3(W - 2 * T, H - 2 * T, 0.002f), dark);

        // the door (swings) with a handle and status light on it
        GameObject door = Box("Safe Door", root.transform, new Vector3(0f, H / 2f, D / 2f + T / 2f), new Vector3(W, H, T), steel);
        GameObject handle = Box("Handle", root.transform, new Vector3(-W * 0.3f, H / 2f, D / 2f + T + 0.025f), new Vector3(0.05f, 0.16f, 0.05f), brass);
        handle.transform.SetParent(door.transform, true);
        GameObject dial = Box("Keypad Panel", root.transform, new Vector3(0.05f, H * 0.6f, D / 2f + T + 0.006f), new Vector3(0.16f, 0.2f, 0.012f), dark);
        dial.transform.SetParent(door.transform, true);
        GameObject led = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        led.name = "Status LED";
        Object.DestroyImmediate(led.GetComponent<Collider>());
        led.transform.SetParent(root.transform, false);
        led.transform.localPosition = new Vector3(0.05f, H * 0.6f + 0.13f, D / 2f + T + 0.012f);
        led.transform.localScale = Vector3.one * 0.025f;
        led.GetComponent<Renderer>().sharedMaterial = red;
        led.transform.SetParent(door.transform, true);

        // a test item inside
        GameObject item = Box("Demo Item (Key)", root.transform, new Vector3(0f, T + 0.04f, 0.02f), new Vector3(0.18f, 0.08f, 0.12f), brass);
        ItemPickup pickup = item.AddComponent<ItemPickup>();
        pickup.itemName = "Safe Key";
        pickup.description = "A small brass key, cold to the touch. It was locked away for a reason.";
        pickup.kind = InventoryItem.Kind.Item;

        // the scripts
        Safe safe = root.AddComponent<Safe>();
        safe.safeDoor = door.transform;
        safe.hingeSide = Safe.HingeSide.Left;
        safe.swingOutward = true;

        Keypad keypad = root.AddComponent<Keypad>();
        keypad.code = "1234";
        keypad.title = "SAFE";
        keypad.promptMessage = "Use Safe";
        keypad.statusLed = led.GetComponent<Renderer>();

        Undo.RegisterCreatedObjectUndo(root, "Create Demo Safe");
        Selection.activeGameObject = root;
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("Demo Safe created (code 1234). Walk up to it in Play mode and press E.", root);
    }

    static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = localPos;
        g.transform.localScale = size;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        return g;
    }

    static Material Mat(Color c)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        if (!s) s = Shader.Find("Standard");
        Material m = new Material(s);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        return m;
    }
}
