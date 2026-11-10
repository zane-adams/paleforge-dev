using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Ankle-deep water. Put this on the flat water mesh stretched across the floor.
//   - Murky, see-through water with a slow shimmer (Style Surface, replaces the mesh's material).
//   - Splashes, spray and ripple rings when the player, the boss and zombies step in it, with real splash sounds.
//   - Bodies, chunks, barrels and shell casings that land in it splash too, and so do bullets that hit under it.
//   - The boss's tentacle ball throws up spray and waves as it rolls through.
//   - Drips from the ceiling make little rings now and then.
// The mesh's own collider is switched off, so you walk through the water on the floor below.
// Sounds: Audio/Resources/Water (CC0, see CREDITS.txt there).
public class ShallowWater : MonoBehaviour
{
    [Header("Surface")]
    [Tooltip("Give the mesh a murky, see-through water material. Off = keep your own material.")]
    public bool styleSurface = true;
    [Tooltip("Colour of the water. Alpha = how murky (1 = can't see the floor).")]
    public Color waterColor = new Color(0.13f, 0.16f, 0.12f, 0.78f);
    [Range(0f, 1f)] public float smoothness = 0.9f;
    [Tooltip("How strong the little waves on the surface are.")]
    public float waveStrength = 0.5f;
    [Tooltip("How fast the surface drifts.")]
    public float flowSpeed = 0.025f;
    [Tooltip("Size of the wave pattern in metres (works out the tiling from the mesh size).")]
    public float waveSize = 2.5f;
    [Tooltip("Switch off the mesh's collider so bullets and feet go through to the floor below.")]
    public bool removeCollider = true;

    [Header("PS1 Look")]
    [Tooltip("PS1 water: flat colour bands, low-res sliding ripples, wobbly vertices and sparkles. Off = smooth modern water.")]
    public bool ps1Style = true;
    [Tooltip("Filled in automatically (PS1/Water). Keeps the shader in builds.")]
    public Shader ps1WaterShader;
    [Tooltip("Colour of the ripples (Water Color is the dark part between them).")]
    public Color ps1RippleColor = new Color(0.3f, 0.37f, 0.28f, 0.85f);
    public Color sparkleColor = new Color(0.85f, 0.9f, 0.8f, 1f);
    [Tooltip("Higher = fewer sparkles.")]
    [Range(0.5f, 1f)] public float sparkleThreshold = 0.86f;
    [Tooltip("How many flat colour bands the water is drawn with.")]
    [Range(2, 10)] public int colorBands = 5;
    [Tooltip("Size of the ripple pattern in metres.")]
    public float rippleSize = 2f;
    [Tooltip("How fast the ripples slide.")]
    public float rippleSpeed = 0.04f;
    [Tooltip("How high the surface bobs up and down (metres).")]
    public float vertexWaves = 0.015f;
    [Tooltip("Brighter on the crests, darker in the dips, per vertex.")]
    [Range(0f, 1f)] public float shimmer = 0.3f;
    [Tooltip("Rebuild the mesh as a grid (same shape) so the waves, shimmer and wobble have vertices to work with.")]
    public bool subdivide = true;
    [Tooltip("Size of each grid square in metres.")]
    public float gridSize = 0.75f;

    [Header("Splashes")]
    [Tooltip("Makes every splash bigger or smaller.")]
    public float splashScale = 1f;
    public Color splashColor = new Color(0.72f, 0.77f, 0.7f, 0.8f);
    public Color rippleColor = new Color(0.78f, 0.83f, 0.76f, 0.5f);
    [Tooltip("How far under the surface something can be and still be in the water.")]
    public float depth = 1f;

    [Header("Sound")]
    [Tooltip("Overall splash volume.")]
    [Range(0f, 1f)] public float splashVolume = 0.35f;
    [Tooltip("Dampens the splashes (cuts the bright, sharp part). Lower = more muffled. 22000 = off.")]
    public float dampen = 1800f;
    [Tooltip("Splashes further away than this (metres) can't be heard.")]
    public float hearingDistance = 25f;
    [Tooltip("Empty = the built-in sounds in Audio/Resources/Water.")]
    public AudioClip[] stepSounds, bigSounds, smallSounds, dripSounds;

