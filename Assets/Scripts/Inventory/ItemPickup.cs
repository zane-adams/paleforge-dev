using UnityEngine;

// Put this on an item in the level (like the Flash Light prefab) to make it something the player can pick up.
// Walk up to it and an arrow appears over it (like the intercom). Press E: the game pauses, the view blurs,
// and the item is shown up close to turn over and look at. Then it goes in the inventory (Tab).
// Set Kind to say what it is. Changing Kind fills in a name and description you can then edit.
//   Flashlight: F on the examine screen takes it out; after that F takes it out and puts it away.
//   Pistol / Shotgun: 1 / 2 on the examine screen equips it; after that 1 / 2 (or the inventory) do the same.
//   Document: a note or logbook. Opens the reading screen and goes in the inventory's Files tab.
//             Write the text in Document Text. *Words between stars* show in yellow. A line with --- starts a new page.
//   Map: shown on the examine screen, then the whole area shows on the map (M).
//   Health Spray: goes in the inventory. Use it there to heal (it's used up).
public class ItemPickup : Interactable
{
    [Header("Item")]
    public string itemName = "Flashlight";
    [TextArea(2, 5)]
    public string description = "A heavy rubber flashlight. Standard issue for the night staff. The batteries still have some life in them.";
    public InventoryItem.Kind kind = InventoryItem.Kind.Flashlight;
    [Tooltip("How it's turned when it first appears on the examine screen and in the inventory (degrees).")]
    public Vector3 viewRotation = new Vector3(15f, -35f, 0f);
    [Tooltip("For ammo boxes: how many rounds (pistol) or shells (shotgun) the box gives.")]
    public int ammoAmount = 15;
    [Tooltip("For the knife: how much wear it can take before it breaks.")]
    public float knifeDurability = 100f;
    [Tooltip("For the health spray: how much health it restores (100 = all of it).")]
    public float healAmount = 100f;
    [Tooltip("Show the up-close examine screen when picked up. Off: it just goes in the inventory with a short message (handy for ammo).")]
    public bool showExamineScreen = true;
    [Tooltip("Only show the examine screen the first time this kind of item is picked up. After that it goes straight in with a short message.")]
    public bool examineFirstTimeOnly = true;

    // Items picked up so far this play session (kind + name), for Examine First Time Only.
    private static readonly System.Collections.Generic.HashSet<string> seen = new System.Collections.Generic.HashSet<string>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetSeen() => seen.Clear();

    [Header("Document (Kind = Document)")]
    [Tooltip("The text. *Words between stars* show in yellow. A line with just --- starts a new page.")]
    [TextArea(8, 30)] public string documentText = "";
    [Tooltip("Leave it in the world after reading (so it can be read again there). Off: it's taken, like in Resident Evil.")]
    public bool keepDocumentInWorld = false;
    public AudioClip pageSound;

    [Header("Map (Kind = Map)")]
    [Tooltip("Which area this map shows. Must match the Area on that area's Map Rooms.")]
    public string mapArea = "Patient Wing";

    [Header("Picking Up")]
    [Tooltip("How close you need to be (metres).")]
    public float useDistance = 1.8f;
    [Tooltip("Extra degrees around the item that still count as looking right at it (for the centre dot).")]
    public float directLookMargin = 2f;
    [Tooltip("How directly you need to be facing it (degrees).")]
    public float useAngle = 80f;

    [Header("Sounds (optional)")]
    public AudioClip pickupSound;
    public AudioClip examineCloseSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Hint")]
    [Tooltip("Seconds the 'Press F / Press 1...' hint stays on screen after picking it up.")]
    public float hintTime = 5f;

    [SerializeField, HideInInspector] private InventoryItem.Kind lastKind = InventoryItem.Kind.Flashlight;

    // Changing Kind in the Inspector swaps in that kind's usual name and description
    // (only if you haven't written your own).
    void OnValidate()
    {
        UpdateOldLog();
        if (kind == lastKind) return;
        if (IsDefaultText(lastKind))
        {
            DefaultText(kind, out string n, out string d);
            itemName = n;
            description = d;
        }
        if (kind == InventoryItem.Kind.Document && string.IsNullOrEmpty(documentText)) documentText = GuardLog;
        // ammo boxes: their usual amount, and no examine screen
        if (kind == InventoryItem.Kind.PistolAmmo) { ammoAmount = 15; showExamineScreen = false; }
        else if (kind == InventoryItem.Kind.ShotgunAmmo) { ammoAmount = 8; showExamineScreen = false; }
        else if (lastKind == InventoryItem.Kind.PistolAmmo || lastKind == InventoryItem.Kind.ShotgunAmmo) showExamineScreen = true;
        lastKind = kind;
    }

    bool IsDefaultText(InventoryItem.Kind k)
    {
        DefaultText(k, out string n, out string d);
        return string.IsNullOrEmpty(itemName) || (itemName == n && description == d);
    }

