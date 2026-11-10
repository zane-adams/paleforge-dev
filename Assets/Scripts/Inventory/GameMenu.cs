using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Shared helpers for the inventory and item screens. Nothing to put in the scene.
//  - GameMenu.Push / Pop: pause the game and lock the player's controls while a menu is up.
//  - ScreenBlur.Capture: grabs the current frame as a blurred picture for a menu background.
//  - ModelUtil.Spawn: shows a copy of an item's model, centred and sized to fit.
//  - UIUtil: small helpers for building UI in code.
public static class GameMenu
{
    public static bool Open => depth > 0;

    private static int depth;
    private static float savedTimeScale = 1f;
    private static CursorLockMode savedLock;
    private static bool savedCursor;
    private static readonly List<Behaviour> frozen = new List<Behaviour>();
    private static InputManager input;

    // Fresh start every time Play is pressed (also when Unity's "reload domain" is switched off,
    // where leftovers from the last run would otherwise keep the game thinking a menu is open).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        depth = 0;
        savedTimeScale = 1f;
        frozen.Clear();
        input = null;
        AudioListener.pause = false;
        Time.timeScale = 1f;
    }

    // Unsticks everything (used if a menu closed without tidying up).
    public static void ForceReset()
    {
        if (depth <= 0) return;
        depth = 1;
        Pop();
    }

    // Pauses the game (time, sounds) and stops the player moving, looking, shooting and switching weapons.
    public static void Push(bool showCursor)
    {
        if (depth++ == 0)
        {
            savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            savedLock = Cursor.lockState;
            savedCursor = Cursor.visible;
            Freeze(true);
        }
        if (showCursor)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    public static void Pop()
    {
        if (depth == 0) return;
        if (--depth > 0) return;
        Time.timeScale = savedTimeScale;
        AudioListener.pause = false;
        Cursor.lockState = savedLock;
        Cursor.visible = savedCursor;
        Freeze(false);
    }

    static void Freeze(bool freeze)
    {
        if (freeze)
        {
            frozen.Clear();
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (!p) return;
            input = p.GetComponentInChildren<InputManager>();
            if (input) input.onFoot.Disable(); // movement and look read zero (doesn't make you stand up from a crouch)
            foreach (MonoBehaviour mb in p.GetComponentsInChildren<MonoBehaviour>())
            {
                if (!mb.enabled) continue;
                string n = mb.GetType().Name;
                if (n == "PlayerInteract" || n == "WeaponSwitcher")
                {
                    mb.enabled = false;
                    frozen.Add(mb);
                }
            }
        }
        else
        {
            if (input && input.enabled) input.onFoot.Enable();
            foreach (Behaviour b in frozen) if (b) b.enabled = true;
            frozen.Clear();
        }
    }

    // A player that's mid-cutscene (intercom), knocked down or dead can't open menus.
    public static bool PlayerCanOpen()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (!p) return true;
        InputManager im = p.GetComponentInChildren<InputManager>();
        if (im && !im.enabled) return false;
        PlayerHealth h = p.GetComponentInChildren<PlayerHealth>();
        if (h && h.IsDead) return false;
        PlayerKnockdown k = p.GetComponentInChildren<PlayerKnockdown>();
        if (k && k.IsKnockedDown) return false;
        return true;
    }
}

public static class ScreenBlur
{
    // Waits for the frame to finish, then hands back a soft, blurred copy of it.
    // 'strength' 1 = a light blur, higher = blurrier.
    public static IEnumerator Capture(float strength, Action<RenderTexture> done)
    {
        yield return new WaitForEndOfFrame();
        Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
        int w = shot.width, h = shot.height;

        // shrink it down in steps (each step softens it), then scale back up a little
        int steps = Mathf.Clamp(Mathf.RoundToInt(2f + strength), 2, 5);
        RenderTexture src = null;
        Texture from = shot;
        for (int i = 1; i <= steps; i++)
        {
            int sw = Mathf.Max(8, w >> i), sh = Mathf.Max(8, h >> i);
            RenderTexture rt = RenderTexture.GetTemporary(sw, sh, 0, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            Graphics.Blit(from, rt);
            if (src) RenderTexture.ReleaseTemporary(src);
            src = rt;
            from = rt;
        }
        var result = new RenderTexture(Mathf.Max(8, w >> 2), Mathf.Max(8, h >> 2), 0, RenderTextureFormat.ARGB32)
        { filterMode = FilterMode.Bilinear, name = "Menu Blur" };
        Graphics.Blit(src, result);
        RenderTexture.ReleaseTemporary(src);
        UnityEngine.Object.Destroy(shot);
        done?.Invoke(result);
    }
}

public static class ModelUtil
{
    // Makes a stripped-down, hidden copy of an object that's just its look (meshes and materials),
    // for showing in menus and in the player's hand after the real thing is gone.
    public static GameObject MakeTemplate(GameObject source, Transform keepUnder)
    {
        // copy it switched off, so none of its scripts wake up in the copy
        bool wasActive = source.activeSelf;
        source.SetActive(false);
        GameObject copy = UnityEngine.Object.Instantiate(source);
        source.SetActive(wasActive);
        copy.name = source.name + " (Model)";
        copy.SetActive(false);
        copy.transform.SetParent(keepUnder, false);
        copy.transform.localPosition = Vector3.zero;

        // drop the floating arrow and any effects
        foreach (SpriteRenderer s in copy.GetComponentsInChildren<SpriteRenderer>(true)) UnityEngine.Object.DestroyImmediate(s.gameObject);
        foreach (ParticleSystem ps in copy.GetComponentsInChildren<ParticleSystem>(true)) if (ps) UnityEngine.Object.DestroyImmediate(ps.gameObject);

        // scripts first (some need the others), then everything that isn't a mesh
        foreach (MonoBehaviour mb in copy.GetComponentsInChildren<MonoBehaviour>(true)) if (mb) UnityEngine.Object.DestroyImmediate(mb);
        for (int pass = 0; pass < 2; pass++)
            foreach (Component c in copy.GetComponentsInChildren<Component>(true))
            {
                if (!c || c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer) continue;
                if (c is Joint) { UnityEngine.Object.DestroyImmediate(c); continue; }
                if (pass == 1 || !(c is Rigidbody)) UnityEngine.Object.DestroyImmediate(c);
            }
        return copy;
    }

