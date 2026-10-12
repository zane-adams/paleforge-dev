using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

// Controller button hints.
// InputHints.UsingGamepad is true when a controller is plugged in and was the last thing you used
// (press a key or move the mouse and it switches back to keyboard hints).
// Hint text can hold button tokens like "{Cross} Pick up". A HintLine draws those as PS5 button icons.
// InputHints.Plain(text) turns the tokens into words, for longer paragraphs.
public static class InputHints
{
    public enum Btn
    {
        Cross, Circle, Square, Triangle,
        DpadUp, DpadDown, DpadLeft, DpadRight, Dpad,
        L1, R1, L2, R2, Create, Options,
        LStick, RStick, Touchpad
    }

    static bool usingGamepad;
    static bool started;
    public static event Action Changed;

    public static bool UsingGamepad
    {
        get { Start(); return usingGamepad; }
    }

    // Keyboard text, or the controller button token, depending on what's being used.
    public static string K(string keyboard, Btn pad) => UsingGamepad ? Tok(pad) : keyboard;
    public static string Tok(Btn b) => "{" + b + "}";

    public static string Name(Btn b)
    {
        switch (b)
        {
            case Btn.DpadUp: return "D-pad Up";
            case Btn.DpadDown: return "D-pad Down";
            case Btn.DpadLeft: return "D-pad Left";
            case Btn.DpadRight: return "D-pad Right";
            case Btn.Dpad: return "D-pad";
            case Btn.LStick: return "Left Stick";
            case Btn.RStick: return "Right Stick";
            case Btn.Touchpad: return "the Touchpad";
            default: return b.ToString();
        }
    }

    // "{Cross} Done" -> "Cross Done"
    public static string Plain(string text)
    {
        if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text;
        var sb = new System.Text.StringBuilder();
        foreach (Part p in Split(text)) sb.Append(p.isButton ? Name(p.button) : p.text);
        return sb.ToString();
    }

    public struct Part { public bool isButton; public Btn button; public string text; }