    [Header("Drips")]
    [Tooltip("Water dripping from the ceiling makes rings now and then.")]
    public bool drips = true;
    [Tooltip("Seconds between drips (random between the two).")]
    public Vector2 dripInterval = new Vector2(0.4f, 1.8f);
    [Range(0f, 1f)] public float dripSoundChance = 0.35f;

    public enum Kind { Step, Big, Small, Bullet, Drip }

    public static readonly List<ShallowWater> All = new List<ShallowWater>();

    private Bounds area;
    private float surfaceY;
    private Material surfaceMat;
    private bool ps1Surface;
    private Vector2 tiling, flow;
    private ParticleSystem drops, rings;
    private AudioSource[] pool;
    private int poolNext;
    private AudioSource flat;
    private float nextDrip, nextScan, nextCleanup, nextBossScan;
    private int soundsThisWindow;
    private float soundWindowEnd;
    private readonly Collider[] overlap = new Collider[256];
    private readonly Dictionary<Object, float> cooldown = new Dictionary<Object, float>();
    private BossAI[] bosses = new BossAI[0];
    private readonly Dictionary<BossAI, BallTrack> balls = new Dictionary<BossAI, BallTrack>();
    private class BallTrack { public Vector3 last; public float spray, ring, sound; public bool has; }
    private AudioClip lastClip;

    private static Dictionary<string, AudioClip[]> builtIn;

    // ======================================================================
    // Setup
    // ======================================================================

    void OnEnable() => All.Add(this);
    void OnDisable() => All.Remove(this);

    void Start()
    {
        Renderer r = GetComponent<Renderer>();
        if (!r) r = GetComponentInChildren<Renderer>();
        if (!r) { Debug.LogWarning($"ShallowWater '{name}': put this on the water mesh.", this); enabled = false; return; }
        area = r.bounds;
        surfaceY = area.max.y;

        if (removeCollider)
            foreach (Collider c in GetComponentsInChildren<Collider>())
                if (!c.isTrigger) c.enabled = false;

        if (styleSurface)
        {
            if (ps1Style && !ps1WaterShader) ps1WaterShader = Shader.Find("PS1/Water");
            if (ps1Style && ps1WaterShader && ps1WaterShader.isSupported)
            {
                if (subdivide) Subdivide();
                StylePS1(r);
            }
            else StyleSurface(r);
        }
        LoadSounds();
        BuildParticles();
        BuildAudio();
        nextDrip = Time.time + Random.Range(dripInterval.x, dripInterval.y);
    }

    void OnDestroy()
    {
        if (drops) Destroy(drops.gameObject);
        if (rings) Destroy(rings.gameObject);
    }

    // ======================================================================
    // Asking the water things (footsteps and guns call these)
    // ======================================================================

    public float SurfaceY => surfaceY;

    bool InArea(Vector3 p) => p.x >= area.min.x && p.x <= area.max.x && p.z >= area.min.z && p.z <= area.max.z;

    // Is this point in the water (or up to 'above' metres over it)?
    public bool Contains(Vector3 p, float above = 0.4f) => InArea(p) && p.y <= surfaceY + above && p.y >= surfaceY - depth;

    public static ShallowWater At(Vector3 p, float above = 0.4f)
    {
        foreach (ShallowWater w in All) if (w && w.isActiveAndEnabled && w.Contains(p, above)) return w;
        return null;
    }

    // A foot came down. Splashes (with sound) if it's in water and returns true, so the dry step can be quieter.
    // player: the sound plays flat (it's you), not placed in the world.
    public static bool FootDown(Vector3 foot, float size, float loud, bool player)
    {
        ShallowWater w = At(foot, 0.35f);
        if (!w) return false;
        w.Splash(new Vector3(foot.x, w.surfaceY, foot.z), size, Kind.Step, loud, player);
        return true;
    }

