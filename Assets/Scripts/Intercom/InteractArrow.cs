using UnityEngine;

// A little white arrow in a circle, pointing down, floating over something you can use
// (Resident Evil style). Shown in the world, not on the HUD. It fades in when 'visible' is set.
// Added and driven automatically by the Intercom; you can also put it on anything yourself.
public class InteractArrow : MonoBehaviour
{
    [Tooltip("Where the arrow floats, relative to the top-centre of this object's meshes.")]
    public Vector3 offset = new Vector3(0f, 0.15f, 0f);
    [Tooltip("Size in metres.")]
    public float size = 0.16f;
    public Color color = Color.white;
    [Tooltip("How far it bobs up and down.")]
    public float bobAmount = 0.02f;
    public float bobSpeed = 3f;
    public float fadeSpeed = 6f;

    [Tooltip("Optional. Put the arrow exactly here instead of above the object (the offset is ignored).")]
    public Transform anchor;
    [HideInInspector] public bool visible;

    // Hides it straight away (no fade), e.g. when the player starts using the thing.
    public void HideNow()
    {
        visible = false;
        alpha = 0f;
        if (sr) sr.enabled = false;
    }
    [Tooltip("The camera it faces. Empty = the player's camera (or Main Camera).")]
    public Camera viewCamera;

    private static Sprite sprite;
    private static Material material;
    private SpriteRenderer sr;
    private Transform arrow;
    private float alpha;
    private Vector3 anchorLocal;

    void Awake()
    {
        arrow = new GameObject("Interact Arrow").transform;
        arrow.SetParent(transform, false);
        sr = arrow.gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = ArrowSprite();
        sr.sharedMaterial = ArrowMaterial();
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;
        sr.sortingOrder = 100;
        sr.enabled = false;

        // float above the top of whatever this is
        Bounds b = WorldBounds(transform);
        anchorLocal = transform.InverseTransformPoint(new Vector3(b.center.x, b.max.y, b.center.z));
    }

    void LateUpdate()
    {
        alpha = Mathf.MoveTowards(alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * fadeSpeed);   // still fades while the game is paused
        sr.enabled = alpha > 0.001f;
        if (!sr.enabled) return;

        Camera cam = viewCamera ? viewCamera : FindViewCamera();
        Vector3 pos = (anchor ? anchor.position : transform.TransformPoint(anchorLocal) + offset)
                      + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmount);
        arrow.position = pos;
        // billboard: always flat-on to the camera, upright on screen
        if (cam) arrow.rotation = cam.transform.rotation;

        // keep its world size the same whatever this object is scaled to
        Vector3 ls = transform.lossyScale;
        float spriteWorld = sr.sprite.bounds.size.y;
        arrow.localScale = new Vector3(size / (spriteWorld * Mathf.Max(0.0001f, Mathf.Abs(ls.x))),
                                       size / (spriteWorld * Mathf.Max(0.0001f, Mathf.Abs(ls.y))),
                                       size / (spriteWorld * Mathf.Max(0.0001f, Mathf.Abs(ls.z))));
        Color c = color;
        c.a *= alpha;
        sr.color = c;
    }

    Camera FindViewCamera()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        PlayerLook look = p ? p.GetComponent<PlayerLook>() : null;
        viewCamera = look && look.cam ? look.cam : Camera.main;
        return viewCamera;
    }

    static Bounds WorldBounds(Transform t)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>();
        bool any = false;
        Bounds b = new Bounds(t.position, Vector3.zero);
        foreach (Renderer r in rs)
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // A ring with a down-pointing triangle inside, drawn into a small point-filtered texture (PS1 friendly).
    static Sprite ArrowSprite()
    {
        if (sprite) return sprite;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        Color clear = new Color(1f, 1f, 1f, 0f);
        float c = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x - c, dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                bool ring = d <= 15.2f && d >= 12.6f;

                // triangle pointing down: wide at the top, tip at the bottom
                float top = c + 6.5f, bottom = c - 7f;
                bool tri = false;
                if (y <= top && y >= bottom)
                {
                    float halfWidth = Mathf.Lerp(0f, 7.5f, (y - bottom) / (top - bottom));
                    tri = Mathf.Abs(dx) <= halfWidth;
                }
                tex.SetPixel(x, y, ring || tri ? Color.white : clear);
            }
        tex.Apply();
        sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        sprite.name = "Interact Arrow";
        return sprite;
    }

    static Material ArrowMaterial()
    {
        if (material) return material;
        material = new Material(Shader.Find("Sprites/Default"));
        return material;
    }
}
