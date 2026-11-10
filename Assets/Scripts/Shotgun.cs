using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// First-person pump-action shotgun. Put this on the Player (the object with PlayerLook).
// Every animation is procedural: draw, sway, walk bob, heavy recoil, pumping (which ejects the
// spent hull), aiming down the bead, shell-by-shell reloading you can interrupt by firing.
// With no model assigned it builds a placeholder shotgun; with no audio it generates sounds.
// Use a WeaponSwitcher on the Player to swap between this and the Pistol.
[DefaultExecutionOrder(150)] // after PlayerLook, so the gun follows the final camera
public class Shotgun : MonoBehaviour
{
    [Header("Model")]
    [Tooltip("Optional. Your own shotgun prefab. Empty = built-in placeholder shotgun.")]
    public GameObject modelPrefab;
    public Vector3 modelOffset;
    public Vector3 modelRotation;
    public float modelScale = 1f;
    [Tooltip("Names of the parts inside your prefab (any depth). Missing parts are skipped or guessed.")]
    public string pumpName = "Pump";
    public string muzzleName = "Muzzle";
    public string ejectPortName = "EjectPort";
    public string loadPortName = "LoadPort";

    [Header("Positions (relative to the camera)")]
    public Vector3 hipPosition = new Vector3(0.12f, -0.15f, 0.2f);
    public Vector3 hipRotation = new Vector3(0f, -2f, 0f);
    [Tooltip("Where the gun sits when aiming. Tune in Play mode until the bead sits at the screen centre.")]
    public Vector3 adsPosition = new Vector3(0f, -0.019f, 0.16f);
    public Vector3 adsRotation = Vector3.zero;

    [Header("Ammo")]
    [Tooltip("Spare ammo comes from ammo boxes in the inventory. Off: uses Starting Reserve / Max Reserve below.")]
    public bool ammoFromInventory = true;
    [Tooltip("The gun is empty when you first get it (load it from your ammo boxes with R).")]
    public bool startUnloaded = true;
    [Tooltip("Shells the tube holds (plus one in the chamber).")]
    public int tubeCapacity = 6;
    public int startingReserve = 12;
    public int maxReserve = 48;
    [Tooltip("Pulling the trigger on empty starts a reload if you have spare shells.")]
    public bool autoReloadWhenEmpty = true;

    [Header("Shooting")]
    public int pelletCount = 8;
    public float damagePerPellet = 12f;
    public float range = 40f;
    [Tooltip("Degrees of pellet spread from the hip.")]
    public float hipSpread = 5f;
    [Tooltip("Shotguns still spread when aiming, just less.")]
    public float adsSpread = 3.5f;
    public float moveSpread = 1.5f;
    public float impactForcePerPellet = 2.5f;
    [Tooltip("Gunshots alert creatures within this distance.")]
    public float noiseRadius = 50f;
    public LayerMask hitMask = Physics.DefaultRaycastLayers;

    [Header("Pump")]
    [Tooltip("Pump automatically after each shot. Off: click again to pump.")]
    public bool autoPump = true;
    public float pumpDelay = 0.1f;
    public float pumpTime = 0.5f;
    [Tooltip("How far the forend slides back.")]
    public float pumpTravel = 0.075f;

    [Header("Right Click: Focus (instead of aiming down sights)")]
    [Tooltip("On: right click keeps the shotgun at the hip and just focuses a little (slight zoom, steadier). Off: full aim down sights.")]
    public bool focusInsteadOfADS = true;
    [Range(0.7f, 1f)] public float focusFovMultiplier = 0.93f;
    [Range(0.3f, 1f)] public float focusSensitivity = 0.9f;
    [Range(0.3f, 1f)] public float focusMoveSpeed = 0.85f;
    [Tooltip("Pellet spread while focusing, compared to the hip (0.85 = 15% tighter).")]
    [Range(0.5f, 1f)] public float focusSpreadMultiplier = 0.85f;
    [Tooltip("How far the gun eases in toward the middle while focusing (metres, relative to the hip position).")]
    public Vector3 focusGunOffset = new Vector3(-0.02f, 0.008f, -0.01f);

    [Header("Aiming Down Sights")]
    public bool holdToAim = true;
    public float adsTime = 0.22f;
    [Range(0.3f, 1f)] public float adsFovMultiplier = 0.85f;
    [Range(0.1f, 1f)] public float adsSensitivity = 0.75f;
    [Range(0.1f, 1f)] public float adsMoveSpeed = 0.6f;
    [Range(0f, 1f)] public float adsBob = 0.35f;

    [Header("Recoil")]
    public float cameraKick = 5f;
    public float cameraKickSide = 1.2f;
    public float gunKickBack = 0.09f;
    public float gunKickUp = 14f;
    [Range(0f, 1f)] public float adsRecoil = 0.75f;

    [Header("Sway & Bob")]
    public float swayAmount = 0.025f;
    public float maxSway = 6f;
    [Tooltip("Lower = heavier, laggier gun.")]
    public float swaySmooth = 8f;
    public float bobAmount = 0.016f;
    public float bobSpeed = 10f;
    [Tooltip("Pulls the gun back when your face is this close to a wall (it's long).")]
    public float wallCheckDistance = 0.9f;

    [Header("Reload (shell by shell)")]
    public float reloadStartTime = 0.3f;
    [Tooltip("Seconds per shell loaded.")]
    public float shellInsertTime = 0.55f;
    public float reloadEndTime = 0.35f;

    [Header("Hulls & Effects")]
    public bool ejectHulls = true;
    public int maxHulls = 30;
    public float hullEjectSpeed = 2.4f;
    public int maxBulletHoles = 80;

    [Header("Audio (empty = generated)")]
    public AudioClip fireSound;
    public AudioClip dryFireSound;
    public AudioClip pumpBackSound;
    public AudioClip pumpForwardSound;
    public AudioClip shellInsertSound;
    public AudioClip drawSound;
    [Tooltip("Play the built-in draw sound when no Draw Sound is set. Off = silent when taken out.")]
    public bool builtInDrawSound = false;
    [Tooltip("Optional sound when it's put away.")]
    public AudioClip holsterSound;
    [Tooltip("Seconds to lower it out of view when it's put away.")]
    public float holsterTime = 0.3f;
    [Range(0f, 1f)] public float volume = 0.85f;

