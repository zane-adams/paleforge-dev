using UnityEngine;

// Added by BossAI to a reaching tentacle so it can be shot.
public class BossTentacleHitbox : MonoBehaviour, IShootable
{
    [HideInInspector] public BossAI boss;
    [HideInInspector] public int tentacle;

    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        if (boss) boss.TentacleShot(tentacle, hit.point, hit.normal, direction, damage);
    }
}
