using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The on-screen dialogue box, styled like the inventory: a see-through dark panel along the bottom with
// thin outlines, yellow corner marks and side bar, the speaker's name above it, typed-out text,
// a blinking "continue" marker and a list of choices. Built in code, so there's nothing to set up.
// Created and driven by the Intercom (or anything else that wants to show dialogue).
public class DialogueBox : MonoBehaviour
{
    public Color panelColor = new Color(0.02f, 0.02f, 0.02f, 0.62f);
    public Color borderColor = new Color(0.62f, 0.6f, 0.55f, 0.45f);
    public Color accentColor = new Color(0.86f, 0.74f, 0.38f);   // tarnished yellow, same as the inventory
    public Color textColor = new Color(0.9f, 0.89f, 0.85f);
    public Color speakerColor = new Color(0.86f, 0.74f, 0.38f);
    public Color choiceColor = new Color(0.6f, 0.59f, 0.55f);
    public Color selectedChoiceColor = new Color(0.86f, 0.74f, 0.38f);

    public bool IsShowing => group && group.alpha > 0.01f;

    private CanvasGroup group;
    private Text speakerText, bodyText, continueMark;
    private GameObject speakerRoot;
    private RectTransform selectionBar;
    private RectTransform choicesRoot;
    private readonly List<Text> choiceTexts = new List<Text>();
    private readonly List<string> choiceLabels = new List<string>();
    private int selected;
    private float targetAlpha;
    private Font font;

    public int Selected => selected;
    public int ChoiceCount => choiceLabels.Count;

    public static DialogueBox Create(Font font)
    {
        var go = new GameObject("Dialogue Box");
        DontDestroyOnLoad(go);
        var box = go.AddComponent<DialogueBox>();
        box.font = font ? font : DefaultFont();
        box.Build();
        return box;
    }

    static Font DefaultFont()
    {
        Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (!f) f = Resources.GetBuiltinResource<Font>("Arial.ttf");
        return f;
    }

    void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        // the box: see-through panel, thin outline, faint scanlines, yellow side bar and corner marks
        RectTransform panel = UIUtil.Box("Panel", transform, borderColor, panelColor, 1f);
        panel.anchorMin = new Vector2(0.14f, 0.04f);
        panel.anchorMax = new Vector2(0.86f, 0.31f);
        panel.offsetMin = panel.offsetMax = Vector2.zero;

        RawImage scan = UIUtil.Raw("Scanlines", panel);
        UIUtil.Stretch(scan.rectTransform, 1f);
        scan.texture = ScanlineTexture();
        scan.uvRect = new Rect(0f, 0f, 1f, 50f);
        scan.color = new Color(1f, 1f, 1f, 0.5f);

        Image bar = UIUtil.Image("Side Bar", panel, accentColor);
        bar.rectTransform.anchorMin = new Vector2(0f, 0f);
        bar.rectTransform.anchorMax = new Vector2(0f, 1f);
        bar.rectTransform.pivot = new Vector2(0f, 0.5f);
        bar.rectTransform.offsetMin = Vector2.zero;
        bar.rectTransform.offsetMax = new Vector2(4f, 0f);
        Corners(panel, accentColor, 16f, 3f);

        // speaker's name sits just above the box, with a short yellow rule under it
        RectTransform speaker = UIUtil.Rect("Speaker", panel);
        speaker.anchorMin = speaker.anchorMax = speaker.pivot = new Vector2(0f, 1f);
        speaker.anchoredPosition = new Vector2(20f, 16f);   // in from the left edge, up off the box
        speaker.sizeDelta = new Vector2(400f, 30f);
        speakerRoot = speaker.gameObject;
        speakerText = NewText("Name", speaker, 18, speakerColor, TextAnchor.LowerLeft);
        speakerText.fontStyle = FontStyle.Bold;
        UIUtil.Stretch(speakerText.rectTransform);
        speakerText.rectTransform.offsetMin = new Vector2(0f, 10f);
        Image rule = UIUtil.Image("Rule", speaker, accentColor);
        rule.rectTransform.anchorMin = rule.rectTransform.anchorMax = rule.rectTransform.pivot = new Vector2(0f, 0f);
        rule.rectTransform.anchoredPosition = Vector2.zero;
        rule.rectTransform.sizeDelta = new Vector2(60f, 2f);

        bodyText = NewText("Body", panel, 24, textColor, TextAnchor.UpperLeft);
        RectTransform br = bodyText.rectTransform;
        br.anchorMin = new Vector2(0f, 0f);
        br.anchorMax = new Vector2(1f, 1f);
        br.offsetMin = new Vector2(32f, 18f);
        br.offsetMax = new Vector2(-30f, -20f);
        bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        bodyText.verticalOverflow = VerticalWrapMode.Overflow;
        bodyText.lineSpacing = 1.1f;

        continueMark = NewText("Continue", panel, 20, accentColor, TextAnchor.LowerRight);
        continueMark.text = "▼";
        RectTransform cr = continueMark.rectTransform;
        cr.anchorMin = cr.anchorMax = new Vector2(1f, 0f);
        cr.pivot = new Vector2(1f, 0f);
        cr.anchoredPosition = new Vector2(-16f, 10f);
        cr.sizeDelta = new Vector2(40f, 30f);
        continueMark.enabled = false;