    public static List<Part> Split(string text)
    {
        var parts = new List<Part>();
        if (string.IsNullOrEmpty(text)) return parts;
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf('{', i);
            int close = open >= 0 ? text.IndexOf('}', open) : -1;
            Btn b = Btn.Cross;
            bool ok = close > open && open >= 0 && TryParse(text.Substring(open + 1, close - open - 1), out b);
            if (!ok)
            {
                // no (more) valid tokens: the rest is text (or skip past a lone brace)
                int end = open < 0 ? text.Length : open + 1;
                parts.Add(new Part { text = text.Substring(i, end - i) });
                i = end;
                continue;
            }
            if (open > i) parts.Add(new Part { text = text.Substring(i, open - i) });
            parts.Add(new Part { isButton = true, button = b });
            i = close + 1;
        }
        return parts;
    }

    static bool TryParse(string s, out Btn b)
    {
        foreach (Btn v in (Btn[])Enum.GetValues(typeof(Btn)))
            if (v.ToString() == s) { b = v; return true; }
        b = Btn.Cross;
        return false;
    }

    // Adds a binding to an action if it doesn't have it yet (for components already saved in a scene).
    public static void EnsureBinding(InputAction action, string path)
    {
        if (action == null || action.enabled) return;
        foreach (InputBinding b in action.bindings)
            if (b.path == path) return;
        action.AddBinding(path);
    }

    // ---------------- which device is in use ----------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        usingGamepad = false;
        started = false;
        Changed = null;
    }

    static void Start()
    {
        if (started || !Application.isPlaying) return;
        started = true;
        var go = new GameObject("Input Hints");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideInHierarchy;
        go.AddComponent<Watcher>();
        Set(Gamepad.all.Count > 0); // a controller is plugged in: start with its buttons
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void StartOnPlay() => Start();

    static void Set(bool pad)
    {
        if (pad == usingGamepad) return;
        usingGamepad = pad;
        Changed?.Invoke();
    }

    class Watcher : MonoBehaviour
    {
        void OnEnable() => InputSystem.onDeviceChange += DeviceChange;
        void OnDisable() => InputSystem.onDeviceChange -= DeviceChange;

        void DeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Gamepad)) return;
            if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected) Set(true);
            else if ((change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected) && Gamepad.all.Count == 0) Set(false);
        }

        void Update()
        {
            Gamepad pad = Gamepad.current;
            if (Gamepad.all.Count == 0) { Set(false); return; }
            if (pad != null && PadUsed(pad)) { Set(true); return; }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool kbm = (kb != null && kb.anyKey.wasPressedThisFrame)
                    || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame
                                          || mouse.delta.ReadValue().sqrMagnitude > 36f || Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f));
            if (kbm) Set(false);
        }

        static bool PadUsed(Gamepad pad)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.36f || pad.rightStick.ReadValue().sqrMagnitude > 0.36f) return true;
            if (pad.leftTrigger.ReadValue() > 0.5f || pad.rightTrigger.ReadValue() > 0.5f) return true;
            ButtonControl[] buttons =
            {
                pad.buttonSouth, pad.buttonEast, pad.buttonWest, pad.buttonNorth,
                pad.leftShoulder, pad.rightShoulder, pad.startButton, pad.selectButton,
                pad.leftStickButton, pad.rightStickButton,
                pad.dpad.up, pad.dpad.down, pad.dpad.left, pad.dpad.right
            };
            foreach (ButtonControl b in buttons)
                if (b != null && b.wasPressedThisFrame) return true;
            return false;
        }
    }

    // ---------------- button icons (drawn in code, PS1 style) ----------------

    static readonly Dictionary<Btn, Texture2D> icons = new Dictionary<Btn, Texture2D>();
    static Sprite pill;

    static readonly Color Badge = new Color(0.1f, 0.1f, 0.11f, 0.92f);
    static readonly Color Rim = new Color(0.62f, 0.6f, 0.56f, 0.95f);
    static readonly Color Dim = new Color(0.36f, 0.36f, 0.36f, 1f);
    static readonly Color Lit = new Color(0.95f, 0.93f, 0.88f, 1f);

    public static bool HasLabel(Btn b, out string label)
    {
        switch (b)
        {
            case Btn.L1: label = "L1"; return true;
            case Btn.R1: label = "R1"; return true;
            case Btn.L2: label = "L2"; return true;
            case Btn.R2: label = "R2"; return true;
            case Btn.Create: label = "CREATE"; return true;
            case Btn.Options: label = "OPTIONS"; return true;
            case Btn.Touchpad: label = "TOUCHPAD"; return true;
            case Btn.LStick: label = "L"; return true;
            case Btn.RStick: label = "R"; return true;
            default: label = null; return false;
        }
    }

    public static bool IsPill(Btn b) => b == Btn.L1 || b == Btn.R1 || b == Btn.L2 || b == Btn.R2 || b == Btn.Create || b == Btn.Options || b == Btn.Touchpad;

    // Rounded box with a border, for shoulder buttons and Create/Options (stretched with 9-slicing).
    public static Sprite Pill()
    {
        if (pill) return pill;
        const int w = 32, h = 32;
        Texture2D t = Draw(w, h, p =>
        {
            float d = RoundBox(p, new Vector2(0.92f, 0.92f), 0.5f);
            Color c = Layer(Color.clear, Badge, Fill(d, h));
            c = Layer(c, Rim, Fill(Mathf.Abs(d + 0.05f) - 0.05f, h));
            return c;
        });
        pill = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(15, 15, 15, 15));
        pill.name = "Hint Pill";
        return pill;
    }

    public static Texture2D Icon(Btn b)
    {
        if (icons.TryGetValue(b, out Texture2D tex) && tex) return tex;
        const int s = 32;
        Func<Vector2, Color> f;
        switch (b)
        {
            case Btn.Cross: f = p => Face(p, Mathf.Min(Seg(p, new Vector2(-0.4f, -0.4f), new Vector2(0.4f, 0.4f)),
                                                       Seg(p, new Vector2(-0.4f, 0.4f), new Vector2(0.4f, -0.4f))) - 0.11f,
                                          new Color(0.5f, 0.7f, 1f)); break;
            case Btn.Circle: f = p => Face(p, Mathf.Abs(p.magnitude - 0.4f) - 0.11f, new Color(1f, 0.42f, 0.42f)); break;
            case Btn.Square: f = p => Face(p, Mathf.Abs(Box(p, new Vector2(0.37f, 0.37f))) - 0.1f, new Color(0.95f, 0.55f, 0.82f)); break;
            case Btn.Triangle: f = p =>
                {
                    Vector2 a = new Vector2(0f, 0.46f), c = new Vector2(-0.45f, -0.34f), d = new Vector2(0.45f, -0.34f);
                    return Face(p, Mathf.Min(Seg(p, a, c), Mathf.Min(Seg(p, c, d), Seg(p, d, a))) - 0.1f, new Color(0.3f, 0.88f, 0.72f));
                }; break;
            case Btn.DpadUp: f = p => DPad(p, Vector2.up); break;
            case Btn.DpadDown: f = p => DPad(p, Vector2.down); break;
            case Btn.DpadLeft: f = p => DPad(p, Vector2.left); break;
            case Btn.DpadRight: f = p => DPad(p, Vector2.right); break;
            case Btn.Dpad: f = p => DPad(p, Vector2.zero); break;
            default: // sticks: a round cap with a ring, the letter goes on top
                f = p =>
                {
                    Color c = Layer(Color.clear, Badge, Fill(p.magnitude - 0.92f, s));
                    c = Layer(c, Rim, Fill(Mathf.Abs(p.magnitude - 0.88f) - 0.06f, s));
                    return Layer(c, Dim, Fill(Mathf.Abs(p.magnitude - 0.64f) - 0.05f, s));
                }; break;
        }
        tex = Draw(s, s, f);
        tex.name = "Hint " + b;
        icons[b] = tex;
        return tex;
    }

    static Color Face(Vector2 p, float symbol, Color symbolColor)
    {
        const int s = 32;
        Color c = Layer(Color.clear, Badge, Fill(p.magnitude - 0.94f, s));
        c = Layer(c, Rim, Fill(Mathf.Abs(p.magnitude - 0.9f) - 0.05f, s));
        return Layer(c, symbolColor, Fill(symbol, s));
    }

    static Color DPad(Vector2 p, Vector2 dir)
    {
        const int s = 32;
        float plus = Mathf.Min(Box(p, new Vector2(0.3f, 0.96f)), Box(p, new Vector2(0.96f, 0.3f)));
        Color c = Layer(Color.clear, Rim, Fill(plus, s));
        c = Layer(c, Badge, Fill(plus + 0.1f, s));
        if (dir != Vector2.zero)
        {
            Vector2 centre = dir * 0.58f;
            Vector2 half = dir.x != 0f ? new Vector2(0.3f, 0.2f) : new Vector2(0.2f, 0.3f);
            c = Layer(c, Lit, Fill(Box(p - centre, half), s));
        }
        return c;
    }

    // ---- tiny shape helpers (p goes from -1 to 1) ----

    static Texture2D Draw(int w, int h, Func<Vector2, Color> shade)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.filterMode = FilterMode.Point;
        t.wrapMode = TextureWrapMode.Clamp;
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Vector2 p = new Vector2((x + 0.5f) / w * 2f - 1f, (y + 0.5f) / h * 2f - 1f);
                px[y * w + x] = shade(p);
            }
        t.SetPixels(px);
        t.Apply(false, true);
        return t;
    }

    static float Fill(float d, int res) => Mathf.Clamp01(0.5f - d * res * 0.5f);

    static Color Layer(Color under, Color over, float k)
    {
        float a = over.a * k;
        float outA = a + under.a * (1f - a);
        if (outA <= 0f) return Color.clear;
        Color c = (over * a + under * under.a * (1f - a)) / outA;
        c.a = outA;
        return c;
    }

    static float Box(Vector2 p, Vector2 half)
    {
        Vector2 d = new Vector2(Mathf.Abs(p.x) - half.x, Mathf.Abs(p.y) - half.y);
        return new Vector2(Mathf.Max(d.x, 0f), Mathf.Max(d.y, 0f)).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
    }

    static float RoundBox(Vector2 p, Vector2 half, float r) => Box(p, half - new Vector2(r, r)) - r;

    static float Seg(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 pa = p - a, ba = b - a;
        float k = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
        return (pa - ba * k).magnitude;
    }
}

