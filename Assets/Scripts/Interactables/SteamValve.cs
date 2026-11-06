using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

// A burst pipe pouring steam across the hall, and an empty slot where a valve handle goes.
// Until the valve is fitted, the steam blocks the hallway (a barrier the player and enemies can't pass).
// Press E on the slot: the view moves to a close-up (the game pauses) and it says this is a slot for a valve.
// The inventory opens with everything blacked out except the valve. The valve slides onto the stem and is turned
// shut, the steam dies down as it turns, and the barrier clears.
// Put this on the slot (or the pipe around it). Drag in the object the steam should pour out of.
public class SteamValve : MonoBehaviour
{
    public static bool IsBusy => busyCount > 0;
    public static bool LookedAt { get; private set; }
    private static int busyCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { busyCount = 0; LookedAt = false; }

    [Header("Valve")]
    [KeyItem] public string valveItem = "Valve Handle";
    public bool useUpValve = true;
    [Tooltip("Where the valve goes (the stem it fits on). Empty = this object.")]
    public Transform slot;
    [Tooltip("Optional. Your valve model already sitting in the slot. Hidden until the player puts the valve in. Empty = the valve's inventory model is used.")]
    public GameObject valveInSlot;
    public enum StemAxis { Auto, X, Y, Z, MinusX, MinusY, MinusZ }
    [Tooltip("Which way the stem sticks out of the pipe, in the Slot's own axes. The valve slides in along this and spins around it. Auto = the Slot axis that points most toward the player.")]
    public StemAxis stemDirection = StemAxis.Auto;
    [Tooltip("Size of the valve on screen when using its inventory model (metres).")]
    public float valveSize = 0.25f;
    [Tooltip("Extra turn of the valve model, if it sits the wrong way on the stem (degrees).")]
    public Vector3 valveRotation = Vector3.zero;
    [Tooltip("How many full turns it takes to close.")]
    public float turns = 2f;
    [Tooltip("Seconds per turn.")]
    public float secondsPerTurn = 1.1f;

    [Header("Steam")]
    [Tooltip("The object the steam pours out of. Its blue Z arrow is the direction the steam blows.")]
    public Transform steamSource;
    public Color steamColor = new Color(0.82f, 0.84f, 0.86f, 0.35f);
    [Tooltip("How thick the steam is (puffs per second).")]
    public float steamAmount = 70f;
    [Tooltip("How fast it blows out.")]
    public float steamSpeed = 3.5f;
    [Tooltip("How far the steam travels from the pipe before it fades away (metres).")]
    public float steamDistance = 4f;
    [Tooltip("Size of each puff (metres).")]
    public float steamSize = 0.8f;

    [Header("Barrier")]
    [Tooltip("Optional. Your own blocker (an object with a collider) across the hall. Empty = one is made in the steam.")]
    public GameObject barrier;
    [Tooltip("Size of the automatic blocker (width, height, length along the steam).")]
    public Vector3 barrierSize = new Vector3(2.5f, 2.6f, 2.5f);
    [Tooltip("Shown when the player walks up to the steam.")]
    public string blockedText = "The steam is too hot to get through.";

    [Header("Text")]
    public string slotText = "There's a slot here for a valve handle.";
    public string doneText = "The valve is shut.";
    public string solvedText = "The steam stopped.";

    [Header("View")]
    [Tooltip("Optional. Where the close-up camera sits (blue arrow facing the slot). Empty = in front of the slot.")]
    public Transform viewPoint;
    public float viewDistance = 0.8f;
    [Tooltip("Optional. Where the floating arrow sits. Empty = above this object.")]
    public Transform arrowPoint;

    [Header("When It's Solved")]
    public UnityEvent onSolved;

    [Header("Sounds (optional, real recordings are used if empty)")]
    public AudioClip steamLoop, steamStop, insertSound, turnSound, tightSound;
    [Range(0f, 1f)] public float steamVolume = 0.8f;
    [Tooltip("The steam can't be heard past this distance (metres).")]
    public float steamHearingDistance = 7f;
    [Tooltip("Full volume inside this distance (metres).")]
    public float steamFullVolumeDistance = 1.5f;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool Solved { get; private set; }