        // choices sit under the text, inside the panel; the selected one gets a faint highlight strip
        choicesRoot = new GameObject("Choices", typeof(RectTransform)).GetComponent<RectTransform>();
        choicesRoot.SetParent(panel, false);
        choicesRoot.anchorMin = new Vector2(0f, 0f);
        choicesRoot.anchorMax = new Vector2(1f, 0f);
        choicesRoot.pivot = new Vector2(0f, 0f);
        choicesRoot.offsetMin = new Vector2(40f, 14f);
        choicesRoot.offsetMax = new Vector2(-30f, 14f);

        Image highlight = UIUtil.Image("Selection", choicesRoot, new Color(accentColor.r, accentColor.g, accentColor.b, 0.12f));
        selectionBar = highlight.rectTransform;
        selectionBar.anchorMin = new Vector2(0f, 0f);
        selectionBar.anchorMax = new Vector2(1f, 0f);
        selectionBar.pivot = new Vector2(0f, 0f);
        selectionBar.offsetMin = new Vector2(-10f, 0f);
        selectionBar.offsetMax = new Vector2(0f, 0f);
        selectionBar.sizeDelta = new Vector2(10f, 28f);
        selectionBar.gameObject.SetActive(false);
    }

    // Four L-shaped marks in the corners of a box (same as the inventory).
    static void Corners(RectTransform box, Color c, float length, float thick)
    {
        RectTransform root = UIUtil.Rect("Corners", box);
        UIUtil.Stretch(root, -thick);
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = new Vector2(i % 2, i / 2);
            for (int k = 0; k < 2; k++)
            {
                Image b = UIUtil.Image("Corner", root, c);
                RectTransform r = b.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = corner;
                r.anchoredPosition = Vector2.zero;
                r.sizeDelta = k == 0 ? new Vector2(length, thick) : new Vector2(thick, length);
            }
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

    void Update()
    {
        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, Time.unscaledDeltaTime * 6f);
        if (continueMark.enabled)
        {
            Color c = continueMark.color;
            c.a = Mathf.PingPong(Time.unscaledTime * 2.2f, 1f) > 0.5f ? 1f : 0.15f;
            continueMark.color = c;
        }
    }

    public void Show() => targetAlpha = 1f;

    public void Hide()
    {
        targetAlpha = 0f;
        ClearChoices();
        continueMark.enabled = false;
    }

    public void SetSpeaker(string name)
    {
        speakerText.text = string.IsNullOrEmpty(name) ? "" : name.ToUpperInvariant();
        speakerRoot.SetActive(!string.IsNullOrEmpty(name));
    }

    public void SetText(string text) => bodyText.text = text;

    public void ShowContinue(bool on) => continueMark.enabled = on;

    public void ShowChoices(IList<string> labels)
    {
        ClearChoices();
        float lineHeight = 28f;
        for (int i = 0; i < labels.Count; i++)
        {
            Text t = NewText("Choice " + (i + 1), choicesRoot, 22, choiceColor, TextAnchor.MiddleLeft);
            RectTransform r = t.rectTransform;
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(1f, 0f);
            r.pivot = new Vector2(0f, 0f);
            r.sizeDelta = new Vector2(0f, lineHeight);
            r.anchoredPosition = new Vector2(0f, (labels.Count - 1 - i) * lineHeight);
            choiceTexts.Add(t);
            choiceLabels.Add(labels[i]);
        }
        selected = 0;
        RefreshChoices();
    }

    public void MoveSelection(int delta)
    {
        if (choiceLabels.Count == 0) return;
        selected = (selected + delta + choiceLabels.Count) % choiceLabels.Count;
        RefreshChoices();
    }

    public void SetSelection(int index)
    {
        if (index < 0 || index >= choiceLabels.Count) return;
        selected = index;
        RefreshChoices();
    }

    public void ClearChoices()
    {
        foreach (Text t in choiceTexts) if (t) Destroy(t.gameObject);
        choiceTexts.Clear();
        choiceLabels.Clear();
        if (selectionBar) selectionBar.gameObject.SetActive(false);
    }

    void RefreshChoices()
    {
        for (int i = 0; i < choiceTexts.Count; i++)
        {
            bool on = i == selected;
            choiceTexts[i].text = (on ? "▶  " : "     ") + choiceLabels[i];
            choiceTexts[i].color = on ? selectedChoiceColor : choiceColor;
            if (on && selectionBar)
            {
                selectionBar.gameObject.SetActive(true);
                selectionBar.anchoredPosition = choiceTexts[i].rectTransform.anchoredPosition;
                selectionBar.sizeDelta = new Vector2(10f, choiceTexts[i].rectTransform.sizeDelta.y);
            }
        }
    }

    // ---------------- Building helpers ----------------

    RectTransform NewImage(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        return go.GetComponent<RectTransform>();
    }

    Text NewText(string name, Transform parent, int size, Color color, TextAnchor anchor)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
        go.transform.SetParent(parent, false);
        Text t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.color = color;
        t.alignment = anchor;
        t.raycastTarget = false;
        Shadow s = go.GetComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.9f);
        s.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    static void Stretch(RectTransform r, float inset, float leftPad = 0f)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(inset + leftPad, inset);
        r.offsetMax = new Vector2(-inset, -inset);
    }
}