    // A bullet hit something under the water: a little spout where it went in.
    public static void BulletHit(Vector3 point, Vector3 dir)
    {
        foreach (ShallowWater w in All)
        {
            if (!w || !w.isActiveAndEnabled || !w.InArea(point)) continue;
            if (point.y > w.surfaceY + 0.02f || point.y < w.surfaceY - w.depth) continue;
            Vector3 at = point;
            if (dir.y < -0.05f) at = point - dir * ((point.y - w.surfaceY) / dir.y);   // back up the shot to the surface
            if (!w.InArea(at)) at = point;
            at.y = w.surfaceY;
            w.Splash(at, 0.4f, Kind.Bullet, 0.6f, false);
            return;
        }
    }

    // ======================================================================
    // Splashes
    // ======================================================================

    public void Splash(Vector3 at, float size, Kind kind, float loud, bool flatSound)
    {
        if (!drops) return;
        size *= splashScale;
        at.y = surfaceY;
        switch (kind)
        {
            case Kind.Step:
                Ring(at, 0.55f * size, 0.75f);
                Ring(at, 0.95f * size, 1.1f);
                Droplets(at, Mathf.RoundToInt(5 + 9 * size), 1.7f * Mathf.Sqrt(size), 0.55f, size);
                Play(stepSounds, at, loud, Mathf.Clamp(1.12f - 0.12f * size, 0.75f, 1.15f), 0.08f, flatSound);
                break;
            case Kind.Big:
                Ring(at, 0.8f * size, 0.9f);
                Ring(at, 1.5f * size, 1.4f);
                Ring(at, 2.3f * size, 1.9f);
                Droplets(at, Mathf.RoundToInt(25 + 25 * size), 3f * Mathf.Sqrt(size), 0.65f, size * 1.4f);
                Droplets(at, Mathf.RoundToInt(8 * size), 4.5f * Mathf.Sqrt(size), 0.15f, size);   // a spout in the middle
                Play(bigSounds, at, loud, Mathf.Clamp(1.1f - 0.1f * size, 0.75f, 1.1f), 0.06f, flatSound);
                break;
            case Kind.Small:
                Ring(at, 0.35f * size + 0.15f, 0.7f);
                Droplets(at, 3, 1.1f, 0.5f, 0.5f);
                Play(smallSounds, at, loud, 1.1f, 0.12f, flatSound);
                break;
            case Kind.Bullet:
                Ring(at, 0.45f, 0.7f);
                Droplets(at, 9, 3.6f, 0.18f, 0.8f);
                Play(smallSounds, at, loud, 1.0f, 0.15f, flatSound);
                break;
            case Kind.Drip:
                Ring(at, 0.3f, 0.9f);
                Ring(at, 0.55f, 1.3f);
                Droplets(at, 2, 0.9f, 0.2f, 0.4f);
                Play(dripSounds, at, loud, 1.05f, 0.2f, flatSound);
                break;
        }
    }

    void Ring(Vector3 at, float size, float life)
    {
        var ep = new ParticleSystem.EmitParams
        {
            position = at + Vector3.up * 0.012f,
            velocity = Vector3.zero,
            startSize = size,
            startLifetime = life,
            startColor = rippleColor,
            rotation = Random.Range(0f, 360f)
        };
        rings.Emit(ep, 1);
    }