    [Header("Sprint")]
    [Tooltip("While sprinting the shotgun is carried low, muzzle pointing down. Offset (metres) and turn (degrees).")]
    public Vector3 sprintPosition = new Vector3(0.03f, -0.07f, -0.06f);
    public Vector3 sprintRotation = new Vector3(38f, -30f, 15f);
    [Tooltip("How much it swings with your steps while sprinting.")]
    public float sprintSwing = 1f;

    [Header("Input")]
    public InputAction fireAction = Bind("Fire", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
    public InputAction aimAction = Bind("Aim", "<Mouse>/rightButton", "<Gamepad>/leftTrigger");
    public InputAction reloadAction = Bind("Reload", "<Keyboard>/r", "<Gamepad>/rightShoulder");
    public InputAction showAmmoAction = Bind("ShowAmmo", "<Keyboard>/tab");

    // ---------------- Public state ----------------

    public int LoadedAmmo => tube + (chambered ? 1 : 0);

    // Sets how many shells are in the gun (used when a checkpoint is restored).
    public void SetLoaded(int shells)
    {
        CancelReload();
        shells = Mathf.Clamp(shells, 0, tubeCapacity + 1);
        chambered = shells > 0;
        tube = Mathf.Max(0, shells - 1);
        spentInChamber = false;
        AmmoChanged?.Invoke();
    }
    public int ReserveAmmo => reserve;
    public bool IsReloading => reloadPhase != ReloadPhase.None;
    public bool IsAiming => adsT > 0.5f;
    public bool IsPumping => pumping || pumpWait >= 0f;
    // Reloading or pumping uses the left hand (the flashlight hand drops out of the way).
    public bool NeedsSupportHand => isActiveAndEnabled && (IsReloading || IsPumping);
    // For the flashlight held along the pump: the sliding forend and the gun itself (null until it's first drawn).
    public Transform PumpGrip => pump;
    public Transform GunRoot => root;
    public event Action AmmoChanged;

    // ---------------- Internals ----------------

    enum ReloadPhase { None, Enter, Insert, Exit }

    private Camera cam;
    private PlayerLook look;
    private PlayerMotor motor;
    private CharacterController controller;
    private PlayerKnockdown knockdown;
    private PlayerHealth health;

    private Transform root, model, pump, muzzle, ejectPort, loadPort, handShell;
    private Vector3 pumpRest, pumpBackDir, loadUpDir;
    private GameObject flashObject;
    private Light flashLight;
    private float flashTimer;
    private AudioSource shotSource, mechSource;
    private float baseFov;

    private int tube;
    private bool chambered, spentInChamber;
    private float nextFireTime;

    private bool aimToggled;
    private float adsT;
    private float sprintT;          // 0 = ready, 1 = in the sprint pose
    private float lowerT = 1f;

    private bool pumping, pumpEjected, pumpForwardPlayed, pumpChambered;
    private float pumpT, pumpWait = -1f;

    private ReloadPhase reloadPhase;
    private float reloadT;
    private bool shellInserted, stopReload;

    private Vector3 kickPos, kickPosVel, kickRot, kickRotVel;
    private Vector2 sway;
    private float lastYaw, lastPitch;
    private bool haveLastAngles;
    private float bobT, bobBlend, wallT;

    private float showAmmoTimer, noAmmoTimer;

    private readonly Queue<GameObject> hulls = new Queue<GameObject>();
    private readonly Queue<GameObject> bulletHoles = new Queue<GameObject>();
    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];
    private ParticleSystem impactFx;

    private GameObject canvasObject;
    private CanvasGroup ammoGroup;
    private Text loadedText, reserveText, statusText;
    private int shownLoaded = -1, shownReserve = -1;

    private static Material holeMat, flashMat, particleMat;
    private static PhysicsMaterial hullPhysics;
    private static Mesh starMesh, discMesh;

    // ======================================================================
    // Setup
    // ======================================================================

    static InputAction Bind(string name, params string[] paths)
    {
        var action = new InputAction(name, InputActionType.Button);
        foreach (string p in paths) action.AddBinding(p);
        return action;
    }

    void OnEnable()
    {
        // Square is interact, so reload moved to R1 (also fixes weapons already placed in a scene)
        InputManager.SwapBinding(reloadAction, "<Gamepad>/buttonWest", "<Gamepad>/rightShoulder");
        fireAction.Enable();
        aimAction.Enable();
        reloadAction.Enable();
        showAmmoAction.Enable();

        holstering = false;
        holsterDone = null;

        // switched back to: draw it up from below
        if (root)
        {
            root.gameObject.SetActive(true);
            lowerT = 1f;
            adsT = 0f;
            haveLastAngles = false;
            PlayDraw(0.7f);
        }
    }

    void OnDisable()
    {
        // switched off before the put-away finished (e.g. a cutscene): finish it now
        if (holstering)
        {
            holstering = false;
            System.Action d = holsterDone;
            holsterDone = null;
            d?.Invoke();
        }

        fireAction.Disable();
        aimAction.Disable();
        reloadAction.Disable();
        showAmmoAction.Disable();

        if (cam) cam.fieldOfView = baseFov;
        if (look) { look.sensitivityMultiplier = 1f; look.bobScale = 1f; }
        if (motor) motor.externalSpeedMultiplier = 1f;
        if (ammoGroup) ammoGroup.alpha = 0f;

        // switched away: finish any half-done pump so the ammo count stays right, then hide
        CancelReload();
        if (pumping) FinishPumpInstantly();
        pumpWait = -1f;
        flashTimer = 0f;
        if (flashObject) flashObject.SetActive(false);
        if (flashLight) flashLight.enabled = false;
        if (root) root.gameObject.SetActive(false);
    }

    void Start()
    {
        look = GetComponent<PlayerLook>();
        motor = GetComponent<PlayerMotor>();
        controller = GetComponent<CharacterController>();
        knockdown = GetComponent<PlayerKnockdown>();
        health = GetComponent<PlayerHealth>();
        cam = look && look.cam ? look.cam : GetComponentInChildren<Camera>();

        if (!cam)
        {
            Debug.LogWarning("Shotgun: no camera found. Put this on the Player with PlayerLook.", this);
            enabled = false;
            return;
        }

        baseFov = cam.fieldOfView;
        if (cam.nearClipPlane > 0.02f) cam.nearClipPlane = 0.02f;

        BuildRig();
        BuildImpactFx();
        BuildUI();

        shotSource = gameObject.AddComponent<AudioSource>();
        mechSource = gameObject.AddComponent<AudioSource>();
        shotSource.playOnAwake = mechSource.playOnAwake = false;
        shotSource.spatialBlend = mechSource.spatialBlend = 0f;

        if (health) health.Revived += OnRevived;

        GunAudio.WarmupShotgun();
        ResetAmmo();
        PlayDraw(0.7f);
    }