    static void DefaultText(InventoryItem.Kind k, out string name, out string desc)
    {
        switch (k)
        {
            case InventoryItem.Kind.Flashlight:
                name = "Flashlight";
                desc = "A heavy rubber flashlight. Standard issue for the night staff. The batteries still have some life in them.";
                break;
            case InventoryItem.Kind.Pistol:
                name = "Pistol";
                desc = "A security officer's 9mm handgun. Someone left it behind in a hurry. Better than nothing.";
                break;
            case InventoryItem.Kind.Shotgun:
                name = "Shotgun";
                desc = "A pump-action shotgun from the security armory. Heavy, loud and very close range.";
                break;
            case InventoryItem.Kind.Knife:
                name = "Kitchen Knife";
                desc = "A long kitchen knife from the staff canteen. Sharp, but it won't last forever.";
                break;
            case InventoryItem.Kind.PistolAmmo:
                name = "Pistol Ammo";
                desc = "A box of 9mm rounds for the Clock 17.";
                break;
            case InventoryItem.Kind.ShotgunAmmo:
                name = "Shotgun Shells";
                desc = "A box of 12 gauge buckshot for the Remingston 780.";
                break;
            case InventoryItem.Kind.Map:
                name = "Patient Wing Map";
                desc = "A floor plan of the Patient Wing, torn off the wall of the guard station.";
                break;
            case InventoryItem.Kind.Document:
                name = "Guard's Logbook";
                desc = "";
                break;
            case InventoryItem.Kind.HealthSpray:
                name = "First Aid Spray";
                desc = "A can of disinfectant and clotting agent from the infirmary. Sprayed over a wound, it stops the bleeding and numbs the pain. Fully restores health.";
                break;
            default:
                name = "Item";
                desc = "";
                break;
        }
    }

    // The guard station logbook (step 2). Says what the breaker box needs.
    public const string GuardLog =
@"NIGHT SHIFT. E. GARDE.

Gate A lost power again. The breaker box by the hub is dead.

Maintenance says it needs three things: the *breaker box key*, a new *fuse*, and the right *switch order*.

Dr. Chimere keeps the key in the *visiting room*.

Spare fuses are locked in the *storage room*.";

    // swaps out the first version of the log if it's still saved on a pickup
    void UpdateOldLog()
    {
        if (!string.IsNullOrEmpty(documentText) && documentText.Contains("E. GARDE") && documentText.Contains("answering the intercom"))
            documentText = GuardLog;
    }

    /// <summary>Called just before it's picked up (before the inventory copies its look).</summary>
    public event System.Action PickingUp;

    private InteractArrow arrow;
    private Transform player;
    private Camera cam;
    private InputManager inputManager;
    private bool taken;

    void Reset()
    {
        promptMessage = "";
    }