    void Droplets(Vector3 at, int count, float speed, float spread, float size)
    {
        float g = Physics.gravity.magnitude * drops.main.gravityModifier.constant;
        var ep = new ParticleSystem.EmitParams();
        for (int i = 0; i < count; i++)
        {
            Vector2 c = Random.insideUnitCircle;
            Vector3 v = new Vector3(c.x * spread, Random.Range(0.65f, 1f), c.y * spread) * speed * Random.Range(0.55f, 1.1f);
            ep.position = at + new Vector3(c.x, 0f, c.y) * 0.12f * size + Vector3.up * 0.02f;
            ep.velocity = v;
            ep.startLifetime = Mathf.Clamp(2f * v.y / Mathf.Max(0.1f, g), 0.12f, 1.4f);   // gone when it falls back in
            ep.startSize = Random.Range(0.018f, 0.045f) * Mathf.Clamp(Mathf.Sqrt(size), 0.6f, 1.6f);
            ep.startColor = splashColor;
            drops.Emit(ep, 1);
        }
    }

    // ======================================================================
    // Every frame: falling things, the boss's ball, drips, the surface
    // ======================================================================

    void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (surfaceMat && !ps1Surface)
        {
            flow += new Vector2(flowSpeed, flowSpeed * 0.6f) * dt;
            Vector2 sway = new Vector2(Mathf.Sin(Time.time * 0.35f), Mathf.Cos(Time.time * 0.27f)) * 0.04f;
            surfaceMat.SetTextureOffset("_BaseMap", flow + sway);
        }

        if (Time.time >= nextScan) { nextScan = Time.time + 0.04f; ScanFalling(); }
        if (Time.time >= nextCleanup) { nextCleanup = Time.time + 5f; Cleanup(); }
        BossBall(dt);