    void OnDestroy()
    {
        if (health) health.Revived -= OnRevived;
        if (canvasObject) Destroy(canvasObject);
        if (impactFx) Destroy(impactFx.gameObject);
        ClearDebris();
    }

    void ResetAmmo()
    {
        tube = startUnloaded ? 0 : Mathf.Max(0, tubeCapacity);
        chambered = !startUnloaded;
        spentInChamber = false;
        if (!UseInventoryAmmo) localReserve = Mathf.Clamp(startingReserve, 0, maxReserve);
        AmmoChanged?.Invoke();
    }

    // ---------------- spare ammo ----------------
    // With 'Ammo From Inventory' on, spare ammo is the ammo boxes in the inventory (they stack in one slot).
    private int localReserve;
    private InventoryItem.Kind AmmoKind => InventoryItem.Kind.ShotgunAmmo;
    private bool UseInventoryAmmo => ammoFromInventory && Inventory.Instance;
    private int reserve
    {
        get => UseInventoryAmmo ? Inventory.Instance.AmmoCount(AmmoKind) : localReserve;
        set
        {
            if (UseInventoryAmmo) Inventory.Instance.SetAmmoCount(AmmoKind, Mathf.Max(0, value));
            else localReserve = Mathf.Max(0, value);
        }
    }


    void OnRevived()
    {
        CancelReload();
        pumping = false;
        pumpWait = -1f;
        ResetAmmo();
        ClearDebris();
        adsT = 0f;
        lowerT = 1f;
        kickPos = kickPosVel = kickRot = kickRotVel = Vector3.zero;
        haveLastAngles = false;
        if (pump) pump.localPosition = pumpRest;
        if (isActiveAndEnabled) PlayDraw(0.7f);
    }

    void ClearDebris()
    {
        foreach (GameObject g in hulls) if (g) Destroy(g);
        foreach (GameObject g in bulletHoles) if (g) Destroy(g);
        hulls.Clear();
        bulletHoles.Clear();
    }

    // Public: ammo pickups call this. Returns how many shells were actually taken.
    public int AddAmmo(int amount)
    {
        int take = UseInventoryAmmo ? Mathf.Max(0, amount) : Mathf.Clamp(maxReserve - reserve, 0, amount);
        reserve += take;
        showAmmoTimer = 2.5f;
        AmmoChanged?.Invoke();
        return take;
    }

    // ======================================================================
    // Update: input, firing, pumping, reloading
    // ======================================================================

    void Update()
    {
        if (!root) return;
        float dt = Time.deltaTime;

        bool disabled = (knockdown && knockdown.IsKnockedDown) || (health && health.IsDead) || holstering;
        if (disabled && IsReloading) CancelReload();

        // sprinting: the gun goes into the running pose and can't be used
        bool sprinting = motor && motor.IsSprinting;
        if (sprinting && IsReloading) CancelReload();
        sprintT = Mathf.MoveTowards(sprintT, sprinting ? 1f : 0f, dt / (sprinting ? 0.2f : 0.22f));
        if (motor && !GameMenu.Open && sprinting && fireAction.WasPressedThisFrame()) motor.BlockSprint(0.4f); // shooting stops the sprint

        lowerT = Mathf.MoveTowards(lowerT, disabled ? 1f : 0f, dt / (disabled ? (holstering ? Mathf.Max(0.05f, holsterTime) : 0.25f) : 0.5f));

        // put away: once it's fully lowered, switch off and tell the WeaponSwitcher
        if (holstering && lowerT >= 1f)
        {
            holstering = false;
            System.Action d = holsterDone;
            holsterDone = null;
            enabled = false;
            d?.Invoke();
            return;
        }
        bool ready = !disabled && lowerT < 0.05f && !sprinting && sprintT < 0.05f;

        if (!holdToAim && !GameMenu.Open && aimAction.WasPressedThisFrame()) aimToggled = !aimToggled;
        bool wantsAim = holdToAim ? aimAction.IsPressed() : aimToggled;
        if (wantsAim && motor && !disabled && !GameMenu.Open) motor.BlockSprint(); // aiming stops the sprint
        bool canAim = ready && !IsReloading;
        adsT = Mathf.MoveTowards(adsT, wantsAim && canAim ? 1f : 0f, dt / Mathf.Max(adsTime, 0.01f));

        if (ready && !GameMenu.Open) // no shooting from the inventory
        {
            if (fireAction.WasPressedThisFrame()) TryFire();
            if (reloadAction.WasPressedThisFrame()) TryReload();
        }

        // auto pump shortly after a shot
        if (pumpWait >= 0f)
        {
            pumpWait -= dt;
            if (pumpWait < 0f) StartPump();
        }

        if (pumping) UpdatePump(dt);
        if (IsReloading) UpdateReload(dt);

        if (flashTimer > 0f)
        {
            flashTimer -= dt;
            if (flashTimer <= 0f)
            {
                flashObject.SetActive(false);
                flashLight.enabled = false;
            }
            else flashLight.intensity = 5f * (flashTimer / 0.06f);
        }

        showAmmoTimer -= dt;
        noAmmoTimer -= dt;

        float a = Ease(adsT);
        cam.fieldOfView = Mathf.Lerp(baseFov, baseFov * (focusInsteadOfADS ? focusFovMultiplier : adsFovMultiplier), a);
        if (look)
        {
            look.sensitivityMultiplier = Mathf.Lerp(1f, focusInsteadOfADS ? focusSensitivity : adsSensitivity, adsT);
            look.bobScale = Mathf.Lerp(1f, focusInsteadOfADS ? 0.75f : adsBob, adsT);
        }
        if (motor) motor.externalSpeedMultiplier = Mathf.Lerp(1f, focusInsteadOfADS ? focusMoveSpeed : adsMoveSpeed, adsT);

        UpdateUI(dt, disabled);
    }

