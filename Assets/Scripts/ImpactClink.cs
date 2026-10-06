using UnityEngine;

// Plays a sound when a small physics object (shell casing, dropped magazine) hits something.
// Added automatically by the Pistol; bullets pass through objects with this component.
[RequireComponent(typeof(Rigidbody))]
public class ImpactClink : MonoBehaviour
{
    public AudioClip[] clips;
    [Range(0f, 1f)] public float volume = 0.4f;
    public float pitch = 1f;
    [Tooltip("Stops making noise after this many bounces.")]
    public int maxSounds = 4;
    public float minImpactSpeed = 0.35f;

    private AudioSource source;
    private int played;
    private float lastTime = -1f;

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.minDistance = 0.4f;
        source.maxDistance = 14f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.dopplerLevel = 0f;
    }

    public void Setup(AudioClip[] sounds, float vol, float pitchScale)
    {
        clips = sounds;
        volume = vol;
        pitch = pitchScale;
        played = 0;
    }

    void OnCollisionEnter(Collision collision)
    {
        if (played >= maxSounds || clips == null || clips.Length == 0) return;

        float speed = collision.relativeVelocity.magnitude;
        if (speed < minImpactSpeed || Time.time - lastTime < 0.05f) return;

        lastTime = Time.time;
        played++;

        // each bounce is quieter than the last
        float loudness = volume * Mathf.Clamp01(speed / 3f) * Mathf.Max(0.2f, 1f - played * 0.18f);
        source.pitch = pitch * Random.Range(0.9f, 1.12f);
        source.PlayOneShot(clips[Random.Range(0, clips.Length)], loudness);
    }
}
