using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// A barrel that blows up when shot. Put this on a barrel (it needs a collider).
// Zombies close to the blast are blown apart and their bodies flung (zombies hanging from the ceiling are left alone). The boss is staggered and takes heavy damage.
// The player is hurt and knocked down if they're too close. Other barrels in range go off too (a chain reaction).
public class ExplodingBarrel : MonoBehaviour, IShootable
{
    [Header("Blast")]
    [Tooltip("Shots it takes (a pistol shot is 25, so 1 = any hit sets it off).")]
    public float health = 1f;
    [Tooltip("How far the blast reaches (metres).")]
    public float radius = 6f;
    [Tooltip("Zombies closer than this are blown apart. Further out (up to Radius) they're knocked flying.")]
    public float gibRadius = 4f;
    [Tooltip("How hard bodies are flung.")]
    public float force = 9f;
    [Tooltip("Pushes loose objects (rigidbodies) in range.")]
    public float physicsForce = 12f;

    [Header("Damage")]
    [Tooltip("Damage to the boss if he's in range (critical: far more than a shot).")]
    public float bossDamage = 150f;
    [Tooltip("How long the boss is staggered.")]
    public float bossStagger = 2.5f;
    [Tooltip("Damage to the player at the centre of the blast (less further out).")]
    public float playerDamage = 50f;
    [Tooltip("The player is knocked down within this distance.")]
    public float playerKnockdownRadius = 4f;
    [Tooltip("Also breaks BreakableWalls (and boss pillars) close to the blast.")]
    public bool breakWalls = true;

    [Header("Look and Sound")]
    public Color fireColor = new Color(1f, 0.55f, 0.15f);
    public AudioClip explodeSound;
    [Range(0f, 1f)] public float volume = 1f;

    private bool exploded, carried, flying;
    private float startHealth, flyTime, curveTime;
    private Vector3 homePos, curve;
    private Quaternion homeRot;
    private Rigidbody rb;
    private bool addedRb, rbWasKinematic;
    private Transform player;
    private readonly List<Collider> ignoring = new List<Collider>();

    public bool Exploded => exploded;
    // Free to be picked up (by the boss).
    public bool Available => !exploded && !carried && !flying;
    public Vector3 CenterPoint => Center();

    void Awake()
    {
        startHealth = health;
        homePos = transform.position;
        homeRot = transform.rotation;
        rb = GetComponent<Rigidbody>();
        if (rb) rbWasKinematic = rb.isKinematic;
        obstacles = GetComponentsInChildren<NavMeshObstacle>(true);
        obstacleWasOn = new bool[obstacles.Length];
        for (int i = 0; i < obstacles.Length; i++) obstacleWasOn[i] = obstacles[i].enabled;
    }

    // NavMesh Obstacles on the barrel: switched off once it's gone (or in the boss's hand), so nothing paths around it.
    private NavMeshObstacle[] obstacles = new NavMeshObstacle[0];
    private bool[] obstacleWasOn = new bool[0];

    void SetObstacles(bool on)
    {
        for (int i = 0; i < obstacles.Length; i++)
            if (obstacles[i]) obstacles[i].enabled = on && obstacleWasOn[i];
    }
    void OnEnable() => PlayerDeath.Respawned += Restore;
    void OnDestroy() => PlayerDeath.Respawned -= Restore;

