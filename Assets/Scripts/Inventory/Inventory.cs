using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Resident Evil style inventory. Put this on the Player.
// Tab opens it: the game pauses, the view behind blurs, and you see your heart monitor,
// your items, and a turning preview of the selected one.
//   WASD / arrows / mouse  pick an item
//   E / Enter / click      use it (the flashlight: take it out or put it away)
//   X / right click        examine it up close
//   Tab / Esc              close
public class Inventory : MonoBehaviour
{
    public static Inventory Instance { get; private set; }

    [Header("Slots")]
    [Range(2, 12)] public int slots = 8;
    [Range(2, 6)] public int columns = 4;

    [Header("Sounds (optional)")]
    public AudioClip openSound;
    public AudioClip closeSound;
    public AudioClip moveSound;
    public AudioClip useSound;
    [Tooltip("Played when you can't use something.")]
    public AudioClip denySound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Tooltip("Optional font for the menu text (empty = Unity's default).")]
    public Font font;

    public readonly List<InventoryItem> items = new List<InventoryItem>();
    public event Action Changed;
    public bool IsOpen { get; private set; }

    // ---------------- UI ----------------
    private Canvas canvas;
    private CanvasGroup group;
    private RawImage backdrop, preview;
    private Text previewEmpty, itemName, itemDesc, status, hints;
    private EcgGraph ecg;
    private Text conditionText, bpmText;
    private readonly List<Slot> slotViews = new List<Slot>();
    private int selected;
    private bool busy;
    private float statusTimer;
    private Transform modelStore;
    private AudioSource audioSource;
    private PlayerHealth health;
    private HealthHUD healthHud;

    private class Slot
    {
        public RectTransform rect;
        public Image fill;
        public RawImage icon;
        public Text tag, number;
        public GameObject corners;
    }

    void Awake()
    {
        Instance = this;
        modelStore = new GameObject("Inventory Models").transform;
        modelStore.SetParent(transform, false);
        modelStore.gameObject.SetActive(false);

        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.ignoreListenerPause = true; // menu sounds still play while the game is paused
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    void Start()
    {
        health = GetComponentInParent<PlayerHealth>();
        if (!health) health = FindFirstObjectByType<PlayerHealth>();
        healthHud = FindFirstObjectByType<HealthHUD>();
        Build();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (canvas) Destroy(canvas.gameObject);
        if (IsOpen) GameMenu.Pop();
    }

    // ======================================================================
    // Items
    // ======================================================================

    public bool IsFull => items.Count >= slots;

    // Adds an item. 'source' is the object in the world; a hidden copy of its look is kept for the menus.
    public bool Add(InventoryItem item, GameObject source)
    {
        if (IsFull) return false;
        if (source && !item.model) item.model = ModelUtil.MakeTemplate(source, modelStore);
        if (item.model && !item.icon) item.icon = ExamineStage.Instance.RenderIcon(item.model, item.viewRotation);
        items.Add(item);
        Changed?.Invoke();
        return true;
    }

    public bool Has(string id) => Find(id) != null;

    public InventoryItem Find(string id)
    {
        foreach (InventoryItem i in items) if (i.id == id) return i;
        return null;
    }

    public InventoryItem FindKind(InventoryItem.Kind kind)
    {
        foreach (InventoryItem i in items) if (i.kind == kind) return i;
        return null;
    }

    public void Remove(InventoryItem item)
    {
        if (!items.Remove(item)) return;
        if (item.model) Destroy(item.model);
        Changed?.Invoke();
    }

    // ======================================================================
    // Opening and closing
    // ======================================================================

    void Update()
    {
        if (busy || ExamineView.IsBusy) return;
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        bool toggle = (kb != null && kb.tabKey.wasPressedThisFrame) || (pad != null && pad.selectButton.wasPressedThisFrame);

        if (!IsOpen)
        {
            if (toggle && !GameMenu.Open && GameMenu.PlayerCanOpen()) StartCoroutine(OpenMenu());
            return;
        }

        bool close = toggle || (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
        if (close) { StartCoroutine(CloseMenu()); return; }
        MenuInput(kb, pad);
        Refresh();
    }

    IEnumerator OpenMenu()
    {
        busy = true;
        GameMenu.Push(true);
        Play(openSound);

        RenderTexture blur = null;
        yield return ScreenBlur.Capture(1.5f, rt => blur = rt);
        backdrop.texture = blur;

        IsOpen = true;
        selected = Mathf.Clamp(selected, 0, slots - 1);
        canvas.gameObject.SetActive(true);
        Refresh();
        while (group.alpha < 1f)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime * 7f);
            UpdateMonitor();
            yield return null;
        }
        busy = false;
    }

    IEnumerator CloseMenu()
    {
        busy = true;
        Play(closeSound);
        while (group.alpha > 0f)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, 0f, Time.unscaledDeltaTime * 8f);
            yield return null;
        }
        canvas.gameObject.SetActive(false);
        ExamineStage.Instance.Hide();
        if (backdrop.texture is RenderTexture rt) { rt.Release(); Destroy(rt); }
        backdrop.texture = null;
        IsOpen = false;
        GameMenu.Pop();
        yield return null; // let this frame's key press finish
        busy = false;
    }

    // ======================================================================
    // Inside the menu
    // ======================================================================

    void MenuInput(Keyboard kb, Gamepad pad)
    {
        int rows = Mathf.CeilToInt(slots / (float)columns);
        int move = 0;
        if (kb != null)
        {
            if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) move = 1;
            if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) move = -1;
            if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) move = columns;
            if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) move = -columns;
        }
        if (pad != null)
        {
            if (pad.dpad.right.wasPressedThisFrame) move = 1;
            if (pad.dpad.left.wasPressedThisFrame) move = -1;
            if (pad.dpad.down.wasPressedThisFrame) move = columns;
            if (pad.dpad.up.wasPressedThisFrame) move = -columns;
        }
        if (move != 0)
        {
            int next = selected + move;
            if (Mathf.Abs(move) == 1) next = (selected / columns) * columns + ((selected % columns) + move + columns) % columns; // wrap within the row
            else next = ((selected + move) % (rows * columns) + rows * columns) % (rows * columns);
            if (next < slots && next != selected) { selected = next; Play(moveSound); }
        }

        // mouse: hover picks, left click uses, right click examines
        Mouse mouse = Mouse.current;
        bool clickUse = false, clickExamine = false;
        if (mouse != null)
        {
            for (int i = 0; i < slotViews.Count; i++)
            {
                if (!UIUtil.MouseOver(slotViews[i].rect)) continue;
                if (mouse.delta.ReadValue().sqrMagnitude > 0.01f && selected != i) { selected = i; Play(moveSound); }
                if (mouse.leftButton.wasPressedThisFrame) { selected = i; clickUse = true; }
                if (mouse.rightButton.wasPressedThisFrame) { selected = i; clickExamine = true; }
            }
            if (UIUtil.MouseOver(preview.rectTransform) && mouse.leftButton.wasPressedThisFrame) clickExamine = true;
        }

        bool use = clickUse || (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                   || (pad != null && pad.buttonSouth.wasPressedThisFrame);
        bool examine = clickExamine || (kb != null && kb.xKey.wasPressedThisFrame) || (pad != null && pad.buttonWest.wasPressedThisFrame);

        InventoryItem item = selected < items.Count ? items[selected] : null;
        if (item == null) return;
        if (use) Use(item);
        else if (examine) StartCoroutine(Examine(item));
    }

    void Use(InventoryItem item)
    {
        switch (item.kind)
        {
            case InventoryItem.Kind.Flashlight:
                PlayerFlashlight fl = PlayerFlashlight.Get(gameObject);
                fl.SetEquipped(!fl.Equipped, true);
                Play(useSound);
                ShowStatus(fl.Equipped ? "Flashlight out. Press F to put it away." : "Flashlight put away. Press F to take it out.");
                break;
            default:
                Play(denySound);
                ShowStatus("You can't use that here.");
                break;
        }
    }

    IEnumerator Examine(InventoryItem item)
    {
        busy = true;
        group.alpha = 0f; // hide the menu while examining (it stays paused)
        bool equip = false, done = false;
        ExamineView.Open(item, false, e => { equip = e; done = true; });
        // the examine screen pops its own pause; keep ours
        while (!done) yield return null;
        if (equip && item.kind == InventoryItem.Kind.Flashlight) PlayerFlashlight.Get(gameObject).SetEquipped(true, true);
        group.alpha = 1f;
        busy = false;
    }

    void ShowStatus(string text)
    {
        status.text = text;
        statusTimer = 3f;
    }

    void Play(AudioClip clip)
    {
        if (clip) audioSource.PlayOneShot(clip, volume);
    }

    // Keeps everything on screen up to date.
    void Refresh()
    {
        PlayerFlashlight fl = PlayerFlashlight.Current;
        for (int i = 0; i < slotViews.Count; i++)
        {
            Slot s = slotViews[i];
            InventoryItem item = i < items.Count ? items[i] : null;
            s.icon.texture = item != null ? item.icon : null;
            s.icon.enabled = item != null && item.icon;
            bool sel = i == selected;
            float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 5f);
            UIUtil.SetBorderColor(s.rect, sel ? new Color(0.86f, 0.74f, 0.38f, 0.8f) : new Color(0.62f, 0.6f, 0.55f, 0.35f));
            s.fill.color = sel ? new Color(0.25f, 0.2f, 0.08f, 0.35f) : new Color(0.03f, 0.03f, 0.03f, 0.38f);
            s.corners.SetActive(sel);
            foreach (Image c in s.corners.GetComponentsInChildren<Image>()) c.color = new Color(0.86f, 0.74f, 0.38f, pulse);
            s.number.color = sel ? new Color(0.86f, 0.74f, 0.38f) : new Color(0.6f, 0.59f, 0.55f, 0.7f);
            string tag = "";
            if (item != null && item.kind == InventoryItem.Kind.Flashlight && fl && fl.Equipped) tag = fl.IsOn ? "ON" : "EQUIPPED";
            s.tag.text = tag;
        }

        InventoryItem cur = selected < items.Count ? items[selected] : null;
        ExamineStage stage = ExamineStage.Instance;
        if (cur != null && cur.model)
        {
            stage.Show(cur.model, cur.viewRotation);
            stage.Rotate(Time.unscaledDeltaTime * 25f, 0f);   // slowly turning
            preview.texture = stage.View;
            preview.enabled = true;
            previewEmpty.enabled = false;
            itemName.text = cur.displayName.ToUpperInvariant();
            itemDesc.text = cur.description;
        }
        else
        {
            stage.Hide();
            preview.enabled = false;
            previewEmpty.enabled = true;
            itemName.text = "";
            itemDesc.text = cur == null && items.Count == 0 ? "You aren't carrying anything." : "";
        }

        string useWord = "Use";
        if (cur != null && cur.kind == InventoryItem.Kind.Flashlight) useWord = fl && fl.Equipped ? "Put Away" : "Equip";
        hints.text = "WASD / MOUSE  Select          E / CLICK  " + useWord + "          X / RIGHT CLICK  Examine          TAB  Close";

        statusTimer -= Time.unscaledDeltaTime;
        status.enabled = statusTimer > 0f;
        UpdateMonitor();
    }

    void UpdateMonitor()
    {
        if (!health || !ecg) return;
        Color c; float bpm, amp, noise, irr; string label;
        switch (health.State)
        {
            case PlayerHealth.Condition.Danger:
                if (healthHud) Style(healthHud.danger, out c, out bpm, out amp, out noise, out irr, out label);
                else { c = new Color(1f, 0.18f, 0.15f); bpm = 140f; amp = 0.6f; noise = 0.07f; irr = 0.3f; label = "DANGER"; }
                break;
            case PlayerHealth.Condition.Caution:
                if (healthHud) Style(healthHud.caution, out c, out bpm, out amp, out noise, out irr, out label);
                else { c = new Color(1f, 0.78f, 0.15f); bpm = 100f; amp = 0.75f; noise = 0.03f; irr = 0.08f; label = "CAUTION"; }
                break;
            default:
                if (healthHud) Style(healthHud.fine, out c, out bpm, out amp, out noise, out irr, out label);
                else { c = new Color(0.35f, 1f, 0.45f); bpm = 68f; amp = 0.85f; noise = 0.01f; irr = 0.02f; label = "FINE"; }
                break;
        }
        ecg.color = c;
        ecg.bpm = bpm;
        ecg.amplitude = amp;
        ecg.noise = noise;
        ecg.irregularity = irr;
        conditionText.text = label;
        Color lc = c;
        if (health.State == PlayerHealth.Condition.Danger) lc.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
        conditionText.color = lc;
        bpmText.text = Mathf.RoundToInt(bpm) + " BPM";
        bpmText.color = new Color(c.r, c.g, c.b, 0.7f);
    }

    static void Style(HealthHUD.ConditionStyle s, out Color c, out float bpm, out float amp, out float noise, out float irr, out string label)
    {
        c = s.color; bpm = s.bpm; amp = s.amplitude; noise = s.noise; irr = s.irregularity; label = s.label;
    }

    // ======================================================================
    // Building the screen (1920x1080 layout)
    // ======================================================================

    void Build()
    {
        Font f = font ? font : UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Inventory Canvas", 200);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        Color accent = new Color(0.86f, 0.74f, 0.38f);          // tarnished yellow
        Color line = new Color(0.62f, 0.6f, 0.55f, 0.45f);
        Color panel = new Color(0.02f, 0.02f, 0.02f, 0.55f);
        Color text = new Color(0.93f, 0.92f, 0.88f);
        Color dim = new Color(0.6f, 0.59f, 0.55f);

        // blurred game behind, darkened at the edges, with faint scanlines
        backdrop = UIUtil.Raw("Blurred Background", canvas.transform);
        UIUtil.Stretch(backdrop.rectTransform);
        backdrop.color = new Color(0.5f, 0.5f, 0.5f, 1f);
        Image tint = UIUtil.Image("Tint", canvas.transform, new Color(0.02f, 0.015f, 0f, 0.35f));
        UIUtil.Stretch(tint.rectTransform);
        RawImage vignette = UIUtil.Raw("Vignette", canvas.transform);
        UIUtil.Stretch(vignette.rectTransform);
        vignette.texture = VignetteTexture();
        RawImage scan = UIUtil.Raw("Scanlines", canvas.transform);
        UIUtil.Stretch(scan.rectTransform);
        scan.texture = ScanlineTexture();
        scan.uvRect = new Rect(0f, 0f, 1f, 1080f / 4f);
        scan.color = new Color(1f, 1f, 1f, 0.5f);

        // header
        Text title = UIUtil.Text("Title", canvas.transform, f, 52, text, TextAnchor.LowerLeft);
        title.fontStyle = FontStyle.Bold;
        title.text = "INVENTORY";
        UIUtil.Place(title.rectTransform, 120f, 48f, 700f, 70f);
        Text who = UIUtil.Text("Name", canvas.transform, f, 22, dim, TextAnchor.LowerRight);
        who.text = "RODIN RÊVERIE   /   JAUNE ASYLUM";
        UIUtil.Place(who.rectTransform, 1000f, 48f, 800f, 60f);
        Image rule = UIUtil.Image("Rule", canvas.transform, accent);
        UIUtil.Place(rule.rectTransform, 120f, 124f, 1680f, 2f);
        Image ruleTick = UIUtil.Image("Rule Tick", canvas.transform, accent);
        UIUtil.Place(ruleTick.rectTransform, 120f, 118f, 90f, 6f);

        // heart monitor
        Label(f, "CONDITION", 120f, 146f, accent);
        RectTransform monitor = UIUtil.Box("Monitor", canvas.transform, line, new Color(0f, 0.025f, 0.012f, 0.6f), 1f);
        UIUtil.Place(monitor, 120f, 176f, 520f, 190f);
        Corners(monitor, accent, 18f, 3f);
        RectTransform graphRect = UIUtil.Rect("ECG", monitor);
        graphRect.anchorMin = Vector2.zero; graphRect.anchorMax = Vector2.one;
        graphRect.offsetMin = new Vector2(14f, 46f); graphRect.offsetMax = new Vector2(-14f, -14f);
        ecg = graphRect.gameObject.AddComponent<EcgGraph>();
        ecg.raycastTarget = false;
        conditionText = UIUtil.Text("Condition", monitor, f, 30, Color.green, TextAnchor.MiddleLeft);
        conditionText.fontStyle = FontStyle.Bold;
        BottomStrip(conditionText.rectTransform);
        bpmText = UIUtil.Text("BPM", monitor, f, 18, Color.green, TextAnchor.MiddleRight);
        BottomStrip(bpmText.rectTransform);

        // big preview of the selected item: no box, just corner marks
        RectTransform previewBox = UIUtil.Rect("Preview", canvas.transform);
        UIUtil.Place(previewBox, 120f, 396f, 520f, 494f);
        Corners(previewBox, line, 34f, 2f);
        preview = UIUtil.Raw("Item", previewBox);
        preview.rectTransform.anchorMin = preview.rectTransform.anchorMax = preview.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        preview.rectTransform.sizeDelta = new Vector2(480f, 480f);
        preview.material = ChromaKey.Material;
        previewEmpty = UIUtil.Text("Empty", previewBox, f, 24, new Color(0.45f, 0.45f, 0.43f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(previewEmpty.rectTransform);
        previewEmpty.text = "- EMPTY -";

        // the item slots: see-through, numbered, with corner marks on the selected one
        float size = 210f, gap = 20f, x0 = 760f, y0 = 176f;
        Label(f, "ITEMS", x0, 146f, accent);
        for (int i = 0; i < slots; i++)
        {
            int cx = i % columns, cy = i / columns;
            var s = new Slot();
            s.rect = UIUtil.Box("Slot " + (i + 1), canvas.transform, line, new Color(0.03f, 0.03f, 0.03f, 0.38f), 1f);
            UIUtil.Place(s.rect, x0 + cx * (size + gap), y0 + cy * (size + gap), size, size);
            s.fill = s.rect.GetComponent<Image>();
            s.icon = UIUtil.Raw("Icon", s.rect);
            UIUtil.Stretch(s.icon.rectTransform, 18f);
            s.icon.material = ChromaKey.Material;
            s.number = UIUtil.Text("Number", s.rect, f, 16, dim, TextAnchor.UpperLeft);
            UIUtil.Stretch(s.number.rectTransform, 8f);
            s.number.text = (i + 1).ToString("00");
            s.tag = UIUtil.Text("Tag", s.rect, f, 18, new Color(0.55f, 1f, 0.6f), TextAnchor.LowerRight);
            UIUtil.Stretch(s.tag.rectTransform, 10f);
            s.corners = Corners(s.rect, accent, 26f, 4f).gameObject;
            slotViews.Add(s);
        }

        // name and description of the selected item
        int rows = Mathf.CeilToInt(slots / (float)columns);
        float infoY = y0 + rows * (size + gap) + 10f;
        float infoW = columns * (size + gap) - gap;
        RectTransform info = UIUtil.Box("Info", canvas.transform, line, panel, 1f);
        UIUtil.Place(info, x0, infoY, infoW, Mathf.Max(160f, 890f - infoY));
        Image infoBar = UIUtil.Image("Bar", info, accent);
        infoBar.rectTransform.anchorMin = new Vector2(0f, 0f); infoBar.rectTransform.anchorMax = new Vector2(0f, 1f);
        infoBar.rectTransform.pivot = new Vector2(0f, 0.5f);
        infoBar.rectTransform.offsetMin = new Vector2(0f, 0f); infoBar.rectTransform.offsetMax = new Vector2(5f, 0f);
        itemName = UIUtil.Text("Name", info, f, 34, accent, TextAnchor.UpperLeft);
        itemName.fontStyle = FontStyle.Bold;
        UIUtil.Place(itemName.rectTransform, 30f, 16f, infoW - 60f, 44f);
        itemDesc = UIUtil.Text("Description", info, f, 24, new Color(0.84f, 0.83f, 0.79f), TextAnchor.UpperLeft);
        UIUtil.Place(itemDesc.rectTransform, 30f, 66f, infoW - 60f, 100f);
        status = UIUtil.Text("Status", info, f, 22, accent, TextAnchor.LowerLeft);
        status.rectTransform.anchorMin = Vector2.zero; status.rectTransform.anchorMax = new Vector2(1f, 0f);
        status.rectTransform.pivot = new Vector2(0f, 0f);
        status.rectTransform.offsetMin = new Vector2(30f, 12f); status.rectTransform.offsetMax = new Vector2(-24f, 44f);
        status.enabled = false;

        // control hints along the bottom, over a faint strip
        Image strip = UIUtil.Image("Hint Strip", canvas.transform, new Color(0f, 0f, 0f, 0.45f));
        RectTransform sr = strip.rectTransform;
        sr.anchorMin = new Vector2(0f, 0f); sr.anchorMax = new Vector2(1f, 0f); sr.pivot = new Vector2(0.5f, 0f);
        sr.anchoredPosition = new Vector2(0f, 40f); sr.sizeDelta = new Vector2(0f, 52f);
        hints = UIUtil.Text("Hints", strip.transform, f, 22, dim, TextAnchor.MiddleCenter);
        UIUtil.Stretch(hints.rectTransform);

        canvas.gameObject.SetActive(false);
    }

    void Label(Font f, string word, float x, float y, Color c)
    {
        Text t = UIUtil.Text(word, canvas.transform, f, 18, c, TextAnchor.LowerLeft);
        t.text = word;
        UIUtil.Place(t.rectTransform, x, y, 400f, 26f);
    }

    // Four L-shaped marks in the corners of a box.
    static RectTransform Corners(RectTransform box, Color c, float length, float thick)
    {
        RectTransform root = UIUtil.Rect("Corners", box);
        UIUtil.Stretch(root, -thick);
        for (int i = 0; i < 4; i++)
        {
            Vector2 corner = new Vector2(i % 2, i / 2);
            for (int k = 0; k < 2; k++)
            {
                Image bar = UIUtil.Image("Corner", root, c);
                RectTransform r = bar.rectTransform;
                r.anchorMin = r.anchorMax = r.pivot = corner;
                r.anchoredPosition = Vector2.zero;
                r.sizeDelta = k == 0 ? new Vector2(length, thick) : new Vector2(thick, length);
            }
        }
        return root;
    }

    static Texture2D vignetteTex, scanTex;

    static Texture2D VignetteTexture()
    {
        if (vignetteTex) return vignetteTex;
        const int n = 128;
        vignetteTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x / (n - 1f)) * 2f - 1f, dy = (y / (n - 1f)) * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy);
                vignetteTex.SetPixel(x, y, new Color(0f, 0f, 0f, Mathf.Clamp01((d - 0.55f) * 1.4f) * 0.85f));
            }
        vignetteTex.Apply();
        return vignetteTex;
    }

    static Texture2D ScanlineTexture()
    {
        if (scanTex) return scanTex;
        scanTex = new Texture2D(1, 4, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
        scanTex.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.35f));
        scanTex.SetPixel(0, 1, new Color(0f, 0f, 0f, 0f));
        scanTex.SetPixel(0, 2, new Color(0f, 0f, 0f, 0f));
        scanTex.SetPixel(0, 3, new Color(0f, 0f, 0f, 0f));
        scanTex.Apply();
        return scanTex;
    }

    static void BottomStrip(RectTransform r)
    {
        r.anchorMin = new Vector2(0f, 0f);
        r.anchorMax = new Vector2(1f, 0f);
        r.pivot = new Vector2(0.5f, 0f);
        r.offsetMin = new Vector2(16f, 6f);
        r.offsetMax = new Vector2(-16f, 44f);
    }
}