    void TryFire()
    {
        // firing during a reload stops it after the shell in hand goes in
        if (IsReloading)
        {
            stopReload = true;
            return;
        }
        if (pumping || pumpWait >= 0f || Time.time < nextFireTime) return;

        if (!chambered)
        {
            // spent hull in the chamber, or shells waiting in the tube: rack it
            if (spentInChamber || tube > 0)
            {
                StartPump();
                return;
            }

            Play(mechSource, dryFireSound ? dryFireSound : GunAudio.DryFire, 0.8f);
            kickRotVel += new Vector3(-10f, 0f, 0f);
            showAmmoTimer = 2f;
            nextFireTime = Time.time + 0.25f;

            if (reserve <= 0) noAmmoTimer = 1.5f;
            else if (autoReloadWhenEmpty) TryReload();
            return;
        }

        Shoot();
    }

    void Shoot()
    {
        chambered = false;
        spentInChamber = true;
        nextFireTime = Time.time + 0.15f;

        // pellets
        float speed01 = motor ? Mathf.Clamp01(motor.currentSpeed / 3f) : 0f;
        float spread = Mathf.Lerp(hipSpread + moveSpread * speed01, focusInsteadOfADS ? hipSpread * focusSpreadMultiplier : adsSpread, adsT);
        Vector3 origin = cam.transform.position;
        Vector3 forward = cam.transform.forward;
        for (int i = 0; i < Mathf.Max(1, pelletCount); i++)
        {
            Vector3 dir = SpreadDirection(forward, spread);
            if (RaycastIgnoringPlayer(origin, dir, range, out RaycastHit hit)) HandleHit(hit, dir);
        }

        // muzzle flash
        flashObject.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        flashObject.transform.localScale = Vector3.one * (0.11f * Random.Range(0.85f, 1.25f));
        flashObject.SetActive(true);
        flashLight.enabled = true;
        flashLight.intensity = 5f;
        flashTimer = 0.06f;

        shotSource.pitch = Random.Range(0.95f, 1.04f);
        Play(shotSource, fireSound ? fireSound : GunAudio.ShotgunFire, 1f);

        // recoil
        float r = Mathf.Lerp(1f, focusInsteadOfADS ? 0.9f : adsRecoil, adsT);
        kickPos += new Vector3(Random.Range(-0.004f, 0.004f), 0.012f, -gunKickBack) * r;
        kickRot += new Vector3(-gunKickUp, Random.Range(-2f, 2f), Random.Range(-4f, 4f)) * r;
        if (look) look.AddRecoil(cameraKick * r, Random.Range(-1f, 1f) * cameraKickSide * r);

        AlertCreatures();

        if (autoPump) pumpWait = pumpDelay;
        showAmmoTimer = 3f;
        AmmoChanged?.Invoke();
    }

    void HandleHit(RaycastHit hit, Vector3 dir)
    {
        ShallowWater.BulletHit(hit.point, dir);   // went in under shallow water: a little spout
        IShootable shootable = hit.collider.GetComponentInParent<IShootable>();
        if (shootable != null) shootable.OnShot(hit, dir, damagePerPellet);

        Rigidbody rb = hit.rigidbody;
        if (rb && !rb.isKinematic) rb.AddForceAtPosition(dir * impactForcePerPellet, hit.point, ForceMode.Impulse);

        bool creature = hit.collider.GetComponentInParent<CreatureAI>() != null
                     || hit.collider.GetComponentInParent<ZombieAI>() != null
                     || hit.collider.GetComponentInParent<BossAI>() != null || hit.collider.GetComponentInParent<ShedTentacle>() != null;
        bool breakable = hit.collider.GetComponentInParent<BreakableWall>() != null;
        SpawnImpactParticles(hit.point, hit.normal, creature);
        if (!creature && !breakable) SpawnBulletHole(hit);
    }

    void AlertCreatures()
    {
        float r2 = noiseRadius * noiseRadius;
        foreach (CreatureAI c in FindObjectsByType<CreatureAI>(FindObjectsSortMode.None))
            if ((c.transform.position - transform.position).sqrMagnitude <= r2)
                c.HearNoise(transform.position);
        ZombieAI.AlertAll(transform.position, noiseRadius);
    }

    // ---------------- Pump ----------------

    void StartPump()
    {
        pumpWait = -1f;
        if (pumping) return;
        pumping = true;
        pumpT = 0f;
        pumpEjected = pumpForwardPlayed = pumpChambered = false;
        Play(mechSource, pumpBackSound ? pumpBackSound : GunAudio.PumpBack, 0.9f);
    }

    void UpdatePump(float dt)
    {
        pumpT += dt / Mathf.Max(pumpTime, 0.05f);

        // fully back: the spent hull flies out
        if (!pumpEjected && pumpT >= 0.45f)
        {
            pumpEjected = true;
            if (spentInChamber)
            {
                spentInChamber = false;
                if (ejectHulls) EjectHull();
            }
            kickPosVel += new Vector3(0f, 0f, -0.25f);
        }

        if (!pumpForwardPlayed && pumpT >= 0.52f)
        {
            pumpForwardPlayed = true;
            Play(mechSource, pumpForwardSound ? pumpForwardSound : GunAudio.PumpForward, 0.9f);
        }

        // slammed forward: next shell chambered
        if (!pumpChambered && pumpT >= 0.9f)
        {
            pumpChambered = true;
            if (!chambered && tube > 0)
            {
                tube--;
                chambered = true;
            }
            kickPosVel += new Vector3(0f, 0.08f, 0.3f);
            kickRotVel += new Vector3(-12f, 0f, 0f);
            AmmoChanged?.Invoke();
        }

        if (pumpT >= 1f) pumping = false;
    }

    void FinishPumpInstantly()
    {
        if (!pumpEjected) spentInChamber = false;
        if (!pumpChambered && !chambered && tube > 0)
        {
            tube--;
            chambered = true;
        }
        pumping = false;
        if (pump) pump.localPosition = pumpRest;
        AmmoChanged?.Invoke();
    }

    float PumpOffset()
    {
        if (!pumping) return 0f;
        if (pumpT < 0.45f) return Ease(pumpT / 0.45f) * pumpTravel;
        if (pumpT < 0.52f) return pumpTravel;
        if (pumpT < 0.9f) return (1f - Ease((pumpT - 0.52f) / 0.38f)) * pumpTravel;
        return 0f;
    }

    // ---------------- Reload (one shell at a time) ----------------

    void TryReload()
    {
        if (IsReloading || pumping || pumpWait >= 0f) return;

        if (tube >= tubeCapacity)
        {
            if (!chambered && (spentInChamber || tube > 0)) StartPump(); // tube full, chamber empty: just rack
            return;
        }

        if (reserve <= 0)
        {
            noAmmoTimer = 1.5f;
            showAmmoTimer = 2f;
            return;
        }

        reloadPhase = ReloadPhase.Enter;
        reloadT = 0f;
        stopReload = false;
    }

