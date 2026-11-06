using UnityEngine;

// Added by BossAI to the object with the Animator. Unity only sends OnAnimatorIK there,
// so this passes it on to the boss (for the stomp and for looking at the player).
public class BossIKRelay : MonoBehaviour
{
    [HideInInspector] public BossAI boss;

    void OnAnimatorIK(int layerIndex)
    {
        if (boss) boss.OnIK(layerIndex);
    }
}
