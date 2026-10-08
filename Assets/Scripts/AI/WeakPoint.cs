using UnityEngine;

// Put on a collider over a creature's weak spot (like the Enforcer's chest eye).
// Every hit makes him flinch and sprays blood. Enough damage in a short time drops him to one knee
// for a few seconds, giving the player a chance to get away.
[RequireComponent(typeof(Collider))]
public class WeakPoint : MonoBehaviour, IShootable
{
    [Tooltip("Left empty, it finds the CreatureAI on a parent.")]
    public CreatureAI creature;

    [Header("Taking a Knee")]
    [Tooltip("Damage to the eye that drops him to one knee. A pistol shot is 25, a shotgun pellet 12.")]
    public float kneelDamage = 100f;
    [Tooltip("If he isn't hit again for this long, the damage starts wearing off.")]
    public float forgetDelay = 4f;
    [Tooltip("How fast built-up damage wears off after that (per second).")]
    public float forgetRate = 20f;
    [Tooltip("After getting back up, he can't be dropped again for this long (hits still make him flinch).")]
    public float kneelCooldown = 8f;

    [Header("Blood")]
    [Tooltip("Blood droplets per shot.")]
    public int bloodAmount = 45;
    public float bloodSpeed = 3.5f;
    [Tooltip("Small chunks of eye per shot.")]
    public int chunks = 2;
    [Tooltip("A pumping spurt from the eye for this long after a hit (0 = none).")]
    public float spurtTime = 1.2f;

    [Header("Flinch")]
    [Tooltip("Optional: the eye mesh or bone. It squeezes shut for a moment when hit.")]
    public Transform eyeVisual;
    [Range(0.1f, 1f)] public float flinchScale = 0.7f;
    public AudioClip hitSound;
    [Range(0f, 1f)] public float hitVolume = 0.8f;

    public float Damage => accumulated;
    public float DamageFraction => kneelDamage > 0f ? Mathf.Clamp01(accumulated / kneelDamage) : 0f;

    private float accumulated, lastHitTime = -99f, flinch, nextKneelAllowed, nextSpurt;
    private int lastShotFrame = -1;
    private Vector3 eyeBaseScale;

    void Awake()
    {
        if (!creature) creature = GetComponentInParent<CreatureAI>();
        if (eyeVisual) eyeBaseScale = eyeVisual.localScale;
        if (!creature) Debug.LogWarning($"WeakPoint '{name}' isn't under a CreatureAI.", this);
    }

    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        if (!creature) return;

        bool newShot = Time.frameCount != lastShotFrame; // a shotgun's pellets arrive in the same frame
        lastShotFrame = Time.frameCount;
        lastHitTime = Time.time;
        flinch = 1f;

        Vector3 outward = (hit.normal - direction.normalized * 0.3f).normalized;

        // blood: lots of it, so there's no doubt the eye was hit
        ZombieGore.Blood(hit.point, outward, newShot ? bloodAmount : bloodAmount / 4, bloodSpeed, 0.7f);
        if (newShot)
        {
            if (chunks > 0) ZombieGore.Chunks(hit.point, outward, chunks, 0.035f, 2.5f);
            if (hitSound) AudioSource.PlayClipAtPoint(hitSound, hit.point, hitVolume);
            if (spurtTime > 0f && Time.time >= nextSpurt)
            {
                nextSpurt = Time.time + spurtTime * 0.6f;
                ZombieGore.Spurt(eyeVisual ? eyeVisual : transform, hit.point, outward, spurtTime);
            }
        }

        if (creature.IsKneeling) return;   // already down: just bleeds

        accumulated += damage;
        if (accumulated >= kneelDamage && Time.time >= nextKneelAllowed && creature.Kneel(direction))
        {
            accumulated = 0f;
            nextKneelAllowed = Time.time + creature.KneelTotalTime + kneelCooldown;
            return;
        }

        if (newShot) creature.Stagger(direction); // flinch on every shot
    }

    void Update()
    {
        // built-up damage slowly wears off if he isn't kept under fire
        if (accumulated > 0f && Time.time - lastHitTime > forgetDelay)
            accumulated = Mathf.Max(0f, accumulated - forgetRate * Time.deltaTime);
    }

    void LateUpdate()
    {
        if (!eyeVisual || flinch <= 0f) return;
        flinch = Mathf.MoveTowards(flinch, 0f, Time.deltaTime * 3f);
        eyeVisual.localScale = eyeBaseScale * Mathf.Lerp(1f, flinchScale, flinch);
    }
}
