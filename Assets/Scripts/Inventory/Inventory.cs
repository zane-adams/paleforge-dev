using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Resident Evil style inventory. Put this on the Player.
// Three tabs: ITEMS, MAP (also opened with M) and FILES (notes you've read).
// Switch tabs with 1 / 2 / 3, clicking them, or L1 / R1 on a controller.
// Tab opens it: the game pauses, the view behind blurs, and you see your heart monitor,
// your items, and a turning preview of the selected one.
//   WASD / arrows / mouse  pick an item
//   E / Enter / click      use it (the flashlight or a gun: take it out or put it away)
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
    [Tooltip("Played when a health spray is used. Empty = a built-in spray hiss.")]
    public AudioClip healSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Tooltip("Optional font for the menu text (empty = Unity's default).")]
    public Font font;

    public readonly List<InventoryItem> items = new List<InventoryItem>();
    public readonly List<NoteData> notes = new List<NoteData>();
    public enum Tab { Items, Map, Files }
    public Tab CurrentTab { get; private set; }
    public event Action Changed;
    public bool IsOpen { get; private set; }

    // ---------------- UI ----------------
    private Canvas canvas;
    private CanvasGroup group;
    private RawImage backdrop, preview;
    private Text previewEmpty, itemName, itemDesc;
    private HintLine status, hints;   // can show controller button icons
    private Vector2Int stickDir;      // stick held in this direction (for repeat while held)
    private float stickRepeat;
    private EcgGraph ecg;
    private RectTransform itemsPage;
    private MapPage mapPage;
    private FilesPage filesPage;
    private Text[] tabLabels;
    private RectTransform tabTick;
    private HintLine tabKeys;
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
        public GameObject bar;        // condition bar (knife)
        public RectTransform barFill;
        public Image barFillImage;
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
        // ammo of a kind you already carry goes on the same stack (no new slot)
        if (item.IsAmmo)
        {
            InventoryItem stack = FindKind(item.kind);
            if (stack != null)
            {
                stack.count += Mathf.Max(0, item.count);
                Changed?.Invoke();
                return true;
            }
        }
        if (IsFull) return false;
        if (source && !item.model) item.model = ModelUtil.MakeTemplate(source, modelStore);
        if (item.model && !item.icon) item.icon = ExamineStage.Instance.RenderIcon(item.model, item.viewRotation);
        if (item.IsAmmo && item.model) RememberAmmoLook(item);
        items.Add(item);
        // the flashlight needs its hand-held part on the player so F works straight away
        if (item.kind == InventoryItem.Kind.Flashlight) PlayerFlashlight.Get(gameObject);
        Changed?.Invoke();
        return true;
    }

    public bool Has(string id) => Find(id) != null;

    // Can this be picked up? (a free slot, or ammo that joins a stack you already have)
    public bool CanTake(InventoryItem.Kind kind) => kind == InventoryItem.Kind.Map || kind == InventoryItem.Kind.Document
                                                    || !IsFull || (IsAmmoKind(kind) && FindKind(kind) != null);

    // ---------------- files (notes, logbooks) ----------------

    // Adds a note to the Files tab. Returns false if it was already there.
    public bool AddNote(NoteData note, GameObject source)
    {
        foreach (NoteData n in notes)
            if (n.id == note.id) { if (!note.model) note.model = n.model; return false; }
        if (source && !note.model) note.model = ModelUtil.MakeTemplate(source, modelStore);
        notes.Add(note);
        Changed?.Invoke();
        return true;
    }

    public bool HasNote(string id) => notes.Exists(n => n.id == id);

    // ---------------- using an item on something (a locked door) ----------------
    // Opens the items with everything blacked out except what canUse allows.
    // done gets the item the player chose, or null if they backed out.

    private Func<InventoryItem, bool> useFilter;
    private Action<InventoryItem> useDone;
    private InventoryItem usePicked;
    public bool UseMode => useFilter != null;

    public void OpenForUse(Func<InventoryItem, bool> canUse, Action<InventoryItem> done)
    {
        if (IsOpen || busy || canvas == null) { done?.Invoke(null); return; }
        useFilter = canUse ?? (i => false);
        useDone = done;
        usePicked = null;
        int k = items.FindIndex(i => useFilter(i));
        if (k >= 0) selected = k;   // start on the item that fits
        StartCoroutine(OpenMenu(Tab.Items));
    }

    void FinishUse()
    {
        if (useFilter == null) return;
        Action<InventoryItem> cb = useDone;
        InventoryItem picked = usePicked;
        useFilter = null;
        useDone = null;
        usePicked = null;
        cb?.Invoke(picked);
    }

    // ---------------- reading notes from somewhere else (e.g. the breaker box puzzle) ----------------
    // Opens straight to the Files tab, even while another screen has the game paused. closed runs when it shuts.
    private Action readDone;

    public void OpenFilesTab(Action closed)
    {
        if (IsOpen || busy || canvas == null) { closed?.Invoke(); return; }
        readDone = closed;
        StartCoroutine(OpenMenu(Tab.Files));
    }

    void FinishReading()
    {
        Action rd = readDone;
        readDone = null;
        rd?.Invoke();
    }

    bool Usable(InventoryItem item)
    {
        if (UseMode) return item != null && useFilter(item);
        if (CombineMode) return item != null && (item == combineFirst || ItemCombos.Find(combineFirst, item) != null);
        return true;
    }

    // ---------------- combining two items (Resident Evil style) ----------------
    // Press C / Triangle on an item, then pick what to combine it with.
    // The recipes are set on an Item Combos component in the scene.

    private InventoryItem combineFirst;
    public bool CombineMode => combineFirst != null && items.Contains(combineFirst);

    void StartCombine(InventoryItem item)
    {
        if (!items.Exists(o => o != item && ItemCombos.Find(item, o) != null))
        {
            Play(denySound);
            ShowStatus("There's nothing to combine the " + item.displayName + " with.");
            return;
        }
        combineFirst = item;
        Play(moveSound);
        int k = items.FindIndex(o => o != item && ItemCombos.Find(item, o) != null);
        if (k >= 0) selected = k;   // start on what it goes with
        status.Content = "Combine the " + item.displayName + " with...";
        statusTimer = 9999f;
    }

    void CancelCombine()
    {
        combineFirst = null;
        statusTimer = 0f;
    }

    void FinishCombine(InventoryItem second)
    {
        InventoryItem first = combineFirst;
        if (second == first) { Play(moveSound); CancelCombine(); return; }
        ItemCombos.Recipe r = ItemCombos.Find(first, second);
        if (r == null) { Play(denySound); ShowStatus("Those don't go together."); return; }

        combineFirst = null;
        var made = new InventoryItem
        {
            id = r.resultName,
            displayName = r.resultName,
            description = r.resultDescription,
            kind = InventoryItem.Kind.Item,
            viewRotation = r.resultViewRotation
        };
        GameObject look = r.Look;
        if (!look)
        {
            // no look set for the result: it keeps the look of the first item
            made.model = first.model; made.icon = first.icon; made.viewRotation = first.viewRotation;
            first.model = null;
        }
        Remove(first);
        Remove(second);
        Add(made, look);
        selected = Mathf.Max(0, items.IndexOf(made));
        Play(useSound);
        ShowStatus("Made the " + made.displayName + ".");
        StartCoroutine(Examine(made));   // show what you made
    }

    // A hidden copy of something's look, for showing it in menus.
    public GameObject KeepModel(GameObject source) => source ? ModelUtil.MakeTemplate(source, modelStore) : null;

    static bool IsAmmoKind(InventoryItem.Kind k) => k == InventoryItem.Kind.PistolAmmo || k == InventoryItem.Kind.ShotgunAmmo;

    // ---------------- ammo (the guns use these for their spare ammo) ----------------

    public int AmmoCount(InventoryItem.Kind kind)
    {
        InventoryItem stack = FindKind(kind);
        return stack != null ? stack.count : 0;
    }

    // Sets how much of this ammo you carry. An empty box disappears from the inventory.
    public void SetAmmoCount(InventoryItem.Kind kind, int count)
    {
        InventoryItem stack = FindKind(kind);
        if (stack == null)
        {
            if (count <= 0 || IsFull) return;
            stack = new InventoryItem
            {
                id = kind.ToString(),
                displayName = kind == InventoryItem.Kind.ShotgunAmmo ? "Shotgun Shells" : "Pistol Ammo",
                description = "",
                kind = kind
            };
            GiveAmmoLook(stack);   // a stack made from nothing (a save, unloading a gun) still looks like ammo
            items.Add(stack);
        }
        if (stack.count == count) return;
        stack.count = count;
        if (count <= 0) Remove(stack);
        else Changed?.Invoke();
    }

    // ---------------- how ammo looks ----------------
    // Ammo stacks can be made without picking anything up (loading a save, unloading a gun), so the
    // look of each ammo kind is kept: from the first box you picked up, or from one lying in the level.

    private class AmmoLook { public GameObject model; public Vector3 viewRotation; public string name, description; }
    private readonly Dictionary<InventoryItem.Kind, AmmoLook> ammoLooks = new Dictionary<InventoryItem.Kind, AmmoLook>();

    void RememberAmmoLook(InventoryItem item)
    {
        if (ammoLooks.ContainsKey(item.kind)) return;
        ammoLooks[item.kind] = new AmmoLook
        {
            model = ModelUtil.MakeTemplate(item.model, modelStore),   // its own copy (the stack's goes when it runs out)
            viewRotation = item.viewRotation,
            name = item.displayName,
            description = item.description
        };
    }

    void GiveAmmoLook(InventoryItem stack)
    {
        if (!ammoLooks.TryGetValue(stack.kind, out AmmoLook look) || !look.model)
        {
            // never picked any up: borrow the look of a box of it somewhere in the level
            ItemPickup src = null;
            foreach (ItemPickup p in FindObjectsByType<ItemPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!p || p.kind != stack.kind) continue;
                bool visible = false;
                foreach (Renderer r in p.GetComponentsInChildren<Renderer>(true)) if (r.enabled && !(r is SpriteRenderer)) { visible = true; break; }
                if (!visible) continue;
                src = p;
                break;
            }
            if (!src) return;
            look = new AmmoLook
            {
                model = ModelUtil.MakeTemplate(src.gameObject, modelStore),
                viewRotation = src.viewRotation,
                name = src.itemName,
                description = src.description
            };
            ammoLooks[stack.kind] = look;
        }
        stack.model = ModelUtil.MakeTemplate(look.model, modelStore);
        stack.viewRotation = look.viewRotation;
        if (!string.IsNullOrEmpty(look.name)) stack.displayName = look.name;
        if (string.IsNullOrEmpty(stack.description)) stack.description = look.description;
        if (stack.model && ExamineStage.Instance) stack.icon = ExamineStage.Instance.RenderIcon(stack.model, stack.viewRotation);
    }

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

    // ---------------- checkpoint: what you carried when the boss fight started ----------------

    class SavedItem { public InventoryItem item; public int count; public float durability; public GameObject model; }
    private List<SavedItem> checkpoint;
    private int savedPistol = -1, savedShotgun = -1;
    public bool HasCheckpoint => checkpoint != null;

    public void SaveCheckpoint()
    {
        ClearCheckpoint();
        checkpoint = new List<SavedItem>();
        foreach (InventoryItem i in items)
        {
            GameObject copy = null;
            if (i.model)
            {
                copy = Instantiate(i.model, modelStore);   // in case the item gets used up (its model is destroyed then)
                copy.name = i.model.name;
            }
            checkpoint.Add(new SavedItem { item = i, count = i.count, durability = i.durability, model = copy });
        }
        Pistol pistol = FindFirstObjectByType<Pistol>(FindObjectsInactive.Include);
        Shotgun shotgun = FindFirstObjectByType<Shotgun>(FindObjectsInactive.Include);
        savedPistol = pistol ? pistol.LoadedAmmo : -1;
        savedShotgun = shotgun ? shotgun.LoadedAmmo : -1;
    }

    public void ClearCheckpoint()
    {
        if (checkpoint != null)
            foreach (SavedItem s in checkpoint) if (s.model) Destroy(s.model);
        checkpoint = null;
    }

    // Back to exactly what you had at the checkpoint: things picked up since are gone, things used up come back.
    public void RestoreCheckpoint()
    {
        if (checkpoint == null) return;
        var keep = new HashSet<InventoryItem>();
        foreach (SavedItem s in checkpoint) keep.Add(s.item);

        foreach (InventoryItem i in items.ToArray())
        {
            if (keep.Contains(i)) continue;
            if (i.CanEquip && ItemActions.IsEquipped(i.kind, gameObject)) ItemActions.SetEquipped(i.kind, gameObject, false);
            if (i.model) Destroy(i.model);
        }
        items.Clear();

        foreach (SavedItem s in checkpoint)
        {
            s.item.count = s.count;
            s.item.durability = s.durability;
            if (!s.item.model && s.model)
            {
                s.item.model = Instantiate(s.model, modelStore);
                s.item.model.name = s.model.name;
            }
            items.Add(s.item);
        }

        Pistol pistol = FindFirstObjectByType<Pistol>(FindObjectsInactive.Include);
        Shotgun shotgun = FindFirstObjectByType<Shotgun>(FindObjectsInactive.Include);
        if (pistol && savedPistol >= 0) pistol.SetLoaded(savedPistol);
        if (shotgun && savedShotgun >= 0) shotgun.SetLoaded(savedShotgun);
        Changed?.Invoke();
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

    private float stuckTimer;

    void Update()
    {
        // safety net: the game says a menu is open but none is, so unpause and carry on
        if (!IsOpen && !busy && !ExamineView.IsBusy && !DocumentView.IsBusy && !DoorLockView.IsBusy && !YellowGrowth.IsBusy && !FuseBox.IsBusy && !SteamValve.IsBusy && !KeycardReader.IsBusy && !MainMenu.IsOpen && GameMenu.Open)
        {
            stuckTimer += Time.unscaledDeltaTime;
            if (stuckTimer > 0.5f)
            {
                Debug.LogWarning("Inventory: the game was left paused with no menu open. Unpausing.");
                GameMenu.ForceReset();
                stuckTimer = 0f;
            }
        }
        else stuckTimer = 0f;

        if (busy || ExamineView.IsBusy || DocumentView.IsBusy) return;
        Keyboard kb = Keyboard.current;
        Gamepad pad = Gamepad.current;
        bool toggle = (kb != null && kb.tabKey.wasPressedThisFrame) || (pad != null && pad.selectButton.wasPressedThisFrame);

        if (!IsOpen)
        {
            bool canOpen = !GameMenu.Open && GameMenu.PlayerCanOpen();
            if (toggle && canOpen) StartCoroutine(OpenMenu(Tab.Items));
            else if (MapKeyPressed(kb, pad) && canOpen) StartCoroutine(OpenMenu(Tab.Map));
            return;
        }

        bool close = toggle || (kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
        if (close && CombineMode) { Play(moveSound); CancelCombine(); close = false; }   // back out of combining, not the menu
        if (close) { StartCoroutine(CloseMenu()); return; }
        // tabs: 1 / 2 / 3, click, L1 / R1, and M jumps to the map (or closes it). Not while picking an item to use.
        int to = -1;
        Mouse mouse = Mouse.current;
        if (!UseMode && !CombineMode)
        {
        if (kb != null)
        {
            if (kb.digit1Key.wasPressedThisFrame) to = 0;
            if (kb.digit2Key.wasPressedThisFrame) to = 1;
            if (kb.digit3Key.wasPressedThisFrame) to = 2;
        }
        if (pad != null)
        {
            if (pad.leftShoulder.wasPressedThisFrame) to = ((int)CurrentTab + 2) % 3;
            if (pad.rightShoulder.wasPressedThisFrame) to = ((int)CurrentTab + 1) % 3;
        }
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            for (int i = 0; i < tabLabels.Length; i++)
                if (UIUtil.MouseOver(tabLabels[i].rectTransform)) to = i;
        if (MapKeyPressed(kb, pad))
        {
            if (CurrentTab == Tab.Map) { StartCoroutine(CloseMenu()); return; }
            to = (int)Tab.Map;
        }
        }
        if (to >= 0 && to != (int)CurrentTab) { SetTab((Tab)to); Play(moveSound); }

        if (CurrentTab == Tab.Items) MenuInput(kb, pad);
        else if (CurrentTab == Tab.Map) mapPage.HandleInput(kb, pad, mouse);
        else FilesInput(kb, pad, mouse);
        Refresh();
    }

    static bool MapKeyPressed(Keyboard kb, Gamepad pad)
    {
        if (kb != null && kb.mKey.wasPressedThisFrame) return true;
        // the PlayStation touchpad (other controllers: open the inventory and press R1)
        return pad is UnityEngine.InputSystem.DualShock.DualShockGamepad ds && ds.touchpadButton.wasPressedThisFrame;
    }

    void SetTab(Tab t)
    {
        CurrentTab = t;
        itemsPage.gameObject.SetActive(t == Tab.Items);
        mapPage.Show(t == Tab.Map);
        filesPage.Show(t == Tab.Files);
        if (t == Tab.Map) mapPage.Open();
        if (t != Tab.Items && ExamineStage.Instance) ExamineStage.Instance.Hide();
    }

    void FilesInput(Keyboard kb, Gamepad pad, Mouse mouse)
    {
        int move = 0;
        if (kb != null && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame)) move = -1;
        if (kb != null && (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame)) move = 1;
        if (pad != null)
        {
            if (pad.dpad.up.wasPressedThisFrame) move = -1;
            if (pad.dpad.down.wasPressedThisFrame) move = 1;
            Vector2Int dir = StickDirection(pad);
            if (dir != stickDir) { stickDir = dir; stickRepeat = 0.4f; if (dir.y != 0) move = -dir.y; }
            else if (dir.y != 0 && (stickRepeat -= Time.unscaledDeltaTime) <= 0f) { stickRepeat = 0.16f; move = -dir.y; }
        }
        bool read = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                 || (pad != null && pad.buttonSouth.wasPressedThisFrame);
        if (move != 0) Play(moveSound);
        NoteData note = filesPage.HandleInput(notes, move, read, mouse);
        if (note != null) StartCoroutine(ReadNote(note));
    }

    IEnumerator ReadNote(NoteData note)
    {
        if (DocumentView.IsBusy) yield break;
        busy = true;
        group.alpha = 0f;   // the reading screen takes over (still paused)
        try
        {
            bool done = false;
            DocumentView.Open(note, () => done = true);
            while (!done) yield return null;
        }
        finally
        {
            group.alpha = 1f;
            busy = false;
        }
    }

    void RefreshTabs()
    {
        float x = 120f;
        for (int i = 0; i < tabLabels.Length; i++)
        {
            Text t = tabLabels[i];
            bool on = i == (int)CurrentTab;
            float w = Mathf.Max(60f, t.preferredWidth);
            UIUtil.Place(t.rectTransform, x, 48f, w + 4f, 70f);
            t.color = on ? new Color(0.93f, 0.92f, 0.88f) : new Color(0.6f, 0.59f, 0.55f, 0.6f);
            if (on) UIUtil.Place(tabTick, x, 122f, w, 3f);
            x += w + 56f;
        }
        UIUtil.Place(tabKeys.Rect, x - 10f, 70f, 400f, 44f);
        tabKeys.Content = InputHints.UsingGamepad ? "{L1} {R1}" : "1  2  3";
    }

    IEnumerator OpenMenu(Tab start = Tab.Items)
    {
        busy = true;
        GameMenu.Push(true);
        Play(openSound);
        bool done = false;
        try
        {
        RenderTexture blur = null;
        yield return ScreenBlur.Capture(1.5f, rt => blur = rt);
        backdrop.texture = blur;

        IsOpen = true;
        combineFirst = null;   // never open part-way through combining
        statusTimer = 0f;
        selected = Mathf.Clamp(selected, 0, slots - 1);
        // a stick that's already pushed (from walking) doesn't move the cursor until it's let go
        stickDir = Gamepad.current != null ? StickDirection(Gamepad.current) : Vector2Int.zero;
        stickRepeat = 9999f;
        canvas.gameObject.SetActive(true);
        SetTab(start);
        if (UseMode) { status.Content = "Use which item?"; statusTimer = 9999f; }
        Refresh();
        while (group.alpha < 1f)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, 1f, Time.unscaledDeltaTime * 7f);
            UpdateMonitor();
            yield return null;
        }
        done = true;
        }
        finally
        {
            busy = false;
            if (!done)   // something failed while opening: back out cleanly
            {
                IsOpen = false;
                if (canvas) canvas.gameObject.SetActive(false);
                GameMenu.Pop();
                FinishUse();
                FinishReading();
            }
        }
    }

    IEnumerator CloseMenu()
    {
        busy = true;
        Play(closeSound);
        try
        {
        while (group.alpha > 0f)
        {
            group.alpha = Mathf.MoveTowards(group.alpha, 0f, Time.unscaledDeltaTime * 8f);
            yield return null;
        }
        canvas.gameObject.SetActive(false);
        ExamineStage.Instance.Hide();
        if (backdrop.texture is RenderTexture rt) { rt.Release(); Destroy(rt); }
        backdrop.texture = null;
        }
        finally
        {
            if (canvas) canvas.gameObject.SetActive(false);
            if (IsOpen) { IsOpen = false; GameMenu.Pop(); }
            busy = false;
            combineFirst = null;
            statusTimer = 0f;
            FinishUse();   // tell whoever asked which item was used (or none)
            FinishReading();
        }
        yield return null; // let this frame's key press finish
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

            // left or right stick: one step per push, repeats while held
            Vector2Int dir = StickDirection(pad);
            if (dir != stickDir)
            {
                stickDir = dir;
                stickRepeat = 0.4f;
                if (dir != Vector2Int.zero) move = dir.x != 0 ? dir.x : -dir.y * columns;
            }
            else if (dir != Vector2Int.zero)
            {
                stickRepeat -= Time.unscaledDeltaTime;
                if (stickRepeat <= 0f)
                {
                    stickRepeat = 0.16f;
                    move = dir.x != 0 ? dir.x : -dir.y * columns;
                }
            }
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

        bool combine = (kb != null && kb.cKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
        bool drop = (kb != null && kb.gKey.wasPressedThisFrame) || (pad != null && pad.rightTrigger.wasPressedThisFrame);

        InventoryItem item = selected < items.Count ? items[selected] : null;
        if (item == null) return;
        if (CombineMode)
        {
            if (use || combine) FinishCombine(item);
            return;
        }
        if (combine && !UseMode) StartCombine(item);
        else if (drop && !UseMode) Drop(item);
        else if (use) Use(item);
        else if (examine) StartCoroutine(Examine(item));
    }

    // Which way a stick is pushed (whichever stick is pushed further), or zero.
    static Vector2Int StickDirection(Gamepad pad)
    {
        Vector2 l = pad.leftStick.ReadValue(), r = pad.rightStick.ReadValue();
        Vector2 v = l.sqrMagnitude >= r.sqrMagnitude ? l : r;
        if (v.magnitude < 0.55f) return Vector2Int.zero;
        if (Mathf.Abs(v.x) > Mathf.Abs(v.y)) return new Vector2Int(v.x > 0f ? 1 : -1, 0);
        return new Vector2Int(0, v.y > 0f ? 1 : -1);
    }

    void Use(InventoryItem item)
    {
        if (UseMode)
        {
            if (Usable(item)) { usePicked = item; Play(useSound); StartCoroutine(CloseMenu()); }
            else { Play(denySound); ShowStatus("That won't work here."); }
            return;
        }
        switch (item.kind)
        {
            case InventoryItem.Kind.Flashlight:
            case InventoryItem.Kind.Pistol:
            case InventoryItem.Kind.Shotgun:
            case InventoryItem.Kind.Knife:
                bool on = !ItemActions.IsEquipped(item.kind, gameObject);
                ItemActions.SetEquipped(item.kind, gameObject, on);
                Play(useSound);
                string key = ItemActions.EquipKey(item.kind);
                ShowStatus(ItemActions.IsEquipped(item.kind, gameObject)
                    ? item.displayName + " equipped. Press " + key + " to put it away."
                    : item.displayName + " put away. Press " + key + " to take it out.");
                break;
            case InventoryItem.Kind.HealthSpray:
                if (!health || health.IsDead) { Play(denySound); break; }
                if (health.Current >= health.maxHealth - 0.01f)
                {
                    Play(denySound);
                    ShowStatus("You don't need that right now.");
                    break;
                }
                health.Heal(item.healAmount > 0f ? item.healAmount : health.maxHealth);
                AudioClip spray = healSound ? healSound : Resources.Load<AudioClip>("Valve/steam_stop");   // an aerosol-style hiss
                Play(spray);
                Remove(item);
                ShowStatus("Used the " + item.displayName + ".");
                break;
            default:
                Play(denySound);
                ShowStatus(item.IsAmmo ? "Take out the " + (item.kind == InventoryItem.Kind.ShotgunAmmo ? "shotgun" : "pistol") + " and press " + InputHints.K("R", InputHints.Btn.R1) + " to reload."
                                       : "You can't use that here.");
                break;
        }
    }

    // ---------------- dropping ----------------

    // Puts the item on the floor in front of you (it can be picked up again) and takes it out of the inventory.
    void Drop(InventoryItem item)
    {
        if (item == null) return;
        if (item.CanEquip && ItemActions.IsEquipped(item.kind, gameObject)) ItemActions.SetEquipped(item.kind, gameObject, false);   // out of your hands first

        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 0.0001f ? fwd.normalized : Vector3.forward;
        Vector3 at = transform.position + fwd * 0.7f;
        DropInWorld(item, at, Quaternion.LookRotation(fwd).eulerAngles.y + UnityEngine.Random.Range(-25f, 25f));

        Remove(item);
        if (selected >= items.Count) selected = Mathf.Max(0, items.Count - 1);
        Play(moveSound ? moveSound : useSound);
        ShowStatus("Dropped the " + item.displayName + ".");
    }

    // A pickup in the world for this item, sitting on the floor at 'at'.
    GameObject DropInWorld(InventoryItem item, Vector3 at, float yaw)
    {
        GameObject go;
        if (item.model)
        {
            go = Instantiate(item.model);   // the hidden copy of how it looks
            go.SetActive(true);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * item.model.transform.rotation;
        }
        else
        {
            // nothing to show it with (e.g. ammo put together in the inventory): a small box
            go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.localScale = new Vector3(0.16f, 0.09f, 0.11f);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            Renderer br = go.GetComponent<Renderer>();
            Shader sh = Shader.Find("PS1/Lit");
            if (!sh) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (br && sh)
            {
                Material m = new Material(sh);
                Color c = item.kind == InventoryItem.Kind.ShotgunAmmo ? new Color(0.45f, 0.12f, 0.08f) : new Color(0.25f, 0.24f, 0.2f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                br.sharedMaterial = m;
            }
        }
        go.name = item.displayName;
        go.transform.position = at;

        // sit it on the floor
        float floorY = at.y - 1f;
        foreach (RaycastHit h in Physics.RaycastAll(at + Vector3.up * 1f, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider is CharacterController || h.collider.transform.IsChildOf(go.transform)) continue;
            if (h.rigidbody && !h.rigidbody.isKinematic) continue;
            if (h.point.y > floorY) floorY = h.point.y;
        }
        bool any = false;
        Bounds b = new Bounds(at, Vector3.zero);
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        go.transform.position += Vector3.up * ((floorY + 0.005f) - (any ? b.min.y : at.y));

        ItemPickup pickup = go.AddComponent<ItemPickup>();
        pickup.itemName = item.displayName;
        pickup.description = item.description;
        pickup.kind = item.kind;
        pickup.viewRotation = item.viewRotation;
        pickup.ammoAmount = Mathf.Max(1, item.count);
        pickup.knifeDurability = item.HasDurability ? Mathf.Max(1f, item.durability) : 100f;
        pickup.healAmount = item.healAmount > 0f ? item.healAmount : 100f;
        pickup.showExamineScreen = false;   // you've seen it already
        pickup.promptMessage = "";
        return go;
    }

    IEnumerator Examine(InventoryItem item)
    {
        busy = true;
        group.alpha = 0f; // hide the menu while examining (it stays paused)
        try
        {
        bool equip = false, done = false;
        ExamineView.Open(item, false, e => { equip = e; done = true; });
        // the examine screen pops its own pause; keep ours
        while (!done) yield return null;
        if (equip && item.CanEquip) ItemActions.SetEquipped(item.kind, gameObject, true);
        }
        finally
        {
            group.alpha = 1f;
            busy = false;
        }
    }

    void ShowStatus(string text)
    {
        status.Content = text;
        statusTimer = 3f;
    }

    void Play(AudioClip clip)
    {
        if (clip) audioSource.PlayOneShot(clip, volume);
    }

    // Keeps everything on screen up to date.
    void Refresh()
    {
        RefreshTabs();
        if (CurrentTab == Tab.Items) { RefreshItems(); return; }
        bool padUI = InputHints.UsingGamepad;
        string page = CurrentTab == Tab.Map ? mapPage.Hints(padUI) : filesPage.Hints(padUI, notes.Count);
        hints.Content = (page.Length > 0 ? page + "          " : "") + (padUI ? "{Circle}  Close" : "TAB  Close");
        if (CurrentTab == Tab.Map) mapPage.Refresh();
        else filesPage.Refresh(notes);
    }

    void RefreshItems()
    {
        PlayerFlashlight fl = PlayerFlashlight.Current;
        for (int i = 0; i < slotViews.Count; i++)
        {
            Slot s = slotViews[i];
            InventoryItem item = i < items.Count ? items[i] : null;
            s.icon.texture = item != null ? item.icon : null;
            s.icon.enabled = item != null && item.icon;
            s.icon.color = item != null && !Usable(item) ? new Color(0f, 0f, 0f, 0.92f) : Color.white;   // blacked out
            bool sel = i == selected;
            float pulse = 0.7f + 0.3f * Mathf.Sin(Time.unscaledTime * 5f);
            UIUtil.SetBorderColor(s.rect, sel ? new Color(1f, 1f, 1f, 0.85f) : new Color(1f, 1f, 1f, 0.18f));
            s.fill.color = sel ? new Color(1f, 1f, 1f, 0.08f) : new Color(0f, 0f, 0f, 0.5f);
            s.corners.SetActive(sel);
            foreach (Image c in s.corners.GetComponentsInChildren<Image>()) c.color = new Color(0.86f, 0.74f, 0.38f, pulse);
            s.number.color = sel ? new Color(0.86f, 0.74f, 0.38f) : new Color(0.6f, 0.59f, 0.55f, 0.7f);
            string tag = "";
            if (item != null && item.kind == InventoryItem.Kind.Flashlight && fl && fl.Equipped) tag = fl.IsOn ? "ON" : "EQUIPPED";
            else if (item != null && item.CanEquip && ItemActions.IsEquipped(item.kind, gameObject)) tag = "EQUIPPED";
            else if (item != null && item.IsAmmo) tag = "x" + item.count;
            if (item != null && item == combineFirst) tag = "COMBINE";

            // condition bar: green when sharp, yellow when worn, red when about to break
            bool showBar = item != null && item.HasDurability;
            if (s.bar.activeSelf != showBar) s.bar.SetActive(showBar);
            if (showBar)
            {
                float c = item.Condition;
                s.barFill.anchorMax = new Vector2(Mathf.Max(0.02f, c), 1f);
                s.barFillImage.color = c > 0.5f ? Color.Lerp(new Color(1f, 0.8f, 0.2f), new Color(0.4f, 0.95f, 0.45f), (c - 0.5f) * 2f)
                                                : Color.Lerp(new Color(1f, 0.2f, 0.15f), new Color(1f, 0.8f, 0.2f), c * 2f);
            }
            s.tag.text = tag;
        }

        InventoryItem cur = selected < items.Count ? items[selected] : null;
        ExamineStage stage = ExamineStage.Instance;
        if (cur != null && cur.model)
        {
            stage.Show(cur.model, cur.viewRotation);
            stage.Rotate(Time.unscaledDeltaTime * 25f, 0f);   // slowly turning
            preview.texture = stage.View;
            preview.color = Usable(cur) ? Color.white : new Color(0f, 0f, 0f, 0.92f);
            preview.enabled = true;
            previewEmpty.enabled = false;
            itemName.text = cur.displayName.ToUpperInvariant();
            itemDesc.text = cur.IsAmmo
                ? cur.description + (string.IsNullOrEmpty(cur.description) ? "" : "\n") + cur.count + " " + InventoryItem.AmmoWord(cur.kind) + ". Reload with R when the gun is out."
                : cur.HasDurability
                    ? cur.description + "\nCondition: " + Mathf.CeilToInt(cur.Condition * 100f) + "%" + (cur.Condition < 0.25f ? "  (about to break)" : "")
                    : cur.description;
        }
        else
        {
            stage.Hide();
            preview.enabled = false;
            previewEmpty.enabled = true;
            itemName.text = "";
            itemDesc.text = cur == null && items.Count == 0 ? "You aren't carrying anything." : "";
        }

        if (UseMode)
        {
            hints.Content = InputHints.UsingGamepad
                ? "{LStick}  Select          {Cross}  Use          {Circle}  Back"
                : "WASD / MOUSE  Select          E / CLICK  Use          TAB  Back";
            statusTimer -= Time.unscaledDeltaTime;
            status.Alpha = statusTimer > 0f ? 1f : 0f;
            UpdateMonitor();
            return;
        }
        if (CombineMode)
        {
            hints.Content = InputHints.UsingGamepad
                ? "{LStick}  Select          {Cross}  Combine          {Circle}  Cancel"
                : "WASD / MOUSE  Select          E / CLICK  Combine          ESC  Cancel";
            status.Alpha = 1f;
            UpdateMonitor();
            return;
        }
        string useWord = "Use";
        if (cur != null && cur.CanEquip) useWord = ItemActions.IsEquipped(cur.kind, gameObject) ? "Put Away" : "Equip";
        hints.Content = InputHints.UsingGamepad
            ? "{LStick}  Select          {Cross}  " + useWord + "          {Square}  Examine          {Triangle}  Combine          {R2}  Drop          {Circle}  Close"
            : "WASD / MOUSE  Select          E / CLICK  " + useWord + "          X / RIGHT CLICK  Examine          C  Combine          G  Drop          TAB  Close";

        statusTimer -= Time.unscaledDeltaTime;
        status.Alpha = statusTimer > 0f ? 1f : 0f;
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

        // plain, quiet colours: white text, grey lines, dark see-through panels
        Color accent = new Color(0.92f, 0.92f, 0.9f);
        Color line = new Color(1f, 1f, 1f, 0.18f);
        Color panel = new Color(0f, 0f, 0f, 0.5f);
        Color text = new Color(0.92f, 0.92f, 0.9f);
        Color dim = new Color(0.6f, 0.6f, 0.58f);

        // blurred game behind, darkened at the edges, with faint scanlines
        backdrop = UIUtil.Raw("Blurred Background", canvas.transform);
        UIUtil.Stretch(backdrop.rectTransform);
        backdrop.color = new Color(0.5f, 0.5f, 0.5f, 1f);
        Image tint = UIUtil.Image("Tint", canvas.transform, new Color(0f, 0f, 0f, 0.55f));
        UIUtil.Stretch(tint.rectTransform);

        // header
        string[] tabNames = { "ITEMS", "MAP", "FILES" };
        tabLabels = new Text[tabNames.Length];
        for (int i = 0; i < tabNames.Length; i++)
        {
            Text t = UIUtil.Text("Tab " + tabNames[i], canvas.transform, f, 46, text, TextAnchor.LowerLeft);
            UIUtil.Bold(t);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.text = tabNames[i];
            UIUtil.Place(t.rectTransform, 120f + i * 220f, 48f, 180f, 70f);
            tabLabels[i] = t;
        }
        tabKeys = HintLine.Create("Tab Keys", canvas.transform, f, 20, dim, TextAnchor.MiddleLeft);
        Image rule = UIUtil.Image("Rule", canvas.transform, line);
        UIUtil.Place(rule.rectTransform, 120f, 124f, 1680f, 1f);
        Image ruleTick = UIUtil.Image("Rule Tick", canvas.transform, accent);
        tabTick = ruleTick.rectTransform;
        UIUtil.Place(tabTick, 120f, 122f, 90f, 3f);

        // everything below belongs to the ITEMS tab
        itemsPage = UIUtil.Rect("Items Page", canvas.transform);
        UIUtil.Stretch(itemsPage);

        // heart monitor
        Label(itemsPage, f, "CONDITION", 120f, 146f, dim);
        RectTransform monitor = UIUtil.Box("Monitor", itemsPage, line, panel, 1f);
        UIUtil.Place(monitor, 120f, 176f, 520f, 190f);
        RectTransform graphRect = UIUtil.Rect("ECG", monitor);
        graphRect.anchorMin = Vector2.zero; graphRect.anchorMax = Vector2.one;
        graphRect.offsetMin = new Vector2(14f, 46f); graphRect.offsetMax = new Vector2(-14f, -14f);
        ecg = graphRect.gameObject.AddComponent<EcgGraph>();
        ecg.raycastTarget = false;
        conditionText = UIUtil.Text("Condition", monitor, f, 30, Color.green, TextAnchor.MiddleLeft);
        UIUtil.Bold(conditionText);
        BottomStrip(conditionText.rectTransform);
        bpmText = UIUtil.Text("BPM", monitor, f, 18, Color.green, TextAnchor.MiddleRight);
        BottomStrip(bpmText.rectTransform);

        // big preview of the selected item: no box, just corner marks
        RectTransform previewBox = UIUtil.Rect("Preview", itemsPage);
        UIUtil.Place(previewBox, 120f, 396f, 520f, 494f);
        preview = UIUtil.Raw("Item", previewBox);
        preview.rectTransform.anchorMin = preview.rectTransform.anchorMax = preview.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        preview.rectTransform.sizeDelta = new Vector2(480f, 480f);
        preview.material = ChromaKey.Material;
        previewEmpty = UIUtil.Text("Empty", previewBox, f, 24, new Color(0.45f, 0.45f, 0.43f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(previewEmpty.rectTransform);
        previewEmpty.text = "";

        // the item slots: see-through, numbered, with corner marks on the selected one
        float size = 210f, gap = 20f, x0 = 760f, y0 = 176f;
        Label(itemsPage, f, "ITEMS", x0, 146f, dim);
        for (int i = 0; i < slots; i++)
        {
            int cx = i % columns, cy = i / columns;
            var s = new Slot();
            s.rect = UIUtil.Box("Slot " + (i + 1), itemsPage, line, panel, 1f);
            UIUtil.Place(s.rect, x0 + cx * (size + gap), y0 + cy * (size + gap), size, size);
            s.fill = s.rect.GetComponent<Image>();
            s.icon = UIUtil.Raw("Icon", s.rect);
            UIUtil.Stretch(s.icon.rectTransform, 18f);
            s.icon.material = ChromaKey.Material;
            s.number = UIUtil.Text("Number", s.rect, f, 16, dim, TextAnchor.UpperLeft);
            UIUtil.Stretch(s.number.rectTransform, 8f);
            s.number.text = "";
            s.tag = UIUtil.Text("Tag", s.rect, f, 18, dim, TextAnchor.LowerRight);
            UIUtil.Stretch(s.tag.rectTransform, 10f);
            s.corners = UIUtil.Rect("Corners", s.rect).gameObject;   // (no corner marks)

            // condition bar along the bottom of the slot, for things that wear out
            Image barBack = UIUtil.Image("Condition", s.rect, new Color(0f, 0f, 0f, 0.65f));
            RectTransform br = barBack.rectTransform;
            br.anchorMin = new Vector2(0f, 0f); br.anchorMax = new Vector2(1f, 0f); br.pivot = new Vector2(0.5f, 0f);
            br.offsetMin = new Vector2(16f, 38f); br.offsetMax = new Vector2(-16f, 46f);   // above the EQUIPPED tag
            s.barFillImage = UIUtil.Image("Fill", br, Color.green);
            s.barFill = s.barFillImage.rectTransform;
            s.barFill.anchorMin = Vector2.zero; s.barFill.anchorMax = Vector2.one; s.barFill.pivot = new Vector2(0f, 0.5f);
            s.barFill.offsetMin = new Vector2(1f, 1f); s.barFill.offsetMax = new Vector2(-1f, -1f);
            s.bar = barBack.gameObject;
            s.bar.SetActive(false);
            slotViews.Add(s);
        }

        // name and description of the selected item
        int rows = Mathf.CeilToInt(slots / (float)columns);
        float infoY = y0 + rows * (size + gap) + 10f;
        float infoW = columns * (size + gap) - gap;
        RectTransform info = UIUtil.Box("Info", itemsPage, line, panel, 1f);
        UIUtil.Place(info, x0, infoY, infoW, Mathf.Max(160f, 890f - infoY));
        itemName = UIUtil.Text("Name", info, f, 34, text, TextAnchor.UpperLeft);
        UIUtil.Bold(itemName);
        UIUtil.Place(itemName.rectTransform, 30f, 16f, infoW - 60f, 44f);
        itemDesc = UIUtil.Text("Description", info, f, 24, new Color(0.84f, 0.83f, 0.79f), TextAnchor.UpperLeft);
        UIUtil.Place(itemDesc.rectTransform, 30f, 66f, infoW - 60f, 100f);
        status = HintLine.Create("Status", info, f, 22, text, TextAnchor.MiddleLeft);
        status.Rect.anchorMin = Vector2.zero; status.Rect.anchorMax = new Vector2(1f, 0f);
        status.Rect.pivot = new Vector2(0f, 0f);
        status.Rect.offsetMin = new Vector2(30f, 12f); status.Rect.offsetMax = new Vector2(-24f, 44f);
        status.Alpha = 0f;

        // control hints along the bottom, over a faint strip
        Image strip = UIUtil.Image("Hint Strip", canvas.transform, new Color(0f, 0f, 0f, 0f));
        RectTransform sr = strip.rectTransform;
        sr.anchorMin = new Vector2(0f, 0f); sr.anchorMax = new Vector2(1f, 0f); sr.pivot = new Vector2(0.5f, 0f);
        sr.anchoredPosition = new Vector2(0f, 40f); sr.sizeDelta = new Vector2(0f, 52f);
        hints = HintLine.Create("Hints", strip.transform, f, 22, dim, TextAnchor.MiddleCenter);
        UIUtil.Stretch(hints.Rect);

        // the other tabs
        mapPage = new MapPage(canvas.transform, f, accent, line, dim);
        filesPage = new FilesPage(canvas.transform, f, accent, line, dim);
        hints.transform.parent.SetAsLastSibling();
        SetTab(Tab.Items);

        canvas.gameObject.SetActive(false);
    }

    void Label(Transform parent, Font f, string word, float x, float y, Color c)
    {
        Text t = UIUtil.Text(word, parent, f, 18, c, TextAnchor.LowerLeft);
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
