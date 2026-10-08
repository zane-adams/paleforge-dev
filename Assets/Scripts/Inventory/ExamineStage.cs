using UnityEngine;
using UnityEngine.Rendering;

// A tiny hidden photo studio far below the level: a camera, two small lights and a turntable.
// The inventory and the examine screen show an item by putting a copy of it here and
// showing what this camera sees. Created automatically; nothing to set up.
public class ExamineStage : MonoBehaviour
{
    public static ExamineStage Instance
    {
        get
        {
            if (!instance) instance = Create();
            return instance;
        }
    }
    private static ExamineStage instance;

    static readonly Vector3 StagePosition = new Vector3(0f, -5000f, 0f);
    const float ModelSize = 1f;     // items are sized to fit in a 1 m box here
    const float ViewDistance = 2.4f;

    public RenderTexture View { get; private set; }

    private Camera cam;
    private Transform turntable;     // the item spins and tilts on this
    private GameObject current;
    private GameObject currentTemplate;
    private float zoom = 1f;

    static ExamineStage Create()
    {
        var go = new GameObject("Examine Stage");
        DontDestroyOnLoad(go);
        go.transform.position = StagePosition;
        var stage = go.AddComponent<ExamineStage>();
        stage.Build();
        return stage;
    }

    void Build()
    {
        View = new RenderTexture(448, 448, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, name = "Examine View" };
        View.Create();

        turntable = new GameObject("Turntable").transform;
        turntable.SetParent(transform, false);

        var camGo = new GameObject("Examine Camera");
        camGo.transform.SetParent(transform, false);
        camGo.transform.localPosition = new Vector3(0f, 0f, -ViewDistance);
        cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = ChromaKey.KeyColor; // cut out by the UI (see ChromaKey)
        cam.fieldOfView = 30f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 8f;
        cam.targetTexture = View;
        cam.depth = -50f;
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.enabled = false;

        // a warm key light from the upper left and a cool fill from the right, both short-range
        AddLight("Key Light", new Vector3(-1.2f, 1.3f, -1.6f), new Color(1f, 0.93f, 0.82f), 3.2f);
        AddLight("Fill Light", new Vector3(1.5f, -0.3f, -1.2f), new Color(0.6f, 0.68f, 0.85f), 1.3f);
        AddLight("Rim Light", new Vector3(0.3f, 1.2f, 1.6f), new Color(0.9f, 0.9f, 1f), 1.6f);
    }

    void AddLight(string name, Vector3 pos, Color color, float intensity)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = pos;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 5f;
        l.color = color;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        l.renderMode = LightRenderMode.ForcePixel;
    }

    // ---------------- showing an item ----------------

    // Puts an item on the turntable. A new item (or 'resetView') starts at 'startEuler' and normal zoom;
    // showing the same item again keeps it turned the way it was.
    public void Show(GameObject template, Vector3 startEuler, bool resetView = false)
    {
        if (template != currentTemplate || !current)
        {
            Clear();
            currentTemplate = template;
            if (template) current = ModelUtil.Spawn(template, turntable, ModelSize, Quaternion.identity);
            resetView = true;
        }
        if (resetView)
        {
            turntable.localRotation = Quaternion.Euler(startEuler);
            zoom = 1f;
            ApplyZoom();
        }
        cam.enabled = current;
    }

    public void Hide()
    {
        cam.enabled = false;
    }

    public void Clear()
    {
        if (current) Destroy(current);
        current = null;
        currentTemplate = null;
        cam.enabled = false;
    }

    // Turn the item: yaw spins it left/right, pitch tips it toward/away from you (degrees).
    public void Rotate(float yaw, float pitch)
    {
        Quaternion spin = Quaternion.AngleAxis(-yaw, Vector3.up) * Quaternion.AngleAxis(pitch, Vector3.right);
        turntable.localRotation = spin * turntable.localRotation;
    }

    public void Zoom(float amount)
    {
        zoom = Mathf.Clamp(zoom + amount, 0.6f, 1.8f);
        ApplyZoom();
    }

    void ApplyZoom()
    {
        cam.transform.localPosition = new Vector3(0f, 0f, -ViewDistance / zoom);
    }

    // ---------------- icons ----------------

    // Takes a still picture of an item for its inventory slot.
    public Texture RenderIcon(GameObject template, Vector3 euler, int size = 128)
    {
        var rt = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Point, name = template.name + " Icon" };
        rt.Create();

        // stash whatever is on show, take the picture, put it back
        bool wasOn = cam.enabled;
        bool hadCurrent = current;
        if (current) current.SetActive(false);
        Quaternion oldRot = turntable.localRotation;

        GameObject temp = ModelUtil.Spawn(template, turntable, ModelSize, Quaternion.identity);
        turntable.localRotation = Quaternion.Euler(euler);
        cam.transform.localPosition = new Vector3(0f, 0f, -ViewDistance * 0.92f);
        cam.targetTexture = rt;
        RenderNow();
        cam.targetTexture = View;
        DestroyImmediate(temp);

        turntable.localRotation = oldRot;
        if (hadCurrent) current.SetActive(true);
        ApplyZoom();
        cam.enabled = wasOn;
        return rt;
    }

    void RenderNow()
    {
        var request = new RenderPipeline.StandardRequest { destination = cam.targetTexture };
        if (RenderPipeline.SupportsRenderRequest(cam, request))
            RenderPipeline.SubmitRenderRequest(cam, request);
        else
            cam.Render();
    }
}