    private Camera cam;
    private Transform player;
    private InputManager playerInput;
    private InteractArrow arrow;
    private AudioSource fx, hiss;
    private ParticleSystem steam;
    private Collider barrierCollider;
    private Bounds localBounds;
    private bool busy;
    private float steamRate = 1f;    // 0..1, how much steam there is (drops as the valve turns)
    private float nextBlockedHint;
    private Vector3 valveLocalPos;
    private Quaternion valveLocalRot;

    private Canvas canvas;
    private CanvasGroup group;
    private Text message;
    private HintLine hint;

    // ======================================================================
    // Setup
    // ======================================================================

    void Start()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (p)
        {
            player = p.transform;
            playerInput = p.GetComponentInChildren<InputManager>();
            PlayerLook look = p.GetComponentInChildren<PlayerLook>();
            cam = look && look.cam ? look.cam : null;
        }
        if (!cam) cam = Camera.main;
        if (!slot) slot = transform;
        localBounds = ModelUtil.LocalBounds(transform, transform);

        if (valveInSlot)
        {
            valveLocalPos = valveInSlot.transform.localPosition;
            valveLocalRot = valveInSlot.transform.localRotation;
            valveInSlot.SetActive(false);
        }

        fx = gameObject.AddComponent<AudioSource>();
        fx.ignoreListenerPause = true;   // heard in the close-up while the game is paused
        fx.playOnAwake = false;
        fx.spatialBlend = 0f;

        if (!steamSource) Debug.LogWarning($"SteamValve '{name}': drag the object the steam should come out of into Steam Source.", this);
        else
        {
            BuildSteam();
            BuildBarrier();
        }