    void Awake()
    {
        arrow = GetComponent<InteractArrow>();
        if (!arrow) arrow = gameObject.AddComponent<InteractArrow>();

        // make sure there's something to stand on / bump into (and for the interact raycast)
        if (!GetComponentInChildren<Collider>())
        {
            Bounds b = ModelUtil.LocalBounds(transform, transform);
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = b.size;
        }
    }

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            inputManager = p.GetComponent<InputManager>();
            PlayerLook look = p.GetComponent<PlayerLook>();
            if (look) cam = look.cam;
            if (!p.GetComponentInChildren<Inventory>()) p.AddComponent<Inventory>();
        }
        if (!cam) cam = Camera.main;
        AimDot.Ensure();
    }

    void Update()
    {
        if (taken) return;
        // with several items close together, only the one nearest the middle of the screen can be picked up
        bool mine = Focused == this;
        arrow.visible = mine;
        if (mine && inputManager && inputManager.enabled && inputManager.onFoot.enabled && inputManager.onFoot.Interact.triggered)
            PickUp();
    }

    // Also works through the normal interact raycast (only for the item in the middle of the screen).
    protected override void Interact()
    {
        if (Focused == null || Focused == this) PickUp();
    }

    // ---------------- which item you're looking at ----------------

    private static readonly System.Collections.Generic.List<ItemPickup> all = new System.Collections.Generic.List<ItemPickup>();
    private static ItemPickup focused;
    private static int focusFrame = -1;

    void OnEnable() { if (!all.Contains(this)) all.Add(this); }
    void OnDisable() { all.Remove(this); }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay() { all.Clear(); focused = null; focusFrame = -1; }

    // The pickable item closest to the middle of the screen (worked out once per frame).
    public static ItemPickup Focused
    {
        get
        {
            if (focusFrame != Time.frameCount)
            {
                focusFrame = Time.frameCount;
                focused = null;
                float best = float.MaxValue;
                foreach (ItemPickup p in all)
                {
                    if (!p || p.taken || !p.CanUse()) continue;
                    float a = p.ViewAngle();
                    if (a < best) { best = a; focused = p; }
                }
            }
            return focused;
        }
    }

    // Degrees between the middle of the screen and the item.
    float ViewAngle()
    {
        Vector3 to = Centre() - cam.transform.position;
        return Vector3.Angle(cam.transform.forward, to);
    }

    // Is the middle of the screen right on the item (within its outline, give or take a little)?
    public bool LookedAtDirectly()
    {
        if (!cam) return false;
        Bounds b = WorldBounds();
        float dist = Mathf.Max(0.05f, Vector3.Distance(cam.transform.position, b.center));
        float radius = Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
        float allowed = Mathf.Atan2(radius, dist) * Mathf.Rad2Deg + directLookMargin;
        return ViewAngle() <= allowed;
    }

    bool CanUse()
    {
        if (!player || !cam || GameMenu.Open) return false;
        Vector3 centre = Centre();
        Vector3 to = centre - player.position; to.y = 0f;
        if (to.magnitude > useDistance) return false;
        Vector3 look = cam.transform.forward; look.y = 0f;
        return Vector3.Angle(look, to) <= useAngle * 0.5f;
    }

    Vector3 Centre() => WorldBounds().center;

    Bounds WorldBounds()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b;
    }

    void PickUp()
    {
        if (taken || GameMenu.Open || ExamineView.IsBusy || !GameMenu.PlayerCanOpen()) return;
        Inventory inv = Inventory.Instance;
        if (!inv && player) inv = player.gameObject.AddComponent<Inventory>();
        if (!inv.CanTake(kind))
        {
            HintToast.Show("You can't carry any more.", 2.5f);
            return;
        }
        PickingUp?.Invoke();

        if (kind == InventoryItem.Kind.Document) { Read(inv); return; }
        if (kind == InventoryItem.Kind.Map) { TakeMap(inv); return; }

        taken = true;
        arrow.visible = false;
        var item = new InventoryItem
        {
            id = itemName,
            displayName = itemName,
            description = description,
            kind = kind,
            viewRotation = viewRotation,
            count = (kind == InventoryItem.Kind.PistolAmmo || kind == InventoryItem.Kind.ShotgunAmmo) ? Mathf.Max(1, ammoAmount) : 0,
            maxDurability = kind == InventoryItem.Kind.Knife ? Mathf.Max(1f, knifeDurability) : 0f,
            durability = kind == InventoryItem.Kind.Knife ? Mathf.Max(1f, knifeDurability) : 0f,
            healAmount = kind == InventoryItem.Kind.HealthSpray ? Mathf.Max(1f, healAmount) : 0f
        };
        try
        {
            inv.Add(item, gameObject);
        }
        catch (System.Exception e)
        {
            Debug.LogException(e, this);
            taken = false;   // leave it in the world so it can be tried again
            return;
        }
        if (pickupSound) AudioSource.PlayClipAtPoint(pickupSound, transform.position, volume);

        // gone from the world; shown up close instead
        foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;

        // seen one of these before? then no need to look it over again
        bool firstTime = seen.Add(kind + ":" + itemName);

        // quick pickup (ammo, or something already seen): straight into the inventory with a short message
        if (!showExamineScreen || (examineFirstTimeOnly && !firstTime))
        {
            HintToast.Show(ItemActions.PickupHint(item, false), hintTime * 0.6f);
            Destroy(gameObject);
            return;
        }

        ExamineView.closeSound = examineCloseSound;
        ExamineView.Open(item, true, equip =>
        {
            if (item.CanEquip && player)
            {
                if (equip) ItemActions.SetEquipped(kind, player.gameObject, true);
                HintToast.Show(ItemActions.PickupHint(item, equip), hintTime);
            }
            else HintToast.Show(ItemActions.PickupHint(item, false), hintTime * 0.6f);
            Destroy(gameObject);
        });
    }

    void Hide(bool hidden)
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = !hidden;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = !hidden;
    }

    // Document: read it (the game pauses), then it's kept in Files.
    void Read(Inventory inv)
    {
        UpdateOldLog();
        taken = true;
        arrow.visible = false;
        var note = new NoteData { id = itemName, title = itemName, text = documentText, viewRotation = viewRotation };
        bool isNew = inv.AddNote(note, gameObject);
        if (pickupSound) AudioSource.PlayClipAtPoint(pickupSound, transform.position, volume);
        Hide(true);
        DocumentView.pageSound = pageSound;
        DocumentView.closeSound = examineCloseSound;
        DocumentView.Open(note, () =>
        {
            if (isNew) HintToast.Show(itemName + " added to Files. Press " + InputHints.K("Tab", InputHints.Btn.Create) + " to read it again.", hintTime * 0.8f);
            if (keepDocumentInWorld) { Hide(false); taken = false; }
            else Destroy(gameObject);
        });
    }

    // Map: look it over, then the whole area shows on the map.
    void TakeMap(Inventory inv)
    {
        taken = true;
        arrow.visible = false;
        var item = new InventoryItem { id = itemName, displayName = itemName, description = description, kind = kind, viewRotation = viewRotation };
        item.model = inv.KeepModel(gameObject);
        MapSystem.AddMap(mapArea);
        if (pickupSound) AudioSource.PlayClipAtPoint(pickupSound, transform.position, volume);
        Hide(true);
        ExamineView.closeSound = examineCloseSound;
        ExamineView.Open(item, true, _ =>
        {
            HintToast.Show("Press " + InputHints.K("M", InputHints.Btn.Touchpad) + " to view the map.", hintTime);
            if (item.model) Destroy(item.model);
            Destroy(gameObject);
        });
    }
}