        if (drips && Time.time >= nextDrip)
        {
            nextDrip = Time.time + Random.Range(dripInterval.x, Mathf.Max(dripInterval.x, dripInterval.y));
            Vector3 p = new Vector3(Random.Range(area.min.x, area.max.x), surfaceY, Random.Range(area.min.z, area.max.z));
            bool sound = Random.value < dripSoundChance;
            Splash(p, 1f, Kind.Drip, sound ? 0.35f : 0f, false);
        }
    }

    // Anything with physics (bodies, chunks, barrels, casings) falling into the water.
    void ScanFalling()
    {
        Vector3 c = new Vector3(area.center.x, surfaceY, area.center.z);
        Vector3 half = new Vector3(area.extents.x, 0.12f, area.extents.z);
        int n = Physics.OverlapBoxNonAlloc(c, half, overlap, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider col = overlap[i];
            Rigidbody rb = col ? col.attachedRigidbody : null;
            if (!rb || rb.isKinematic) continue;
            Vector3 v = rb.linearVelocity;
            if (v.y > -1.3f) continue;   // only things coming down into it

            ZombieAI z = col.GetComponentInParent<ZombieAI>();
            Object key = z ? (Object)z : rb;   // a whole ragdoll splashes once, not once per limb
            if (cooldown.TryGetValue(key, out float until) && Time.time < until) continue;
            cooldown[key] = Time.time + (z ? 0.7f : 0.45f);

            Bounds b = col.bounds;
            Vector3 at = new Vector3(b.center.x, surfaceY, b.center.z);
            if (!InArea(at)) continue;
            float speed = -v.y;
            float size = b.extents.magnitude;
            float loud = Mathf.Clamp(0.35f + speed / 7f, 0.35f, 1f);

            if (z) Splash(at, 1.2f, Kind.Big, loud, false);
            else if (size < 0.07f) Splash(at, 0.3f, Kind.Small, loud * 0.6f, false);
            else if (size > 0.35f || rb.mass >= 15f) Splash(at, Mathf.Clamp(size * 2f, 0.8f, 2f), Kind.Big, loud, false);
            else Splash(at, 0.7f, Kind.Step, loud, false);
        }
    }

    void Cleanup()
    {
        var gone = new List<Object>();
        foreach (var kv in cooldown) if (!kv.Key || Time.time > kv.Value) gone.Add(kv.Key);
        foreach (Object o in gone) cooldown.Remove(o);
    }

    // Phase 2: the tentacle ball rolling through the water throws up spray and waves.
    void BossBall(float dt)
    {
        if (Time.time >= nextBossScan)
        {
            nextBossScan = Time.time + 1f;
            bosses = FindObjectsByType<BossAI>(FindObjectsSortMode.None);
        }
        foreach (BossAI b in bosses)
        {
            if (!b || !b.isActiveAndEnabled || b.Phase < 2 || b.BallRadiusNow < 0.3f) continue;
            float r = b.BallRadiusNow;
            Vector3 bottom = b.BallCenter + Vector3.down * r;
            if (!Contains(bottom, 0.5f)) continue;

            if (!balls.TryGetValue(b, out BallTrack t)) { t = new BallTrack(); balls[b] = t; }
            Vector3 flatPos = new Vector3(bottom.x, surfaceY, bottom.z);
            Vector3 move = t.has ? flatPos - t.last : Vector3.zero;
            t.last = flatPos;
            t.has = true;
            float speed = move.magnitude / dt;
            if (speed > 30f) continue;   // jumped (respawn)
            if (speed < 0.4f) continue;

            Vector3 fwd = move.normalized;
            float contact = r * 0.6f;   // how wide the ball is where it meets the water

            // spray thrown out to the sides and ahead
            t.spray += dt * speed * 18f;
            float g = Physics.gravity.magnitude * drops.main.gravityModifier.constant;
            var ep = new ParticleSystem.EmitParams();
            while (t.spray >= 1f)
            {
                t.spray -= 1f;
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 outDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                if (Vector3.Dot(outDir, fwd) < -0.3f) outDir = -outDir;   // mostly ahead and to the sides
                Vector3 vel = (outDir * Random.Range(1f, 2.2f) + fwd * speed * 0.35f + Vector3.up * Random.Range(1.5f, 3.2f))
                              * Mathf.Clamp(0.6f + speed * 0.08f, 0.6f, 1.6f);
                ep.position = flatPos + outDir * contact + Vector3.up * 0.03f;
                ep.velocity = vel;
                ep.startLifetime = Mathf.Clamp(2f * vel.y / Mathf.Max(0.1f, g), 0.2f, 1.4f);
                ep.startSize = Random.Range(0.025f, 0.06f);
                ep.startColor = splashColor;
                drops.Emit(ep, 1);
            }

            // waves pushed out behind it
            t.ring -= dt;
            if (t.ring <= 0f)
            {
                t.ring = 0.12f;
                Ring(flatPos + Random.insideUnitSphere.Flat() * contact * 0.4f, r * 2.4f, 1.2f);
            }

            // sloshing
            t.sound -= dt;
            if (t.sound <= 0f)
            {
                t.sound = Mathf.Lerp(0.45f, 0.18f, Mathf.Clamp01(speed / 8f));
                Play(stepSounds, flatPos, Mathf.Clamp(0.5f + speed * 0.06f, 0.5f, 1f), 0.8f, 0.1f, false);
            }
        }
    }

    // ======================================================================
    // Sound
    // ======================================================================

    void Play(AudioClip[] set, Vector3 at, float loud, float pitch, float pitchJitter, bool flatSound)
    {
        if (loud <= 0f || set == null || set.Length == 0 || pool == null) return;
        // never a wall of sound (e.g. a shotgun blast into the water)
        if (Time.time >= soundWindowEnd) { soundWindowEnd = Time.time + 0.08f; soundsThisWindow = 0; }
        if (++soundsThisWindow > 4) return;

        AudioClip c = set[Random.Range(0, set.Length)];
        if (c == lastClip && set.Length > 1) c = set[(System.Array.IndexOf(set, c) + 1) % set.Length];
        lastClip = c;

        AudioSource s;
        if (flatSound) s = flat;
        else
        {
            s = pool[poolNext];
            poolNext = (poolNext + 1) % pool.Length;
            s.transform.position = at + Vector3.up * 0.1f;
            s.maxDistance = Mathf.Max(3f, hearingDistance);
        }
        s.pitch = pitch + Random.Range(-pitchJitter, pitchJitter);
        s.PlayOneShot(c, Mathf.Clamp01(loud) * splashVolume);
    }

    void LoadSounds()
    {
        if (builtIn == null)
        {
            builtIn = new Dictionary<string, AudioClip[]>();
            AudioClip[] all = Resources.LoadAll<AudioClip>("Water");
            foreach (string key in new[] { "water_step", "water_big", "water_plop", "water_drip" })
            {
                var list = new List<AudioClip>();
                foreach (AudioClip a in all) if (a.name.StartsWith(key)) list.Add(a);
                builtIn[key] = list.ToArray();
            }
            if (all.Length == 0) Debug.LogWarning("ShallowWater: no sounds found in a Resources/Water folder.");
        }
        if (stepSounds == null || stepSounds.Length == 0) stepSounds = builtIn["water_step"];
        if (bigSounds == null || bigSounds.Length == 0) bigSounds = builtIn["water_big"];
        if (smallSounds == null || smallSounds.Length == 0) smallSounds = builtIn["water_plop"];
        if (dripSounds == null || dripSounds.Length == 0) dripSounds = builtIn["water_drip"];
    }

    void BuildAudio()
    {
        pool = new AudioSource[10];
        for (int i = 0; i < pool.Length; i++)
        {
            GameObject go = new GameObject("Splash Sound");
            go.transform.SetParent(transform, true);
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 2f;
            s.maxDistance = hearingDistance;
            s.dopplerLevel = 0f;
            Dampen(go);
            pool[i] = s;
        }
        flat = gameObject.AddComponent<AudioSource>();
        flat.playOnAwake = false;
        flat.spatialBlend = 0f;
        Dampen(gameObject);
    }

    void Dampen(GameObject go)
    {
        AudioLowPassFilter f = go.AddComponent<AudioLowPassFilter>();
        f.cutoffFrequency = Mathf.Clamp(dampen, 200f, 22000f);
        f.lowpassResonanceQ = 1f;
    }

    // ======================================================================
    // Particles (built in code: little square droplets and flat ripple rings, PS1 style)
    // ======================================================================

    void BuildParticles()
    {
        Material dropMat = new Material(Shader.Find("Sprites/Default")) { name = "Water Droplet" };
        drops = MakeSystem("Water Droplets", dropMat, ParticleSystemRenderMode.Billboard, 1.3f, 1500);
        ParticleSystem.SizeOverLifetimeModule ds = drops.sizeOverLifetime;
        ds.enabled = true;
        ds.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.5f)));

        Material ringMat = new Material(Shader.Find("Sprites/Default")) { name = "Water Ripple", mainTexture = RingTexture() };
        rings = MakeSystem("Water Ripples", ringMat, ParticleSystemRenderMode.HorizontalBillboard, 0f, 400);
        ParticleSystem.SizeOverLifetimeModule rs = rings.sizeOverLifetime;
        rs.enabled = true;
        rs.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.12f, 2.6f, 2.6f), new Keyframe(1f, 1f, 0f, 0f)));
        ParticleSystem.ColorOverLifetimeModule rc = rings.colorOverLifetime;
        rc.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                     new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        rc.color = grad;
    }

    ParticleSystem MakeSystem(string n, Material mat, ParticleSystemRenderMode mode, float gravity, int max)
    {
        GameObject go = new GameObject(n);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = gravity;
        main.maxParticles = max;
        main.startSpeed = 0f;
        ParticleSystem.EmissionModule em = ps.emission;
        em.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;
        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = mode;
        r.material = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        if (mode == ParticleSystemRenderMode.HorizontalBillboard) r.alignment = ParticleSystemRenderSpace.World;
        return ps;
    }

    static Texture2D RingTexture()
    {
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Ripple" };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.84f) / 0.08f);
                a = Mathf.Max(a, 0.35f * Mathf.Clamp01(1f - Mathf.Abs(d - 0.6f) / 0.06f));   // a fainter ring inside
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        return tex;
    }

    // ======================================================================
    // Surface material
    // ======================================================================