// One line of text that can hold button icons, e.g. "{Cross} Done    {Circle} Back".
// Make one with HintLine.Create, place its RectTransform like any UI element, then set Content.
public class HintLine : MonoBehaviour
{
    private Font font;
    private int fontSize;      // final size, after the PS1 HUD scale
    private int baseSize;
    private Color color;
    private RectTransform row;
    private CanvasGroup group;
    private string current;
    private readonly List<GameObject> parts = new List<GameObject>();

    public RectTransform Rect => (RectTransform)transform;

    public static HintLine Create(string name, Transform parent, Font font, int size, Color color, TextAnchor anchor)
    {
        RectTransform r = UIUtil.Rect(name, parent);
        HintLine line = r.gameObject.AddComponent<HintLine>();
        line.group = r.gameObject.AddComponent<CanvasGroup>();
        line.group.blocksRaycasts = false;
        line.group.interactable = false;
        line.font = font;
        line.baseSize = size;
        line.color = color;

        // find out the size the HUD will give this font
        Text probe = UIUtil.Text("Probe", r, font, size, color, anchor);
        line.fontSize = probe.fontSize;
        Destroy(probe.gameObject);

        float ax = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.MiddleLeft || anchor == TextAnchor.LowerLeft ? 0f
                 : anchor == TextAnchor.UpperRight || anchor == TextAnchor.MiddleRight || anchor == TextAnchor.LowerRight ? 1f : 0.5f;
        float ay = anchor == TextAnchor.UpperLeft || anchor == TextAnchor.UpperCenter || anchor == TextAnchor.UpperRight ? 1f
                 : anchor == TextAnchor.LowerLeft || anchor == TextAnchor.LowerCenter || anchor == TextAnchor.LowerRight ? 0f : 0.5f;

        line.row = UIUtil.Rect("Row", r);
        line.row.anchorMin = line.row.anchorMax = line.row.pivot = new Vector2(ax, ay);
        line.row.anchoredPosition = Vector2.zero;
        HorizontalLayoutGroup h = line.row.gameObject.AddComponent<HorizontalLayoutGroup>();
        h.childAlignment = TextAnchor.MiddleCenter;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        h.spacing = 4f;
        ContentSizeFitter fit = line.row.gameObject.AddComponent<ContentSizeFitter>();
        fit.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        return line;
    }

