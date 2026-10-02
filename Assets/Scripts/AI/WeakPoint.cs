using UnityEngine;

// Put on a collider over a creature's weak spot (like the Enforcer's chest eye).
// Enough damage there in a short time makes the creature stagger.
[RequireComponent(typeof(Collider))]
public class WeakPoint : MonoBehaviour, IShootable
{
    [Tooltip("Left empty, it finds the CreatureAI on a parent.")]
    public CreatureAI creature;
    [Tooltip("Damage needed to stagger. A pistol shot is 25, a shotgun pellet 12 (so 2 pellets).")]
    public float staggerThreshold = 20f;
    [Tooltip("Damage that isn't followed up within this many seconds is forgotten.")]
    public float resetTime = 1.5f;

    [Header("Flinch")]
    [Tooltip("Optional: the eye mesh or bone. It squeezes shut for a moment when hit.")]
    public Transform eyeVisual;
    [Range(0.1f, 1f)] public float flinchScale = 0.7f;
    public AudioClip hitSound;
    [Range(0f, 1f)] public float hitVolume = 0.8f;

    private float accumulated, lastHitTime = -99f, flinch;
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

        if (Time.time - lastHitTime > resetTime) accumulated = 0f;
        if (Time.time - lastHitTime > 0.05f && hitSound) // once per shot, not once per pellet
            AudioSource.PlayClipAtPoint(hitSound, hit.point, hitVolume);

        lastHitTime = Time.time;
        accumulated += damage;
        flinch = 1f;

        if (accumulated >= staggerThreshold && creature.Stagger(direction))
            accumulated = 0f;
    }

    void LateUpdate()
    {
        if (!eyeVisual || flinch <= 0f) return;
        flinch = Mathf.MoveTowards(flinch, 0f, Time.deltaTime * 3f);
        eyeVisual.localScale = eyeBaseScale * Mathf.Lerp(1f, flinchScale, flinch);
    }
}
