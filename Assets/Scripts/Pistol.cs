using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Anything that should react to being shot (enemies, targets, glass...) can implement this.
public interface IShootable
{
    void OnShot(RaycastHit hit, Vector3 direction, float damage);
}

// First-person pistol. Put this on the Player (the object with PlayerLook).
// Every animation is procedural: draw, sway, walk bob, recoil, slide cycling and slide lock,
// aiming down sights, tactical and empty reloads, lowering when knocked down.
// With no model assigned it builds a placeholder pistol; with no audio it generates sounds.
[DefaultExecutionOrder(150)] // after PlayerLook, so the gun follows the final camera
public class Pistol : MonoBehaviour
{
    [Header("Model")]
    [Tooltip("Optional. Your own pistol prefab. Empty = built-in placeholder pistol.")]
    public GameObject modelPrefab;
    [Tooltip("Automatically turn your model to face forward, shrink it to real pistol size and line its sights up. " +
             "Offset/Rotation/Scale below are then small extra adjustments on top.")]
    public bool autoFit = true;
    [Tooltip("Real length of the gun in metres when Auto Fit is on (Glock 17 = 0.19).")]
    public float autoFitLength = 0.19f;
    public Vector3 modelOffset;
    public Vector3 modelRotation;
    public float modelScale = 1f;
    [Tooltip("Parts of your model to hide (loose bullets, spare casings...). A casing listed here is used as the ejected shell.")]
    public string[] hideParts = { "9mm-casing", "9mm-round" };
    [Tooltip("Name of the casing inside your model to eject as shells (it's hidden on the gun itself).")]
    public string casingName = "9mm-casing";
    [Tooltip("Names of the moving parts inside your prefab (any depth). Missing parts are skipped.")]
    public string slideName = "Slide";
    public string magazineName = "Magazine";
    public string muzzleName = "Muzzle";
    public string ejectPortName = "EjectPort";

    [Header("Positions (relative to the camera)")]
    public Vector3 hipPosition = new Vector3(0.14f, -0.15f, 0.34f);
    public Vector3 hipRotation = new Vector3(0f, -2f, 0f);
    [Tooltip("Where the gun sits when aiming. Tune in Play mode until the sights line up with the screen centre.")]
    public Vector3 adsPosition = new Vector3(0f, -0.021f, 0.24f);
    public Vector3 adsRotation = Vector3.zero;

    [Header("Ammo")]
    [Tooltip("Spare ammo comes from ammo boxes in the inventory. Off: uses Starting Reserve / Max Reserve below.")]
    public bool ammoFromInventory = true;
    [Tooltip("The gun is empty when you first get it (load it from your ammo boxes with R).")]
    public bool startUnloaded = true;
    public int magazineSize = 12;
    [Tooltip("Reloading before the mag is empty keeps a round in the chamber (12+1).")]
    public bool plusOneInChamber = true;
    public int startingReserve = 24;
    public int maxReserve = 99;
    [Tooltip("Pulling the trigger on empty starts a reload if you have spare ammo.")]
    public bool autoReloadWhenEmpty = true;

    [Header("Shooting")]
    public float damage = 25f;
    public float range = 100f;
    [Tooltip("Minimum seconds between shots. Semi-auto: one shot per click.")]
    public float fireInterval = 0.14f;
    [Tooltip("Degrees of random spread from the hip.")]
    public float hipSpread = 2.5f;
    public float adsSpread = 0.25f;
    [Tooltip("Extra hip spread while walking at full speed.")]
    public float moveSpread = 2f;
    public float impactForce = 4f;
    [Tooltip("Gunshots alert creatures within this distance.")]
    public float noiseRadius = 35f;
    public LayerMask hitMask = Physics.DefaultRaycastLayers;

    [Header("Aiming Down Sights")]
    public bool holdToAim = true;
    public float adsTime = 0.18f;
    [Range(0.3f, 1f)] public float adsFovMultiplier = 0.8f;
    [Range(0.1f, 1f)] public float adsSensitivity = 0.7f;
    [Range(0.1f, 1f)] public float adsMoveSpeed = 0.65f;
    [Tooltip("How much camera bob remains while aiming.")]
    [Range(0f, 1f)] public float adsBob = 0.3f;

    [Header("Slide")]
    [Tooltip("How far the slide slams back per shot, in metres (a real Glock is about 0.045).")]
    public float slideTravel = 0.045f;
    [Tooltip("Seconds the slide stays fully back before returning.")]
    public float slideHoldTime = 0.035f;
    [Tooltip("How fast it returns. Lower = slower and easier to see.")]
    public float slideReturnSpeed = 22f;
    [Tooltip("How far back it locks when the gun is empty.")]
    public float slideLockDistance = 0.035f;

    [Header("Recoil")]
    [Tooltip("Degrees the camera kicks up per shot. It recovers on its own.")]
    public float cameraKick = 1.6f;
    public float cameraKickSide = 0.5f;
    public float gunKickBack = 0.04f;
    [Tooltip("Degrees the muzzle flips up.")]
    public float gunKickUp = 8f;
    [Tooltip("Recoil multiplier while aiming.")]
    [Range(0f, 1f)] public float adsRecoil = 0.6f;

    [Header("Sway & Bob")]
    [Tooltip("Degrees of lag per degree/second of turning.")]
    public float swayAmount = 0.02f;
    public float maxSway = 5f;
    public float swaySmooth = 10f;
    public float bobAmount = 0.012f;
    public float bobSpeed = 11f;
    [Tooltip("Pulls the gun back when your face is this close to a wall.")]
    public float wallCheckDistance = 0.6f;

    [Header("Reload")]
    public float reloadTime = 1.45f;
    [Tooltip("Empty reload also racks the slide, so it takes longer.")]
    public float emptyReloadTime = 1.8f;

    [Header("Shells & Effects")]
    public bool ejectShells = true;
    [Tooltip("Oldest casings are removed past this count.")]
    public int maxShells = 40;
    public float shellEjectSpeed = 2.2f;
    public int maxDroppedMags = 6;
    public int maxBulletHoles = 60;