    public string Content
    {
        get => current;
        set => Set(value);
    }

    // how wide the line is right now
    public float Width()
    {
        LayoutRebuilder.ForceRebuildLayoutImmediate(row);
        return row.rect.width;
    }

    public float Alpha
    {
        get => group ? group.alpha : 1f;
        set { if (group) group.alpha = value; }
    }

    public Color Color
    {
        get => color;
        set
        {
            if (color == value) return;
            color = value;
            foreach (GameObject g in parts)
            {
                UnityEngine.UI.Text t = g ? g.GetComponent<UnityEngine.UI.Text>() : null;
                if (t && g.transform.parent == row) t.color = color;
            }
        }
    }

    void Set(string text)
    {
        if (text == null) text = "";
        if (text == current) return;
        current = text;

        foreach (GameObject g in parts)
            if (g) { g.SetActive(false); Destroy(g); }
        parts.Clear();

        float icon = Mathf.Round(fontSize * 1.35f);
        foreach (InputHints.Part p in InputHints.Split(text))
        {
            if (!p.isButton)
            {
                Text t = UIUtil.Text("Text", row, font, baseSize, color, TextAnchor.MiddleLeft);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.text = p.text;
                parts.Add(t.gameObject);
            }
            else parts.Add(MakeIcon(p.button, icon));
        }
    }

    GameObject MakeIcon(InputHints.Btn b, float size)
    {
        RectTransform r = UIUtil.Rect("Icon " + b, row);
        LayoutElement le = r.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = size;
        le.preferredWidth = size;

        InputHints.HasLabel(b, out string label);
        if (InputHints.IsPill(b))
        {
            Image bg = r.gameObject.AddComponent<Image>();
            bg.sprite = InputHints.Pill();
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 30f / size;
            bg.raycastTarget = false;
        }
        else
        {
            RawImage img = r.gameObject.AddComponent<RawImage>();
            img.texture = InputHints.Icon(b);
            img.raycastTarget = false;
        }

        if (label != null)
        {
            RectTransform lr = UIUtil.Rect("Label", r);
            UIUtil.Stretch(lr);
            Text t = lr.gameObject.AddComponent<Text>();
            t.font = font;
            t.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * (label.Length > 2 ? 0.42f : 0.55f)));
            t.color = new Color(0.95f, 0.93f, 0.88f);
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            t.text = label;
            if (InputHints.IsPill(b)) le.preferredWidth = Mathf.Max(size * 1.5f, t.preferredWidth + size * 0.7f);
        }
        return r.gameObject;
    }
}
