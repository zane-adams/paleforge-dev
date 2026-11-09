using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class ZombieAudio : MonoBehaviour
{
    [Header("Clips")]
    public AudioClip[] idleGroans;
    public AudioClip[] alertSounds;
    public AudioClip[] attackSounds;
    public AudioClip[] hurtSounds;
    public AudioClip[] deathSounds;
    public AudioClip[] footsteps;

    [Header("Idle Groan Timing")]
    public float minGroanDelay = 4f;
    public float maxGroanDelay = 12f;

    [Header("Variation")]
    [Range(0f, 0.3f)] public float pitchVariation = 0.1f;

    AudioSource source;
    float nextGroanTime;
    bool isDead;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        ScheduleGroan();
    }

    void Update()
    {
        if (isDead) return;

        if (Time.time >= nextGroanTime)
        {
            Play(idleGroans);
            ScheduleGroan();
        }
    }

    void ScheduleGroan()
    {
        nextGroanTime = Time.time + Random.Range(minGroanDelay, maxGroanDelay);
    }

    void Play(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return;

        source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
        source.PlayOneShot(clips[Random.Range(0, clips.Length)]);
    }

    // Call these from your AI / health scripts or animation events
    public void PlayAlert()  => Play(alertSounds);
    public void PlayAttack() => Play(attackSounds);
    public void PlayHurt()   => Play(hurtSounds);
    public void PlayFootstep() => Play(footsteps);

    public void PlayDeath()
    {
        isDead = true;
        Play(deathSounds);
    }
}