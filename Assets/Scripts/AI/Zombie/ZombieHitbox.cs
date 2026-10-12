using UnityEngine;

// Added automatically to every ragdoll collider on a zombie (by ZombieBody).
// Tells the zombie which part of the body a bullet hit.
public class ZombieHitbox : MonoBehaviour, IShootable
{
    public enum Region { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg }

    public Region region;
    [Tooltip("The bone this collider belongs to.")]
    public HumanBodyBones bone;
    [HideInInspector] public ZombieAI zombie;

    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        if (!zombie) zombie = GetComponentInParent<ZombieAI>();
        if (zombie) zombie.TakeHit(this, hit.point, direction, damage);
    }

    // Knife hits: hurt and bleed, but never sever limbs or explode the head.
    public void OnMelee(RaycastHit hit, Vector3 direction, float damage)
    {
        if (!zombie) zombie = GetComponentInParent<ZombieAI>();
        if (zombie) zombie.TakeMeleeHit(this, hit.point, direction, damage);
    }
}
