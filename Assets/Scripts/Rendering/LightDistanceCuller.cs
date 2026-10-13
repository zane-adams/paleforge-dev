using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Keeps the lighting fast and stops lights shining through walls.
// Every point light with shadows costs 6 shadow renders of the scene (more with zombies nearby), and URP can only
// fit so many in its shadow texture. Past that it silently drops shadows (the "too many shadowed additional
// punctual lights" warning), the dropped lights shine through walls, and the frame rate falls.
// So this keeps only the nearest shadow-casting lights switched on (Max Shadowed Lights) and switches the rest off
// until you get closer. Lights past the shadow distance are always off. Lights without shadows are left alone.
// It runs on its own. To change the settings, add this component to any object in the scene.
// It only switches off lights it switched off itself, so lights you turn on and off from scripts still work.
// Add a "Keep Light On" component to a light to leave it alone.
public class LightDistanceCuller : MonoBehaviour
{
    [Tooltip("How many shadow-casting lights can be on at once (the nearest ones). Point lights use 6 shadow maps each, spot lights 1.")]
    [Range(2, 40)] public int maxShadowedLights = 14;
    [Tooltip("How much closer (metres) a switched-off light must be before it takes the place of one that's on. Stops lights flicking on and off.")]
    public float swapMargin = 2f;
    [Tooltip("Seconds between checks.")]
    public float checkInterval = 0.2f;

    static LightDistanceCuller instance;
    readonly List<Light> lights = new List<Light>();
    readonly HashSet<Light> culled = new HashSet<Light>();
    struct Ranked { public Light light; public float score; }
    readonly List<Ranked> ranked = new List<Ranked>();
    float checkTimer, refreshTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        if (instance || FindFirstObjectByType<LightDistanceCuller>()) return;   // the scene has its own
        var go = new GameObject("Light Distance Culler");
        go.hideFlags = HideFlags.HideInHierarchy;
        DontDestroyOnLoad(go);
        instance = go.AddComponent<LightDistanceCuller>();
    }

    void Awake()
    {
        if (instance && instance != this) { Destroy(this); return; }
        instance = this;
    }

    void OnDisable()
    {
        // give back every light this switched off
        foreach (Light l in culled) if (l) l.enabled = true;
        culled.Clear();
    }

    // The camera the player sees through. Your player camera isn't tagged MainCamera, so Camera.main is empty:
    // use the player's look camera, then Camera.main, then any active camera.
    Camera viewCam;
    Camera ViewCamera()
    {
        if (viewCam && viewCam.isActiveAndEnabled) return viewCam;
        PlayerLook look = FindFirstObjectByType<PlayerLook>();
        viewCam = look && look.cam ? look.cam : Camera.main;
        if (!viewCam)
            foreach (Camera c in Camera.allCameras)
                if (c.isActiveAndEnabled && c.targetTexture == null && (!viewCam || c.depth > viewCam.depth)) viewCam = c;
        return viewCam;
    }

    void Update()
    {
        refreshTimer -= Time.unscaledDeltaTime;
        if (refreshTimer <= 0f)   // pick up lights added or loaded later
        {
            refreshTimer = 2f;
            lights.Clear();
            lights.AddRange(FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
        }

        checkTimer -= Time.unscaledDeltaTime;
        if (checkTimer > 0f) return;
        checkTimer = checkInterval;

        Camera cam = ViewCamera();
        if (!cam) return;
        float shadowDistance = QualitySettings.shadowDistance;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) shadowDistance = urp.shadowDistance;
        Vector3 eye = cam.transform.position;

        // rank the shadow-casting lights that want to be on by how close their light gets to you
        ranked.Clear();
        foreach (Light l in lights)
        {
            if (!l || l.type == LightType.Directional || l.shadows == LightShadows.None) continue;
            if (!l.enabled && !culled.Contains(l)) continue;           // switched off by the level or a script
            if (l.GetComponent<KeepLightOn>()) continue;
            if (l.transform.IsChildOf(cam.transform)) continue;         // the flashlight, muzzle flash and the like
            float score = Vector3.Distance(eye, l.transform.position) - l.range;
            if (!culled.Contains(l)) score -= swapMargin;               // lights already on keep their place unless clearly beaten
            ranked.Add(new Ranked { light = l, score = score });
        }
        ranked.Sort((a, b) => a.score.CompareTo(b.score));

        int on = 0;
        foreach (Ranked r in ranked)
        {
            Light l = r.light;
            float score = r.score;
            bool keep = on < maxShadowedLights && score + swapMargin < shadowDistance;
            if (keep)
            {
                on++;
                if (culled.Remove(l)) l.enabled = true;
            }
            else if (l.enabled)
            {
                culled.Add(l);
                l.enabled = false;
            }
        }
        culled.RemoveWhere(x => !x);
    }
}
