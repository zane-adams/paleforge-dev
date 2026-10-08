using UnityEngine;
using UnityEngine.InputSystem;

// The flashlight in the player's hand. Added to the Player automatically when they pick one up
// (or add it yourself to change the settings below).
// F: takes it out (switched on) or puts it away.
// It sits in the lower left of the screen, swaying a little behind your view, and lights up where you look.
[DefaultExecutionOrder(150)] // after PlayerLook, so it follows the final camera
public class PlayerFlashlight : MonoBehaviour
{
    public static PlayerFlashlight Current { get; private set; }

    [Header("Controls")]
    public InputAction toggleAction = Bind("ToggleFlashlight", "<Keyboard>/f", "<Gamepad>/dpad/up");

    [Header("In Hand")]
    [Tooltip("Where it's held, relative to the camera (right, up, forward) in metres.")]
    public Vector3 holdPosition = new Vector3(-0.2f, -0.19f, 0.27f);
    [Tooltip("Extra turn of the model in your hand (degrees).")]
    public Vector3 holdRotation = new Vector3(4f, 6f, 0f);
    [Tooltip("How long the model is on screen (metres).")]
    public float modelLength = 0.24f;
    [Tooltip("Tick if it's held back to front (the lens pointing at you).")]
    public bool flipModel = false;
    [Tooltip("How tightly it follows your view. Lower = more lag and sway.")]
    public float followSpeed = 14f;
    [Tooltip("Seconds to take it out or put it away.")]
    public float raiseTime = 0.35f;

    [Header("Light")]
    public Color lightColor = new Color(1f, 0.93f, 0.8f);
    public float intensity = 4f;
    public float range = 22f;
    [Range(10f, 120f)] public float spotAngle = 60f;
    [Range(0f, 120f)] public float innerSpotAngle = 28f;
    public LightShadows shadows = LightShadows.Hard;
    [Tooltip("How far ahead the beam points at (it angles in from your hand toward the middle of the screen).")]
    public float aimDistance = 8f;
    [Tooltip("Flickers for a moment when switched on.")]
    public bool flickerOnSwitch = true;

    [Header("Sounds (optional)")]
    public AudioClip equipSound;
    public AudioClip putAwaySound;
    public AudioClip onSound;
    public AudioClip offSound;
    [Range(0f, 1f)] public float volume = 0.8f;

    public bool Equipped { get; private set; }

    [SerializeField, HideInInspector] private int settingsVersion;

    void OnValidate()
    {
        // one-time update of the hold position for components added before it changed
        if (settingsVersion < 2) { holdPosition = new Vector3(-0.2f, -0.19f, 0.27f); settingsVersion = 2; }
    }
    public bool IsOn { get; private set; }

    private Camera cam;
    private Transform viewRoot, modelHolder;
    private Light beam;
    private Quaternion lagged;
    private float raise;          // 0 = put away (below the screen), 1 = in hand
    private float flicker;
    private AudioSource audioSource;
    private PlayerHealth health;
    private GameObject builtFrom;

    static InputAction Bind(string name, params string[] paths)
    {
        var a = new InputAction(name, InputActionType.Button);
        foreach (string p in paths) a.AddBinding(p);
        return a;
    }

    // The player's flashlight (added if it isn't there yet).
    public static PlayerFlashlight Get(GameObject player)
    {
        PlayerFlashlight f = player.GetComponentInChildren<PlayerFlashlight>();
        if (!f) f = player.AddComponent<PlayerFlashlight>();
        return f;
    }

