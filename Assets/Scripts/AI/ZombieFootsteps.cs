using UnityEngine;

// Footsteps for zombies: a quiet, soft thud. Quieter than the Enforcer and heard from less far away.
// Works the same as the Enforcer's steps: muffled and quieter through walls, silent past Hearing Distance,
// timed to the feet landing in the walk animation. Silent once the zombie is dead.
// Real recordings (CC0) from Audio/Resources/Zombie/Steps. Added to every zombie automatically by ZombieAI.
public class ZombieFootsteps : EnforcerFootsteps
{
    protected override string SoundFolder => "Zombie/Steps";

    [SerializeField, HideInInspector] private bool zombieDefaults;
    private ZombieAI ai;

    void Reset() => UseZombieDefaults();

    void Awake()
    {
        ai = GetComponent<ZombieAI>();
        if (!zombieDefaults) UseZombieDefaults();
    }

    // lighter and closer than the Enforcer (only applied once, so your own tweaks are kept)
    void UseZombieDefaults()
    {
        zombieDefaults = true;
        volume = 0.5f;
        hearingDistance = 14f;
        fullVolumeDistance = 2f;
        wallVolume = 0.4f;
        pitch = new Vector2(0.9f, 1.05f);
        echo = 0.25f;
        minSpeed = 0.12f;
        strideLength = 0.7f;
    }

    protected override bool Silent() => ai && ai.IsDead;
    protected override float SplashSize => 0.8f;
}