        arrow = gameObject.AddComponent<InteractArrow>();
        arrow.anchor = arrowPoint;
        AimDot.Ensure();
        BuildUI();
    }

    void OnDisable()
    {
        if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
        LookedAt = false;
    }

    void Update()
    {
        bool near = !busy && cam && !GameMenu.Open && Looking(2.2f);
        LookedAt = near;
        arrow.visible = near;
        if (near && playerInput && playerInput.enabled && playerInput.onFoot.enabled
            && playerInput.onFoot.Interact.WasPressedThisFrame() && GameMenu.PlayerCanOpen())
            StartCoroutine(Use());

        // walking up to the steam: say why you can't go through
        if (!Solved && barrierCollider && player && Time.time >= nextBlockedHint && !GameMenu.Open)
        {
            Vector3 c = barrierCollider.ClosestPoint(player.position);
            if ((c - player.position).sqrMagnitude < 1.2f * 1.2f)
            {
                nextBlockedHint = Time.time + 8f;
                if (!string.IsNullOrEmpty(blockedText)) HintToast.Show(blockedText, 3f);
            }
        }
    }

    bool Looking(float range)
    {
        Vector3 o = cam.transform.position, f = cam.transform.forward;
        bool hitSomething = Physics.Raycast(o, f, out RaycastHit hit, range, ~0, QueryTriggerInteraction.Ignore);
        if (hitSomething && hit.collider.transform.IsChildOf(transform) && hit.collider != barrierCollider) return true;
        if (localBounds.size.sqrMagnitude <= 0f) return false;
        Vector3 lo = transform.InverseTransformPoint(o);
        Vector3 ld = transform.InverseTransformVector(f);
        if (!localBounds.IntersectRay(new Ray(lo, ld), out float d)) return false;
        float dist = Vector3.Distance(o, transform.TransformPoint(lo + ld.normalized * d));
        return dist <= range && !(hitSomething && hit.distance < dist - 0.05f && hit.collider != barrierCollider);
    }

    // ======================================================================
    // Steam and the barrier
    // ======================================================================

    void BuildSteam()
    {
        var go = new GameObject("Steam");
        go.transform.SetParent(steamSource, false);
        steam = go.AddComponent<ParticleSystem>();
        steam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = steam.main;
        main.loop = true;
        main.useUnscaledTime = true;   // keeps billowing during the close-up (the game is paused then)
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        float life = Mathf.Max(0.2f, steamDistance) / Mathf.Max(0.1f, steamSpeed * 0.85f);   // time to cover the distance
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(steamSpeed * 0.6f, steamSpeed);
        main.startSize = new ParticleSystem.MinMaxCurve(steamSize * 0.5f, steamSize);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = steamColor;
        main.gravityModifier = -0.06f;   // drifts up
        main.maxParticles = 500;

        ParticleSystem.EmissionModule em = steam.emission;
        em.rateOverTime = steamAmount;

        ParticleSystem.ShapeModule shape = steam.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 16f;
        shape.radius = 0.05f;

        ParticleSystem.SizeOverLifetimeModule size = steam.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 2.6f)));

        ParticleSystem.ColorOverLifetimeModule col = steam.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        ParticleSystem.VelocityOverLifetimeModule vel = steam.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);   // all three must use the same mode
        vel.y = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        ParticleSystem.NoiseModule noise = steam.noise;
        noise.enabled = true;
        noise.strength = 0.6f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.4f;

        ParticleSystem.RotationOverLifetimeModule rot = steam.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.material = SteamMaterial();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortMode = ParticleSystemSortMode.Distance;
        steam.Play();

        // the roar of it, in 3D at the pipe
        hiss = go.AddComponent<AudioSource>();
        hiss.clip = steamLoop ? steamLoop : Resources.Load<AudioClip>("Valve/steam_loop");
        hiss.loop = true;
        hiss.spatialBlend = 1f;
        SetRange(hiss);
        hiss.volume = steamVolume;
        hiss.ignoreListenerPause = true;
        if (hiss.clip) { hiss.time = UnityEngine.Random.Range(0f, hiss.clip.length * 0.9f); hiss.Play(); }
    }

    void BuildBarrier()
    {
        if (barrier)
        {
            barrierCollider = barrier.GetComponentInChildren<Collider>();
            if (!barrierCollider) Debug.LogWarning($"SteamValve '{name}': the Barrier has no collider, so it won't block anything.", barrier);
            return;
        }
        // an invisible wall in the steam, along the way it blows
        var go = new GameObject("Steam Barrier");
        go.transform.SetParent(transform, true);
        Vector3 dir = steamSource.forward;
        Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
        if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
        go.transform.SetPositionAndRotation(steamSource.position + flat.normalized * barrierSize.z * 0.5f,
                                            Quaternion.LookRotation(flat.normalized, Vector3.up));
        Vector3 pos = go.transform.position;
        pos.y = steamSource.position.y;   // centred on the steam's height
        go.transform.position = pos;
        BoxCollider box = go.AddComponent<BoxCollider>();
        box.size = barrierSize;
        barrierCollider = box;
        NavMeshObstacle ob = go.AddComponent<NavMeshObstacle>();   // enemies can't walk through it either
        ob.shape = NavMeshObstacleShape.Box;
        ob.size = barrierSize;
        ob.carving = true;
        barrier = go;
    }

    static Material steamMat;

    static Material SteamMaterial()
    {
        if (steamMat) return steamMat;
        Texture2D tex = PuffTexture();
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh)
        {
            steamMat = new Material(sh) { name = "Steam" };
            steamMat.SetFloat("_Surface", 1f);
            steamMat.SetFloat("_Blend", 0f);
            steamMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            steamMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            steamMat.SetFloat("_ZWrite", 0f);
            steamMat.SetOverrideTag("RenderType", "Transparent");
            steamMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            steamMat.renderQueue = 3000;
            steamMat.SetTexture("_BaseMap", tex);
            steamMat.SetColor("_BaseColor", Color.white);
        }
        else
        {
            steamMat = new Material(Shader.Find("Sprites/Default")) { name = "Steam", mainTexture = tex };
        }
        return steamMat;
    }

    // A soft, slightly lumpy puff.
    static Texture2D PuffTexture()
    {
        const int n = 64;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        float c = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - c) / c, dy = (y - c) / c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float lump = 0.75f + 0.25f * Mathf.PerlinNoise(x * 0.12f, y * 0.12f);
                float a = Mathf.Clamp01(1f - d) * lump;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        t.Apply();
        return t;
    }

    void SetSteam(float amount)
    {
        steamRate = Mathf.Clamp01(amount);
        if (steam)
        {
            ParticleSystem.EmissionModule em = steam.emission;
            em.rateOverTime = steamAmount * steamRate;
            ParticleSystem.MainModule main = steam.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(steamSpeed * 0.6f * Mathf.Max(0.3f, steamRate), steamSpeed * Mathf.Max(0.3f, steamRate));
        }
        if (hiss) hiss.volume = steamVolume * steamRate;
    }

    // ======================================================================
    // Using it
    // ======================================================================

    IEnumerator Use()
    {
        busy = true;
        busyCount++;
        arrow.HideNow();
        LookedAt = false;
        GameMenu.Push(false);
        Transform ct = cam.transform;
        Vector3 homeLocalPos = ct.localPosition;
        Quaternion homeLocalRot = ct.localRotation;
        Vector3 eye = ct.position;
        var hidden = new List<Renderer>();
        try
        {
            Transform body = player ? player : ct;
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; hidden.Add(r); }

            Vector3 outward = Outward(eye);
            View(outward, out Vector3 viewPos, out Quaternion viewRot);
            yield return Move(ct, ct.position, ct.rotation, viewPos, viewRot, 0.45f);
            canvas.gameObject.SetActive(true);

            if (Solved) yield return Say(doneText, true);
            else
            {
                yield return Say(slotText, false);
                yield return Wait(0.9f);
                group.alpha = 0f;

                // pick an item: everything but the valve is blacked out
                InventoryItem picked = null;
                bool done = false;
                Inventory inv = Inventory.Instance;
                if (inv) inv.OpenForUse(Fits, item => { picked = item; done = true; });
                else done = true;
                while (!done) yield return null;

                if (picked != null)
                {
                    yield return FitAndTurn(picked, outward);
                    if (useUpValve && inv) inv.Remove(picked);
                    Solve();
                    yield return Say(solvedText, false);
                    yield return Wait(1.4f);
                }
            }
            group.alpha = 0f;
            yield return Move(ct, ct.position, ct.rotation,
                              ct.parent ? ct.parent.TransformPoint(homeLocalPos) : homeLocalPos,
                              ct.parent ? ct.parent.rotation * homeLocalRot : homeLocalRot, 0.3f);
        }
        finally
        {
            if (ct) { ct.localPosition = homeLocalPos; ct.localRotation = homeLocalRot; }
            foreach (Renderer r in hidden) if (r) r.enabled = true;
            if (group) group.alpha = 0f;
            if (canvas) canvas.gameObject.SetActive(false);
            GameMenu.Pop();
            if (busy) { busy = false; busyCount = Mathf.Max(0, busyCount - 1); }
        }
    }

    bool Fits(InventoryItem i) => i != null && !string.IsNullOrEmpty(valveItem) && (i.id == valveItem || i.displayName == valveItem);

    // The way the stem sticks out of the pipe (toward the player).
    Vector3 Outward(Vector3 eye)
    {
        switch (stemDirection)
        {
            case StemAxis.X: return slot.right;
            case StemAxis.Y: return slot.up;
            case StemAxis.Z: return slot.forward;
            case StemAxis.MinusX: return -slot.right;
            case StemAxis.MinusY: return -slot.up;
            case StemAxis.MinusZ: return -slot.forward;
        }
        // Auto: whichever of the slot's six axis directions points most toward the player
        Vector3 toEye = eye - slot.position;
        toEye.y *= 0.3f;   // valves on a wall face sideways, so don't let height pick "up"
        Vector3[] dirs = { slot.right, -slot.right, slot.up, -slot.up, slot.forward, -slot.forward };
        Vector3 best = dirs[0];
        float bestDot = float.MinValue;
        foreach (Vector3 d in dirs)
        {
            float dot = Vector3.Dot(d, toEye.normalized);
            if (dot > bestDot) { bestDot = dot; best = d; }
        }
        return best;
    }

    void View(Vector3 outward, out Vector3 pos, out Quaternion rot)
    {
        if (viewPoint) { pos = viewPoint.position; rot = viewPoint.rotation; return; }
        Vector3 side = Vector3.Cross(Vector3.up, outward);
        if (side.sqrMagnitude < 0.01f) side = Vector3.right;
        pos = slot.position + outward * viewDistance + side.normalized * viewDistance * 0.35f + Vector3.up * viewDistance * 0.15f;
        rot = Quaternion.LookRotation(slot.position - pos, Vector3.up);
    }

    // The valve slides onto the stem, clunks home, then is turned shut while the steam dies down.
    IEnumerator FitAndTurn(InventoryItem valve, Vector3 outward)
    {
        Transform v;
        Quaternion seated;
        Vector3 end;
        if (valveInSlot)
        {
            valveInSlot.SetActive(true);
            MakeFixed(valveInSlot);
            v = valveInSlot.transform;
            end = v.parent ? v.parent.TransformPoint(valveLocalPos) : valveLocalPos;
            seated = v.parent ? v.parent.rotation * valveLocalRot : valveLocalRot;
        }
        else
        {
            GameObject spawned = null;
            if (valve.model)
            {
                // the valve wheel's thinnest side faces along the stem
                Bounds b = ModelUtil.LocalBounds(valve.model.transform, valve.model.transform);
                Vector3 s = b.size;
                Vector3 thin = s.x <= s.y && s.x <= s.z ? Vector3.right : (s.y <= s.z ? Vector3.up : Vector3.forward);
                spawned = ModelUtil.Spawn(valve.model, null, valveSize, Quaternion.FromToRotation(thin, Vector3.forward));
            }
            if (!spawned) { Play(insertSound, "valve_insert", 1f); yield return Wait(0.4f); yield break; }
            MakeFixed(spawned);
            v = spawned.transform;
            v.SetParent(slot, true);   // it stays on the pipe afterwards
            end = slot.position;
            Vector3 up = Mathf.Abs(Vector3.Dot(outward, Vector3.up)) > 0.95f ? slot.forward : Vector3.up;
            seated = Quaternion.LookRotation(-outward, up) * Quaternion.Euler(valveRotation);
        }

        Vector3 start = end + outward * 0.3f;
        float t = 0f;
        while (t < 1f)   // onto the stem
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.6f);
            float e = 1f - (1f - t) * (1f - t);
            v.SetPositionAndRotation(Vector3.Lerp(start, end, e), seated);
            yield return null;
        }
        Play(insertSound, "valve_insert", 1f);
        yield return Wait(0.25f);

        // turn it shut: slow to start, slow at the end, steam dying away as it goes
        Play(turnSound, "valve_turn", 0.9f);
        float total = Mathf.Max(0.2f, turns * secondsPerTurn);
        t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / total);
            float e = t * t * (3f - 2f * t);
            v.rotation = Quaternion.AngleAxis(360f * turns * e, outward) * seated;
            SetSteam(1f - e);
            yield return null;
        }
        Play(tightSound, "valve_tight", 1f);
        yield return Wait(0.3f);
    }

    // The valve on the pipe is just a model now: it can't be picked up, pushed or bumped into.
    static void MakeFixed(GameObject go)
    {
        foreach (ItemPickup p in go.GetComponentsInChildren<ItemPickup>(true)) Destroy(p);
        foreach (Rigidbody rb in go.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
        foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (InteractArrow a in go.GetComponentsInChildren<InteractArrow>(true)) { a.HideNow(); Destroy(a); }
    }

    void Solve()
    {
        Solved = true;
        SetSteam(0f);
        if (steam) steam.Stop(true, ParticleSystemStopBehavior.StopEmitting);   // the last puffs drift off
        if (hiss) hiss.Stop();
        AudioClip stop = steamStop ? steamStop : Resources.Load<AudioClip>("Valve/steam_stop");
        if (stop && steamSource)
        {
            var go = new GameObject("Steam Stop Sound");
            go.transform.position = steamSource.position;
            AudioSource a = go.AddComponent<AudioSource>();
            a.clip = stop;
            a.spatialBlend = 1f;
            a.volume = steamVolume;
            a.ignoreListenerPause = true;
            SetRange(a);
            a.Play();
            Destroy(go, stop.length + 0.2f);
        }
        if (barrier)
        {
            foreach (NavMeshObstacle o in barrier.GetComponentsInChildren<NavMeshObstacle>()) o.enabled = false;
            barrier.SetActive(false);
        }
        onSolved?.Invoke();
    }

    // Loud up close, fades to nothing at the hearing distance.
    void SetRange(AudioSource a)
    {
        float far = Mathf.Max(0.5f, steamHearingDistance);
        float near = Mathf.Clamp(steamFullVolumeDistance, 0.1f, far * 0.9f);
        a.rolloffMode = AudioRolloffMode.Custom;
        a.minDistance = near;
        a.maxDistance = far;
        float n = near / far;
        a.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(n, 1f),
            new Keyframe(Mathf.Lerp(n, 1f, 0.4f), 0.35f), new Keyframe(1f, 0f)));
        a.dopplerLevel = 0f;
    }

    void Play(AudioClip own, string builtIn, float vol)
    {
        AudioClip c = own ? own : Resources.Load<AudioClip>("Valve/" + builtIn);
        if (c) fx.PlayOneShot(c, vol * volume);
    }

    // ======================================================================
    // Text box
    // ======================================================================

    void BuildUI()
    {
        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Steam Valve Canvas", 190);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        Image back = UIUtil.Image("Back", canvas.transform, new Color(0f, 0f, 0f, 0.65f));
        RectTransform r = back.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0f, 140f);
        r.sizeDelta = new Vector2(1000f, 64f);
        message = UIUtil.Text("Message", r, font, 30, new Color(0.92f, 0.92f, 0.9f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(message.rectTransform, 6f);
        hint = HintLine.Create("Hint", canvas.transform, font, 20, new Color(0.6f, 0.6f, 0.58f), TextAnchor.MiddleCenter);
        hint.Rect.anchorMin = hint.Rect.anchorMax = hint.Rect.pivot = new Vector2(0.5f, 0f);
        hint.Rect.anchoredPosition = new Vector2(0f, 90f);
        hint.Rect.sizeDelta = new Vector2(1000f, 36f);
        canvas.gameObject.SetActive(false);
    }

    IEnumerator Say(string text, bool waitForPress)
    {
        message.text = text;
        hint.Content = waitForPress ? (InputHints.UsingGamepad ? "{Cross}  OK" : "E  OK") : "";
        group.alpha = 1f;
        if (!waitForPress) yield break;
        yield return Wait(0.25f);
        while (!Pressed()) yield return null;
    }

    static bool Pressed()
    {
        Keyboard kb = Keyboard.current;
        Mouse mouse = Mouse.current;
        Gamepad pad = Gamepad.current;
        return (kb != null && (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
            || (mouse != null && mouse.leftButton.wasPressedThisFrame)
            || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame));
    }

    static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds) { t += Time.unscaledDeltaTime; yield return null; }
    }

    static IEnumerator Move(Transform ct, Vector3 p0, Quaternion r0, Vector3 p1, Quaternion r1, float time)
    {
        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.Min(1f, t + Time.unscaledDeltaTime / time);
            float e = t * t * (3f - 2f * t);
            ct.SetPositionAndRotation(Vector3.Lerp(p0, p1, e), Quaternion.Slerp(r0, r1, e));
            yield return null;
        }
    }
}