    [Header("Audio (empty = generated)")]
    public AudioClip fireSound;
    public AudioClip dryFireSound;
    public AudioClip magOutSound;
    public AudioClip magInSound;
    public AudioClip slideSound;
    public AudioClip drawSound;
    [Tooltip("Play the built-in draw sound when no Draw Sound is set. Off = silent when taken out.")]
    public bool builtInDrawSound = false;
    [Tooltip("Optional sound when it's put away.")]
    public AudioClip holsterSound;
    [Tooltip("Seconds to lower it out of view when it's put away.")]
    public float holsterTime = 0.3f;
    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Sprint")]
    [Tooltip("While sprinting the pistol is held up by your chest, muzzle pointing up. Offset (metres) and turn (degrees).")]
    public Vector3 sprintPosition = new Vector3(-0.06f, 0.0f, -0.1f);
    public Vector3 sprintRotation = new Vector3(-65f, -10f, 20f);
    [Tooltip("How much it swings with your steps while sprinting.")]
    public float sprintSwing = 1f;

    [Header("Input")]
    public InputAction fireAction = Bind("Fire", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
    public InputAction aimAction = Bind("Aim", "<Mouse>/rightButton", "<Gamepad>/leftTrigger");
    public InputAction reloadAction = Bind("Reload", "<Keyboard>/r", "<Gamepad>/rightShoulder");
    public InputAction showAmmoAction = Bind("ShowAmmo", "<Keyboard>/tab");

    // ---------------- Public state ----------------

    public int LoadedAmmo => magAmmo + (chambered ? 1 : 0);

    // Sets how many rounds are in the gun (used when a checkpoint is restored).
    public void SetLoaded(int rounds)
    {
        CancelReload();
        rounds = Mathf.Clamp(rounds, 0, magazineSize + 1);
        chambered = rounds > 0;
        magAmmo = Mathf.Max(0, rounds - 1);
        AmmoChanged?.Invoke();
    }
    public int ReserveAmmo => reserve;
    public bool IsReloading => reloading;
    public bool IsAiming => adsT > 0.5f;
    // How many rounds the magazine can take right now (one fewer if the chamber is loaded and +1 is off).
    int Capacity => plusOneInChamber ? magazineSize : magazineSize - (chambered ? 1 : 0);
    public event Action AmmoChanged;

    // ---------------- Internals ----------------


    private Camera cam;
    private PlayerLook look;
    private PlayerMotor motor;
    private CharacterController controller;
    private PlayerKnockdown knockdown;
    private PlayerHealth health;

    private Transform root, model, slide, magazine, muzzle, ejectPort, shellSource;
    private Vector3 slideRest, slideBack, magRest, magDown;
    private GameObject flashObject;
    private Light flashLight;
    private float flashTimer;
    private AudioSource shotSource, mechSource;
    private float baseFov, baseNearClip;

    private int magAmmo;
    private bool chambered;
    private float nextFireTime;

    private bool aimToggled;
    private float adsT;
    private float sprintT;          // 0 = ready, 1 = in the sprint pose
    private float lowerT = 1f;      // 1 = lowered out of view (drawn on start)
    private float slidePos;         // metres back from rest
    private float slideHold;        // time left fully back after a shot

    private bool reloading, emptyReload, magOutPlayed, magDropped, magSeated, slideReleased;
    private float reloadT;          // in "base" seconds (1.45 tactical / 1.8 empty)

    private Vector3 kickPos, kickPosVel, kickRot, kickRotVel;
    private Vector2 sway;
    private float lastYaw, lastPitch;
    private bool haveLastAngles;
    private float bobT, bobBlend, wallT;

    private float showAmmoTimer, noAmmoTimer;

    private readonly Queue<GameObject> shells = new Queue<GameObject>();
    private readonly Queue<GameObject> droppedMags = new Queue<GameObject>();
    private readonly Queue<GameObject> bulletHoles = new Queue<GameObject>();
    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];
    private ParticleSystem impactFx;

    // UI
    private GameObject canvasObject;
    private CanvasGroup ammoGroup;
    private Text loadedText, reserveText, statusText;
    private int shownLoaded = -1, shownReserve = -1;

    private static Material brassMat, holeMat, flashMat, particleMat;
    private static PhysicsMaterial shellPhysics;
    private static Mesh starMesh, discMesh;
    private static Shader litShader;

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
            PlayDraw(0.6f);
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

        // hand the camera and movement back to normal
        if (cam) cam.fieldOfView = baseFov;
        if (look) { look.sensitivityMultiplier = 1f; look.bobScale = 1f; }
        if (motor) motor.externalSpeedMultiplier = 1f;
        if (ammoGroup) ammoGroup.alpha = 0f;

