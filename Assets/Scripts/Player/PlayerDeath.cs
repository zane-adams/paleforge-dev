using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// On death: the player stays down, the screen darkens, YOU DIED fades in,
// then Enter fades to black and respawns the player at the respawn point.
public class PlayerDeath : MonoBehaviour
{
    // Fired after the player respawns and creatures, walls and doors have been reset (the boss fight restarts on this).
    public static event System.Action Respawned;

    [Header("Respawn")]
    [Tooltip("Where the player comes back. Empty = where they started the level.")]
    public Transform respawnPoint;
    [Tooltip("Send every creature back to its spawn point on respawn.")]
    public bool resetCreatures = true;
    [Tooltip("Rebuild every smashed BreakableWall on respawn.")]
    public bool resetWalls = true;
    [Tooltip("Close every Door on respawn.")]
    public bool resetDoors = true;

    [Header("Input")]
    public InputAction retryAction = new InputAction("Retry", InputActionType.Button, "<Keyboard>/enter");

    [Header("Timing (seconds)")]
    [Tooltip("Time lying on the floor before the screen starts to darken.")]
    public float delayBeforeText = 1.5f;
    public float textFadeIn = 2f;
    public float promptDelay = 1f;
    public float fadeToBlack = 0.6f;
    public float fadeFromBlack = 1f;

    [Header("Look")]
    public string deathMessage = "YOU DIED";
    public Color textColor = new Color(0.65f, 0.02f, 0.02f);
    [Range(0f, 1f)] public float darkenAmount = 0.6f;

    private PlayerHealth health;
    private PlayerKnockdown knockdown;
    private PlayerLook look;
    private CharacterController controller;

    private Vector3 startPosition;
    private Quaternion startRotation;

    private GameObject canvasObject;
    private Image darken, band;
    private Text title, prompt;
    private HintLine padPrompt;   // the prompt with a button icon, when using a controller

    private bool waitingForRetry;
    private bool respawning;

    void Awake()
    {
        health = GetComponent<PlayerHealth>();
        knockdown = GetComponent<PlayerKnockdown>();
        look = GetComponent<PlayerLook>();
        controller = GetComponent<CharacterController>();

        // numpad Enter works too
        bool hasNumpad = false;
        foreach (InputBinding b in retryAction.bindings)
            if (b.path == "<Keyboard>/numpadEnter") hasNumpad = true;
        if (!hasNumpad) retryAction.AddBinding("<Keyboard>/numpadEnter");
        // controller: Cross or Options
        InputHints.EnsureBinding(retryAction, "<Gamepad>/buttonSouth");
        InputHints.EnsureBinding(retryAction, "<Gamepad>/start");
    }

    void OnEnable() => retryAction.Enable();
    void OnDisable() => retryAction.Disable();

    void Start()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;

