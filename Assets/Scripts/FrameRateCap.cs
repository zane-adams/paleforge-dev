using UnityEngine;

// Stops the game rendering as many frames as the GPU can manage (which pins it at 100%
// even for a simple scene). Runs automatically when the game starts: no need to add it to anything.
public static class FrameRateCap
{
    // Used if v-sync is turned off or ignored by the graphics driver.
    public const int FallbackFps = 60;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Apply()
    {
        QualitySettings.vSyncCount = 1;              // one frame per monitor refresh, no tearing
        Application.targetFrameRate = FallbackFps;   // cap if v-sync isn't honoured
    }
}