#if UNITY_EDITOR
    void OnValidate()
    {
        if (!ps1WaterShader) ps1WaterShader = Shader.Find("PS1/Water");   // a saved reference keeps it in builds
    }
#endif

    void StylePS1(Renderer r)
    {
        Material m = new Material(ps1WaterShader) { name = "PS1 Water (runtime)" };
        m.SetTexture("_MainTex", RippleTexture());
        m.SetColor("_DeepColor", waterColor);
        m.SetColor("_LightColor", ps1RippleColor);
        m.SetColor("_SparkleColor", sparkleColor);
        m.SetFloat("_SparkleThreshold", sparkleThreshold);
        m.SetFloat("_Steps", colorBands);
        m.SetFloat("_TileSize", rippleSize);
        m.SetVector("_Scroll1", new Vector4(rippleSpeed, rippleSpeed * 0.5f, 0f, 0f));
        m.SetVector("_Scroll2", new Vector4(-rippleSpeed * 0.75f, rippleSpeed * 0.9f, 0f, 0f));
        m.SetFloat("_WaveHeight", vertexWaves);
        m.SetFloat("_Shimmer", shimmer);
        m.renderQueue = 2990;   // drawn before the splashes, so they show on top of it
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        surfaceMat = m;
        ps1Surface = true;
    }

    // A 32x32 ripple pattern in a few hard steps, point filtered (chunky pixels).
    static Texture2D RippleTexture()
    {
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, name = "PS1 Ripples" };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (float)x / n, v = (float)y / n;
                float h = Noise(u * 4f, v * 4f, 4) * 0.65f + Noise(u * 8f, v * 8f, 8) * 0.35f;
                float ridge = 1f - Mathf.Abs(h * 2f - 1f);          // bright lines where the noise crosses the middle
                ridge = Mathf.Pow(ridge, 2.2f);
                ridge = Mathf.Floor(ridge * 4f) / 3f;                // 4 hard steps
                px[y * n + x] = new Color(Mathf.Clamp01(ridge), 0f, 0f, 1f);
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // Rebuilds the water mesh as a grid of small squares, keeping its shape (only squares over the old mesh).
    void Subdivide()
    {
        MeshFilter mf = GetComponent<MeshFilter>();
        if (!mf || !mf.sharedMesh) return;

        GameObject probe = new GameObject("Water Shape Probe");
        probe.transform.SetPositionAndRotation(transform.position, transform.rotation);
        probe.transform.localScale = transform.lossyScale;
        MeshCollider shape = probe.AddComponent<MeshCollider>();
        shape.sharedMesh = mf.sharedMesh;
        Physics.SyncTransforms();

        float cell = Mathf.Max(0.2f, gridSize);
        int nx = Mathf.Clamp(Mathf.CeilToInt(area.size.x / cell), 1, 250);
        int nz = Mathf.Clamp(Mathf.CeilToInt(area.size.z / cell), 1, 250);
        float cx = area.size.x / nx, cz = area.size.z / nz;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        var index = new Dictionary<int, int>();
        float reach = area.size.y + 4f;

        int Vert(int i, int j)
        {
            int key = j * (nx + 1) + i;
            if (index.TryGetValue(key, out int at)) return at;
            Vector3 w = new Vector3(area.min.x + i * cx, surfaceY, area.min.z + j * cz);
            verts.Add(transform.InverseTransformPoint(w));
            uvs.Add(new Vector2((float)i / nx, (float)j / nz));
            index[key] = verts.Count - 1;
            return verts.Count - 1;
        }

        for (int j = 0; j < nz; j++)
            for (int i = 0; i < nx; i++)
            {
                Vector3 c = new Vector3(area.min.x + (i + 0.5f) * cx, surfaceY, area.min.z + (j + 0.5f) * cz);
                bool over = shape.Raycast(new Ray(c + Vector3.up * 2f, Vector3.down), out _, reach)
                         || shape.Raycast(new Ray(c - Vector3.up * 2f, Vector3.up), out _, reach);   // either way the faces point
                if (!over) continue;
                int a = Vert(i, j), b = Vert(i, j + 1), d = Vert(i + 1, j + 1), e = Vert(i + 1, j);
                tris.Add(a); tris.Add(b); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(e);
            }
        DestroyImmediate(probe);
        if (tris.Count == 0) return;   // couldn't work out the shape: keep the original mesh

        Mesh m = new Mesh { name = "Water Grid" };
        if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
        m.SetVertices(verts);
        m.SetUVs(0, uvs);
        m.SetTriangles(tris, 0);
        Vector3 up = transform.InverseTransformDirection(Vector3.up).normalized;
        var normals = new Vector3[verts.Count];
        for (int k = 0; k < normals.Length; k++) normals[k] = up;
        m.normals = normals;
        m.RecalculateBounds();
        mf.sharedMesh = m;
    }

    void StyleSurface(Renderer r)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (!sh) { Debug.LogWarning("ShallowWater: URP Lit shader not found, keeping your material.", this); return; }
        Material m = new Material(sh) { name = "Shallow Water (runtime)" };

        m.SetColor("_BaseColor", waterColor);
        m.SetTexture("_BaseMap", MurkTexture());
        m.SetTexture("_BumpMap", WaveNormals());
        m.SetFloat("_BumpScale", waveStrength);
        m.EnableKeyword("_NORMALMAP");
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", 0f);

        // see-through
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_AlphaClip", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.SetShaderPassEnabled("ShadowCaster", false);
        m.renderQueue = 2990;   // drawn before the splashes, so they show on top of it

        // tiling worked out from the mesh's size (assumes its UVs go 0 to 1 across it)
        tiling = new Vector2(Mathf.Max(1f, area.size.x / Mathf.Max(0.2f, waveSize)), Mathf.Max(1f, area.size.z / Mathf.Max(0.2f, waveSize)));
        m.SetTextureScale("_BaseMap", tiling);

        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
        surfaceMat = m;
    }

    // Tileable value noise (wraps at 'period' cells).
    static float Noise(float x, float y, int period)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(x0, y0, period), b = Hash(x0 + 1, y0, period), c = Hash(x0, y0 + 1, period), d = Hash(x0 + 1, y0 + 1, period);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Hash(int x, int y, int period)
    {
        x = ((x % period) + period) % period;
        y = ((y % period) + period) % period;
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return (h & 0xFFFF) / 65535f;
    }

    static float Height(int x, int y, int n)
    {
        float u = (float)x / n, v = (float)y / n;
        return Noise(u * 4f, v * 4f, 4) * 0.6f + Noise(u * 8f, v * 8f, 8) * 0.3f + Noise(u * 16f, v * 16f, 16) * 0.1f;
    }

    static Texture2D WaveNormals()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Water Waves" };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Height((x + 1) % n, y, n) - Height((x - 1 + n) % n, y, n);
                float dy = Height(x, (y + 1) % n, n) - Height(x, (y - 1 + n) % n, n);
                Vector3 nm = new Vector3(-dx * 6f, -dy * 6f, 1f).normalized;
                px[y * n + x] = new Color(nm.x * 0.5f + 0.5f, nm.y * 0.5f + 0.5f, nm.z * 0.5f + 0.5f, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    static Texture2D MurkTexture()
    {
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point, name = "Water Murk" };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float h = Height(x, y, n);
                float v = Mathf.Lerp(0.72f, 1f, h);
                if (Hash(x * 7 + 3, y * 13 + 5, 4096) > 0.985f) v *= 0.7f;   // specks of muck
                px[y * n + x] = new Color(v, v, v, 1f);
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }
}

static class ShallowWaterExt
{
    public static Vector3 Flat(this Vector3 v) { v.y = 0f; return v; }
}
