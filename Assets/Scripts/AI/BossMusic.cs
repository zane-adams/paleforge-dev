using System.Collections.Generic;
using UnityEngine;

// Added by BossAI to its music object. The fight song keeps playing while the game is paused
// (inventory, files, menus), just muffled and quieter, as if heard through a wall. Back to normal when you close it.
public class BossMusic : MonoBehaviour
{
    [Tooltip("How muffled it gets while a menu is open (lower = more muffled).")]
    public float muffledCutoff = 900f;
    [Tooltip("How loud it is while a menu is open (0.4 = 40%).")]
    [Range(0f, 1f)] public float muffledVolume = 0.4f;
    [Tooltip("How fast it muffles and clears.")]
    public float speed = 5f;

    private readonly Dictionary<AudioSource, float> levels = new Dictionary<AudioSource, float>();

    // The song's own volume (fades), before the menu quietening is applied.
    public void SetLevel(AudioSource a, float v) { if (a) levels[a] = v; }
    public float GetLevel(AudioSource a) => a && levels.TryGetValue(a, out float v) ? v : 0f;

    private AudioLowPassFilter filter;
    private float mix;   // 0 = clear, 1 = muffled

    // Makes a music player. The muffling filter goes on after its AudioSource, and is switched off
    // unless a menu is open, so it can never get in the way of normal playback.
    public AudioSource NewSource(bool loop)
    {
        AudioSource a = gameObject.AddComponent<AudioSource>();
        a.ignoreListenerPause = true;   // keeps playing in the inventory (muffled)
        a.spatialBlend = 0f;            // heard the same everywhere
        a.playOnAwake = false;
        a.loop = loop;
        a.volume = 0f;
        a.priority = 0;
        a.bypassEffects = false;
        levels[a] = 0f;
        if (!filter)
        {
            filter = gameObject.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 22000f;
            filter.lowpassResonanceQ = 1f;
            filter.enabled = false;
        }
        return a;
    }

    void Update()
    {
        float want = GameMenu.Open ? 1f : 0f;
        mix = Mathf.MoveTowards(mix, want, Time.unscaledDeltaTime * speed);   // runs while paused
        // ease the cutoff on a log scale so it sounds even
        if (filter)
        {
            filter.enabled = mix > 0.001f;
            float lo = Mathf.Log(Mathf.Max(100f, muffledCutoff)), hi = Mathf.Log(22000f);
            filter.cutoffFrequency = Mathf.Exp(Mathf.Lerp(hi, lo, mix));
        }

        float quiet = Mathf.Lerp(1f, muffledVolume, mix);
        foreach (var kv in levels) if (kv.Key) kv.Key.volume = kv.Value * quiet;
    }
}
