using UnityEngine;

// Put this on an item in the level (like the Flash Light prefab) to make it something the player can pick up.
// Walk up to it and an arrow appears over it (like the intercom). Press E: the game pauses, the view blurs,
// and the item is shown up close to turn over and look at. Then it goes in the inventory (Tab).
// For the flashlight, set Kind to Flashlight: pressing F on the examine screen takes it out,
// and after that F turns it on and off.
public class ItemPickup : Interactable
{
    [Header("Item")]
    public string itemName = "Flashlight";
    [TextArea(2, 5)]
    public string description = "A heavy rubber flashlight. Standard issue for the night staff. The batteries still have some life in them.";
    public InventoryItem.Kind kind = InventoryItem.Kind.Flashlight;
    [Tooltip("How it's turned when it first appears on the examine screen and in the inventory (degrees).")]
    public Vector3 viewRotation = new Vector3(15f, -35f, 0f);

    [Header("Picking Up")]
    [Tooltip("How close you need to be (metres).")]
    public float useDistance = 1.8f;
    [Tooltip("How directly you need to be facing it (degrees).")]
    public float useAngle = 80f;

    [Header("Sounds (optional)")]
    public AudioClip pickupSound;
    public AudioClip examineCloseSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Hint")]
    [Tooltip("Shown at the bottom of the screen after picking up a flashlight.")]
    public string flashlightHint = "Press F to turn the flashlight on and off";
    public float hintTime = 5f;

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
    }

    void Update()
    {
        if (taken) return;
        bool canUse = CanUse();
        arrow.visible = canUse;
        if (canUse && inputManager && inputManager.enabled && inputManager.onFoot.enabled && inputManager.onFoot.Interact.triggered)
            PickUp();
    }

    // Also works through the normal interact raycast.
    protected override void Interact()
    {
        PickUp();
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

    Vector3 Centre()
    {
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is SpriteRenderer || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        return b.center;
    }

    void PickUp()
    {
        if (taken || GameMenu.Open || ExamineView.IsBusy || !GameMenu.PlayerCanOpen()) return;
        Inventory inv = Inventory.Instance;
        if (!inv && player) inv = player.gameObject.AddComponent<Inventory>();
        if (inv.IsFull)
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
            viewRotation = viewRotation
        };
        inv.Add(item, gameObject);
        if (pickupSound) AudioSource.PlayClipAtPoint(pickupSound, transform.position, volume);

        // gone from the world; shown up close instead
        foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = false;
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;

        ExamineView.closeSound = examineCloseSound;
        ExamineView.Open(item, true, equip =>
        {
            if (kind == InventoryItem.Kind.Flashlight && player)
            {
                PlayerFlashlight fl = PlayerFlashlight.Get(player.gameObject);
                if (equip) fl.SetEquipped(true, true);
                HintToast.Show(equip ? flashlightHint : "Press F to take out the flashlight", hintTime);
            }
            else HintToast.Show(itemName + " added. Press Tab to see your items.", hintTime * 0.6f);
            Destroy(gameObject);
        });
    }
}