    void Awake()
    {
        Current = this;
        PlayerLook look = GetComponent<PlayerLook>();
        cam = look && look.cam ? look.cam : GetComponentInChildren<Camera>();
        if (!cam) cam = Camera.main;
        health = GetComponent<PlayerHealth>();
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    void OnEnable() => toggleAction.Enable();
    void OnDisable() => toggleAction.Disable();

    void OnDestroy()
    {
        if (Current == this) Current = null;
        if (viewRoot) Destroy(viewRoot.gameObject);
    }

    bool Owned()
    {
        Inventory inv = Inventory.Instance;
        return inv && inv.FindKind(InventoryItem.Kind.Flashlight) != null;
    }

    void Update()
    {
        if (GameMenu.Open || (health && health.IsDead)) return;
        if (!toggleAction.WasPressedThisFrame() || !Owned()) return;

        SetEquipped(!Equipped, true);
    }

    // Takes it out (optionally switched on) or puts it away.
    public void SetEquipped(bool equipped, bool turnOn)
    {
        if (equipped && !Owned()) return;
        if (equipped && !Build()) return;
        if (equipped == Equipped) { if (equipped && turnOn && !IsOn) SetOn(true); return; }

        Equipped = equipped;
        if (equipped)
        {
            raise = 0f;
            lagged = cam.transform.rotation;
            viewRoot.gameObject.SetActive(true);
            Play(equipSound);
            if (turnOn) SetOn(true);
        }
        else
        {
            SetOn(false, false);
            Play(putAwaySound);
        }
    }

    public void SetOn(bool on, bool sound = true)
    {
        if (on && !Equipped) return;
        if (on == IsOn) return;
        IsOn = on;
        if (beam) beam.enabled = on;
        if (on && flickerOnSwitch) flicker = 0.22f;
        if (sound) Play(on ? onSound : offSound);
    }

    void Play(AudioClip clip)
    {
        if (clip) audioSource.PlayOneShot(clip, volume);
    }

    // Makes the model in the hand and the light (once, from the picked-up flashlight's look).
    bool Build()
    {
        if (!cam) return false;
        Inventory inv = Inventory.Instance;
        InventoryItem item = inv ? inv.FindKind(InventoryItem.Kind.Flashlight) : null;
        if (item == null || !item.model) return false;
        if (viewRoot && builtFrom == item.model) return true;
        if (viewRoot) Destroy(viewRoot.gameObject);
        builtFrom = item.model;

        viewRoot = new GameObject("Flashlight (In Hand)").transform;
        viewRoot.SetParent(cam.transform, false);
        viewRoot.gameObject.SetActive(false);

        // point the model's long side forward
        Bounds b = ModelUtil.LocalBounds(item.model.transform, item.model.transform);
        Vector3 s = b.size;
        Vector3 axis = s.x >= s.y && s.x >= s.z ? Vector3.right : (s.y >= s.z ? Vector3.up : Vector3.forward);
        if (flipModel) axis = -axis;
        Quaternion orient = Quaternion.FromToRotation(axis, Vector3.forward);
        modelHolder = ModelUtil.Spawn(item.model, viewRoot, modelLength, orient).transform;
        modelHolder.localRotation = Quaternion.identity;

        // the light comes out of the front end
        var lightGo = new GameObject("Beam");
        lightGo.transform.SetParent(viewRoot, false);
        lightGo.transform.localPosition = new Vector3(0f, 0f, modelLength * 0.5f + 0.02f);
        beam = lightGo.AddComponent<Light>();
        beam.type = LightType.Spot;
        beam.enabled = IsOn;
        ApplyLightSettings();
        return true;
    }

    void ApplyLightSettings()
    {
        if (!beam) return;
        beam.color = lightColor;
        beam.range = range;
        beam.spotAngle = spotAngle;
        beam.innerSpotAngle = Mathf.Min(innerSpotAngle, spotAngle);
        beam.shadows = shadows;
        beam.shadowNearPlane = 0.1f;
    }

    void LateUpdate()
    {
        if (!viewRoot || !cam) return;
        float dt = Time.deltaTime;

        raise = Mathf.MoveTowards(raise, Equipped ? 1f : 0f, dt / Mathf.Max(0.05f, raiseTime));
        if (!Equipped && raise <= 0f)
        {
            if (viewRoot.gameObject.activeSelf) viewRoot.gameObject.SetActive(false);
            return;
        }

        // follows the view with a little lag, so it sways when you turn
        lagged = Quaternion.Slerp(lagged, cam.transform.rotation, 1f - Mathf.Exp(-followSpeed * dt));
        float ease = raise * raise * (3f - 2f * raise);
        viewRoot.localPosition = holdPosition + new Vector3(-0.04f, -0.28f, -0.05f) * (1f - ease);
        viewRoot.localRotation = Quaternion.Inverse(cam.transform.rotation) * lagged
                               * Quaternion.Euler(holdRotation + new Vector3(35f, 0f, 0f) * (1f - ease));

        if (beam)
        {
            ApplyLightSettings();
            Vector3 target = cam.transform.position + lagged * Vector3.forward * aimDistance;
            beam.transform.rotation = Quaternion.LookRotation(target - beam.transform.position, cam.transform.up);

            float k = intensity;
            if (flicker > 0f)
            {
                flicker -= dt;
                k *= Random.value < 0.45f ? Random.Range(0.05f, 0.35f) : 1f;
            }
            beam.intensity = k * ease;
        }
    }
}
