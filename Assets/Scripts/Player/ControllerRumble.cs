using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Makes the controller vibrate when the player gets hurt. Bigger hits shake harder and longer.
// Added to the player automatically (anything with PlayerHealth), or add it yourself to change the settings.
public class ControllerRumble : MonoBehaviour
{
    [Tooltip("Turn controller vibration on or off.")]
    public bool vibrate = true;
    [Tooltip("Overall strength (0 to 1).")]
    [Range(0f, 1f)] public float strength = 1f;
    [Tooltip("A hit that takes this share of max health (or more) gives the strongest shake. 0.4 = 40%.")]
    [Range(0.05f, 1f)] public float fullShakeAt = 0.4f;

    [Header("Small hit")]
    [Range(0f, 1f)] public float smallLow = 0.2f;     // heavy motor (deep rumble)
    [Range(0f, 1f)] public float smallHigh = 0.35f;   // light motor (buzz)
    public float smallTime = 0.15f;

    [Header("Big hit")]
    [Range(0f, 1f)] public float bigLow = 1f;
    [Range(0f, 1f)] public float bigHigh = 0.7f;
    public float bigTime = 0.6f;

    [Header("Death")]
    [Range(0f, 1f)] public float deathLow = 1f;
    [Range(0f, 1f)] public float deathHigh = 0.5f;
    public float deathTime = 1.1f;

    private PlayerHealth health;
    private Gamepad pad;               // the controller we last set (so we can stop it)
    private float low, high;           // shake at the start of the current hit
    private float time, length;        // how far into the shake, and how long it lasts
    private bool running;

    // ---- add it to the player by itself ----
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Setup()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        AddToPlayers();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) => AddToPlayers();

    static void AddToPlayers()
    {
        foreach (PlayerHealth h in FindObjectsByType<PlayerHealth>(FindObjectsSortMode.None))
            if (!h.GetComponent<ControllerRumble>()) h.gameObject.AddComponent<ControllerRumble>();
    }

    void Awake() => health = GetComponent<PlayerHealth>();

    void OnEnable()
    {
        if (!health) health = GetComponent<PlayerHealth>();
        if (!health) return;
        health.Damaged += OnDamaged;
        health.Died += OnDied;
    }

    void OnDisable()
    {
        if (health)
        {
            health.Damaged -= OnDamaged;
            health.Died -= OnDied;
        }
        Stop();
    }

    void OnApplicationFocus(bool focused)
    {
        if (!focused) Stop();
    }

    void OnApplicationQuit() => Stop();

    void OnDamaged(float amount)
    {
        if (health && health.IsDead) return; // the death shake takes over
        float max = health && health.maxHealth > 0f ? health.maxHealth : 100f;
        float k = Mathf.Clamp01(amount / (max * fullShakeAt));
        k = Mathf.Sqrt(k); // small hits still feel like something
        Shake(Mathf.Lerp(smallLow, bigLow, k), Mathf.Lerp(smallHigh, bigHigh, k), Mathf.Lerp(smallTime, bigTime, k));
    }

    void OnDied() => Shake(deathLow, deathHigh, deathTime);

    // In Play mode: click the three dots on this component and pick Test Rumble.
    [ContextMenu("Test Rumble")]
    void TestRumble()
    {
        Gamepad p = Gamepad.current;
        Debug.Log(p == null ? "ControllerRumble: no controller found." : "ControllerRumble: shaking " + p.displayName + " (" + p.GetType().Name + ")", this);
        Shake(1f, 1f, 1f);
    }

    // Starts a shake. If one is already going, keeps whichever is stronger right now.
    public void Shake(float lowMotor, float highMotor, float seconds)
    {
        if (!vibrate || seconds <= 0f) return;
        float left = running ? Remaining() : 0f;
        float nowLow = running ? low * left : 0f, nowHigh = running ? high * left : 0f;
        low = Mathf.Max(lowMotor, nowLow);
        high = Mathf.Max(highMotor, nowHigh);
        length = Mathf.Max(seconds, running ? (length - time) : 0f);
        time = 0f;
        running = true;
    }

    // 1 at the start of the shake, fading to 0 at the end
    float Remaining()
    {
        float t = Mathf.Clamp01(time / Mathf.Max(0.01f, length));
        return (1f - t) * (1f - t);
    }

    void Update()
    {
        if (!running) return;

        // hold still while the game is paused (inventory, examine...)
        if (GameMenu.Open || Time.timeScale == 0f)
        {
            Apply(0f, 0f);
            return;
        }

        time += Time.unscaledDeltaTime;
        if (time >= length)
        {
            Stop();
            return;
        }
        float k = Remaining() * strength;
        Apply(low * k, high * k);
    }

    void Apply(float l, float h)
    {
        Gamepad current = Gamepad.current;
        if (pad != null && pad != current) pad.SetMotorSpeeds(0f, 0f); // switched controllers
        pad = current;
        if (pad != null) pad.SetMotorSpeeds(Mathf.Clamp01(l), Mathf.Clamp01(h));
    }

    public void Stop()
    {
        running = false;
        if (pad != null) pad.SetMotorSpeeds(0f, 0f);
        pad = null;
    }
}
