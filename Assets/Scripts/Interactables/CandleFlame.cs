using UnityEngine;

// A candle flame: a small flickering, swaying flame with a warm glow and a flickering light.
// Put this on the empty object in the candle where the flame should be (at the tip of the wick).
// Everything is made when the game starts; there's nothing else to set up.
public class CandleFlame : MonoBehaviour
{
    [Header("Flame")]
    [Tooltip("Sizes the flame and glow to fit the candle it's in (measured from the candle's mesh). Untick to use the sizes below.")]
    public bool autoSize = true;
    [Tooltip("Height of the flame (metres).")]
    public float flameHeight = 0.045f;
    [Tooltip("Width of the flame (metres).")]
    public float flameWidth = 0.02f;
    public Color flameColor = new Color(1f, 0.62f, 0.2f);
    public Color coreColor = new Color(1f, 0.95f, 0.75f);
    [Tooltip("Pixels tall. Low = chunkier, more PS1.")]
    [Range(8, 64)] public int textureSize = 24;

    [Header("Movement")]
    [Tooltip("How fast it flickers.")]
    public float flickerSpeed = 9f;
    [Tooltip("How much its height jumps about (0..1).")]
    [Range(0f, 0.6f)] public float flickerAmount = 0.22f;
    [Tooltip("How far it leans and sways (degrees).")]
    [Range(0f, 25f)] public float sway = 7f;
    [Tooltip("Chance per second of a quick gutter (the flame dips, like a draught).")]
    [Range(0f, 2f)] public float gutterChance = 0.15f;

    [Header("Glow")]
    public bool glow = true;
    [Tooltip("Size of the soft halo round the flame (metres).")]
    public float glowSize = 0.12f;
    [Range(0f, 1f)] public float glowStrength = 0.35f;

    [Header("Light")]
    public bool castLight = true;
    public Color lightColor = new Color(1f, 0.6f, 0.3f);
    public float lightIntensity = 0.8f;
    public float lightRange = 3f;
    [Range(0f, 1f)] public float lightFlicker = 0.35f;
    [Tooltip("Shadows cost a lot with many candles. Leave off unless it's a hero candle.")]
    public bool shadows = false;

    [Header("State")]
    public bool lit = true;

    // ---------------------------------------------------------------------------------

    static Sprite flameSprite, glowSprite;
    static int flameSpriteSize;
    static Material material;

    Transform flameT, glowT;
    SpriteRenderer flameR, glowR;
    Light lightC;
    float seed, gutter, gutterVel;
    Camera cam;

    public void SetLit(bool on)
    {
        lit = on;
        if (flameR) flameR.enabled = on;
        if (glowR) glowR.enabled = on && glow;
        if (lightC) lightC.enabled = on && castLight;
    }

    void Start()
    {
        seed = Random.value * 100f;
        if (!material) material = new Material(Shader.Find("Sprites/Default"));

        // the flame
        if (autoSize) AutoSize();
        // kept out of the candle's hierarchy so the model's own scale and rotation can't stretch it
        flameT = new GameObject($"{name} Flame").transform;
        flameR = flameT.gameObject.AddComponent<SpriteRenderer>();
        flameR.sprite = FlameSprite(textureSize, flameColor, coreColor);
        flameR.sharedMaterial = material;
        flameR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        flameR.receiveShadows = false;

        // the halo
        if (glow)
        {
            glowT = new GameObject($"{name} Glow").transform;
            glowR = glowT.gameObject.AddComponent<SpriteRenderer>();
            glowR.sprite = GlowSprite();
            glowR.sharedMaterial = material;
            glowR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            glowR.receiveShadows = false;
            glowR.sortingOrder = -1;
        }

        // the light, a little above the wick
        if (castLight)
        {
            var lg = new GameObject($"{name} Light");
            lightC = lg.AddComponent<Light>();
            lightC.type = LightType.Point;
            lightC.color = lightColor;
            lightC.range = lightRange;
            lightC.intensity = lightIntensity;
            lightC.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        }
        SetLit(lit);
    }

    void LateUpdate()
    {
        if (!lit || !flameT) return;
        if (!cam || !cam.isActiveAndEnabled) cam = Camera.main;
        float t = Time.time * flickerSpeed + seed;

        // a quick dip now and then, springing back
        if (Random.value < gutterChance * Time.deltaTime) gutterVel -= Random.Range(4f, 9f);
        gutterVel += (-gutter * 60f - gutterVel * 9f) * Time.deltaTime;
        gutter = Mathf.Clamp(gutter + gutterVel * Time.deltaTime, -0.6f, 0.3f);

        float n1 = Mathf.PerlinNoise(t, 0.3f) * 2f - 1f;
        float n2 = Mathf.PerlinNoise(0.7f, t * 0.6f) * 2f - 1f;
        float height = 1f + n1 * flickerAmount + gutter;
        float width = 1f - n1 * flickerAmount * 0.35f;
        float lean = n2 * sway + gutter * sway * 1.5f;

        // stays upright and turns to face the camera round its own vertical line (a flame never lies flat)
        float sx = flameWidth * width;
        float sy = flameHeight * Mathf.Max(0.2f, height);
        Vector3 at = transform.position;
        Quaternion face = Quaternion.identity;
        if (cam)
        {
            Vector3 to = cam.transform.position - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude > 0.0001f) face = Quaternion.LookRotation(-to.normalized, Vector3.up);
        }
        flameT.rotation = face * Quaternion.Euler(0f, 0f, lean);
        Vector3 spriteSize = flameR.sprite.bounds.size;
        flameT.localScale = new Vector3(sx / Mathf.Max(0.0001f, spriteSize.x), sy / Mathf.Max(0.0001f, spriteSize.y), 1f);
        flameT.position = at;   // the sprite's pivot is its base, on the wick

