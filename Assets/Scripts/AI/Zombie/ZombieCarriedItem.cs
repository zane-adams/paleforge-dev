using UnityEngine;

// Hangs an item (like the Staff Key) round a zombie's neck on a lanyard.
// When the zombie dies the item falls off and can be picked up like any other item.
// Put this on the zombie, and drag the item (an object with an Item Pickup, placed anywhere in the scene) into Item.
[RequireComponent(typeof(ZombieAI))]
public class ZombieCarriedItem : MonoBehaviour
{
    [Tooltip("The item to carry. It needs an Item Pickup. It's moved onto the zombie when the game starts.")]
    public ItemPickup item;

    [Header("Hanging")]
    [Tooltip("The bone the lanyard goes round.")]
    public HumanBodyBones neckBone = HumanBodyBones.Neck;
    [Tooltip("The bone the item hangs in front of.")]
    public HumanBodyBones chestBone = HumanBodyBones.UpperChest;
    [Tooltip("Where the item hangs from the chest bone: right, up, out in front (metres).")]
    public Vector3 hangOffset = new Vector3(0f, -0.04f, 0.2f);
    [Tooltip("Extra turn of the item while it hangs (degrees).")]
    public Vector3 hangRotation = new Vector3(0f, 0f, 0f);
    [Tooltip("How much it swings about as he moves. 0 = stiff.")]
    [Range(0f, 1f)] public float swing = 0.6f;

    [Header("Lanyard")]
    public Color lanyardColor = new Color(0.45f, 0.08f, 0.06f);
    public float lanyardWidth = 0.012f;
    [Tooltip("How wide the loop is round the neck (metres).")]
    public float neckRadius = 0.075f;

    [Header("Falling Off")]
    [Tooltip("Seconds after landing before it can be picked up (so it's not grabbed mid-air).")]
    public float pickupDelay = 0.6f;

    private ZombieAI zombie;
    private Animator animator;
    private Transform neck, chest;
    private LineRenderer lanyard;
    private Renderer[] itemRenderers;
    private Collider[] itemColliders;
    private Rigidbody body;
    private bool carried, dropped, ready;
    private Vector3 dangle, dangleVel;   // the item's swing, as an offset from where it should hang
    private Vector3 lastAnchor;
    private float restTimer;

    void Start()
    {
        zombie = GetComponent<ZombieAI>();
        animator = GetComponentInChildren<Animator>();
        if (!item)
        {
            Debug.LogWarning($"ZombieCarriedItem on '{name}': drag the item (with an Item Pickup) into the Item slot.", this);
            enabled = false;
            return;
        }
        if (animator && animator.isHuman)
        {
            neck = animator.GetBoneTransform(neckBone) ?? animator.GetBoneTransform(HumanBodyBones.Head);
            chest = animator.GetBoneTransform(chestBone) ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                    ?? animator.GetBoneTransform(HumanBodyBones.Spine);
        }
        if (!neck || !chest) { neck = chest = transform; }

        // it can't be picked up, shot or bumped while he's wearing it
        item.enabled = false;
        itemRenderers = item.GetComponentsInChildren<Renderer>();
        itemColliders = item.GetComponentsInChildren<Collider>();
        foreach (Collider c in itemColliders) c.enabled = false;
        body = item.GetComponent<Rigidbody>();
        if (body) body.isKinematic = true;

        BuildLanyard();
        item.PickingUp += OnPickedUp;
        carried = true;
        lastAnchor = HangPoint();
    }

    void BuildLanyard()
    {
        var go = new GameObject("Lanyard");
        go.transform.SetParent(item.transform, false);
        lanyard = go.AddComponent<LineRenderer>();
        lanyard.useWorldSpace = true;
        lanyard.loop = true;
        lanyard.positionCount = 7;
        lanyard.widthMultiplier = lanyardWidth;
        lanyard.numCapVertices = 0;
        lanyard.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lanyard.material = new Material(Shader.Find("Sprites/Default"));
        lanyard.startColor = lanyard.endColor = lanyardColor;
    }

    // Where the item hangs: in front of his chest.
    Vector3 HangPoint()
    {
        Transform root = transform;
        return chest.position + root.right * hangOffset.x + Vector3.up * hangOffset.y + root.forward * hangOffset.z;
    }

