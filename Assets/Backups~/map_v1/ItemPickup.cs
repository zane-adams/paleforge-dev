using UnityEngine;

// Put this on an item in the level (like the Flash Light prefab) to make it something the player can pick up.
// Walk up to it and an arrow appears over it (like the intercom). Press E: the game pauses, the view blurs,
// and the item is shown up close to turn over and look at. Then it goes in the inventory (Tab).
// Set Kind to say what it is. Changing Kind fills in a name and description you can then edit.
//   Flashlight: F on the examine screen takes it out; after that F takes it out and puts it away.
//   Pistol / Shotgun: 1 / 2 on the examine screen equips it; after that 1 / 2 (or the inventory) do the same.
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
    [Tooltip("Show the up-close examine screen when picked up. Off: it just goes in the inventory with a short message (handy for ammo).")]
    public bool showExamineScreen = true;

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
        if (kind == lastKind) return;
        if (IsDefaultText(lastKind))
        {
            DefaultText(kind, out string n, out string d);
            itemName = n;
            description = d;
        }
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
            default:
                name = "Item";
                desc = "";
                break;
        }
    }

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
            durability = kind == InventoryItem.Kind.Knife ? Mathf.Max(1f, knifeDurability) : 0f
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

        // quick pickup (ammo): straight into the inventory with a short message
        if (!showExamineScreen)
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
}
