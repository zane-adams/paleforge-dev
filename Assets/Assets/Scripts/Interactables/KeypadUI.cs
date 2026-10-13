using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The on-screen keypad a Keypad opens. Built in code, nothing to put in the scene.
// Same look as the dialogue box and inventory: see-through dark panel, thin outline, scanlines,
// tarnished-yellow accents. One is shared by every Keypad in the game.
public class KeypadUI : MonoBehaviour
{
    public static readonly Color LcdColor = new Color(0.62f, 0.95f, 0.55f);

    static readonly Color panelColor = new Color(0.02f, 0.02f, 0.02f, 0.82f);
    static readonly Color borderColor = new Color(0.62f, 0.6f, 0.55f, 0.45f);
    static readonly Color accentColor = new Color(0.86f, 0.74f, 0.38f);
    static readonly Color textColor = new Color(0.9f, 0.89f, 0.85f);
    static readonly Color dimText = new Color(0.6f, 0.59f, 0.55f);
    static readonly Color buttonFill = new Color(0.09f, 0.09f, 0.085f, 0.95f);
    static readonly Color buttonFillSelected = new Color(0.86f, 0.74f, 0.38f, 0.22f);
    static readonly Color buttonFillPressed = new Color(0.86f, 0.74f, 0.38f, 0.45f);

    static KeypadUI instance;

    private CanvasGroup group;
    private float targetAlpha;
    private Text titleText, displayText, hintText;
    private Image led;
    private readonly List<RectTransform> buttons = new List<RectTransform>();
    private readonly List<Text> labels = new List<Text>();
    private readonly List<Text> allText = new List<Text>();
    private float[] pressTimers = new float[12];
    private int selected = -1;
    private Font currentFont;

    public bool IsShowing => group && group.alpha > 0.01f;

    public static KeypadUI Get()
    {
        if (!instance)
        {
            var go = new GameObject("Keypad UI");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<KeypadUI>();
            instance.Build();
        }
        return instance;
    }

    void Build()
    {
        currentFont = UIUtil.DefaultFont();

        Canvas canvas = UIUtil.NewCanvas("Keypad Canvas", 120);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        // darken the game behind it
        Image dim = UIUtil.Image("Dim", canvas.transform, new Color(0f, 0f, 0f, 0.55f));
        UIUtil.Stretch(dim.rectTransform);

        RectTransform panel = UIUtil.Box("Panel", canvas.transform, borderColor, panelColor, 2f);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(460f, 712f);

        RawImage scan = UIUtil.Raw("Scanlines", panel);
        UIUtil.Stretch(scan.rectTransform, 2f);
        scan.texture = ScanlineTexture();
        scan.uvRect = new Rect(0f, 0f, 1f, 120f);
        scan.color = new Color(1f, 1f, 1f, 0.5f);

        Corners(panel, accentColor, 18f, 3f);

        // title with the status light beside it
        titleText = NewText("Title", panel, 26, accentColor, TextAnchor.MiddleCenter);
        Top(titleText.rectTransform, 0f, 24f, 360f, 36f);
        titleText.fontStyle = FontStyle.Bold;

        led = UIUtil.Image("LED", panel, Color.red);
        Top(led.rectTransform, 190f, 35f, 14f, 14f);

        Image rule = UIUtil.Image("Rule", panel, new Color(accentColor.r, accentColor.g, accentColor.b, 0.5f));
        Top(rule.rectTransform, 0f, 72f, 380f, 2f);

        // the little LCD screen
        RectTransform screen = UIUtil.Box("Screen", panel, new Color(accentColor.r, accentColor.g, accentColor.b, 0.35f),
                                          new Color(0.02f, 0.045f, 0.025f, 0.97f), 2f);
        Top(screen, 0f, 92f, 380f, 110f);
        displayText = NewText("Display", screen, 62, LcdColor, TextAnchor.MiddleCenter);
        UIUtil.Stretch(displayText.rectTransform, 6f);
        displayText.horizontalOverflow = HorizontalWrapMode.Overflow;

        // 3 x 4 buttons
        const float w = 112f, h = 82f, gapX = 22f, gapY = 18f, startY = 232f;
        for (int i = 0; i < 12; i++)
        {
            int col = i % 3, row = i / 3;
            RectTransform b = UIUtil.Box("Button " + i, panel, borderColor, buttonFill, 2f);
            Top(b, (col - 1) * (w + gapX), startY + row * (h + gapY), w, h);
            Text t = NewText("Label", b, 38, textColor, TextAnchor.MiddleCenter);
            UIUtil.Stretch(t.rectTransform);
            buttons.Add(b);
            labels.Add(t);
        }

        hintText = NewText("Hint", panel, 16, dimText, TextAnchor.MiddleCenter);
        Top(hintText.rectTransform, 0f, 640f, 420f, 50f);
        hintText.text = "0-9  type      BACKSPACE  delete      ENTER  confirm      ESC  leave";
    }

