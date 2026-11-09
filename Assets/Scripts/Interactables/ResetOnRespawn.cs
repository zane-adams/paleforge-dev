using UnityEngine;

// Put this on a parent object (like BossItems). When the player dies and respawns, everything under it
// goes back to how it was when the scene started: picked-up items come back, moved or blown-up things return.
// An object named "BossItems" gets this added automatically.
public class ResetOnRespawn : MonoBehaviour
{
    static GameObject shelf;
    GameObject spare;
    Vector3 localPos, localScale;
    Quaternion localRot;

    void Awake()
    {
        if (!shelf)
        {
            shelf = new GameObject("Respawn Spares");
            shelf.SetActive(false);
        }
        localPos = transform.localPosition;
        localRot = transform.localRotation;
        localScale = transform.localScale;
        spare = Instantiate(gameObject, shelf.transform);   // a fresh copy, kept switched off
        spare.name = name;
    }

    void OnEnable() => PlayerDeath.Respawned += Swap;
    void OnDisable() => PlayerDeath.Respawned -= Swap;

    void OnDestroy()
    {
        if (spare && spare.transform.parent == (shelf ? shelf.transform : null)) Destroy(spare);
    }

    // Swap this for the fresh copy.
    void Swap()
    {
        if (!spare) return;
        Transform t = spare.transform;
        // place it first (still switched off), then move it in, which switches it on
        t.localPosition = localPos;
        t.localRotation = localRot;
        t.localScale = localScale;
        t.SetParent(transform.parent, false);
        t.SetSiblingIndex(transform.GetSiblingIndex());
        spare = null;
        Destroy(gameObject);
    }
}