        // switched away: put it away
        CancelReload();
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
            Debug.LogWarning("Pistol: no camera found. Put this on the Player with PlayerLook.", this);
            enabled = false;
            return;
        }

        baseFov = cam.fieldOfView;
        baseNearClip = cam.nearClipPlane;
        if (cam.nearClipPlane > 0.02f) cam.nearClipPlane = 0.02f; // so the gun never clips at close range

        BuildRig();
        BuildImpactFx();
        BuildUI();

        shotSource = gameObject.AddComponent<AudioSource>();
        mechSource = gameObject.AddComponent<AudioSource>();
        shotSource.playOnAwake = mechSource.playOnAwake = false;
        shotSource.spatialBlend = mechSource.spatialBlend = 0f;

        if (health) health.Revived += OnRevived;

        GunAudio.Warmup(); // generate sounds now, not mid-fight
        ResetAmmo();
        PlayDraw(0.6f);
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
        if (startUnloaded)
        {
            chambered = false;
            magAmmo = 0;
        }
        else
        {
            chambered = magazineSize > 0;
            magAmmo = Mathf.Max(0, magazineSize - 1); // full gun: mag + chambered round = magazineSize
        }
        if (!UseInventoryAmmo) localReserve = Mathf.Clamp(startingReserve, 0, maxReserve);
        AmmoChanged?.Invoke();
    }

    // ---------------- spare ammo ----------------
    // With 'Ammo From Inventory' on, spare ammo is the ammo boxes in the inventory (they stack in one slot).
    private int localReserve;
    private InventoryItem.Kind AmmoKind => InventoryItem.Kind.PistolAmmo;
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
        ResetAmmo();
        ClearDebris();
        adsT = 0f;
        lowerT = 1f;
        slidePos = 0f;
        kickPos = kickPosVel = kickRot = kickRotVel = Vector3.zero;
        haveLastAngles = false;
        if (isActiveAndEnabled) PlayDraw(0.6f);
    }

    void ClearDebris()
    {
        foreach (GameObject g in shells) if (g) Destroy(g);
        foreach (GameObject g in droppedMags) if (g) Destroy(g);
        foreach (GameObject g in bulletHoles) if (g) Destroy(g);
        shells.Clear();
        droppedMags.Clear();
        bulletHoles.Clear();
    }

    // Public: ammo pickups call this. Returns how many rounds were actually taken.
    public int AddAmmo(int amount)
    {
        int take = UseInventoryAmmo ? Mathf.Max(0, amount) : Mathf.Clamp(maxReserve - reserve, 0, amount);
        reserve += take;
        showAmmoTimer = 2.5f;
        AmmoChanged?.Invoke();
        return take;
    }

    // ======================================================================
    // Update: input, firing, reloading, player effects
    // ======================================================================

    void Update()
    {
        if (!root) return;
        float dt = Time.deltaTime;

        bool disabled = (knockdown && knockdown.IsKnockedDown) || (health && health.IsDead) || holstering;
        if (disabled && reloading) CancelReload();

        // sprinting: the gun goes into the running pose and can't be used
        bool sprinting = motor && motor.IsSprinting;
        if (sprinting && reloading) CancelReload();
        sprintT = Mathf.MoveTowards(sprintT, sprinting ? 1f : 0f, dt / (sprinting ? 0.2f : 0.22f));
        if (motor && !GameMenu.Open && sprinting && fireAction.WasPressedThisFrame()) motor.BlockSprint(0.4f); // shooting stops the sprint

        // lower out of view when down, raise (draw) when back up
        lowerT = Mathf.MoveTowards(lowerT, disabled ? 1f : 0f, dt / (disabled ? (holstering ? Mathf.Max(0.05f, holsterTime) : 0.25f) : 0.45f));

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

        // aiming
        if (!holdToAim && !GameMenu.Open && aimAction.WasPressedThisFrame()) aimToggled = !aimToggled;
        bool wantsAim = holdToAim ? aimAction.IsPressed() : aimToggled;
        if (wantsAim && motor && !disabled && !GameMenu.Open) motor.BlockSprint(); // aiming stops the sprint
        bool canAim = ready && !reloading;
        adsT = Mathf.MoveTowards(adsT, wantsAim && canAim ? 1f : 0f, dt / Mathf.Max(adsTime, 0.01f));

        if (ready && !GameMenu.Open) // no shooting from the inventory
        {
            if (fireAction.WasPressedThisFrame()) TryFire();
            if (reloadAction.WasPressedThisFrame()) TryReload();
        }

        if (reloading) UpdateReload(dt);

        // muzzle flash
        if (flashTimer > 0f)
        {
            flashTimer -= dt;
            if (flashTimer <= 0f)
            {
                flashObject.SetActive(false);
                flashLight.enabled = false;
            }
            else flashLight.intensity = 3f * (flashTimer / 0.05f);
        }

        showAmmoTimer -= dt;
        noAmmoTimer -= dt;

        // camera and movement while aiming
        float a = Ease(adsT);
        cam.fieldOfView = Mathf.Lerp(baseFov, baseFov * adsFovMultiplier, a);
        if (look)
        {
            look.sensitivityMultiplier = Mathf.Lerp(1f, adsSensitivity, adsT);
            look.bobScale = Mathf.Lerp(1f, adsBob, adsT);
        }
        if (motor) motor.externalSpeedMultiplier = Mathf.Lerp(1f, adsMoveSpeed, adsT);

        UpdateUI(dt, disabled);
    }

    void TryFire()
    {
        if (reloading || Time.time < nextFireTime) return;
        nextFireTime = Time.time + fireInterval;

        // a round in the mag but none in the chamber (e.g. a reload got cut off): rack it instead of clicking
        if (!chambered && magAmmo > 0) { RackSlide(); return; }

        if (!chambered)
        {
            Play(mechSource, dryFireSound ? dryFireSound : GunAudio.DryFire, 0.7f);
            kickRotVel += new Vector3(-12f, 0f, 0f); // tiny trigger flinch
            showAmmoTimer = 2f;

            if (reserve <= 0) noAmmoTimer = 1.5f;
            else if (autoReloadWhenEmpty) TryReload();
            return;
        }

        Shoot();
    }

    void Shoot()
    {
        // the chambered round fires; the next one feeds from the mag, or the slide locks back
        if (magAmmo > 0) magAmmo--;
        else chambered = false;

        // bullet (from the camera centre, with spread)
        float speed01 = motor ? Mathf.Clamp01(motor.currentSpeed / 3f) : 0f;
        float spread = Mathf.Lerp(hipSpread + moveSpread * speed01, adsSpread, adsT);
        Vector3 dir = SpreadDirection(cam.transform.forward, spread);
        if (RaycastIgnoringPlayer(cam.transform.position, dir, range, out RaycastHit hit))
            HandleHit(hit, dir);

        // muzzle flash
        flashObject.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        flashObject.transform.localScale = Vector3.one * (0.05f * Random.Range(0.8f, 1.25f));
        flashObject.SetActive(true);
        flashLight.enabled = true;
        flashLight.intensity = 3f;
        flashTimer = 0.05f;

        shotSource.pitch = Random.Range(0.94f, 1.06f);
        Play(shotSource, fireSound ? fireSound : GunAudio.Fire, 1f);

        // slide cycles back, casing flies out
        slidePos = slideTravel;
        slideHold = slideHoldTime;
        if (ejectShells) EjectShell();

        // recoil
        float r = Mathf.Lerp(1f, adsRecoil, adsT);
        kickPos += new Vector3(Random.Range(-0.003f, 0.003f), 0.006f, -gunKickBack) * r;
        kickRot += new Vector3(-gunKickUp, Random.Range(-1.5f, 1.5f), Random.Range(-3f, 3f)) * r;
        if (look) look.AddRecoil(cameraKick * r, Random.Range(-1f, 1f) * cameraKickSide * r);

        AlertCreatures();

        showAmmoTimer = 3f;
        AmmoChanged?.Invoke();
    }

    void HandleHit(RaycastHit hit, Vector3 dir)
    {
        ShallowWater.BulletHit(hit.point, dir);   // went in under shallow water: a little spout
        IShootable shootable = hit.collider.GetComponentInParent<IShootable>();
        if (shootable != null) shootable.OnShot(hit, dir, damage);

        Rigidbody rb = hit.rigidbody;
        if (rb && !rb.isKinematic) rb.AddForceAtPosition(dir * impactForce, hit.point, ForceMode.Impulse);

        bool creature = hit.collider.GetComponentInParent<CreatureAI>() != null
                     || hit.collider.GetComponentInParent<ZombieAI>() != null
                     || hit.collider.GetComponentInParent<BossAI>() != null || hit.collider.GetComponentInParent<ShedTentacle>() != null;
        bool breakable = hit.collider.GetComponentInParent<BreakableWall>() != null; // holes would float once it shatters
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

    // ---------------- Reload ----------------

    void TryReload()
    {
        if (reloading) return;
        // full mag but the slide is locked back: just rack a round in
        if (!chambered && magAmmo > 0 && magAmmo >= Capacity) { RackSlide(); return; }
        if (magAmmo >= Capacity) return;

        if (reserve <= 0)
        {
            noAmmoTimer = 1.5f;
            showAmmoTimer = 2f;
            return;
        }

        reloading = true;
        emptyReload = !chambered;
        reloadT = 0f;
        magOutPlayed = magDropped = magSeated = slideReleased = false;
    }

    void CancelReload()
    {
        if (!reloading) return;
        reloading = false;
        if (magazine) magazine.gameObject.SetActive(true);

        // cut off after the new mag went in but before the slide was released: finish chambering,
        // so the gun is never left with a full mag and the slide stuck back
        if (emptyReload && magSeated && !slideReleased && magAmmo > 0)
        {
            slideReleased = true;
            magAmmo--;
            chambered = true;
            AmmoChanged?.Invoke();
        }
    }

    // Pull the slide and let it go: feeds a round from the mag into the chamber.
    void RackSlide()
    {
        if (chambered || magAmmo <= 0) return;
        magAmmo--;
        chambered = true;
        Play(mechSource, slideSound ? slideSound : GunAudio.Slide, 0.9f);
        slidePos = slideLockDistance;
        slideHold = 0.08f;
        kickPosVel += new Vector3(0f, 0f, 0.35f);
        kickRotVel += new Vector3(30f, 0f, -20f);
        nextFireTime = Time.time + 0.35f;
        showAmmoTimer = 2f;
        AmmoChanged?.Invoke();
    }

    // Timeline in base seconds. Tactical: 1.45. Empty (adds a slide rack): 1.8.
    void UpdateReload(float dt)
    {
        float baseLen = emptyReload ? 1.8f : 1.45f;
        float len = Mathf.Max(emptyReload ? emptyReloadTime : reloadTime, 0.1f);
        reloadT += dt * baseLen / len;
        float t = reloadT;

        if (!magOutPlayed && t >= 0.22f)
        {
            magOutPlayed = true;
            Play(mechSource, magOutSound ? magOutSound : GunAudio.MagOut, 0.8f);
        }

        if (!magDropped && t >= 0.32f)
        {
            magDropped = true;
            DropMagazine();
            reserve += magAmmo; // rounds left in the old mag go back to your spare ammo
            magAmmo = 0;
            AmmoChanged?.Invoke();
        }

        if (!magSeated && t >= 0.9f)
        {
            magSeated = true;
            Play(mechSource, magInSound ? magInSound : GunAudio.MagIn, 0.9f);

            int take = Mathf.Min(Capacity, reserve);
            magAmmo = take;
            reserve -= take;
            kickPosVel += new Vector3(0f, 0.25f, 0f);   // palm slaps the mag home
            kickRotVel += new Vector3(-40f, 0f, 0f);
            AmmoChanged?.Invoke();
        }

        if (emptyReload && !slideReleased && t >= 1.15f)
        {
            slideReleased = true;
            Play(mechSource, slideSound ? slideSound : GunAudio.Slide, 0.9f);
            if (magAmmo > 0)
            {
                magAmmo--;
                chambered = true;
            }
            kickPosVel += new Vector3(0f, 0f, 0.35f);
            kickRotVel += new Vector3(30f, 0f, -20f);
            AmmoChanged?.Invoke();
        }

        if (t >= baseLen)
        {
            reloading = false;
            showAmmoTimer = 2f;
        }
    }

    // ======================================================================
    // LateUpdate: procedural pose
    // ======================================================================

    void LateUpdate()
    {
        if (!root) return;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // ---- sway: the gun lags behind turning ----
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

        float swayScale = Mathf.Lerp(1f, 0.25f, adsT);
        Vector2 swayTarget = new Vector2(
            Mathf.Clamp(-yawSpeed * swayAmount, -maxSway, maxSway),
            Mathf.Clamp(-pitchSpeed * swayAmount, -maxSway, maxSway)) * swayScale;
        sway = Vector2.Lerp(sway, swayTarget, 1f - Mathf.Exp(-swaySmooth * dt));

        Vector3 swayPos = new Vector3(sway.x, -sway.y, 0f) * 0.0025f;
        Vector3 swayRot = new Vector3(sway.y, sway.x, sway.x * 0.8f);

        // ---- walk bob and breathing ----
        float speed = motor ? motor.currentSpeed : 0f;
        bool grounded = !controller || controller.isGrounded;
        float moving = speed > 0.1f && grounded ? Mathf.Clamp01(speed / 3f) : 0f;
        bobBlend = Mathf.Lerp(bobBlend, moving, 1f - Mathf.Exp(-8f * dt));
        bobT += dt * bobSpeed * (0.7f + 0.3f * moving);

        float bobScale = bobBlend * Mathf.Lerp(1f, 0.25f, adsT);
        Vector3 bobPos = new Vector3(
            Mathf.Cos(bobT * 0.5f) * bobAmount,
            -Mathf.Abs(Mathf.Sin(bobT * 0.5f)) * bobAmount * 0.8f,
            0f) * bobScale;
        Vector3 bobRot = new Vector3(Mathf.Sin(bobT) * 0.8f, 0f, Mathf.Cos(bobT * 0.5f) * 1.5f) * bobScale;

        float breathe = Mathf.Sin(Time.time * 1.3f) * 0.0012f * (1f - bobBlend) * Mathf.Lerp(1f, 0.3f, adsT);

        // lean into strafing
        float lateral = controller ? Vector3.Dot(controller.velocity, transform.right) : 0f;
        Vector3 strafeRot = new Vector3(0f, 0f, -lateral * 1.2f) * Mathf.Lerp(1f, 0.3f, adsT);

        // ---- recoil springs ----
        float sdt = Mathf.Min(dt, 0.05f);
        kickPosVel += (-kickPos * 160f - kickPosVel * 18f) * sdt;
        kickPos += kickPosVel * sdt;
        kickRotVel += (-kickRot * 140f - kickRotVel * 16f) * sdt;
        kickRot += kickRotVel * sdt;

        // ---- pull back from walls ----
        float wallTarget = 0f;
        if (RaycastIgnoringPlayer(cam.transform.position, cam.transform.forward, wallCheckDistance, out RaycastHit wallHit))
            wallTarget = 1f - wallHit.distance / wallCheckDistance;
        wallT = Mathf.Lerp(wallT, wallTarget, 1f - Mathf.Exp(-12f * dt));
        Vector3 wallPos = new Vector3(-0.02f, -0.03f, -0.13f) * wallT;
        Vector3 wallRot = new Vector3(-15f, -35f, 15f) * wallT;

        // ---- lowered (knocked down / drawing) ----
        float low = Ease(lowerT);
        Vector3 lowerPos = new Vector3(0.05f, -0.28f, -0.08f) * low;
        Vector3 lowerRot = new Vector3(40f, -15f, 25f) * low;

        // ---- reload pose ----
        Vector3 reloadPos = Vector3.zero, reloadRot = Vector3.zero;
        if (reloading) ReloadPose(out reloadPos, out reloadRot);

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

        // ---- hip / aim blend ----
        float a = Ease(adsT);
        Vector3 basePos = Vector3.Lerp(hipPosition, adsPosition, a);
        Quaternion baseRot = Quaternion.Slerp(Quaternion.Euler(hipRotation), Quaternion.Euler(adsRotation), a);

        root.localPosition = basePos + swayPos + bobPos + Vector3.up * breathe + kickPos + wallPos + lowerPos + reloadPos + sprintPos;
        root.localRotation = baseRot * Quaternion.Euler(swayRot + bobRot + strafeRot + kickRot + wallRot + lowerRot + reloadRot + sprintRot);

        UpdateSlide(dt);
        UpdateMagazine();
    }

    void ReloadPose(out Vector3 pos, out Vector3 rot)
    {
        float t = reloadT;
        float end = emptyReload ? 1.8f : 1.45f;
        float outStart = emptyReload ? 1.3f : 1.05f;

        // tilt the gun to present the mag well, hold, then bring it back
        float w = Ease(t / 0.22f) * (1f - Ease((t - outStart) / (end - outStart)));
        pos = new Vector3(-0.06f, 0.035f, -0.03f) * w;
        rot = new Vector3(-12f, 18f, 32f) * w;

        // a little dip while the other hand fetches the new mag
        float fetch = Mathf.Sin(Mathf.Clamp01((t - 0.32f) / 0.5f) * Mathf.PI);
        pos += new Vector3(0f, -0.01f, 0f) * fetch;
        rot += new Vector3(4f, 0f, -4f) * fetch;

        // empty reload: roll the gun back while the slide is racked
        if (emptyReload)
        {
            float rack = Mathf.Sin(Mathf.Clamp01((t - 0.98f) / 0.3f) * Mathf.PI);
            rot += new Vector3(-6f, -6f, -12f) * rack;
            pos += new Vector3(0.01f, 0f, -0.015f) * rack;
        }
    }

    void UpdateSlide(float dt)
    {
        if (!slide) return;

        if (reloading && emptyReload && !slideReleased)
        {
            // locked back, then pulled a little further before release
            float pull = Ease((reloadT - 1.0f) / 0.12f);
            slidePos = slideLockDistance + 0.008f * pull;
        }
        else
        {
            if (slideHold > 0f)
            {
                slideHold -= dt; // stay slammed back for a moment so it reads on screen
            }
            else
            {
                float target = chambered || reloading ? 0f : slideLockDistance;
                slidePos = Mathf.Lerp(slidePos, target, 1f - Mathf.Exp(-slideReturnSpeed * dt));
            }
        }

        slide.localPosition = slideRest + slideBack * slidePos;
    }

    void UpdateMagazine()
    {
        if (!magazine) return;

        if (!reloading)
        {
            magazine.gameObject.SetActive(true);
            magazine.localPosition = magRest;
            return;
        }

        float t = reloadT;
        float offset;
        bool visible = true;

        if (t < 0.22f) offset = 0f;
        else if (t < 0.32f) offset = Mathf.Lerp(0f, 0.07f, Ease((t - 0.22f) / 0.1f)); // drops out
        else if (t < 0.62f) { offset = 0.22f; visible = false; }                       // hand fetching new one
        else if (t < 0.85f) offset = Mathf.Lerp(0.22f, 0.03f, Ease((t - 0.62f) / 0.23f)); // rises up
        else if (t < 0.9f) offset = Mathf.Lerp(0.03f, 0f, (t - 0.85f) / 0.05f);           // seated
        else offset = 0f;

        if (magazine.gameObject.activeSelf != visible) magazine.gameObject.SetActive(visible);
        magazine.localPosition = magRest + magDown * offset;
    }

    // ======================================================================
    // Shells, magazines, impacts
    // ======================================================================

    void EjectShell()
    {
        GameObject shell;
        Collider col;

        if (shellSource && shellSource.TryGetComponent(out MeshFilter casingMesh) && casingMesh.sharedMesh)
        {
            // your model's own casing
            shell = new GameObject("Shell Casing");
            shell.AddComponent<MeshFilter>().sharedMesh = casingMesh.sharedMesh;
            MeshRenderer mr = shell.AddComponent<MeshRenderer>();
            if (shellSource.TryGetComponent(out MeshRenderer casingRenderer)) mr.sharedMaterials = casingRenderer.sharedMaterials;
            shell.transform.SetPositionAndRotation(ejectPort.position, shellSource.rotation);
            shell.transform.localScale = shellSource.lossyScale;
            col = shell.AddComponent<BoxCollider>(); // sizes itself to the mesh
        }
        else
        {
            shell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            shell.name = "Shell Casing";
            shell.transform.SetPositionAndRotation(ejectPort.position, root.rotation * Quaternion.Euler(90f, 0f, 0f));
            shell.transform.localScale = new Vector3(0.009f, 0.0095f, 0.009f); // 9 x 19 mm
            shell.GetComponent<MeshRenderer>().sharedMaterial = BrassMaterial();
            col = shell.GetComponent<Collider>();
        }
        col.sharedMaterial = ShellPhysics();
        if (controller) Physics.IgnoreCollision(col, controller);

        Rigidbody rb = shell.AddComponent<Rigidbody>();
        rb.mass = 0.012f;
        rb.linearDamping = 0.05f;
        rb.angularDamping = 0.3f;
        rb.maxAngularVelocity = 60f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Vector3 inherit = controller ? controller.velocity : Vector3.zero;
        rb.linearVelocity = inherit + (root.right * Random.Range(0.8f, 1.2f)
                                      + root.up * Random.Range(0.6f, 1f)
                                      - root.forward * Random.Range(0.1f, 0.4f)) * shellEjectSpeed;
        rb.angularVelocity = Random.insideUnitSphere * 30f;

        shell.AddComponent<ImpactClink>(); // silent: only marks it so bullets pass through casings

        shells.Enqueue(shell);
        while (shells.Count > Mathf.Max(maxShells, 1))
        {
            GameObject old = shells.Dequeue();
            if (old) Destroy(old);
        }
    }

    void DropMagazine()
    {
        if (!magazine) return;

        GameObject mag = Instantiate(magazine.gameObject, magazine.position, magazine.rotation);
        mag.name = "Dropped Magazine";
        mag.transform.localScale = magazine.lossyScale;
        mag.SetActive(true);
        foreach (Renderer r in mag.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;

        Bounds b = LocalMeshBounds(mag.transform);
        BoxCollider box = mag.AddComponent<BoxCollider>();
        box.center = b.center;
        box.size = b.size;
        if (controller) Physics.IgnoreCollision(box, controller);

        Rigidbody rb = mag.AddComponent<Rigidbody>();
        rb.mass = 0.15f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        Vector3 inherit = controller ? controller.velocity : Vector3.zero;
        rb.linearVelocity = inherit - magazine.up * 1.2f + root.right * Random.Range(-0.2f, 0.2f);
        rb.angularVelocity = Random.insideUnitSphere * 4f;

        mag.AddComponent<ImpactClink>(); // silent: only marks it so bullets pass through dropped mags

        magazine.gameObject.SetActive(false);

        droppedMags.Enqueue(mag);
        while (droppedMags.Count > Mathf.Max(maxDroppedMags, 1))
        {
            GameObject old = droppedMags.Dequeue();
            if (old) Destroy(old);
        }
    }

    void SpawnBulletHole(RaycastHit hit)
    {
        GameObject hole = null;
        if (bulletHoles.Count >= Mathf.Max(maxBulletHoles, 1))
            hole = bulletHoles.Dequeue(); // reuse the oldest (null if its surface was destroyed)

        if (!hole)
        {
            hole = new GameObject("Bullet Hole");
            hole.AddComponent<MeshFilter>().sharedMesh = DiscMesh();
            MeshRenderer mr = hole.AddComponent<MeshRenderer>();
            mr.sharedMaterial = HoleMaterial();
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        hole.transform.SetParent(null, false);
        hole.transform.SetPositionAndRotation(
            hit.point + hit.normal * 0.002f,
            Quaternion.LookRotation(-hit.normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        hole.transform.localScale = Vector3.one * Random.Range(0.035f, 0.05f);
        hole.transform.SetParent(hit.collider.transform, true); // sticks to moving doors and crates

        bulletHoles.Enqueue(hole);
    }

    void SpawnImpactParticles(Vector3 point, Vector3 normal, bool creature)
    {
        if (!impactFx) return;
        ParticleSystem.MainModule main = impactFx.main;
        main.startColor = creature ? new Color(0.35f, 0.02f, 0.02f) : new Color(0.55f, 0.52f, 0.48f);
        impactFx.transform.SetPositionAndRotation(point + normal * 0.01f, Quaternion.LookRotation(normal));
        impactFx.Emit(creature ? 14 : 10);
    }

    // ======================================================================
    // Building
    // ======================================================================

    void BuildRig()
    {
        root = new GameObject("Pistol").transform;
        root.SetParent(cam.transform, false);
        root.localPosition = hipPosition;
        root.localRotation = Quaternion.Euler(hipRotation);

        model = new GameObject("Model").transform;
        model.SetParent(root, false);
        model.localPosition = modelOffset;
        model.localRotation = Quaternion.Euler(modelRotation);
        model.localScale = Vector3.one * modelScale;

        bool placeholder = !modelPrefab;
        if (placeholder) BuildPlaceholder();
        else
        {
            GameObject inst = Instantiate(modelPrefab, model);
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;
            foreach (Collider c in inst.GetComponentsInChildren<Collider>()) Destroy(c);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            foreach (Animator a in inst.GetComponentsInChildren<Animator>()) a.enabled = false; // rigged imports: don't fight the slide/mag

            // hide loose parts; keep the casing to use as the ejected shell
            if (hideParts != null)
                foreach (string partName in hideParts)
                {
                    Transform part = FindDeep(inst.transform, partName);
                    if (!part) continue;
                    if (partName == casingName) shellSource = part;
                    part.gameObject.SetActive(false);
                }

            slide = FindDeep(inst.transform, slideName);
            magazine = FindDeep(inst.transform, magazineName);
            muzzle = FindDeep(inst.transform, muzzleName);
            ejectPort = FindDeep(inst.transform, ejectPortName);

            if (autoFit) AutoFit();

            // guess the muzzle and ejection port from the gun's shape if they aren't named (gun space: +Z forward)
            Bounds b = LocalMeshBounds(root, null, true);
            float muzzleY = autoFit ? 0f : b.center.y + b.extents.y * 0.6f;
            if (!muzzle) muzzle = Empty("Muzzle", root, new Vector3(b.center.x, muzzleY, b.max.z));
            if (!ejectPort) ejectPort = Empty("EjectPort", root, new Vector3(b.max.x + 0.005f, b.max.y - 0.012f, b.max.z - b.size.z * 0.4f));
        }

        if (slide)
        {
            slideRest = slide.localPosition;
            slideBack = slide.parent.InverseTransformVector(-root.forward);
        }
        if (magazine)
        {
            magRest = magazine.localPosition;
            Vector3 down = placeholder ? -magazine.up : -root.up;
            magDown = magazine.parent.InverseTransformVector(down);
        }

        // muzzle flash: a star with two spikes along the barrel, plus a light
        flashObject = new GameObject("Muzzle Flash");
        flashObject.transform.SetParent(muzzle, false);
        flashObject.AddComponent<MeshFilter>().sharedMesh = StarMesh();
        MeshRenderer fr = flashObject.AddComponent<MeshRenderer>();
        fr.sharedMaterial = FlashMaterial();
        fr.shadowCastingMode = ShadowCastingMode.Off;
        flashObject.SetActive(false);

        GameObject lightObj = new GameObject("Muzzle Light");
        lightObj.transform.SetParent(muzzle, false);
        lightObj.transform.localPosition = new Vector3(0f, 0f, 0.05f);
        flashLight = lightObj.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.range = 6f;
        flashLight.color = new Color(1f, 0.75f, 0.4f);
        flashLight.shadows = LightShadows.None;
        flashLight.enabled = false;
    }

    // Placeholder pistol, roughly full size. Model space: +Z forward, bore line at y = 0.
    void BuildPlaceholder()
    {
        Material slideMat = MakeLit(new Color(0.13f, 0.13f, 0.14f), 0.75f, 0.55f);
        Material frameMat = MakeLit(new Color(0.07f, 0.07f, 0.075f), 0.2f, 0.35f);
        Material gripMat = MakeLit(new Color(0.05f, 0.045f, 0.04f), 0f, 0.15f);
        Material darkMat = MakeLit(new Color(0.02f, 0.02f, 0.02f), 0f, 0.1f);
        Material sightMat = MakeUnlit(new Color(1f, 0.55f, 0.1f));

        // slide (moves)
        slide = Empty("Slide", model, Vector3.zero);
        Part("Slide Body", slide, new Vector3(0f, 0f, 0.035f), new Vector3(0.03f, 0.03f, 0.19f), slideMat);
        Part("Muzzle Hole", slide, new Vector3(0f, 0f, 0.1302f), new Vector3(0.009f, 0.009f, 0.001f), darkMat);
        Part("Eject Port", slide, new Vector3(0.0151f, 0.004f, 0.03f), new Vector3(0.001f, 0.012f, 0.045f), darkMat);
        Part("Front Sight", slide, new Vector3(0f, 0.018f, 0.12f), new Vector3(0.004f, 0.006f, 0.006f), sightMat);
        Part("Rear Sight L", slide, new Vector3(-0.0065f, 0.018f, -0.05f), new Vector3(0.007f, 0.006f, 0.008f), frameMat);
        Part("Rear Sight R", slide, new Vector3(0.0065f, 0.018f, -0.05f), new Vector3(0.007f, 0.006f, 0.008f), frameMat);
        for (int i = 0; i < 5; i++)
        {
            float z = -0.05f + i * 0.007f;
            Part("Serration", slide, new Vector3(0.0151f, 0f, z), new Vector3(0.001f, 0.022f, 0.0025f), darkMat);
            Part("Serration", slide, new Vector3(-0.0151f, 0f, z), new Vector3(0.001f, 0.022f, 0.0025f), darkMat);
        }

        // frame
        Part("Frame", model, new Vector3(0f, -0.028f, 0.045f), new Vector3(0.028f, 0.026f, 0.15f), frameMat);
        Part("Beavertail", model, new Vector3(0f, -0.03f, -0.055f), new Vector3(0.026f, 0.014f, 0.03f), frameMat);
        Part("Trigger Guard", model, new Vector3(0f, -0.059f, 0.045f), new Vector3(0.018f, 0.005f, 0.05f), frameMat);
        Part("Guard Front", model, new Vector3(0f, -0.05f, 0.068f), new Vector3(0.018f, 0.02f, 0.005f), frameMat);
        Part("Trigger", model, new Vector3(0f, -0.048f, 0.04f), new Vector3(0.005f, 0.016f, 0.005f), slideMat, new Vector3(-10f, 0f, 0f));

        // grip, angled back
        Transform grip = Empty("Grip", model, new Vector3(0f, -0.036f, -0.03f));
        grip.localRotation = Quaternion.Euler(15f, 0f, 0f);
        Part("Grip Body", grip, new Vector3(0f, -0.055f, 0f), new Vector3(0.031f, 0.11f, 0.046f), gripMat);

        // magazine slides out along the grip
        magazine = Empty("Magazine", grip, Vector3.zero);
        Part("Mag Body", magazine, new Vector3(0f, -0.055f, 0.002f), new Vector3(0.022f, 0.1f, 0.034f), slideMat);
        Part("Mag Base", magazine, new Vector3(0f, -0.1125f, 0.002f), new Vector3(0.028f, 0.009f, 0.044f), frameMat);

        muzzle = Empty("Muzzle", model, new Vector3(0f, 0f, 0.135f));
        ejectPort = Empty("EjectPort", model, new Vector3(0.02f, 0.008f, 0.03f));
    }

    void BuildImpactFx()
    {
        GameObject go = new GameObject("Pistol Impact FX");
        impactFx = go.AddComponent<ParticleSystem>();
        impactFx.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = impactFx.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.018f);
        main.gravityModifier = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 400;

        ParticleSystem.EmissionModule emission = impactFx.emission;
        emission.enabled = false; // emitted manually per hit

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
        canvasObject = new GameObject("Pistol HUD", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90; // under the health HUD and death screen

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // ammo counter, bottom right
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

        loadedText = MakeText("Loaded", panel.transform, font, 64, TextAnchor.LowerRight,
                              new Vector2(0f, 0f), new Vector2(0.62f, 0.75f));
        reserveText = MakeText("Reserve", panel.transform, font, 28, TextAnchor.LowerLeft,
                               new Vector2(0.64f, 0.06f), new Vector2(1f, 0.6f));
        statusText = MakeText("Status", panel.transform, font, 20, TextAnchor.LowerRight,
                              new Vector2(0f, 0.75f), new Vector2(1f, 1f));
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

        bool show = !disabled && (adsT > 0.1f || reloading || showAmmoTimer > 0f || noAmmoTimer > 0f
                                  || showAmmoAction.IsPressed());
        ammoGroup.alpha = Mathf.MoveTowards(ammoGroup.alpha, show ? 1f : 0f, dt * 6f);

        int loaded = LoadedAmmo;
        if (loaded != shownLoaded) { shownLoaded = loaded; loadedText.text = loaded.ToString(); }
        loadedText.color = loaded == 0 ? new Color(1f, 0.25f, 0.2f)
                         : loaded <= 3 ? new Color(1f, 0.8f, 0.3f)
                         : new Color(1f, 1f, 1f, 0.95f);
        if (reserve != shownReserve) { shownReserve = reserve; reserveText.text = "/ " + reserve; }
        reserveText.color = reserve == 0 ? new Color(1f, 0.35f, 0.3f, 0.9f) : new Color(1f, 1f, 1f, 0.7f);

        if (noAmmoTimer > 0f)
        {
            statusText.text = "NO AMMO";
            statusText.color = new Color(1f, 0.25f, 0.2f, 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * 8f)));
        }
        else if (reloading)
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

    // Closest hit that isn't the player, a trigger, or loose casings/mags.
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

    static GameObject Part(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, Vector3 euler = default)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        Destroy(go.GetComponent<Collider>()); // view model must never block bullets or the player
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    // Bounds of all meshes under root, in root's local space.
    // Bounds of the meshes under 'subset' (default: all of 'space'), measured in 'space's local axes.
    static Bounds LocalMeshBounds(Transform space, Transform subset = null, bool activeOnly = false)
    {
        bool any = false;
        Bounds result = new Bounds(Vector3.zero, Vector3.one * 0.05f);
        Transform from = subset ? subset : space;

        void Add(Mesh mesh, Transform t)
        {
            if (!mesh || (activeOnly && !t.gameObject.activeInHierarchy)) return;
            Bounds mb = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = new Vector3(
                    (i & 1) == 0 ? mb.min.x : mb.max.x,
                    (i & 2) == 0 ? mb.min.y : mb.max.y,
                    (i & 4) == 0 ? mb.min.z : mb.max.z);
                Vector3 p = space.InverseTransformPoint(t.TransformPoint(c));
                if (!any) { result = new Bounds(p, Vector3.zero); any = true; }
                else result.Encapsulate(p);
            }
        }

        foreach (MeshFilter mf in from.GetComponentsInChildren<MeshFilter>(true)) Add(mf.sharedMesh, mf.transform);
        foreach (SkinnedMeshRenderer smr in from.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Add(smr.sharedMesh, smr.transform);
        return result;
    }

    // Turn the model so its barrel points forward, scale it to real size, and put the top of the
    // slide where the sights should be, so hip and aim positions work without hand-tuning.
    void AutoFit()
    {
        model.localPosition = Vector3.zero;
        model.localRotation = Quaternion.identity;
        model.localScale = Vector3.one;

        // longest horizontal side is the length; the barrel points away from the grip (magazine)
        Bounds b = LocalMeshBounds(model, null, true);
        bool alongX = b.size.x > b.size.z;
        float centre = alongX ? b.center.x : b.center.z;
        float grip = centre;
        if (magazine)
        {
            Bounds mb = LocalMeshBounds(model, magazine, true);
            grip = alongX ? mb.center.x : mb.center.z;
        }
        bool positive = centre >= grip;
        Quaternion face = alongX
            ? Quaternion.Euler(0f, positive ? -90f : 90f, 0f)
            : (positive ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f));
        model.localRotation = Quaternion.Euler(modelRotation) * face; // Model Rotation = extra turn in gun space

        // real-world length
        b = LocalMeshBounds(root, null, true);
        float length = Mathf.Max(b.size.z, 0.0001f);
        model.localScale = Vector3.one * (autoFitLength / length) * modelScale;

        // muzzle at z 0.135, top of the sights at y 0.021 (matches the default aim position), centred
        b = LocalMeshBounds(root, null, true);
        model.localPosition = new Vector3(-b.center.x, 0.021f - b.max.y, 0.135f - b.max.z) + modelOffset;
    }

    // ---------------- Materials & meshes ----------------

    static Material MakeLit(Color color, float metallic, float smoothness)
    {
        if (!litShader)
        {
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (!rp) litShader = Shader.Find("Standard");
            else if (rp.GetType().Name.Contains("HDRender")) litShader = Shader.Find("HDRP/Lit");
            else litShader = Shader.Find("PS1/Lit") ?? Shader.Find("Universal Render Pipeline/Lit"); // PS1 shader if it's in the project
            if (!litShader) litShader = Shader.Find("Sprites/Default");
        }

        Material m = new Material(litShader);
        SetColor(m, color);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        return m;
    }

    // Unlit, vertex-coloured, alpha-blended, double-sided. Works in every render pipeline.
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

    static Material BrassMaterial() => brassMat ? brassMat : (brassMat = MakeLit(new Color(0.8f, 0.6f, 0.25f), 0.9f, 0.75f));
    static Material HoleMaterial() => holeMat ? holeMat : (holeMat = MakeUnlit(new Color(0.03f, 0.03f, 0.03f, 0.92f)));
    static Material FlashMaterial() => flashMat ? flashMat : (flashMat = MakeUnlit(new Color(1f, 0.8f, 0.45f, 1f)));
    static Material ParticleMaterial() => particleMat ? particleMat : (particleMat = MakeUnlit(Color.white));

    static PhysicsMaterial ShellPhysics()
    {
        if (shellPhysics) return shellPhysics;
        shellPhysics = new PhysicsMaterial("Shell Casing")
        {
            bounciness = 0.35f,
            dynamicFriction = 0.5f,
            staticFriction = 0.6f,
            bounceCombine = PhysicsMaterialCombine.Maximum
        };
        return shellPhysics;
    }

    // Muzzle flash: a spiky star facing forward plus two spikes along the barrel.
    static Mesh StarMesh()
    {
        if (starMesh) return starMesh;

        List<Vector3> v = new List<Vector3>();
        List<int> tris = new List<int>();

        const int points = 6;
        v.Add(Vector3.zero);
        for (int i = 0; i <= points * 2; i++)
        {
            float ang = i * Mathf.PI / points;
            float r = i % 2 == 0 ? 1f : 0.35f;
            v.Add(new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, 0f));
            if (i > 0) tris.AddRange(new[] { 0, i, i + 1 });
        }

        int s = v.Count;
        v.AddRange(new[] { new Vector3(0f, 0f, -0.1f), new Vector3(0.25f, 0f, 0.5f), new Vector3(0f, 0f, 1.7f), new Vector3(-0.25f, 0f, 0.5f) });
        tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
        s = v.Count;
        v.AddRange(new[] { new Vector3(0f, 0f, -0.1f), new Vector3(0f, 0.25f, 0.5f), new Vector3(0f, 0f, 1.7f), new Vector3(0f, -0.25f, 0.5f) });
        tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });

        starMesh = new Mesh { name = "Muzzle Flash" };
        starMesh.SetVertices(v);
        starMesh.SetTriangles(tris, 0);
        starMesh.RecalculateBounds();
        return starMesh;
    }

    // Bullet hole: a small disc, diameter 1.
    static Mesh DiscMesh()
    {
        if (discMesh) return discMesh;

        const int segments = 14;
        Vector3[] v = new Vector3[segments + 1];
        int[] tris = new int[segments * 3];
        v[0] = Vector3.zero;
        for (int i = 0; i < segments; i++)
        {
            float ang = i * Mathf.PI * 2f / segments;
            float r = 0.5f * Random.Range(0.85f, 1f); // slightly ragged edge
            v[i + 1] = new Vector3(Mathf.Cos(ang) * r, Mathf.Sin(ang) * r, 0f);
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i + 1) % segments + 1;
        }

        discMesh = new Mesh { name = "Bullet Hole" };
        discMesh.vertices = v;
        discMesh.triangles = tris;
        discMesh.RecalculateBounds();
        return discMesh;
    }
}