    // ======================================================================
    // Used by Keypad
    // ======================================================================

    public void Show(string title, Font font, IList<string> buttonLabels)
    {
        SetFont(font ? font : UIUtil.DefaultFont());
        titleText.text = title;
        for (int i = 0; i < labels.Count && i < buttonLabels.Count; i++)
        {
            labels[i].text = buttonLabels[i];
            labels[i].fontSize = buttonLabels[i].Length > 1 ? 24 : 38;
            labels[i].color = buttonLabels[i].Length > 1 ? accentColor : textColor;
        }
        for (int i = 0; i < pressTimers.Length; i++) pressTimers[i] = 0f;
        targetAlpha = 1f;
    }

    public void Hide() => targetAlpha = 0f;

    public void SetDisplay(string text, Color color)
    {
        displayText.text = text;
        displayText.color = color;
    }

    public void SetLed(Color c) => led.color = c;

    public void SetSelected(int index)
    {
        selected = index;
        RefreshButtons();
    }

    // quick push-in animation on a button
    public void Press(int index)
    {
        if (index >= 0 && index < pressTimers.Length) pressTimers[index] = 0.12f;
    }

    // which button is under this screen position (-1 = none)
    public int ButtonAt(Vector2 screenPos)
    {
        if (!IsShowing) return -1;
        for (int i = 0; i < buttons.Count; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(buttons[i], screenPos, null)) return i;
        return -1;
    }

    // ======================================================================

    void Update()
    {
        // unscaled: the game is paused while the keypad is up
        float dt = Time.unscaledDeltaTime;
                if (!group) return;
        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, dt * 8f);

        bool anyPressed = false;
        for (int i = 0; i < pressTimers.Length; i++)
        {
            if (pressTimers[i] <= 0f) continue;
            pressTimers[i] = Mathf.Max(0f, pressTimers[i] - dt);
            anyPressed = true;
        }
        if (anyPressed) RefreshButtons();
    }

    void RefreshButtons()
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            bool pressed = pressTimers[i] > 0f;
            bool sel = i == selected;
            buttons[i].GetComponent<Image>().color = pressed ? buttonFillPressed : sel ? buttonFillSelected : buttonFill;
            UIUtil.SetBorderColor(buttons[i], sel || pressed ? accentColor : borderColor);
            buttons[i].localScale = Vector3.one * (pressed ? 0.92f : 1f);
        }
    }

    void SetFont(Font font)
    {
        if (font == currentFont) return;
        currentFont = font;
        foreach (Text t in allText) if (t) t.font = font;
    }

    Text NewText(string textName, Transform parent, int size, Color color, TextAnchor anchor)
    {
        Text t = UIUtil.Text(textName, parent, currentFont, size, color, anchor);
        allText.Add(t);
        return t;
    }

    // anchored to the top-centre of its parent; x is the centre offset, y goes down from the top
    static void Top(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
    }

    // four L-shaped marks in the corners (same as the dialogue box and inventory)
    static void Corners(RectTransform box, Color c, float length, float thick)
    {
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = new Vector2(i % 2, i / 2);
            Image a = UIUtil.Image("Corner", box, c);
            a.rectTransform.anchorMin = a.rectTransform.anchorMax = a.rectTransform.pivot = corner;
            a.rectTransform.anchoredPosition = Vector2.zero;
            a.rectTransform.sizeDelta = new Vector2(length, thick);
            Image b = UIUtil.Image("Corner", box, c);
            b.rectTransform.anchorMin = b.rectTransform.anchorMax = b.rectTransform.pivot = corner;
            b.rectTransform.anchoredPosition = Vector2.zero;
            b.rectTransform.sizeDelta = new Vector2(thick, length);
        }
    }

    static Texture2D scanTex;

    static Texture2D ScanlineTexture()
    {
        if (scanTex) return scanTex;
        scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        scanTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.35f));
        for (int i = 1; i < 4; i++) scanTex.SetPixel(0, i, new Color(0f, 0f, 0f, 0f));
        scanTex.Apply();
        return scanTex;
    }
}
