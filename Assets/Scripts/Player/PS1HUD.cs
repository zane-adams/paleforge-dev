using UnityEngine;
using UnityEngine.UI;

// Makes the on-screen UI (health monitor, ammo counters, YOU DIED screen...) go through
// the PS1 screen effect, so it's pixelated, colour-reduced and dithered with the rest
// of the game. Optionally swaps every text to a pixel font.
// Put it on the Player (or any object in the scene).
public class PS1HUD : MonoBehaviour
{
    [Tooltip("The camera with the PS1 screen effect. Empty = the main camera.")]
    public Camera targetCamera;
    [Tooltip("Run UI through the PS1 screen effect (chunky pixels, dithering).")]
    public bool pixelateUI = true;
    [Tooltip("Optional pixel font (a .ttf in your project) used for every UI text.")]
    public Font pixelFont;
    [Tooltip("Scale text sizes when using the pixel font (pixel fonts often look bigger).")]
    public float fontSizeScale = 1f;
    [Tooltip("Turn off bold and italic, which pixel fonts rarely have.")]
    public bool plainTextStyle = true;
    [Tooltip("How often to look for new UI (some HUDs are created later, like the death screen).")]
    public float scanInterval = 0.5f;

    private float nextScan;

    void LateUpdate()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + scanInterval;
        Apply();
    }

    void Apply()
    {
        Camera cam = targetCamera ? targetCamera : Camera.main;

        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas) continue;
            if (canvas.GetComponent<KeepUICrisp>()) continue;   // wants to stay sharp (e.g. the main menu)

            // Screen Space - Overlay is drawn after every camera effect; Screen Space - Camera is drawn
            // by the camera itself, so the PS1 screen effect pixelates it too.
            if (pixelateUI && cam && canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
            }
            if (canvas.renderMode == RenderMode.ScreenSpaceCamera && canvas.worldCamera == cam && cam)
                canvas.planeDistance = cam.nearClipPlane + 0.01f; // in front of the gun

            if (pixelFont) ApplyFont(canvas);
        }
    }

    void ApplyFont(Canvas canvas)
    {
        foreach (Text text in canvas.GetComponentsInChildren<Text>(true))
        {
            if (text.font == pixelFont) continue;
            text.font = pixelFont;
            text.fontSize = Mathf.Max(1, Mathf.RoundToInt(text.fontSize * fontSizeScale));
            if (plainTextStyle) text.fontStyle = FontStyle.Normal;
        }
    }
}

// Put on a canvas to keep it out of the PS1 screen effect: it stays sharp, drawn straight on the screen.
public class KeepUICrisp : MonoBehaviour { }
