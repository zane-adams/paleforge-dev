using UnityEngine;
using UnityEngine.UI;

// A small dot in the middle of the screen that fades in while you're looking right at an item you can pick up.
// Created automatically by ItemPickup.
public class AimDot : MonoBehaviour
{
    public static AimDot Instance { get; private set; }

    public Color color = new Color(1f, 1f, 1f, 0.85f);
    public float size = 7f;          // pixels at 1920x1080
    public float fadeSpeed = 6f;

    private CanvasGroup group;

    public static void Ensure()
    {
        if (Instance) return;
        var go = new GameObject("Aim Dot");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<AimDot>();
        Instance.Build();
    }

    void Build()
    {
        Canvas canvas = UIUtil.NewCanvas("Aim Dot Canvas", 90);
        canvas.transform.SetParent(transform, false);
        group = canvas.GetComponent<CanvasGroup>();
        group.alpha = 0f;

        // soft dark ring behind so it shows on bright walls too
        RawImage shadow = UIUtil.Raw("Shadow", canvas.transform);
        Centre(shadow.rectTransform, size + 4f);
        shadow.texture = DotTexture();
        shadow.color = new Color(0f, 0f, 0f, 0.5f);

        RawImage dot = UIUtil.Raw("Dot", canvas.transform);
        Centre(dot.rectTransform, size);
        dot.texture = DotTexture();
        dot.color = color;
    }

    static void Centre(RectTransform r, float s)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        r.sizeDelta = new Vector2(s, s);
    }

    void Update()
    {
        ItemPickup item = ItemPickup.Focused;
        bool show = !GameMenu.Open && ((item && item.LookedAtDirectly()) || Door.LockLookedAt || YellowGrowth.LookedAt || FuseBox.LookedAt || SteamValve.LookedAt || ElevatorButton.LookedAt || KeycardReader.LookedAt || MorgueLocker.LookedAt);
        group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * fadeSpeed);
    }

    static Texture2D tex;

    static Texture2D DotTexture()
    {
        if (tex) return tex;
        const int n = 16;
        tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        float c = (n - 1) * 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 3f)));
            }
        tex.Apply();
        return tex;
    }
}
