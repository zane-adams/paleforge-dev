using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// A note, letter or logbook the player has read. Kept in the inventory's Files tab.
// In the text, *words between stars* are shown in yellow (hints at the puzzle).
// A line with just --- on it starts a new page.
[Serializable]
public class NoteData
{
    public string id;
    public string title;
    [TextArea(6, 30)] public string text;
    public Vector3 viewRotation = new Vector3(70f, 0f, 0f);
    [NonSerialized] public GameObject model;   // hidden copy of how it looks (shown blurred behind the text)

    public string[] Pages()
    {
        string t = (text ?? "").Replace("\r", "");
        var pages = new List<string>();
        foreach (string p in t.Split(new[] { "\n---\n", "\n---", "---\n" }, StringSplitOptions.None))
            if (p.Trim().Length > 0) pages.Add(p.Trim('\n'));
        if (pages.Count == 0) pages.Add("");
        return pages.ToArray();
    }

    // *word* -> yellow
    public static string Highlight(string s)
    {
        var sb = new System.Text.StringBuilder();
        bool on = false;
        foreach (char c in s)
        {
            if (c == '*') { sb.Append(on ? "</color>" : "<color=#F2CF4A>"); on = !on; }
            else sb.Append(c);
        }
        if (on) sb.Append("</color>");
        return sb.ToString();
    }
}

// The reading screen: the game pauses, the document sits blurred in the background,
// and its text is shown on top. Flip pages with A / D (or the d-pad), close with E, Esc or Tab.
// Created automatically.
public class DocumentView : MonoBehaviour
{
    public static bool IsBusy => instance && instance.busy;
    private static DocumentView instance;
    public static AudioClip pageSound, openSound, closeSound;

    private Canvas canvas;
    private CanvasGroup group, textGroup;
    private RawImage backdrop, view;
    private Text title, body, pageNumber;
    private HintLine hints;
    private bool busy;
    private AudioSource audioSource;

    public static void Open(NoteData note, Action onClosed)
    {
        if (!instance)
        {
            var go = new GameObject("Document View");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<DocumentView>();
            instance.Build();
        }
        if (instance.busy || note == null) return;
        instance.StartCoroutine(instance.Run(note, onClosed));
    }

    void Build()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerPause = true;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Document Canvas", 220);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        backdrop = UIUtil.Raw("Blurred Background", canvas.transform);
        UIUtil.Stretch(backdrop.rectTransform);
        backdrop.color = new Color(0.5f, 0.5f, 0.5f, 1f);   // darkened, so a pale model doesn't wash the screen out
        Image tint = UIUtil.Image("Tint", canvas.transform, new Color(0f, 0f, 0f, 0.35f));
        UIUtil.Stretch(tint.rectTransform);

        // the document model, only shown for a moment so it can be blurred into the background
        view = UIUtil.Raw("Model", canvas.transform);
        view.rectTransform.anchorMin = view.rectTransform.anchorMax = view.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        view.rectTransform.sizeDelta = new Vector2(620f, 620f);
        view.material = ChromaKey.Material;
        view.color = new Color(0.6f, 0.6f, 0.6f, 1f);

        // the text, on a dark see-through page
        RectTransform textRoot = UIUtil.Rect("Text", canvas.transform);
        UIUtil.Stretch(textRoot);
        textGroup = textRoot.gameObject.AddComponent<CanvasGroup>();
        Color accent = new Color(0.86f, 0.74f, 0.38f);
        RectTransform page = UIUtil.Box("Page", textRoot, new Color(0.62f, 0.6f, 0.55f, 0.35f), new Color(0.01f, 0.01f, 0.01f, 0.82f), 1f);
        page.anchorMin = page.anchorMax = page.pivot = new Vector2(0.5f, 0.5f);
        page.anchoredPosition = new Vector2(0f, 20f);
        page.sizeDelta = new Vector2(1080f, 780f);

        title = UIUtil.Text("Title", page, font, 38, accent, TextAnchor.UpperLeft);
        UIUtil.Bold(title);
        UIUtil.Place(title.rectTransform, 60f, 40f, 960f, 50f);
        Image rule = UIUtil.Image("Rule", page, new Color(accent.r, accent.g, accent.b, 0.6f));
        UIUtil.Place(rule.rectTransform, 60f, 96f, 960f, 2f);
        body = UIUtil.Text("Body", page, font, 28, new Color(0.9f, 0.89f, 0.85f), TextAnchor.UpperLeft);
        body.supportRichText = true;
        body.lineSpacing = 1.15f;
        UIUtil.Place(body.rectTransform, 60f, 120f, 960f, 600f);
        pageNumber = UIUtil.Text("Page", page, font, 20, new Color(0.6f, 0.59f, 0.55f), TextAnchor.LowerRight);
        UIUtil.Place(pageNumber.rectTransform, 60f, 730f, 960f, 30f);