    // The player died and respawned: the barrel is back where it started.
    void Restore()
    {
        if (!exploded && !carried && !flying) return;
        StopAllCoroutines();
        exploded = carried = flying = false;
        health = startHealth;
        if (rb)
        {
            if (addedRb) { Destroy(rb); rb = null; addedRb = false; }
            else { rb.isKinematic = rbWasKinematic; if (!rb.isKinematic) rb.linearVelocity = Vector3.zero; }
        }
        RestoreCollisions();
        transform.SetPositionAndRotation(homePos, homeRot);
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = true;
        SetObstacles(true);
    }

    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        if (exploded) return;
        health -= damage;
        if (health <= 0f) Explode();
    }

    // Sets it off after a short delay (other barrels caught in a blast).
    public void ExplodeAfter(float delay)
    {
        if (exploded) return;
        StartCoroutine(Delayed(delay));
    }

    IEnumerator Delayed(float d)
    {
        yield return new WaitForSeconds(d);
        Explode();
    }

    public void Explode()
    {
        if (exploded) return;
        exploded = true;
        Vector3 c = Center();

        Effects(c);
        Hurt(c);

        // the barrel is gone
        carried = flying = false;
        SetObstacles(false);
        if (rb) { rb.linearVelocity = Vector3.zero; rb.isKinematic = true; }
        // hidden rather than deleted, so a respawn can bring it back
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        foreach (Collider col in GetComponentsInChildren<Collider>(true)) col.enabled = false;
    }

    // ---- picked up and thrown (by the boss) ----

    public void PickUp(IEnumerable<Collider> ignore)
    {
        if (!Available) return;
        carried = true;
        SetObstacles(false);
        if (rb) rb.isKinematic = true;
        RestoreCollisions();
        if (ignore != null)
            foreach (Collider mine in GetComponentsInChildren<Collider>())
                foreach (Collider c in ignore)
                    if (c && mine) { Physics.IgnoreCollision(mine, c); ignoring.Add(c); }
    }

    // Keeps the barrel's middle at this point (held by a tentacle).
    public void CarryTo(Vector3 point)
    {
        if (!carried) return;
        transform.position += point - Center();
    }

    // Thrown: blows up when it hits something (or gets to the player).
    // curveAccel bends it around pillars for 'curveFor' seconds.
    public void Launch(Vector3 velocity, Vector3 curveAccel, float curveFor)
    {
        if (!carried) return;
        carried = false;
        flying = true;
        flyTime = 0f;
        curve = curveAccel;
        curveTime = curveFor;
        if (!rb) { rb = gameObject.AddComponent<Rigidbody>(); rb.mass = 20f; addedRb = true; }
        rb.isKinematic = false;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 4f;
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        player = p ? p.transform : null;
    }

    // Let go without throwing: it just falls.
    public void Drop()
    {
        if (!carried) return;
        carried = false;
        SetObstacles(true);   // it's back on the floor
        if (!rb) { rb = gameObject.AddComponent<Rigidbody>(); rb.mass = 20f; addedRb = true; }
        rb.isKinematic = false;
        RestoreCollisions();
    }

    void RestoreCollisions()
    {
        foreach (Collider mine in GetComponentsInChildren<Collider>(true))
            foreach (Collider c in ignoring) if (c && mine) Physics.IgnoreCollision(mine, c, false);
        ignoring.Clear();
    }

    void FixedUpdate()
    {
        if (flying && rb && !rb.isKinematic && curve != Vector3.zero && flyTime < curveTime)
            rb.AddForce(curve, ForceMode.Acceleration);
    }

    void Update()
    {
        if (!flying) return;
        flyTime += Time.deltaTime;
        if (player && (player.position + Vector3.up - Center()).sqrMagnitude < 1.4f * 1.4f) { Explode(); return; }
        if (flyTime > 5f) Explode();
    }

    void OnCollisionEnter(Collision c)
    {
        if (flying && flyTime > 0.05f) Explode();   // goes off on impact
    }

    Vector3 Center()
    {
        Renderer r = GetComponentInChildren<Renderer>();
        return r ? r.bounds.center : transform.position + Vector3.up * 0.5f;
    }

    void Hurt(Vector3 c)
    {
        // zombies: blown apart up close, knocked flying further out
        foreach (ZombieAI z in ZombieAI.All.ToArray())
        {
            if (!z || !z.Body) continue;
            HangingZombie hanging = z.GetComponent<HangingZombie>();
            if (hanging && (hanging.IsHanging || !z.enabled)) continue;   // zombies hanging from the ceiling aren't touched
            Vector3 zp = z.Body.Hips ? z.Body.Hips.position : z.transform.position;
            float d = Vector3.Distance(zp, c);
            if (d > radius || !Clear(c, zp, z.transform)) continue;
            if (d <= gibRadius) z.BlowApart(c, force);
            else
            {
                Vector3 away = (zp - c); away.y = 0f;
                z.KnockFlying(away.normalized * force * 0.6f + Vector3.up * force * 0.4f);
            }
        }
        // the boss
        foreach (BossAI boss in FindObjectsByType<BossAI>(FindObjectsSortMode.None))
        {
            Collider col = boss.GetComponentInChildren<Collider>();
            Vector3 bp = col ? col.ClosestPoint(c) : boss.transform.position;
            if (Vector3.Distance(bp, c) <= radius) boss.ExplosionHit(c, bossDamage, bossStagger);
        }

        // the player
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player)
        {
            Vector3 pp = player.transform.position + Vector3.up;
            float d = Vector3.Distance(pp, c);
            PlayerLook look = player.GetComponentInChildren<PlayerLook>();
            ControllerRumble rumble = player.GetComponentInChildren<ControllerRumble>();
            float near = Mathf.Clamp01(1f - d / (radius * 2.5f));
            if (look) look.AddTremor(near * 1.2f);
            if (rumble) rumble.Shake(near, near * 0.8f, 0.5f);
            if (d <= radius && Clear(c, pp, player.transform))
            {
                PlayerHealth health = player.GetComponentInChildren<PlayerHealth>();
                PlayerKnockdown knock = player.GetComponentInChildren<PlayerKnockdown>();
                float falloff = 1f - Mathf.Clamp01(d / radius) * 0.7f;
                if (health) health.TakeDamage(playerDamage * falloff);
                if (look) look.AddShake(1.2f, pp - c, true);
                if (knock && d <= playerKnockdownRadius) knock.TryKnockDown(c, -1);
            }
        }

        // loose objects, walls, other barrels
        var pushed = new HashSet<Rigidbody>();
        foreach (Collider col in Physics.OverlapSphere(c, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!col) continue;
            ExplodingBarrel other = col.GetComponentInParent<ExplodingBarrel>();
            if (other && other != this) { other.ExplodeAfter(Random.Range(0.12f, 0.3f)); continue; }
            if (breakWalls)
            {
                BreakableWall wall = col.GetComponentInParent<BreakableWall>();
                if (wall && !wall.IsBroken && Vector3.Distance(col.ClosestPoint(c), c) <= radius * 0.5f) { wall.Break(c); continue; }
            }
            Rigidbody rb = col.attachedRigidbody;
            if (rb && !rb.isKinematic && pushed.Add(rb))
                rb.AddExplosionForce(physicsForce, c, radius, 0.6f, ForceMode.Impulse);
        }
    }

    // Nothing solid (a wall) between the blast and the target.
    bool Clear(Vector3 from, Vector3 to, Transform target)
    {
        Vector3 d = to - from;
        foreach (RaycastHit h in Physics.RaycastAll(from, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(transform) || (target && h.collider.transform.IsChildOf(target))) continue;
            if (h.rigidbody && !h.rigidbody.isKinematic) continue;   // loose stuff doesn't shelter you
            if (h.collider.GetComponentInParent<ZombieAI>() || h.collider.GetComponentInParent<BossAI>()) continue;
            return false;
        }
        return true;
    }

    // Fireball, smoke, sparks, a flash of light and the bang.
    void Effects(Vector3 c)
    {
        AudioClip clip = explodeSound ? explodeSound : Resources.Load<AudioClip>("Barrel/barrel_explode");
        if (clip)
        {
            var go = new GameObject("Barrel Explosion Sound");
            go.transform.position = c;
            AudioSource a = go.AddComponent<AudioSource>();
            a.clip = clip;
            a.spatialBlend = 1f;
            a.minDistance = 4f;
            a.maxDistance = 60f;
            a.volume = volume;
            a.pitch = Random.Range(0.94f, 1.04f);
            a.Play();
            Destroy(go, clip.length + 0.5f);
        }

        var fx = new GameObject("Barrel Explosion");
        fx.transform.position = c;
        Material mat = ParticleMat();
        Burst(fx.transform, mat, 60, fireColor, new Color(0.25f, 0.08f, 0.02f), 0.6f, 1.6f, 3f, 7f, 0.5f, -0.2f);           // fireball
        Burst(fx.transform, mat, 40, new Color(0.18f, 0.17f, 0.16f, 0.8f), new Color(0.1f, 0.1f, 0.1f, 0f), 1f, 3f, 1f, 3f, 2.5f, -0.05f);   // smoke
        Burst(fx.transform, mat, 50, new Color(1f, 0.85f, 0.4f), new Color(1f, 0.3f, 0f), 0.05f, 0.1f, 8f, 16f, 0.9f, 1f);     // sparks

        Light flash = fx.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.color = fireColor;
        flash.range = radius * 2.5f;
        flash.intensity = 8f;
        flash.shadows = LightShadows.None;
        fx.AddComponent<FadeLight>();
        Destroy(fx, 6f);
    }

    static Material particleMat;

    static Material ParticleMat()
    {
        if (particleMat) return particleMat;
        Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (!sh) sh = Shader.Find("Sprites/Default");
        particleMat = new Material(sh);
        // soft round puff
        const int n = 32;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - 15.5f) / 15.5f, dy = (y - 15.5f) / 15.5f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        t.Apply();
        if (particleMat.HasProperty("_BaseMap")) particleMat.SetTexture("_BaseMap", t);
        particleMat.mainTexture = t;
        if (particleMat.HasProperty("_Surface")) particleMat.SetFloat("_Surface", 1f);
        particleMat.SetOverrideTag("RenderType", "Transparent");
        particleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        particleMat.renderQueue = 3000;
        if (particleMat.HasProperty("_SrcBlend")) particleMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (particleMat.HasProperty("_DstBlend")) particleMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (particleMat.HasProperty("_ZWrite")) particleMat.SetFloat("_ZWrite", 0f);
        return particleMat;
    }

    static void Burst(Transform parent, Material mat, int count, Color start, Color end, float sizeMin, float sizeMax,
                      float speedMin, float speedMax, float life, float gravity)
    {
        var go = new GameObject("Burst");
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 0.2f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        main.startColor = start;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.3f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
                  new[] { new GradientAlphaKey(start.a, 0f), new GradientAlphaKey(start.a * 0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.6f)));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ps.Play();
    }
}
