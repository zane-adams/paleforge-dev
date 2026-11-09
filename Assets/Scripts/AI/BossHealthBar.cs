using UnityEngine;
using UnityEngine.UI;

// A plain on-screen health bar for the boss, for testing. Added by BossAI.
// Turn it on or off with Show Health Bar on the boss (works during play too).
public class BossHealthBar : MonoBehaviour
{
    [HideInInspector] public BossAI boss;

    private Canvas canvas;
    private RectTransform fill;
    private Text label;

    void Start()
    {
        Font font = UIUtil.DefaultFont();
        canvas = UIUtil.NewCanvas("Boss Health Bar", 150);
        canvas.transform.SetParent(transform, false);

        Image back = UIUtil.Image("Back", canvas.transform, new Color(0f, 0f, 0f, 0.6f));
        RectTransform r = back.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(0f, -40f);
        r.sizeDelta = new Vector2(700f, 22f);

        Image f = UIUtil.Image("Fill", r, new Color(0.62f, 0.08f, 0.06f, 0.95f));
        fill = f.rectTransform;
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(1f, 1f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.offsetMin = new Vector2(3f, 3f);
        fill.offsetMax = new Vector2(-3f, -3f);

        label = UIUtil.Text("Label", r, font, 18, new Color(0.92f, 0.92f, 0.9f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(label.rectTransform, 0f);
    }

    void Update()
    {
        if (!canvas) return;
        bool on = boss && boss.showHealthBar && boss.Phase <= 2 && boss.MaxHealth > 0f;
        canvas.gameObject.SetActive(on);
        if (!on) return;

        float frac = Mathf.Clamp01(boss.Health / boss.MaxHealth);
        fill.anchorMax = new Vector2(frac, 1f);
        label.text = $"BOSS  -  PHASE {boss.Phase}   {Mathf.CeilToInt(Mathf.Max(0f, boss.Health))} / {Mathf.CeilToInt(boss.MaxHealth)}";
    }
}