    void CancelReload()
    {
        if (reloadPhase == ReloadPhase.None) return;
        reloadPhase = ReloadPhase.None;
        if (handShell) handShell.gameObject.SetActive(false);
    }

    void UpdateReload(float dt)
    {
        reloadT += dt;

        switch (reloadPhase)
        {
            case ReloadPhase.Enter:
                if (reloadT >= reloadStartTime) BeginInsertOrExit();
                break;

            case ReloadPhase.Insert:
                if (!shellInserted && reloadT >= shellInsertTime * 0.6f)
                {
                    shellInserted = true;
                    tube++;
                    reserve--;
                    Play(mechSource, shellInsertSound ? shellInsertSound : GunAudio.ShellInsert, 0.85f);
                    kickPosVel += new Vector3(0f, 0.15f, 0.05f);   // thumb pushes the shell home
                    kickRotVel += new Vector3(-15f, 0f, 6f);
                    AmmoChanged?.Invoke();
                }
                if (reloadT >= shellInsertTime) BeginInsertOrExit();
                break;

            case ReloadPhase.Exit:
                if (reloadT >= reloadEndTime)
                {
                    reloadPhase = ReloadPhase.None;
                    showAmmoTimer = 2f;
                    // loaded an empty gun: rack a shell into the chamber
                    if (!chambered && (spentInChamber || tube > 0)) StartPump();
                }
                break;
        }
    }

    void BeginInsertOrExit()
    {
        reloadT = 0f;
        bool more = !stopReload && tube < tubeCapacity && reserve > 0;
        if (more)
        {
            reloadPhase = ReloadPhase.Insert;
            shellInserted = false;
        }
        else reloadPhase = ReloadPhase.Exit;
    }

    // ======================================================================
    // LateUpdate: procedural pose
    // ======================================================================

    void LateUpdate()
    {
        if (!root) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // ---- sway ----
        Vector3 camEuler = cam.transform.eulerAngles;
        if (!haveLastAngles)
        {
            lastYaw = camEuler.y;
            lastPitch = camEuler.x;
            haveLastAngles = true;
        }
        float yawSpeed = Mathf.DeltaAngle(lastYaw, camEuler.y) / dt;
        float pitchSpeed = Mathf.DeltaAngle(lastPitch, camEuler.x) / dt;
        lastYaw = camEuler.y;
        lastPitch = camEuler.x;

        float swayScale = Mathf.Lerp(1f, 0.3f, adsT);
        Vector2 swayTarget = new Vector2(
            Mathf.Clamp(-yawSpeed * swayAmount, -maxSway, maxSway),
            Mathf.Clamp(-pitchSpeed * swayAmount, -maxSway, maxSway)) * swayScale;
        sway = Vector2.Lerp(sway, swayTarget, 1f - Mathf.Exp(-swaySmooth * dt));

        Vector3 swayPos = new Vector3(sway.x, -sway.y, 0f) * 0.003f;
        Vector3 swayRot = new Vector3(sway.y, sway.x, sway.x * 0.8f);

        // ---- bob ----
        float speed = motor ? motor.currentSpeed : 0f;
        bool grounded = !controller || controller.isGrounded;
        float moving = speed > 0.1f && grounded ? Mathf.Clamp01(speed / 3f) : 0f;
        bobBlend = Mathf.Lerp(bobBlend, moving, 1f - Mathf.Exp(-7f * dt));
        bobT += dt * bobSpeed * (0.7f + 0.3f * moving);

        float bobScale = bobBlend * Mathf.Lerp(1f, 0.3f, adsT);
        Vector3 bobPos = new Vector3(
            Mathf.Cos(bobT * 0.5f) * bobAmount,
            -Mathf.Abs(Mathf.Sin(bobT * 0.5f)) * bobAmount * 0.8f,
            0f) * bobScale;
        Vector3 bobRot = new Vector3(Mathf.Sin(bobT) * 1f, 0f, Mathf.Cos(bobT * 0.5f) * 2f) * bobScale;

        float breathe = Mathf.Sin(Time.time * 1.2f) * 0.0015f * (1f - bobBlend) * Mathf.Lerp(1f, 0.3f, adsT);

        float lateral = controller ? Vector3.Dot(controller.velocity, transform.right) : 0f;
        Vector3 strafeRot = new Vector3(0f, 0f, -lateral * 1.5f) * Mathf.Lerp(1f, 0.3f, adsT);

        // ---- recoil springs (a bit softer than the pistol: heavier gun) ----
        float sdt = Mathf.Min(dt, 0.05f);
        kickPosVel += (-kickPos * 110f - kickPosVel * 15f) * sdt;
        kickPos += kickPosVel * sdt;
        kickRotVel += (-kickRot * 90f - kickRotVel * 13f) * sdt;
        kickRot += kickRotVel * sdt;

        // ---- walls: pull back and tip the muzzle up ----
        float wallTarget = 0f;
        if (RaycastIgnoringPlayer(cam.transform.position, cam.transform.forward, wallCheckDistance, out RaycastHit wallHit))
            wallTarget = 1f - wallHit.distance / wallCheckDistance;
        wallT = Mathf.Lerp(wallT, wallTarget, 1f - Mathf.Exp(-10f * dt));
        Vector3 wallPos = new Vector3(-0.02f, -0.04f, -0.22f) * wallT;
        Vector3 wallRot = new Vector3(-40f, -20f, 12f) * wallT;

        // ---- lowered ----
        float low = Ease(lowerT);
        Vector3 lowerPos = new Vector3(0.05f, -0.3f, -0.1f) * low;
        Vector3 lowerRot = new Vector3(45f, -15f, 25f) * low;

        // ---- pump: the gun rocks a little as the forend is racked ----
        float rock = pumping ? Mathf.Sin(Mathf.Clamp01(pumpT) * Mathf.PI) : 0f;
        Vector3 pumpPos = new Vector3(0f, -0.008f, -0.015f) * rock;
        Vector3 pumpRot = new Vector3(3f, 0f, -7f) * rock * Mathf.Lerp(1f, 0.5f, adsT);

        // ---- reload: cant the gun to show the loading port ----
        float rw = ReloadWeight();
        Vector3 reloadPos = new Vector3(-0.03f, 0.045f, -0.05f) * rw;
        Vector3 reloadRot = new Vector3(-8f, 12f, -32f) * rw;

        // ---- sprint pose, swinging with the steps ----
        Vector3 sprintPos = Vector3.zero, sprintRot = Vector3.zero;
        float sp = Ease(sprintT);
        if (sp > 0.001f)
        {
            PlayerMotor.SprintSwing(look ? look.BobPhase : bobT, out Vector3 swingPos, out Vector3 swingRot);
            float swing = sprintSwing * (motor ? Mathf.Clamp01(motor.currentSpeed / 3f) : 1f);
            sprintPos = (sprintPosition + swingPos * swing) * sp;
            sprintRot = (sprintRotation + swingRot * swing) * sp;
        }

        // ---- hip / aim ----
        float a = Ease(adsT);
        Vector3 basePos = focusInsteadOfADS ? hipPosition + focusGunOffset * a : Vector3.Lerp(hipPosition, adsPosition, a);
        Quaternion baseRot = focusInsteadOfADS ? Quaternion.Euler(hipRotation)
                           : Quaternion.Slerp(Quaternion.Euler(hipRotation), Quaternion.Euler(adsRotation), a);

        root.localPosition = basePos + swayPos + bobPos + Vector3.up * breathe + kickPos + wallPos + lowerPos + pumpPos + reloadPos + sprintPos;
        root.localRotation = baseRot * Quaternion.Euler(swayRot + bobRot + strafeRot + kickRot + wallRot + lowerRot + pumpRot + reloadRot + sprintRot);

        if (pump) pump.localPosition = pumpRest + pumpBackDir * PumpOffset();
        UpdateHandShell();
    }

