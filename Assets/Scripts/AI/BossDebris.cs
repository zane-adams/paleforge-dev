using UnityEngine;

// Added by BossAI to something it throws (a chunk of floor or a loose object).
// Hurts the player if it hits them. Shoot it in the air to break it (or knock a loose object off course).
public class BossDebris : MonoBehaviour, IShootable
{
    [HideInInspector] public BossAI boss;
    [HideInInspector] public Transform player;
    [HideInInspector] public bool isChunk;    // made by the boss: breaks apart. A loose prop just gets knocked away.
    [HideInInspector] public bool armed;      // only dangerous while flying at the player
    [HideInInspector] public float hitRadius = 0.8f;
    [HideInInspector] public float damage = 20f;
    [HideInInspector] public bool knocksDown = true;

    private float flying, curveTime;
    private Vector3 curve;   // extra sideways pull, so throws can bend around pillars
    private Rigidbody rb;

    void Awake() => rb = GetComponent<Rigidbody>();

    public void Launch(Vector3 velocity) => Launch(velocity, Vector3.zero, 0f);

    // curve: extra acceleration applied for 'curveFor' seconds (the planned flight time).
    public void Launch(Vector3 velocity, Vector3 curveAccel, float curveFor)
    {
        curve = curveAccel;
        curveTime = curveFor;
        if (!rb) rb = GetComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.linearVelocity = velocity;
        rb.angularVelocity = Random.insideUnitSphere * 8f;
        armed = true;
        flying = 0f;
    }

    void FixedUpdate()
    {
        if (armed && rb && !rb.isKinematic && curve != Vector3.zero && flying < curveTime)
            rb.AddForce(curve, ForceMode.Acceleration);
    }

    void Update()
    {
        if (!armed) return;
        flying += Time.deltaTime;
        // close enough to the player's body counts as a hit (the player's controller isn't always a solid hit)
        if (player && (player.position + Vector3.up * 1f - transform.position).sqrMagnitude < hitRadius * hitRadius)
        {
            armed = false;
            if (boss) boss.DebrisHitPlayer(this);
            if (isChunk) Shatter();
        }
        if (flying > 6f) { armed = false; if (isChunk) Shatter(); }
    }

    void OnCollisionEnter(Collision c)
    {
        if (!armed || flying < 0.05f) return;
        // scraping the ceiling doesn't stop it: it keeps flying
        if (c.contactCount > 0 && c.GetContact(0).normal.y < -0.5f) return;
        armed = false;
        bool hitPlayer = player && c.collider.transform.IsChildOf(player);
        if (boss)
        {
            if (hitPlayer) boss.DebrisHitPlayer(this);
            else boss.DebrisLanded(this);
        }
        if (isChunk) Shatter();
    }

    public void OnShot(RaycastHit hit, Vector3 direction, float damage)
    {
        if (!armed) return;
        armed = false;
        if (boss) boss.DebrisShot(this);
        if (isChunk) Shatter();
        else if (rb) rb.AddForce((direction + Vector3.up * 0.6f).normalized * 6f, ForceMode.VelocityChange);   // knocked off course
    }

    // Breaks into a few pieces that tumble away and disappear.
    public void Shatter()
    {
        Renderer mine = GetComponent<Renderer>();
        Material mat = mine ? mine.sharedMaterial : null;
        Vector3 v = rb ? rb.linearVelocity * 0.3f : Vector3.zero;
        float size = transform.lossyScale.x;
        for (int k = 0; k < 7; k++)
        {
            GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name = "Debris Piece";
            piece.transform.position = transform.position + Random.insideUnitSphere * size * 0.3f;
            piece.transform.rotation = Random.rotation;
            piece.transform.localScale = Vector3.one * size * Random.Range(0.18f, 0.35f);
            if (mat) piece.GetComponent<Renderer>().sharedMaterial = mat;
            Rigidbody p = piece.AddComponent<Rigidbody>();
            p.mass = 2f;
            p.linearVelocity = v + Random.insideUnitSphere * 4f + Vector3.up * 2f;
            p.angularVelocity = Random.insideUnitSphere * 10f;
            Destroy(piece, Random.Range(2.5f, 4f));
        }
        Destroy(gameObject);
    }
}