        BuildUI();
        // the boss room's items reset on respawn
        foreach (string n in new[] { "BossItems", "Boss Items", "bossitems" })
        {
            GameObject bi = GameObject.Find(n);
            if (bi && !bi.GetComponent<ResetOnRespawn>()) bi.AddComponent<ResetOnRespawn>();
        }
        if (health) health.Died += OnDied;
        else Debug.LogWarning("PlayerDeath: no PlayerHealth on this object.", this);
    }

    void OnDestroy()
    {
        if (health) health.Died -= OnDied;
        if (canvasObject) Destroy(canvasObject);
    }

    void OnDied()
    {
        if (!respawning) StartCoroutine(DeathSequence());
    }

    void Update()
    {
        if (waitingForRetry && retryAction.WasPressedThisFrame())
        {
            waitingForRetry = false;
            StartCoroutine(RespawnSequence());
        }

        // blinking prompt
        if (waitingForRetry)
        {
            Color c = prompt.color;
            c.a = 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2f));
            prompt.color = c;
        }
    }

    // On a controller the plain prompt hides and the icon version copies its fade and blink.
    void LateUpdate()
    {
        if (!prompt || !padPrompt) return;
        bool pad = InputHints.UsingGamepad;
        prompt.enabled = !pad;
        padPrompt.Alpha = pad ? prompt.color.a : 0f;
    }

    IEnumerator DeathSequence()
    {
        canvasObject.SetActive(true);
        SetAlpha(darken, 0f);
        SetAlpha(band, 0f);
        SetAlpha(title, 0f);
        SetAlpha(prompt, 0f);

        yield return Wait(delayBeforeText);

        // darken, then the message slowly swells in
        float t = 0f;
        while (t < textFadeIn)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / textFadeIn);
            float eased = k * k * (3f - 2f * k);

            SetAlpha(darken, darkenAmount * eased);
            SetAlpha(band, 0.75f * eased);
            SetAlpha(title, eased);
            title.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.94f, 1.04f, k);
            yield return null;
        }

        yield return Wait(promptDelay);
        waitingForRetry = true;
    }

    IEnumerator RespawnSequence()
    {
        respawning = true;
        SetAlpha(prompt, 0f);

        // fade to black
        yield return FadeImage(darken, darken.color.a, 1f, fadeToBlack);
        SetAlpha(band, 0f);
        SetAlpha(title, 0f);

        // move the player
        Transform rp = LaserHallway.ActiveRespawn;   // died in the laser hallway: its respawn point
        if (!rp) rp = BossRespawn();                 // died in the boss fight: his respawn point, if he has one
        if (!rp) rp = respawnPoint;
        Vector3 pos = rp ? rp.position : startPosition;
        float yaw = (rp ? rp.rotation : startRotation).eulerAngles.y;

        if (controller) controller.enabled = false; // CharacterController blocks teleporting while enabled
        transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        if (controller) controller.enabled = true;

        if (look) look.SnapRotation(yaw, 0f);
        health.Revive();
        if (knockdown) knockdown.Revive();

        if (resetCreatures)
            foreach (CreatureAI creature in FindObjectsByType<CreatureAI>(FindObjectsSortMode.None))
                creature.ResetToHome();
        if (resetCreatures) ZombieAI.ResetAll();

        if (resetWalls)
            foreach (BreakableWall wall in FindObjectsByType<BreakableWall>(FindObjectsSortMode.None))
                wall.Restore();

        if (resetDoors)
            foreach (Door door in FindObjectsByType<Door>(FindObjectsSortMode.None))
                door.ResetClosed();

        // back to the items you had when the boss fight started
        if (Inventory.Instance && Inventory.Instance.HasCheckpoint) Inventory.Instance.RestoreCheckpoint();

        if (resetCreatures) Respawned?.Invoke();

        yield return Wait(0.2f);

        // fade back in
        yield return FadeImage(darken, 1f, 0f, fadeFromBlack);
        canvasObject.SetActive(false);
        respawning = false;
    }

    // ---------------- Helpers ----------------

    // The boss's respawn point while his fight is on (from the intro until he's beaten), or null.
    static Transform BossRespawn()
    {
        foreach (BossAI b in FindObjectsByType<BossAI>(FindObjectsSortMode.None))
            if (b && b.Phase < 3 && b.respawnOutsideArena) return b.respawnOutsideArena;
        foreach (BossArenaIntro i in FindObjectsByType<BossArenaIntro>(FindObjectsSortMode.None))
            if (i && i.Played && i.boss && i.boss.Phase < 3 && i.boss.respawnOutsideArena) return i.boss.respawnOutsideArena;
        return null;
    }

    static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    static IEnumerator FadeImage(Graphic g, float from, float to, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            SetAlpha(g, Mathf.Lerp(from, to, Mathf.Clamp01(t / duration)));
            yield return null;
        }
        SetAlpha(g, to);
    }

    static void SetAlpha(Graphic g, float a)
    {
        Color c = g.color;
        c.a = a;
        g.color = c;
    }

    void BuildUI()
    {
        canvasObject = new GameObject("Death Screen Canvas", typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 200; // above the health HUD

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // full-screen darkening
        darken = NewImage("Darken", canvasObject.transform, Color.black);
        Stretch(darken.rectTransform, Vector2.zero, Vector2.one);

        // dark band behind the text
        band = NewImage("Band", canvasObject.transform, Color.black);
        Stretch(band.rectTransform, new Vector2(0f, 0.42f), new Vector2(1f, 0.58f));

        // YOU DIED
        title = NewText("Title", canvasObject.transform, font, deathMessage, 120, textColor);
        title.fontStyle = FontStyle.Normal;
        Stretch(title.rectTransform, new Vector2(0f, 0.4f), new Vector2(1f, 0.6f));
        Shadow glow = title.gameObject.AddComponent<Shadow>();
        glow.effectColor = new Color(0f, 0f, 0f, 0.8f);
        glow.effectDistance = new Vector2(3f, -3f);

        // prompt
        prompt = NewText("Prompt", canvasObject.transform, font, "Press ENTER to try again", 30, new Color(0.85f, 0.85f, 0.85f));
        Stretch(prompt.rectTransform, new Vector2(0f, 0.3f), new Vector2(1f, 0.38f));
        padPrompt = HintLine.Create("Controller Prompt", canvasObject.transform, font, 30, new Color(0.85f, 0.85f, 0.85f), TextAnchor.MiddleCenter);
        Stretch(padPrompt.Rect, new Vector2(0f, 0.3f), new Vector2(1f, 0.38f));
        padPrompt.Content = "Press {Cross} to try again";

        canvasObject.SetActive(false);
    }

    static Image NewImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    static Text NewText(string name, Transform parent, Font font, string text, int size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        Text t = go.GetComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    static void Stretch(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
    {
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}