    float ReloadWeight()
    {
        switch (reloadPhase)
        {
            case ReloadPhase.Enter: return Ease(reloadT / Mathf.Max(reloadStartTime, 0.01f));
            case ReloadPhase.Insert: return 1f;
            case ReloadPhase.Exit: return 1f - Ease(reloadT / Mathf.Max(reloadEndTime, 0.01f));
            default: return 0f;
        }
    }

    // The shell in your hand rises up to the loading port and is pushed in.
    void UpdateHandShell()
    {
        if (!handShell) return;

        if (reloadPhase != ReloadPhase.Insert)
        {
            if (handShell.gameObject.activeSelf) handShell.gameObject.SetActive(false);
            return;
        }

        float f = reloadT / Mathf.Max(shellInsertTime, 0.01f);
        bool visible = f < 0.6f;
        if (handShell.gameObject.activeSelf != visible) handShell.gameObject.SetActive(visible);
        if (!visible) return;

        float below;
        if (f < 0.35f) below = Mathf.Lerp(0.14f, 0.025f, Ease(f / 0.35f));   // hand brings it up
        else below = Mathf.Lerp(0.025f, -0.02f, Ease((f - 0.35f) / 0.25f));  // thumb pushes it in
        handShell.localPosition = loadPort.localPosition - loadUpDir * below;
    }

    // ======================================================================
    // Hulls and impacts
    // ======================================================================

    void EjectHull()
    {
        GameObject hull = BuildShellVisual("Shotgun Hull", null, true);
        hull.transform.SetPositionAndRotation(ejectPort.position, root.rotation * Quaternion.Euler(90f, 0f, 0f));

        CapsuleCollider col = hull.AddComponent<CapsuleCollider>();
        col.direction = 1;
        col.radius = 0.0098f;
        col.height = 0.07f;
        col.sharedMaterial = HullPhysics();
        if (controller) Physics.IgnoreCollision(col, controller);

        Rigidbody rb = hull.AddComponent<Rigidbody>();
        rb.mass = 0.02f;
        rb.linearDamping = 0.1f;
        rb.angularDamping = 0.4f;
        rb.maxAngularVelocity = 50f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Vector3 inherit = controller ? controller.velocity : Vector3.zero;
        rb.linearVelocity = inherit + (root.right * Random.Range(0.8f, 1.2f)
                                      + root.up * Random.Range(0.7f, 1.1f)
                                      - root.forward * Random.Range(0.1f, 0.3f)) * hullEjectSpeed;
        rb.angularVelocity = Random.insideUnitSphere * 18f;

        hull.AddComponent<ImpactClink>(); // silent: only marks it so pellets pass through hulls

        hulls.Enqueue(hull);
        while (hulls.Count > Mathf.Max(maxHulls, 1))
        {
            GameObject old = hulls.Dequeue();
            if (old) Destroy(old);
        }
    }

    // 12 gauge shell, low-poly to match the gun. Its length runs along local Y.
    // Turns off the PS1 shader's vertex wobble on the gun only (the world keeps it).
    static void NoVertexSnap(Transform t)
    {
        var block = new MaterialPropertyBlock();
        foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
        {
            bool snaps = false;
            foreach (Material m in r.sharedMaterials) if (m && m.HasProperty("_SnapResolution")) snaps = true;
            if (!snaps) continue;
            r.GetPropertyBlock(block);
            block.SetFloat("_SnapResolution", 0f);
            r.SetPropertyBlock(block);
        }
    }

    GameObject BuildShellVisual(string name, Transform parent, bool castShadows)
    {
        return PS1ShotgunModel.BuildShell(name, parent, castShadows);
    }