        hints = HintLine.Create("Hints", textRoot, font, 22, new Color(0.7f, 0.7f, 0.66f), TextAnchor.MiddleCenter);
        hints.Rect.anchorMin = new Vector2(0f, 0f); hints.Rect.anchorMax = new Vector2(1f, 0f); hints.Rect.pivot = new Vector2(0.5f, 0f);
        hints.Rect.anchoredPosition = new Vector2(0f, 40f); hints.Rect.sizeDelta = new Vector2(0f, 40f);

        canvas.gameObject.SetActive(false);
    }

    IEnumerator Run(NoteData note, Action onClosed)
    {
        busy = true;
        GameMenu.Push(true);
        RenderTexture blur = null;
        try
        {
            // 1. blur the game, 2. put the document on top of it, 3. blur that again so the document sits soft behind the text
            yield return ScreenBlur.Capture(1.5f, rt => blur = rt);
            backdrop.texture = blur;
            ExamineStage stage = ExamineStage.Instance;
            bool hasModel = note.model && stage;
            if (hasModel)
            {
                stage.Show(note.model, note.viewRotation, true);
                view.texture = stage.View;
            }
            view.enabled = hasModel;
            textGroup.alpha = 0f;
            group.alpha = 1f;
            canvas.gameObject.SetActive(true);
            if (openSound) audioSource.PlayOneShot(openSound);
            if (hasModel)
            {
                yield return null;   // let the model render once
                RenderTexture soft = null;
                yield return ScreenBlur.Capture(2.5f, rt => soft = rt);
                backdrop.texture = soft;
                blur.Release(); Destroy(blur);
                blur = soft;
                view.enabled = false;
                stage.Hide();
            }

            string[] pages = note.Pages();
            int index = 0;
            title.text = (note.title ?? "").ToUpperInvariant();
            ShowPage(pages, index);

            float t = 0f;
            while (true)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                textGroup.alpha = Mathf.MoveTowards(textGroup.alpha, 1f, dt * 6f);

                Keyboard kb = Keyboard.current;
                Mouse mouse = Mouse.current;
                Gamepad pad = Gamepad.current;
                if (t > 0.35f)   // so the key that opened it doesn't also turn the page
                {
                    bool next = (kb != null && (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame))
                             || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame));
                    bool prev = (kb != null && (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame))
                             || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame));
                    bool advance = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                                || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                                || (pad != null && pad.buttonSouth.wasPressedThisFrame);
                    bool close = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                              || (mouse != null && mouse.rightButton.wasPressedThisFrame)
                              || (pad != null && pad.buttonEast.wasPressedThisFrame);

                    // E / Cross: next page, or done on the last page
                    if (advance) { if (index < pages.Length - 1) next = true; else close = true; }
                    if (close) break;
                    int to = Mathf.Clamp(index + (next ? 1 : 0) - (prev ? 1 : 0), 0, pages.Length - 1);
                    if (to != index)
                    {
                        index = to;
                        ShowPage(pages, index);
                        if (pageSound) audioSource.PlayOneShot(pageSound);
                    }
                }
                yield return null;
            }

            if (closeSound) audioSource.PlayOneShot(closeSound);
            while (group.alpha > 0f)
            {
                group.alpha = Mathf.MoveTowards(group.alpha, 0f, Time.unscaledDeltaTime * 7f);
                yield return null;
            }
        }
        finally
        {
            if (canvas) canvas.gameObject.SetActive(false);
            if (group) group.alpha = 0f;
            if (backdrop) backdrop.texture = null;
            if (blur) { blur.Release(); Destroy(blur); }
            if (ExamineStage.Instance) ExamineStage.Instance.Hide();
            GameMenu.Pop();
            busy = false;
        }
        yield return null;   // let this frame's key press finish
        onClosed?.Invoke();
    }

    void ShowPage(string[] pages, int index)
    {
        body.text = NoteData.Highlight(pages[index]);
        pageNumber.text = pages.Length > 1 ? (index + 1) + " / " + pages.Length : "";
        bool more = pages.Length > 1;
        bool last = index >= pages.Length - 1;
        string pad = (more ? "{DpadLeft}{DpadRight}  Page          " : "") + "{Cross}  " + (last ? "Done" : "Next") + "          {Circle}  Close";
        string keys = (more ? "A / D  Page          " : "") + "E  " + (last ? "Done" : "Next") + "          ESC  Close";
        hints.Content = InputHints.UsingGamepad ? pad : keys;
    }
}
