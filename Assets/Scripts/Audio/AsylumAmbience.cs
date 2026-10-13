using System.Collections;
using UnityEngine;

// Background sound for the asylum, made from real recordings (all CC0, see Audio/Resources/Ambience/CREDITS.txt):
//   - the building: a low ventilation hum, pitched down so it sounds like old machinery in the walls
//   - now and then: a distant bang, knock or clatter somewhere else in the building
// It starts on its own in every scene. To change the settings, add this component to any object in the scene
// (the one in the scene is used instead of the automatic one). Untick "Play Automatically" there to turn it off.
public class AsylumAmbience : MonoBehaviour
{
    [Tooltip("Off = this scene has no asylum ambience.")]
    public bool playAutomatically = true;
    [Range(0f, 1f)] public float masterVolume = 1f;

    [Header("Building Hum")]
    [Range(0f, 1f)] public float humVolume = 0.6f;
    [Tooltip("Below 1 makes it deeper and heavier.")]
    [Range(0.5f, 1.2f)] public float humPitch = 0.8f;

    [Header("Distant Sounds")]
    [Range(0f, 1f)] public float distantVolume = 0.55f;
    [Tooltip("Seconds between distant sounds (random between these).")]
    public Vector2 distantGap = new Vector2(14f, 40f);
    [Tooltip("How far away they seem (metres, random between these).")]
    public Vector2 distantRange = new Vector2(12f, 28f);

    private AudioSource hum;
    private AudioClip[] distant;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoStart()
    {
        if (FindFirstObjectByType<AsylumAmbience>()) return;   // the scene has its own (with its own settings)
        new GameObject("Asylum Ambience").AddComponent<AsylumAmbience>();
    }

    void Start()
    {
        if (!playAutomatically) return;
        AudioClip humClip = Resources.Load<AudioClip>("Ambience/building_hum_aircon");
        distant = Resources.LoadAll<AudioClip>("Ambience/Distant");
        if (!humClip) { Debug.LogWarning("AsylumAmbience: no sounds found in Resources/Ambience."); return; }

        hum = Loop("Building Hum", humClip, humVolume, humPitch, 1400f);
        if (distant.Length > 0) StartCoroutine(DistantSounds());
        StartCoroutine(FadeIn(3f));
    }

    AudioSource Loop(string name, AudioClip clip, float volume, float pitch, float lowPass)
    {
        if (!clip) return null;
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        AudioSource s = go.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.spatialBlend = 0f;
        s.pitch = pitch;
        s.volume = 0f;
        s.playOnAwake = false;
        s.ignoreListenerPause = true;   // keeps going quietly in menus, so the silence doesn't feel like a glitch
        AudioLowPassFilter lp = go.AddComponent<AudioLowPassFilter>();
        lp.cutoffFrequency = lowPass;
        s.Play();
        return s;
    }

    IEnumerator FadeIn(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / seconds);
            if (hum) hum.volume = humVolume * masterVolume * k;
            yield return null;
        }
    }

    void Update()
    {
        if (!playAutomatically) return;
        // live tweaking from the Inspector
        if (hum) { hum.pitch = humPitch; }
    }

    void OnValidate()
    {
        if (!Application.isPlaying) return;
        if (hum) hum.volume = humVolume * masterVolume;
    }

    // A bang, knock or clatter from somewhere else in the building, muffled and echoing.
    IEnumerator DistantSounds()
    {
        AudioClip last = null;
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(distantGap.x, Mathf.Max(distantGap.x, distantGap.y)));   // waits while paused
            AudioListener listener = FindFirstObjectByType<AudioListener>();
            if (!listener) continue;

            AudioClip clip = distant[Random.Range(0, distant.Length)];
            if (clip == last && distant.Length > 1) clip = distant[(System.Array.IndexOf(distant, clip) + 1) % distant.Length];
            last = clip;

            Vector2 dir = Random.insideUnitCircle.normalized;
            float dist = Random.Range(distantRange.x, Mathf.Max(distantRange.x, distantRange.y));
            Vector3 pos = listener.transform.position + new Vector3(dir.x, Random.Range(-0.3f, 0.6f), dir.y) * dist;

            var go = new GameObject("Distant Sound");
            go.transform.position = pos;
            AudioSource s = go.AddComponent<AudioSource>();
            s.clip = clip;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 6f;
            s.maxDistance = 80f;
            s.dopplerLevel = 0f;
            s.pitch = Random.Range(0.55f, 0.8f);   // slower and lower: heavier, further off
            s.volume = distantVolume * masterVolume * Random.Range(0.6f, 1f);
            AudioLowPassFilter lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = Random.Range(500f, 1100f);   // through walls
            AudioReverbFilter rv = go.AddComponent<AudioReverbFilter>();
            rv.reverbPreset = AudioReverbPreset.Hallway;      // long empty corridors
            s.Play();
            Destroy(go, clip.length / s.pitch + 3f);           // leave time for the echo to die away
        }
    }
}
