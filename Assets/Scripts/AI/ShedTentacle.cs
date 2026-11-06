using System.Collections.Generic;
using UnityEngine;

// A tentacle that broke off the boss's ball. Added by BossAI.
// It drops to the floor and wriggles there, lashing at the player's legs if they come close.
// Shoot it to kill it. It shrivels away on its own after a while.
public class ShedTentacle : MonoBehaviour, IShootable
{
    [HideInInspector] public BossAI boss;
    [HideInInspector] public Transform player;
    [HideInInspector] public float hp = 25f, reach = 1.6f, lifetime = 25f;

    private Transform root;
    private readonly List<Transform> bones = new List<Transform>();
    private readonly List<Quaternion> rest = new List<Quaternion>();
    private float floorY, fall, age, nextLash, lashT = -1f, shrivel = -1f, seed;
    private bool landed, lashHit;
    private Vector3 lieDir, startScale;

    public void Setup(float floor)
    {
        floorY = floor;
        root = transform.GetChild(0);
        Collect(root);
        seed = Random.value * 10f;
        startScale = transform.localScale;
        Vector3 d = Random.onUnitSphere;
        d.y = 0f;
        lieDir = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.forward;
        nextLash = Time.time + 1.5f;

        // shootable spots along it
        for (int k = 1; k < bones.Count; k += 2)
        {
            SphereCollider s = bones[k].gameObject.AddComponent<SphereCollider>();
            s.radius = 0.25f / Mathf.Max(0.0001f, bones[k].lossyScale.x);
        }
    }

    void Collect(Transform t)
    {
        if (t.name.EndsWith("_end")) return;
        bones.Add(t);
        rest.Add(t.localRotation);
        foreach (Transform c in t) { Collect(c); break; }   // main line only
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;

        // drop to the floor
        if (!landed)
        {
            fall += 15f * dt;
            Vector3 p = transform.position;
            p.y -= fall * dt;
            if (p.y <= floorY + 0.05f)
            {
                p.y = floorY + 0.05f;
                landed = true;
                if (boss) boss.ShedEffect(p, 12, true);
            }
            transform.position = p;
        }

        // lie along the floor
        if (root) root.rotation = Quaternion.Slerp(root.rotation, Quaternion.FromToRotation(root.up, LashDir()) * root.rotation, 1f - Mathf.Exp(-8f * dt));

        // wriggle like a cut-off worm
        float t = Time.time * 7f + seed;
        int n = Mathf.Max(1, bones.Count);
        for (int k = 1; k < bones.Count; k++)
        {
            float f = k / (float)n;
            float side = Mathf.Sin(t - k * 1.1f) * 30f * (0.4f + f);
            float lift = Mathf.Sin(t * 0.7f - k) * 10f * f;
            bones[k].localRotation = rest[k] * Quaternion.Euler(lift, 0f, side);
        }

        // lash at the player's legs
        if (player && landed && shrivel < 0f)
        {
            Vector3 to = player.position - transform.position;
            to.y = 0f;
            if (lashT < 0f && Time.time >= nextLash && to.magnitude < reach)
            {
                lashT = 0f;
                lashHit = false;
            }
        }
        if (lashT >= 0f)
        {
            lashT += dt;
            if (!lashHit && lashT > 0.18f)
            {
                lashHit = true;
                Vector3 to = player.position - transform.position;
                to.y = 0f;
                if (to.magnitude < reach + 0.3f && boss) boss.ShedLash(transform.position);
            }
            if (lashT > 0.45f) { lashT = -1f; nextLash = Time.time + Random.Range(1.2f, 2f); }
        }

        // shrivel away
        if (shrivel < 0f && age > lifetime) Shrivel();
        if (shrivel >= 0f)
        {
            shrivel += dt;
            transform.localScale = startScale * Mathf.Max(0f, 1f - shrivel);
            if (shrivel >= 1f) Destroy(gameObject);
        }
    }

    // Lying on the floor, or rearing up and snapping toward the player mid-lash.
    Vector3 LashDir()
    {
        if (lashT < 0f || !player) return lieDir;
        Vector3 to = player.position - transform.position;
        to.y = 0f;
        Vector3 flat = to.sqrMagnitude > 0.01f ? to.normalized : lieDir;
        float rear = lashT < 0.12f ? lashT / 0.12f : Mathf.Max(0f, 1f - (lashT - 0.12f) / 0.33f);
        return (flat + Vector3.up * rear * 1.2f).normalized;
    }

    public void Shrivel()
    {
        if (shrivel < 0f) shrivel = 0f;
    }

    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        hp -= damage;
        if (boss) boss.ShedEffect(hit.point, 10, true);
        if (hp <= 0f)
        {
            if (boss) boss.ShedEffect(hit.point, 30, false);
            Destroy(gameObject);
        }
    }
}
