using UnityEngine;

// Put this on a light bulb. It makes the bulb glow yellow and adds a point light in the middle of it.
// Works with URP Lit and the PS1/Lit shader. Only this bulb's material changes (not the shared one).
public class LightBulb : MonoBehaviour
{
    [Header("Glow")]
    public Color glowColor = new Color(1f, 0.82f, 0.4f);
    [Tooltip("How bright the bulb itself glows (URP Lit). PS1/Lit just glows fully.")]
    public float glowStrength = 2.5f;

    [Header("Light")]
    public Color lightColor = new Color(1f, 0.8f, 0.45f);
    public float intensity = 2f;
    [Tooltip("How far the light reaches (metres).")]
    public float range = 8f;
    public LightShadows shadows = LightShadows.Soft;
    [Tooltip("Moves the light from the middle of the bulb (local space).")]
    public Vector3 lightOffset = Vector3.zero;

    [Header("Flicker")]
    [Tooltip("A gentle, uneven buzz in the brightness.")]
    public bool flicker = false;
    [Range(0f, 1f)] public float flickerAmount = 0.15f;
    public float flickerSpeed = 8f;
    [Tooltip("Every so often it cuts out for a split second.")]
    public bool stutter = false;
    public Vector2 stutterEvery = new Vector2(3f, 9f);

    [Header("State")]
    public bool on = true;

    private Light pointLight;
    private Material[] mats;
    private float seed, nextStutter, stutterLeft;

    void Start()
    {
        seed = Random.value * 100f;
        nextStutter = Time.time + Random.Range(stutterEvery.x, stutterEvery.y);

        Renderer r = GetComponent<Renderer>();
        if (!r) r = GetComponentInChildren<Renderer>();
        if (r) mats = r.materials;   // this bulb's own copies

        GameObject go = new GameObject("Bulb Light");
        go.transform.SetParent(transform, false);
        Vector3 centre = r ? transform.InverseTransformPoint(r.bounds.center) : Vector3.zero;
        go.transform.localPosition = centre + lightOffset;
        pointLight = go.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = lightColor;
        pointLight.range = range;
        pointLight.shadows = shadows;
        pointLight.shadowNearPlane = 0.1f;

        Apply(1f);
    }

    public void SetOn(bool value)
    {
        on = value;
        Apply(on ? 1f : 0f);
    }

    public void Toggle() => SetOn(!on);

    void Update()
    {
        if (!on) return;
        if (!flicker && !stutter) { Apply(1f); return; }

        float k = 1f;
        if (flicker)
        {
            float n = Mathf.PerlinNoise(seed, Time.time * flickerSpeed) * 0.7f + Mathf.PerlinNoise(seed + 7f, Time.time * flickerSpeed * 2.3f) * 0.3f;
            k = 1f - flickerAmount * n;
        }
        if (stutter)
        {
            if (stutterLeft > 0f) { stutterLeft -= Time.deltaTime; k *= 0.05f; }
            else if (Time.time >= nextStutter)
            {
                stutterLeft = Random.Range(0.05f, 0.18f);
                nextStutter = Time.time + Random.Range(stutterEvery.x, Mathf.Max(stutterEvery.x, stutterEvery.y));
            }
        }
        Apply(k);
    }

    // k: 0 = off, 1 = full brightness
    void Apply(float k)
    {
        if (pointLight)
        {
            pointLight.enabled = k > 0.001f;
            pointLight.intensity = intensity * k;
            pointLight.color = lightColor;
            pointLight.range = range;
        }
        if (mats == null) return;
        foreach (Material m in mats)
        {
            if (!m) continue;
            if (m.HasProperty("_Emission"))   // PS1/Lit: a 0-1 glow that ignores lighting
            {
                m.SetFloat("_Emission", k);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.Lerp(Color.white * 0.6f, glowColor, Mathf.Max(0.3f, k)));
            }
            if (m.HasProperty("_EmissionColor"))   // URP Lit
            {
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                m.SetColor("_EmissionColor", glowColor * glowStrength * k);
                if (m.HasProperty("_BaseColor") && !m.HasProperty("_Emission")) m.SetColor("_BaseColor", glowColor);
            }
        }
    }
}