    // Puts a visible copy of 'template' under 'parent', centred on it, with its largest size equal to 'size'.
    // 'extraRotation' turns the model inside the holder first (to stand it the right way up).
    public static GameObject Spawn(GameObject template, Transform parent, float size, Quaternion extraRotation)
    {
        var holder = new GameObject(template.name);
        holder.transform.SetParent(parent, false);

        GameObject model = UnityEngine.Object.Instantiate(template, holder.transform);
        model.SetActive(true);
        model.transform.localPosition = Vector3.zero;
        model.transform.localRotation = extraRotation;
        // keep the model's own scale (FBX import scale etc.)
        model.transform.localScale = template.transform.localScale;

        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // measure in the holder's own space, then centre and size it
        Bounds b = LocalBounds(model.transform, holder.transform);
        float biggest = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        float scale = biggest > 0.0001f ? size / biggest : 1f;
        model.transform.localScale *= scale;
        model.transform.localPosition = -b.center * scale;
        return holder;
    }

    // The model's bounds measured in another transform's local space.
    public static Bounds LocalBounds(Transform model, Transform space)
    {
        bool any = false;
        Bounds b = new Bounds(Vector3.zero, Vector3.zero);
        foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = null;
            if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
            else { MeshFilter mf = r.GetComponent<MeshFilter>(); if (mf) mesh = mf.sharedMesh; }
            if (!mesh) continue;
            Bounds mb = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = space.InverseTransformPoint(r.transform.TransformPoint(c));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; }
                else b.Encapsulate(p);
            }
        }
        return b;
    }
}

public static class UIUtil
{
    private static PS1HUD hud;
    private static bool hudSearched;
    private static Font gameFont;

    static PS1HUD Hud()
    {
        if (!hud && !hudSearched)
        {
            hudSearched = true;
            hud = UnityEngine.Object.FindFirstObjectByType<PS1HUD>();
        }
        return hud;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { hud = null; hudSearched = false; gameFont = null; }

    // The game's font straight away (so menus never flash the default font first):
    // the PS1 HUD's pixel font if it has one, otherwise Resources/residentevildirectorscut.
    public static Font DefaultFont()
    {
        PS1HUD h = Hud();
        if (h && h.pixelFont) return h.pixelFont;
        if (!gameFont) gameFont = Resources.Load<Font>("residentevildirectorscut");
        if (gameFont) return gameFont;
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (!f) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    public static Canvas NewCanvas(string name, int order)
    {
        var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        UnityEngine.Object.DontDestroyOnLoad(go);
        Canvas canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        // set up the PS1 look right away (instead of waiting for the PS1 HUD's next scan)
        PS1HUD h = Hud();
        if (h && h.pixelateUI)
        {
            Camera cam = h.targetCamera ? h.targetCamera : Camera.main;
            if (cam)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = cam.nearClipPlane + 0.01f;
            }
        }
        CanvasScaler scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        CanvasGroup g = go.GetComponent<CanvasGroup>();
        g.interactable = false;
        g.blocksRaycasts = false;
        return canvas;
    }

    // Bold, unless the PS1 HUD's pixel font wants plain text.
    public static void Bold(Text t)
    {
        PS1HUD h = Hud();
        if (h && h.pixelFont && h.plainTextStyle && t.font == h.pixelFont) return;
        t.fontStyle = FontStyle.Bold;
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    public static Image Image(string name, Transform parent, Color color)
    {
        RectTransform r = Rect(name, parent);
        Image img = r.gameObject.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    public static RawImage Raw(string name, Transform parent)
    {
        RectTransform r = Rect(name, parent);
        RawImage img = r.gameObject.AddComponent<RawImage>();
        img.raycastTarget = false;
        return img;
    }

    public static Text Text(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor)
    {
        RectTransform r = Rect(name, parent);
        Text t = r.gameObject.AddComponent<Text>();
        t.font = font;
        t.fontSize = size;
        // match what the PS1 HUD does to its font (size scale, no bold/italic), so nothing jumps when it scans
        PS1HUD h = Hud();
        bool hudFont = h && h.pixelFont && font == h.pixelFont;
        if (hudFont) t.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * h.fontSizeScale));
        t.color = color;
        t.alignment = anchor;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        Shadow s = r.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.9f);
        s.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    public static void Stretch(RectTransform r, float inset = 0f)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }

