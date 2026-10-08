using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Builds its own UI at runtime: a heart monitor panel with the condition label.
// Shown while the Show key (Tab) is held, and for a few seconds after taking damage.
public class HealthHUD : MonoBehaviour
{
    [Serializable]
    public class ConditionStyle
    {
        public string label;
        public Color color;
        public float bpm;
        public float amplitude;
        public float noise;
        [Tooltip("0 = regular, higher = erratic.")]
        public float irregularity;
    }

    public PlayerHealth health;

    [Header("Showing")]
    public InputAction showAction = new InputAction("ShowHealth", InputActionType.Button, "<Keyboard>/tab");
    public float showAfterDamage = 3f;
    public float fadeSpeed = 6f;

    [Header("Layout (1920x1080 reference)")]
    public Vector2 panelSize = new Vector2(320f, 130f);
    public Vector2 margin = new Vector2(40f, 40f);

    [Header("Conditions")]
    public ConditionStyle fine = new ConditionStyle
    { label = "FINE", color = new Color(0.35f, 1f, 0.45f), bpm = 68f, amplitude = 0.85f, noise = 0.01f, irregularity = 0.02f };
    public ConditionStyle caution = new ConditionStyle
    { label = "CAUTION", color = new Color(1f, 0.78f, 0.15f), bpm = 100f, amplitude = 0.75f, noise = 0.03f, irregularity = 0.08f };
    public ConditionStyle danger = new ConditionStyle
    { label = "DANGER", color = new Color(1f, 0.18f, 0.15f), bpm = 140f, amplitude = 0.6f, noise = 0.07f, irregularity = 0.3f };
    [Tooltip("How quickly the heart rate and colour shift between conditions.")]
    public float transitionSpeed = 1.5f;

    private CanvasGroup group;
    private EcgGraph graph;
    private Text label;
    private Text bpmText;
    private GameObject canvasObject;

    private float showTimer;
    private Color curColor;
    private float curBpm, curAmp, curNoise, curIrregular;

    void OnEnable() => showAction.Enable();
    void OnDisable() => showAction.Disable();

    void Start()
    {
        if (!health) health = GetComponentInParent<PlayerHealth>();
        if (!health) health = FindFirstObjectByType<PlayerHealth>();
        if (!health)
        {
            Debug.LogWarning("HealthHUD: no PlayerHealth found.", this);
            enabled = false;
            return;
        }

        BuildUI();
        health.Damaged += OnDamaged;

        ConditionStyle s = StyleFor(health.State);
        curColor = s.color;
        curBpm = s.bpm;
        curAmp = s.amplitude;
        curNoise = s.noise;
        curIrregular = s.irregularity;
    }

    void OnDestroy()
    {
        if (health) health.Damaged -= OnDamaged;
        if (canvasObject) Destroy(canvasObject);
    }

    void OnDamaged(float amount)
    {
        showTimer = showAfterDamage;
        if (graph) graph.TriggerBeat(); // heart jumps on impact
    }

    void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // visibility
        showTimer -= dt;
        // Tab opens the inventory (which has its own heart monitor) once there is one
        bool show = ((showAction.IsPressed() && !Inventory.Instance) || showTimer > 0f) && !GameMenu.Open;
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, dt * fadeSpeed);

        // ease the monitor toward the current condition
        ConditionStyle s = StyleFor(health.State);
        float k = 1f - Mathf.Exp(-transitionSpeed * dt);
        curColor = Color.Lerp(curColor, s.color, k);
        curBpm = Mathf.Lerp(curBpm, s.bpm, k);
        curAmp = Mathf.Lerp(curAmp, s.amplitude, k);
        curNoise = Mathf.Lerp(curNoise, s.noise, k);
        curIrregular = Mathf.Lerp(curIrregular, s.irregularity, k);

        graph.color = curColor;
        graph.bpm = curBpm;
        graph.amplitude = curAmp;
        graph.noise = curNoise;
        graph.irregularity = curIrregular;

        label.text = s.label;
        Color labelColor = s.color;
        if (health.State == PlayerHealth.Condition.Danger)
            labelColor.a = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)); // flashing
        label.color = labelColor;

        bpmText.text = Mathf.RoundToInt(curBpm) + " BPM";
        bpmText.color = new Color(curColor.r, curColor.g, curColor.b, 0.7f);
    }

    ConditionStyle StyleFor(PlayerHealth.Condition c)
    {
        switch (c)
        {
            case PlayerHealth.Condition.Danger: return danger;
            case PlayerHealth.Condition.Caution: return caution;
            default: return fine;
        }
    }

    // ---------------- UI construction ----------------

    void BuildUI()
    {
        canvasObject = new GameObject("HealthHUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        group = canvasObject.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        // background panel, top left
        RectTransform panel = NewUI("Panel", canvasObject.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
        panel.anchoredPosition = new Vector2(margin.x, -margin.y);
        panel.sizeDelta = panelSize;
        Image bg = panel.gameObject.AddComponent<Image>();
        bg.color = new Color(0f, 0.02f, 0.01f, 0.7f);
        bg.raycastTarget = false;

        // heart monitor
        RectTransform graphRect = NewUI("ECG", panel);
        Stretch(graphRect, 12f, 12f, 12f, 40f);
        graph = graphRect.gameObject.AddComponent<EcgGraph>();
        graph.raycastTarget = false;

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // condition label, bottom left
        RectTransform labelRect = NewUI("Condition", panel);
        labelRect.anchorMin = new Vector2(0f, 0f);
        labelRect.anchorMax = new Vector2(1f, 0f);
        labelRect.pivot = new Vector2(0.5f, 0f);
        labelRect.offsetMin = new Vector2(14f, 6f);
        labelRect.offsetMax = new Vector2(-14f, 38f);
        label = labelRect.gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = 26;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleLeft;
        label.raycastTarget = false;

        // heart rate, bottom right
        RectTransform bpmRect = NewUI("BPM", panel);
        bpmRect.anchorMin = labelRect.anchorMin;
        bpmRect.anchorMax = labelRect.anchorMax;
        bpmRect.pivot = labelRect.pivot;
        bpmRect.offsetMin = labelRect.offsetMin;
        bpmRect.offsetMax = labelRect.offsetMax;
        bpmText = bpmRect.gameObject.AddComponent<Text>();
        bpmText.font = font;
        bpmText.fontSize = 16;
        bpmText.alignment = TextAnchor.MiddleRight;
        bpmText.raycastTarget = false;
    }

    static RectTransform NewUI(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return go.GetComponent<RectTransform>();
    }

    static void Stretch(RectTransform rt, float left, float right, float top, float bottom)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }
}