    void SpawnBulletHole(RaycastHit hit)
    {
        GameObject hole = null;
        if (bulletHoles.Count >= Mathf.Max(maxBulletHoles, 1)) hole = bulletHoles.Dequeue();

        if (!hole)
        {
            hole = new GameObject("Pellet Hole");
            hole.AddComponent<MeshFilter>().sharedMesh = DiscMesh();
            MeshRenderer mr = hole.AddComponent<MeshRenderer>();
            mr.sharedMaterial = HoleMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        hole.transform.SetParent(null, false);
        hole.transform.SetPositionAndRotation(
            hit.point + hit.normal * 0.002f,
            Quaternion.LookRotation(-hit.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        hole.transform.localScale = Vector3.one * Random.Range(0.018f, 0.028f);
        hole.transform.SetParent(hit.collider.transform, true);

        bulletHoles.Enqueue(hole);
    }

    void SpawnImpactParticles(Vector3 point, Vector3 normal, bool creature)
    {
        if (!impactFx) return;
        ParticleSystem.MainModule main = impactFx.main;
        main.startColor = creature ? new Color(0.35f, 0.02f, 0.02f) : new Color(0.55f, 0.52f, 0.48f);
        impactFx.transform.SetPositionAndRotation(point + normal * 0.01f, Quaternion.LookRotation(normal));
        impactFx.Emit(creature ? 7 : 4);
    }

    // ======================================================================
    // Building
    // ======================================================================

    void BuildRig()
    {
        root = new GameObject("Shotgun").transform;
        root.SetParent(cam.transform, false);
        root.localPosition = hipPosition;
        root.localRotation = Quaternion.Euler(hipRotation);

        model = new GameObject("Model").transform;
        model.SetParent(root, false);
        model.localPosition = modelOffset;
        model.localRotation = Quaternion.Euler(modelRotation);
        model.localScale = Vector3.one * modelScale;

        if (!modelPrefab) BuildPlaceholder();
        else
        {
            GameObject inst = Instantiate(modelPrefab, model);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            foreach (Collider c in inst.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;

            pump = FindDeep(inst.transform, pumpName);
            muzzle = FindDeep(inst.transform, muzzleName);
            ejectPort = FindDeep(inst.transform, ejectPortName);
            loadPort = FindDeep(inst.transform, loadPortName);

            Bounds b = LocalMeshBounds(model);
            if (!muzzle) muzzle = Empty("Muzzle", model, new Vector3(b.center.x, b.center.y + b.extents.y * 0.5f, b.max.z));
            if (!ejectPort) ejectPort = Empty("EjectPort", model, new Vector3(b.max.x, b.center.y, b.center.z - b.extents.z * 0.5f));
            if (!loadPort) loadPort = Empty("LoadPort", model, new Vector3(b.center.x, b.min.y, b.center.z - b.extents.z * 0.4f));
        }

        if (pump)
        {
            pumpRest = pump.localPosition;
            pumpBackDir = pump.parent.InverseTransformVector(-root.forward);
        }

        // shell in the left hand for reloading, lying along the gun like the tube
        if (loadPort && loadPort.parent)
        {
            handShell = BuildShellVisual("Hand Shell", loadPort.parent, false).transform;
            handShell.localRotation = Quaternion.Inverse(loadPort.parent.rotation) * root.rotation * Quaternion.Euler(90f, 0f, 0f);
            loadUpDir = loadPort.parent.InverseTransformVector(root.up); // one world metre 'up', in local units
            handShell.gameObject.SetActive(false);
        }

        NoVertexSnap(root);

        // muzzle flash and light
        flashObject = new GameObject("Muzzle Flash");
        flashObject.transform.SetParent(muzzle, false);
        flashObject.AddComponent<MeshFilter>().sharedMesh = StarMesh();
        MeshRenderer fr = flashObject.AddComponent<MeshRenderer>();
        fr.sharedMaterial = FlashMaterial();
        fr.shadowCastingMode = ShadowCastingMode.Off;
        flashObject.SetActive(false);

        GameObject lightObj = new GameObject("Muzzle Light");
        lightObj.transform.SetParent(muzzle, false);
        lightObj.transform.localPosition = new Vector3(0f, 0f, 0.08f);
        flashLight = lightObj.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.range = 8f;
        flashLight.color = new Color(1f, 0.72f, 0.38f);
        flashLight.shadows = LightShadows.None;
        flashLight.enabled = false;
    }

    // Placeholder: a low-poly PS1-style pump shotgun (see PS1ShotgunModel).
    void BuildPlaceholder()
    {
        PS1ShotgunModel.Build(model, out pump, out muzzle, out ejectPort, out loadPort);
    }

    void BuildImpactFx()
    {
        GameObject go = new GameObject("Shotgun Impact FX");
        impactFx = go.AddComponent<ParticleSystem>();
        impactFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = impactFx.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.016f);
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 600;

        ParticleSystem.EmissionModule emission = impactFx.emission;
        emission.enabled = false;

        ParticleSystem.ShapeModule shape = impactFx.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.005f;

        ParticleSystem.ColorOverLifetimeModule fade = impactFx.colorOverLifetime;
        fade.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = g;

        ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
        psr.sharedMaterial = ParticleMaterial();
        psr.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ======================================================================
    // UI: ammo counter
    // ======================================================================

    void BuildUI()
    {
        canvasObject = new GameObject("Shotgun HUD", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        GameObject panel = new GameObject("Ammo", typeof(RectTransform), typeof(CanvasGroup));
        panel.transform.SetParent(canvasObject.transform, false);
        RectTransform prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 0f);
        prt.anchoredPosition = new Vector2(-60f, 50f);
        prt.sizeDelta = new Vector2(320f, 110f);
        ammoGroup = panel.GetComponent<CanvasGroup>();
        ammoGroup.alpha = 0f;
        ammoGroup.interactable = false;
        ammoGroup.blocksRaycasts = false;

        loadedText = MakeText("Loaded", panel.transform, font, 64, TextAnchor.LowerRight, new Vector2(0f, 0f), new Vector2(0.62f, 0.75f));
        reserveText = MakeText("Reserve", panel.transform, font, 28, TextAnchor.LowerLeft, new Vector2(0.64f, 0.06f), new Vector2(1f, 0.6f));
        statusText = MakeText("Status", panel.transform, font, 20, TextAnchor.LowerRight, new Vector2(0f, 0.75f), new Vector2(1f, 1f));
        loadedText.fontStyle = FontStyle.Bold;
        statusText.fontStyle = FontStyle.Bold;
    }

    static Text MakeText(string name, Transform parent, Font font, int size, TextAnchor anchor, Vector2 min, Vector2 max)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        Text t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        Shadow s = go.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.7f);
        s.effectDistance = new Vector2(2f, -2f);
        return t;
    }

    void UpdateUI(float dt, bool disabled)
    {
        if (!ammoGroup) return;

        bool show = !disabled && (adsT > 0.1f || IsReloading || showAmmoTimer > 0f || noAmmoTimer > 0f
                                  || showAmmoAction.IsPressed());
        ammoGroup.alpha = Mathf.MoveTowards(ammoGroup.alpha, show ? 1f : 0f, dt * 6f);

        int loaded = LoadedAmmo;
        if (loaded != shownLoaded) { shownLoaded = loaded; loadedText.text = loaded.ToString(); }
        loadedText.color = loaded == 0 ? new Color(1f, 0.25f, 0.2f)
                         : loaded <= 2 ? new Color(1f, 0.8f, 0.3f)
                         : new Color(1f, 1f, 1f, 0.95f);
        if (reserve != shownReserve) { shownReserve = reserve; reserveText.text = "/ " + reserve; }
        reserveText.color = reserve == 0 ? new Color(1f, 0.35f, 0.3f, 0.9f) : new Color(1f, 1f, 1f, 0.7f);

        if (noAmmoTimer > 0f)
        {
            statusText.text = "NO AMMO";
            statusText.color = new Color(1f, 0.25f, 0.2f, 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 8f)));
        }
        else if (IsReloading)
        {
            statusText.text = "RELOADING";
            statusText.color = new Color(1f, 1f, 1f, 0.6f);
        }
        else statusText.text = "";
    }