    // Anchored by its top-left corner, measured from the top-left of the screen (1920x1080 layout).
    public static void Place(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
    }

    // A box: 'fill' inside (its Image is on the returned object), and a thin border in a child called "Border".
    public static RectTransform Box(string name, Transform parent, Color border, Color fill, float thickness = 2f)
    {
        Image box = Image(name, parent, fill);
        RectTransform edges = Rect("Border", box.transform);
        Stretch(edges);
        edges.gameObject.AddComponent<UIBorderKeeper>().thickness = thickness;   // keeps it at least a pixel thick at any screen size
        for (int i = 0; i < 4; i++)
        {
            Image bar = Image("Edge", edges, border);
            RectTransform r = bar.rectTransform;
            bool vertical = i >= 2;
            float side = i % 2;
            r.anchorMin = vertical ? new Vector2(side, 0f) : new Vector2(0f, side);
            r.anchorMax = vertical ? new Vector2(side, 1f) : new Vector2(1f, side);
            r.pivot = vertical ? new Vector2(side, 0.5f) : new Vector2(0.5f, side);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = vertical ? new Vector2(thickness, 0f) : new Vector2(0f, thickness);
        }
        return box.rectTransform;
    }

    // The thinnest line (in screen pixels) that always shows. Thinner than a pixel and parts of it fall between
    // pixels and drop out. With the PS1 screen effect on, the screen is sampled once per chunky pixel, so it has
    // to be at least one of those.
    private static float ps1Resolution = -1f;
    public static float MinLinePixels()
    {
        PS1HUD h = Hud();
        if (!h || !h.pixelateUI) return 1.05f;
        if (ps1Resolution < 0f)
        {
            ps1Resolution = 0f;
            foreach (Material m in Resources.FindObjectsOfTypeAll<Material>())
                if (m && m.shader && m.shader.name == "PS1/Screen Effect" && m.HasProperty("_Resolution"))
                {
                    ps1Resolution = m.GetFloat("_Resolution");
                    break;
                }
        }
        return ps1Resolution > 0f ? Mathf.Max(1.05f, Screen.height / ps1Resolution * 1.05f) : 1.05f;
    }

    public static void SetBorderColor(RectTransform box, Color c)
    {
        Transform edges = box.Find("Border");
        if (!edges) return;
        foreach (Image i in edges.GetComponentsInChildren<Image>()) i.color = c;
    }

    public static bool MouseOver(RectTransform r)
    {
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse == null || !r || !r.gameObject.activeInHierarchy) return false;
        return RectTransformUtility.RectangleContainsScreenPoint(r, mouse.position.ReadValue(), null);
    }
}

// Keeps a box's border at least one screen pixel thick (or one PS1 pixel), whatever size the screen is.
// A 1-unit line on a small screen is under a pixel wide, and parts of it vanish.
public class UIBorderKeeper : MonoBehaviour
{
    public float thickness = 1f;   // in canvas units
    private Canvas root;
    private float lastScale = -1f;
    private int lastHeight = -1;

    void OnEnable() { lastScale = -1f; Apply(); }
    void LateUpdate() => Apply();

    void Apply()
    {
        if (!root)
        {
            Canvas c = GetComponentInParent<Canvas>();
            root = c ? c.rootCanvas : null;
            if (!root) return;
        }
        float sf = root.scaleFactor;   // screen pixels per canvas unit
        if (Mathf.Approximately(sf, lastScale) && Screen.height == lastHeight) return;
        lastScale = sf;
        lastHeight = Screen.height;
        float t = Mathf.Max(thickness, UIUtil.MinLinePixels() / Mathf.Max(0.0001f, sf));
        foreach (Transform child in transform)
        {
            RectTransform r = child as RectTransform;
            if (!r) continue;
            bool vertical = Mathf.Approximately(r.anchorMin.x, r.anchorMax.x);
            r.sizeDelta = vertical ? new Vector2(t, 0f) : new Vector2(0f, t);
        }
    }
}