    void LateUpdate()
    {
        if (!item) { enabled = false; return; }
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        if (!lanyard) { enabled = false; return; }   // picked up

        if (carried)
        {
            if (!zombie || zombie.IsDead) { Drop(); return; }

            // hang in front of the chest and swing a little as he moves (a soft spring)
            Vector3 anchor = HangPoint();
            Vector3 moved = anchor - lastAnchor;
            lastAnchor = anchor;
            if (Time.deltaTime > 0f)
            {
                dangleVel += (-moved / dt) * 0.02f * swing;
                dangleVel += (-dangle * 90f - dangleVel * 9f) * Time.deltaTime;
                dangle += dangleVel * Time.deltaTime;
                dangle = Vector3.ClampMagnitude(dangle, 0.06f);
            }
            Vector3 pos = anchor + dangle;
            item.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(transform.forward, Vector3.up) * Quaternion.Euler(hangRotation));

            // the cord: from the item up to one side of the neck, round the back, down the other side
            Vector3 n = neck.position;
            Vector3 r = transform.right * neckRadius, f = transform.forward * neckRadius;
            Vector3 top = pos + Vector3.up * 0.03f;
            lanyard.SetPosition(0, top);
            lanyard.SetPosition(1, n + r + f * 0.6f);
            lanyard.SetPosition(2, n + r * 0.9f - f * 0.6f);
            lanyard.SetPosition(3, n - f);
            lanyard.SetPosition(4, n - r * 0.9f - f * 0.6f);
            lanyard.SetPosition(5, n - r + f * 0.6f);
            lanyard.SetPosition(6, top);
            return;
        }

        // fallen: the lanyard lies in a little loop by the item
        Vector3 c = item.transform.position;
        for (int i = 0; i < lanyard.positionCount; i++)
        {
            float a = i / (float)lanyard.positionCount * Mathf.PI * 2f;
            lanyard.SetPosition(i, c + new Vector3(Mathf.Cos(a) * 0.08f + 0.06f, 0.005f, Mathf.Sin(a) * 0.06f));
        }

        // once it's landed and settled, it can be picked up
        if (!ready && body)
        {
            bool still = body.linearVelocity.sqrMagnitude < 0.01f || body.IsSleeping();
            restTimer = still ? restTimer + Time.deltaTime : 0f;
            if (restTimer >= pickupDelay || Time.time - droppedAt > 4f) MakePickable();
        }
    }

    private float droppedAt;

    // He's dead: the item falls off.
    void Drop()
    {
        carried = false;
        dropped = true;
        droppedAt = Time.time;
        foreach (Collider c in itemColliders) c.enabled = true;
        if (itemColliders.Length == 0)
        {
            Bounds b = ModelUtil.LocalBounds(item.transform, item.transform);
            BoxCollider box = item.gameObject.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = Vector3.Max(b.size, Vector3.one * 0.02f);
        }
        if (!body) body = item.gameObject.AddComponent<Rigidbody>();
        body.mass = 0.2f;
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity = (dangleVel * 0.5f) + transform.forward * 0.6f + Vector3.up * 0.8f;
        body.angularVelocity = Random.insideUnitSphere * 6f;

        // don't let it get caught on his own body
        Collider[] mine = GetComponentsInChildren<Collider>();
        foreach (Collider a in item.GetComponentsInChildren<Collider>())
            foreach (Collider b in mine) if (a && b) Physics.IgnoreCollision(a, b, true);
    }

    void MakePickable()
    {
        ready = true;
        body.isKinematic = true;   // stays put so it can't be kicked about
        item.enabled = true;       // the lanyard loop keeps updating until it's picked up
    }

    // Picked up: the lanyard goes with it.
    void OnPickedUp()
    {
        if (item) item.PickingUp -= OnPickedUp;
        if (lanyard) Destroy(lanyard.gameObject);
    }

    void OnDestroy()
    {
        if (item) item.PickingUp -= OnPickedUp;
        // the zombie was removed while still wearing it: drop it where it is
        if (carried && item && !dropped)
        {
            item.enabled = true;
            foreach (Collider c in item.GetComponentsInChildren<Collider>()) c.enabled = true;
        }
    }
}
