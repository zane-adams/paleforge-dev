using UnityEngine;
using UnityEngine.UI;

// A short line of text near the bottom of the screen, e.g. "Press F to turn the flashlight on and off".
// HintToast.Show("text", seconds) from anywhere. Created automatically.
// Button tokens like {DpadUp} show as controller icons (see InputHints).
public class HintToast : MonoBehaviour
{
    private static HintToast instance;
    private CanvasGroup group;
    private HintLine text;
    private RectTransform back;
    private float timer;

    public static void Show(string message, float seconds = 4f)
    {
        if (!instance)
        {
            var go = new GameObject("Hint Toast");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<HintToast>();
            instance.Build();
        }
        instance.text.Content = message;
        instance.Fit();
        instance.timer = seconds;
    }

    void Build()
    {
        Canvas canvas = UIUtil.NewCanvas("Hint Canvas", 150);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        Image bg = UIUtil.Image("Back", canvas.transform, new Color(0f, 0f, 0f, 0.6f));
        RectTransform r = bg.rectTransform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0f);
        r.anchoredPosition = new Vector2(0f, 150f);
        r.sizeDelta = new Vector2(900f, 56f);

        back = r;
        text = HintLine.Create("Text", r, UIUtil.DefaultFont(), 28, new Color(0.95f, 0.93f, 0.88f), TextAnchor.MiddleCenter);
        UIUtil.Stretch(text.Rect, 6f);
    }

    // widen the dark box for long lines
    void Fit()
    {
        back.sizeDelta = new Vector2(Mathf.Max(900f, text.Width() + 60f), 56f);
    }

    void Update()
    {
        if (!GameMenu.Open) timer -= Time.unscaledDeltaTime; // waits while a menu is up
        bool show = timer > 0f && !GameMenu.Open;
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 4f);
    }
}
