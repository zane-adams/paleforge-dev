using UnityEngine;
using UnityEngine.InputSystem;

// The flashlight in the player's hand. Added to the Player automatically when they pick one up
// (or add it yourself to change the settings below).
// F: takes it out (switched on) or puts it away.
// It sits in the lower left of the screen, swaying a little behind your view, and lights up where you look.
[DefaultExecutionOrder(160)] // after PlayerLook and the guns, so it follows the final camera and the shotgun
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
    [Tooltip("Drop the flashlight out of the way while a gun is being reloaded (that needs the left hand).")]
    public bool lowerWhenReloading = true;
    [Tooltip("How far it drops (right, up, forward in metres) and tips down (degrees) when lowered.")]
    public Vector3 loweredOffset = new Vector3(0.02f, -0.2f, -0.06f);
    public float loweredTilt = 40f;

    [Header("With the Shotgun")]
    [Tooltip("Hold the flashlight against the shotgun's pump, so it slides back and forth with each pump.")]
    public bool holdOnShotgunPump = true;
    [Tooltip("Where the flashlight sits relative to the pump (right, up, forward along the gun, metres).")]
    public Vector3 pumpGripOffset = new Vector3(-0.03f, -0.03f, 0.2f);
    [Tooltip("Extra turn of the flashlight on the pump (degrees).")]
    public Vector3 pumpGripRotation = Vector3.zero;
    [Tooltip("Size of the flashlight while it's on the pump, compared to in the hand.")]
    [Range(0.3f, 1.5f)] public float pumpGripScale = 0.85f;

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
    private float lowered;        // 0 = held up, 1 = dropped out of the way while reloading
    private float onPump;         // 0 = in the hand, 1 = held along the shotgun's pump
    private Shotgun shotgun;
    private PlayerLook look;
    private PlayerMotor motor;
    private Vector2 beamSwing;     // how far the beam swings while sprinting
    private Pistol pistol;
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
        look = GetComponent<PlayerLook>();
        motor = GetComponent<PlayerMotor>();
        cam = look && look.cam ? look.cam : GetComponentInChildren<Camera>();
        if (!cam) cam = Camera.main;
        health = GetComponent<PlayerHealth>();
        shotgun = GetComponent<Shotgun>();
        pistol = GetComponent<Pistol>();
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

        // reloading needs the left hand: drop the flashlight quickly, bring it back a bit slower
        bool reloading = (pistol && pistol.isActiveAndEnabled && pistol.IsReloading)
                      || (shotgun && shotgun.isActiveAndEnabled && shotgun.IsReloading);
        bool busyHand = lowerWhenReloading && reloading;
        lowered = Mathf.MoveTowards(lowered, busyHand ? 1f : 0f, dt / (busyHand ? 0.12f : 0.25f));
        float low = lowered * lowered * (3f - 2f * lowered);

        // follows the view with a little lag, so it sways when you turn
        lagged = Quaternion.Slerp(lagged, cam.transform.rotation, 1f - Mathf.Exp(-followSpeed * dt));
        float ease = raise * raise * (3f - 2f * raise);
        viewRoot.localPosition = holdPosition + new Vector3(-0.04f, -0.28f, -0.05f) * (1f - ease) + loweredOffset * low;
        viewRoot.localRotation = Quaternion.Inverse(cam.transform.rotation) * lagged
                               * Quaternion.Euler(holdRotation + new Vector3(35f, 0f, 0f) * (1f - ease) + new Vector3(loweredTilt, 0f, 0f) * low);

        // sprinting: the hand swings with your steps (opposite to the right hand), and the beam bounces with it
        float sp = motor ? motor.SprintAmount : 0f;
        sp = sp * sp * (3f - 2f * sp);
        beamSwing = Vector2.zero;
        if (sp > 0.001f)
        {
            PlayerMotor.SprintSwing(look ? look.BobPhase : Time.time * 12f, out Vector3 swingPos, out Vector3 swingRot);
            float sw = motor ? Mathf.Clamp01(motor.currentSpeed / 3f) : 1f;
            viewRoot.localPosition += (new Vector3(0.01f, -0.03f, -0.03f) + new Vector3(-swingPos.x, swingPos.y, 0f) * 0.8f * sw) * sp;
            viewRoot.localRotation *= Quaternion.Euler((new Vector3(8f, 0f, 0f) + new Vector3(swingRot.x, -swingRot.y, -swingRot.z) * 0.6f * sw) * sp);
            beamSwing = new Vector2(-swingRot.y, -swingRot.x) * 0.012f * sw * sp;
        }

        // with the shotgun out: the left hand holds the flashlight along the pump and racks it with the pump
        Transform gun = shotgun ? shotgun.GunRoot : null;
        bool wantPump = holdOnShotgunPump && gun && shotgun.isActiveAndEnabled && !shotgun.IsHolstering && !busyHand;
        onPump = Mathf.MoveTowards(onPump, wantPump ? 1f : 0f, dt / 0.2f);
        float pumpBlend = onPump * onPump * (3f - 2f * onPump);
        if (pumpBlend > 0.001f && gun)
        {
            Transform grip = shotgun.PumpGrip ? shotgun.PumpGrip : gun;
            Vector3 offset = shotgun.PumpGrip ? pumpGripOffset : pumpGripOffset + new Vector3(0f, -0.02f, 0.22f);
            Vector3 worldPos = grip.position + gun.rotation * offset;
            Quaternion worldRot = gun.rotation * Quaternion.Euler(pumpGripRotation);
            Vector3 localPos = cam.transform.InverseTransformPoint(worldPos);
            Quaternion localRot = Quaternion.Inverse(cam.transform.rotation) * worldRot;

            // taking it out / putting it away: it rises up onto the pump / drops down off it
            localPos += new Vector3(-0.04f, -0.28f, -0.05f) * (1f - ease);
            localRot = localRot * Quaternion.Euler(35f * (1f - ease), 0f, 0f);
            viewRoot.localPosition = Vector3.Lerp(viewRoot.localPosition, localPos, pumpBlend);
            viewRoot.localRotation = Quaternion.Slerp(viewRoot.localRotation, localRot, pumpBlend);
        }
        viewRoot.localScale = Vector3.one * Mathf.Lerp(1f, pumpGripScale, pumpBlend);

        if (beam)
        {
            ApplyLightSettings();
            Vector3 target = cam.transform.position + lagged * Vector3.forward * aimDistance;
            target += Vector3.down * aimDistance * 0.6f * low;   // lowered: the beam drops toward the floor
            target += (cam.transform.right * beamSwing.x + cam.transform.up * beamSwing.y + Vector3.down * 0.1f * sp) * aimDistance * (1f - onPump);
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