        if (glowT)
        {
            float g = glowSize * (1f + n1 * 0.12f + gutter * 0.3f);
            float gu = 1f / Mathf.Max(0.0001f, glowR.sprite.bounds.size.x);
            glowT.rotation = cam ? cam.transform.rotation : face;
            glowT.localScale = new Vector3(g * gu, g * gu, 1f);
            glowT.position = at + Vector3.up * flameHeight * 0.45f;
            Color gc = flameColor;
            gc.a = glowStrength * Mathf.Clamp01(1f + n1 * 0.25f + gutter);
            glowR.color = gc;
        }

        if (lightC)
        {
            float flick = 1f + n1 * lightFlicker + gutter * 0.8f;
            lightC.intensity = lightIntensity * Mathf.Max(0.1f, flick);
            // the light wobbles a touch, so shadows and highlights shift like a real flame
            lightC.transform.position = at + new Vector3(n2 * 0.01f, flameHeight * 0.5f, n1 * 0.006f);
        }
    }

    void OnDestroy()
    {
        if (flameR && flameR.sprite && flameR.sprite != flameSprite) Destroy(flameR.sprite.texture);
        if (flameT) Destroy(flameT.gameObject);
        if (glowT) Destroy(glowT.gameObject);
        if (lightC) Destroy(lightC.gameObject);
    }

    void OnEnable() { if (flameT) SetLit(lit); }

    void OnDisable()
    {
        if (flameR) flameR.enabled = false;
        if (glowR) glowR.enabled = false;
        if (lightC) lightC.enabled = false;
    }

    // Flame about as tall as the candle is wide, like a real one.
    void AutoSize()
    {
        Transform candle = transform.parent;
        if (!candle) return;
        // the smallest mesh right under the flame point is the candle itself
        // (so a candelabra with several candles still sizes to one candle)
        Transform top = candle;
        while (top.parent && top.parent.GetComponent<Renderer>()) top = top.parent;
        Bounds b = default;
        bool any = false;
        float bestVol = float.MaxValue;
        Vector3 p = transform.position;
        foreach (Renderer r in top.GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            Bounds rb = r.bounds;
            rb.Expand(new Vector3(0.01f, 0.05f, 0.01f));
            if (p.x < rb.min.x || p.x > rb.max.x || p.z < rb.min.z || p.z > rb.max.z) continue;   // not under the point
            float vol = r.bounds.size.x * r.bounds.size.y * r.bounds.size.z;
            if (vol < bestVol) { bestVol = vol; b = r.bounds; any = true; }
        }
        if (!any) return;
        float across = Mathf.Min(b.size.x, b.size.z);
        if (across <= 0.0001f) return;
        across = Mathf.Min(across, 0.08f);   // a candle (not the holder round it) is rarely wider than this
        flameHeight = across * 1.1f;
        flameWidth = across * 0.42f;
        glowSize = across * 3.5f;
    }

    // ---------------- textures ----------------

    // A teardrop: blue at the base, white-yellow core, orange body, red fading edge. Point filtered.
    Sprite FlameSprite(int size, Color body, Color core)
    {
        // candles sharing the default look share one texture
        bool standard = size == 24 && body == new Color(1f, 0.62f, 0.2f) && core == new Color(1f, 0.95f, 0.75f);
        if (standard && flameSprite && flameSpriteSize == size) return flameSprite;

        int h = size, w = Mathf.Max(4, size / 2);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Candle Flame" };
        Color edge = new Color(0.85f, 0.2f, 0.05f);
        Color blue = new Color(0.3f, 0.45f, 1f);
        for (int y = 0; y < h; y++)
        {
            float v = (y + 0.5f) / h;
            // width of the flame at this height: round at the bottom, pointed at the top
            float half = v < 0.3f ? Mathf.Sqrt(v / 0.3f) : Mathf.Pow((1f - v) / 0.7f, 1.4f);
            for (int x = 0; x < w; x++)
            {
                float u = ((x + 0.5f) / w) * 2f - 1f;
                float d = half > 0.001f ? 1f - Mathf.Abs(u) / half : 0f;   // 1 middle .. 0 edge
                if (d <= 0f) { tex.SetPixel(x, y, Color.clear); continue; }
                Color c = Color.Lerp(edge, body, Mathf.Clamp01(d * 2f));
                float coreAmt = Mathf.Clamp01((d - 0.45f) * 2.5f) * Mathf.Clamp01(1.2f - v * 1.6f);
                c = Color.Lerp(c, core, coreAmt);
                c = Color.Lerp(c, blue, Mathf.Clamp01(0.18f - v) * 4f * Mathf.Clamp01(1f - d));   // blue at the root
                c.a = Mathf.Clamp01(d * 2.2f) * Mathf.Clamp01(1.15f - v * 0.4f);
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        Sprite s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0f), h);   // pivot at the base
        if (standard) { flameSprite = s; flameSpriteSize = size; }
        return s;
    }

    static Sprite GlowSprite()
    {
        if (glowSprite) return glowSprite;
        const int n = 16;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Candle Glow" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        tex.Apply();
        glowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return glowSprite;
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.8f);
        Gizmos.DrawLine(transform.position, transform.position + Vector3.up * flameHeight);
        Gizmos.DrawWireSphere(transform.position + Vector3.up * flameHeight * 0.4f, flameWidth * 0.5f);
    }
}