    // ======================================================================
    // Helpers
    // ======================================================================

    void PlayDraw(float vol)
    {
        if (drawSound) Play(mechSource, drawSound, vol);
        else if (builtInDrawSound) Play(mechSource, GunAudio.Draw, vol);
    }

    // ---------------- putting it away ----------------

    private bool holstering;
    private System.Action holsterDone;
    public bool IsHolstering => holstering;

    // Lowers it out of view, then switches it off and calls 'done' (used by WeaponSwitcher).
    public void Holster(System.Action done)
    {
        if (!isActiveAndEnabled || !root)
        {
            enabled = false;
            done?.Invoke();
            return;
        }
        holstering = true;
        holsterDone = done;
        if (holsterSound && mechSource) Play(mechSource, holsterSound, 0.6f);
    }

    void Play(AudioSource source, AudioClip clip, float vol)
    {
        if (source && clip) source.PlayOneShot(clip, vol * volume);
    }

    static float Ease(float x)
    {
        x = Mathf.Clamp01(x);
        return x * x * (3f - 2f * x);
    }

    static Vector3 SpreadDirection(Vector3 forward, float degrees)
    {
        if (degrees <= 0f) return forward;
        Vector2 r = Random.insideUnitCircle * Mathf.Tan(degrees * Mathf.Deg2Rad);
        return (Quaternion.LookRotation(forward) * new Vector3(r.x, r.y, 1f)).normalized;
    }

    bool RaycastIgnoringPlayer(Vector3 origin, Vector3 dir, float distance, out RaycastHit best)
    {
        best = default;
        int count = Physics.RaycastNonAlloc(origin, dir, hitBuffer, distance, hitMask, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;
        RaycastHit weak = default;
        float weakDist = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = hitBuffer[i];
            if (h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponent<ImpactClink>()) continue;
            if (h.distance < bestDist)
            {
                best = h;
                bestDist = h.distance;
                found = true;
            }
            if (h.collider.GetComponent<WeakPoint>() && h.distance < weakDist)
            {
                weak = h;
                weakDist = h.distance;
            }
        }

        // a weak point sunk slightly inside the body collider still counts as hit
        if (found && weakDist < float.MaxValue && weakDist - bestDist < 0.35f && weak.collider != best.collider)
        {
            CreatureAI a = best.collider.GetComponentInParent<CreatureAI>();
            if (a && a == weak.collider.GetComponentInParent<CreatureAI>()) best = weak;
        }
        return found;
    }

    static Transform FindDeep(Transform parent, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (Transform t in parent.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    static Transform Empty(string name, Transform parent, Vector3 localPos)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static Bounds LocalMeshBounds(Transform root)
    {
        bool any = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one * 0.05f);
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            Bounds mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3(
                    (i & 1) == 0 ? mb.min.x : mb.max.x,
                    (i & 2) == 0 ? mb.min.y : mb.max.y,
                    (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 p = root.InverseTransformPoint(mf.transform.TransformPoint(c));
                if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                else result.Encapsulate(p);
            }
        }
        return result;
    }

    // ---------------- Materials & meshes ----------------

    static Material MakeUnlit(Color color)
    {
        Material m = new Material(Shader.Find("Sprites/Default"));
        SetColor(m, color);
        return m;
    }

    static void SetColor(Material m, Color c)
    {
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
    }

    static Material HoleMaterial() => holeMat ? holeMat : (holeMat = MakeUnlit(new Color(0.03f, 0.03f, 0.03f, 0.92f)));
    static Material FlashMaterial() => flashMat ? flashMat : (flashMat = MakeUnlit(new Color(1f, 0.78f, 0.42f, 1f)));
    static Material ParticleMaterial() => particleMat ? particleMat : (particleMat = MakeUnlit(Color.white));

    static PhysicsMaterial HullPhysics()
    {
        if (hullPhysics) return hullPhysics;
        hullPhysics = new PhysicsMaterial("Shotgun Hull")
        {
            bounciness = 0.25f,
            dynamicFriction = 0.6f,
            staticFriction = 0.7f,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        return hullPhysics;
    }

    static Mesh StarMesh()
    {
        if (starMesh) return starMesh;

        List<Vector3> v = new List<Vector3>();
        List<int> tris = new List<int>();

        const int points = 8;
        v.Add(Vector3.zero);
        for (int i = 0; i <= points * 2; i++)
        {
            float ang = i * Mathf.PI / points;
            float r = i % 2 == 0 ? 1f : 0.4f;
            v.Add(new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, 0f));
            if (i > 0) tris.AddRange(new[] { 0, i, i + 1 });
        }

        int s = v.Count;
        v.AddRange(new[] { new Vector3(0f, 0f, -0.1f), new Vector3(0.35f, 0f, 0.6f), new Vector3(0f, 0f, 2f), new Vector3(-0.35f, 0f, 0.6f) });
        tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
        s = v.Count;
        v.AddRange(new[] { new Vector3(0f, 0f, -0.1f), new Vector3(0f, 0.35f, 0.6f), new Vector3(0f, 0f, 2f), new Vector3(0f, -0.35f, 0.6f) });
        tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });

        starMesh = new Mesh { name = "Shotgun Muzzle Flash" };
        starMesh.SetVertices(v);
        starMesh.SetTriangles(tris, 0);
        starMesh.RecalculateBounds();
        return starMesh;
    }

    static Mesh DiscMesh()
    {
        if (discMesh) return discMesh;

        const int segments = 12;
        Vector3[] v = new Vector3[segments + 1];
        int[] tris = new int[segments * 3];
        v[0] = Vector3.zero;
        for (int i = 0; i < segments; i++)
        {
            float ang = i * Mathf.PI * 2f / segments;
            float r = 0.5f * Random.Range(0.85f, 1f);
            v[i + 1] = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, 0f);
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i + 1) % segments + 1;
        }

        discMesh = new Mesh { name = "Pellet Hole" };
        discMesh.vertices = v;
        discMesh.triangles = tris;
        discMesh.RecalculateBounds();
        return discMesh;
    }
}