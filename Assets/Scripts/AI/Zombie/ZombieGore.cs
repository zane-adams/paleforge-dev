using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Gore effects for zombies: blood sprays, flesh chunks, wounds, stumps and severed limbs.
// Everything is built in code (low-poly, PS1 friendly), so there's nothing to set up.
public static class ZombieGore
{
    public static int maxGibs = 60;           // oldest chunks/limbs are removed past this
    public static float gibLifetime = 40f;

    static Material fleshMat, darkMat, boneMat, bloodParticleMat;
    static Mesh[] chunkMeshes;
    static ParticleSystem blood;
    static readonly Queue<GameObject> gibs = new Queue<GameObject>();
    static readonly List<(Collider col, float time)> recentLimbs = new List<(Collider col, float time)>();

    // The player never bumps into gore (it would trip them up or let them stand on it).
    static CharacterController playerController;
    static void IgnorePlayer(Collider c)
    {
        if (!c) return;
        if (!playerController)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            playerController = p ? p.GetComponentInChildren<CharacterController>() : null;
        }
        if (playerController) Physics.IgnoreCollision(c, playerController);
    }

    static readonly Color BloodColor = new Color(0.32f, 0.01f, 0.01f);

    // Removes every chunk and cut-off limb lying around (player respawned).
    public static void ClearAll()
    {
        while (gibs.Count > 0)
        {
            GameObject g = gibs.Dequeue();
            if (g) Object.Destroy(g);
        }
    }

    // ---------------- Blood ----------------

    // A burst of blood droplets at 'point', thrown mostly along 'direction'.
    public static void Blood(Vector3 point, Vector3 direction, int count, float speed = 2.5f, float spread = 0.6f)
    {
        ParticleSystem ps = BloodSystem();
        if (direction.sqrMagnitude < 0.0001f) direction = Vector3.up;
        direction.Normalize();

        var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
        for (int i = 0; i < count; i++)
        {
            Vector3 dir = (direction + Random.insideUnitSphere * spread).normalized;
            p.position = point + Random.insideUnitSphere * 0.03f;
            p.velocity = dir * speed * Random.Range(0.4f, 1.2f);
            p.startSize = Random.Range(0.025f, 0.07f);
            p.startLifetime = Random.Range(0.5f, 1.1f);
            p.startColor = BloodColor * Random.Range(0.7f, 1.2f);
            ps.Emit(p, 1);
        }
    }

    static ParticleSystem BloodSystem()
    {
        if (blood) return blood;

        GameObject go = new GameObject("Zombie Blood");
        blood = go.AddComponent<ParticleSystem>();
        blood.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = blood.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 1.6f;
        main.maxParticles = 1500;
        main.startSpeed = 0f;

        ParticleSystem.EmissionModule em = blood.emission;
        em.enabled = false;
        ParticleSystem.ShapeModule shape = blood.shape;
        shape.enabled = false;

        ParticleSystem.CollisionModule col = blood.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D;
        col.dampen = 0.9f;
        col.bounce = 0.05f;
        col.lifetimeLoss = 0.3f;
        col.quality = ParticleSystemCollisionQuality.Low;

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.material = BloodParticleMaterial();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return blood;
    }

    // A pumping spray of blood from a stump. Stops on its own.
    public static ParticleSystem Spurt(Transform parent, Vector3 worldPos, Vector3 worldDir, float duration = 3f)
    {
        GameObject go = new GameObject("Blood Spurt");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(worldPos, Quaternion.LookRotation(worldDir.sqrMagnitude > 0.0001f ? worldDir : Vector3.up));

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.duration = duration;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
        main.startColor = BloodColor;
        main.gravityModifier = 1.6f;
        main.stopAction = ParticleSystemStopAction.Destroy;

        ParticleSystem.EmissionModule em = ps.emission;
        // pulses like a heartbeat and fades out
        AnimationCurve pulse = new AnimationCurve();
        for (float t = 0f; t <= 1.001f; t += 0.0625f)
        {
            float beat = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 5f));
            pulse.AddKey(t, beat * (1f - t));
        }
        em.rateOverTime = new ParticleSystem.MinMaxCurve(90f, pulse);

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = 0.01f;

        ParticleSystem.CollisionModule col = ps.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.dampen = 0.9f;
        col.bounce = 0.05f;
        col.quality = ParticleSystemCollisionQuality.Low;

        ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
        r.material = BloodParticleMaterial();
        r.shadowCastingMode = ShadowCastingMode.Off;

        ps.Play();
        return ps;
    }

    // ---------------- Chunks ----------------

    // Flesh chunks fly out of 'point' along 'direction' (the way the bullet was going).
    public static void Chunks(Vector3 point, Vector3 direction, int count, float size, float speed = 3f)
    {
        for (int i = 0; i < count; i++)
        {
            bool bone = Random.value < 0.2f;
            float s = size * Random.Range(0.6f, 1.3f);
            GameObject g = NewChunk(bone ? BoneMaterial() : FleshMaterial(), s);
            g.transform.SetPositionAndRotation(point + Random.insideUnitSphere * size, Random.rotation);

            Rigidbody rb = g.GetComponent<Rigidbody>();
            Vector3 dir = (direction.normalized + Random.insideUnitSphere * 0.7f + Vector3.up * 0.3f).normalized;
            rb.linearVelocity = dir * speed * Random.Range(0.5f, 1.3f);
            rb.angularVelocity = Random.insideUnitSphere * 15f;
        }
        Blood(point, direction, count * 6, speed * 0.9f);
    }

    static GameObject NewChunk(Material mat, float size)
    {
        GameObject g = new GameObject("Gib");
        g.AddComponent<MeshFilter>().sharedMesh = ChunkMesh();
        MeshRenderer mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        g.transform.localScale = new Vector3(size, size * Random.Range(0.6f, 1f), size * Random.Range(0.7f, 1.2f));

        BoxCollider box = g.AddComponent<BoxCollider>();
        box.size = Vector3.one * 0.9f;
        IgnorePlayer(box);   // and through flesh chunks
        Rigidbody rb = g.AddComponent<Rigidbody>();
        rb.mass = 0.15f;
        rb.linearDamping = 0.2f;
        rb.angularDamping = 1.5f;
        rb.maxDepenetrationVelocity = 1.5f;   // spawned inside the body: eases out instead of being fired off
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        g.AddComponent<ImpactClink>(); // bullets pass through it
        Track(g);
        return g;
    }

    // A dark lump stuck to the body where a chunk was blown out.
    public static GameObject Wound(Transform bone, Vector3 point, Vector3 normal, float size)
    {
        GameObject g = new GameObject("Wound");
        g.AddComponent<MeshFilter>().sharedMesh = ChunkMesh();
        MeshRenderer mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterial = DarkMaterial();
        mr.shadowCastingMode = ShadowCastingMode.Off;
        g.transform.SetPositionAndRotation(point, Quaternion.LookRotation(normal.sqrMagnitude > 0.0001f ? normal : Vector3.up) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        g.transform.SetParent(bone, true);
        SetWorldScale(g.transform, new Vector3(size, size, size * 0.45f));
        return g;
    }

    // A ragged red cap where a limb (or the head) used to be.
    public static GameObject Stump(Transform parentBone, Vector3 point, Vector3 outward, float size)
    {
        GameObject g = new GameObject("Stump");
        g.transform.SetParent(parentBone, false);
        g.transform.SetPositionAndRotation(point, Quaternion.LookRotation(outward.sqrMagnitude > 0.0001f ? outward : Vector3.up));

        GameObject flesh = new GameObject("Flesh");
        flesh.transform.SetParent(g.transform, false);
        flesh.AddComponent<MeshFilter>().sharedMesh = ChunkMesh();
        MeshRenderer mr = flesh.AddComponent<MeshRenderer>();
        mr.sharedMaterial = FleshMaterial();
        mr.shadowCastingMode = ShadowCastingMode.Off;
        SetWorldScale(flesh.transform, new Vector3(size, size, size * 0.6f));

        GameObject bone = new GameObject("Bone");
        bone.transform.SetParent(g.transform, false);
        bone.transform.localPosition = Vector3.zero;
        bone.AddComponent<MeshFilter>().sharedMesh = ChunkMesh();
        MeshRenderer br = bone.AddComponent<MeshRenderer>();
        br.sharedMaterial = BoneMaterial();
        br.shadowCastingMode = ShadowCastingMode.Off;
        SetWorldScale(bone.transform, new Vector3(size * 0.3f, size * 0.3f, size * 0.9f));

        Spurt(g.transform, point, outward);
        return g;
    }

    static void SetWorldScale(Transform t, Vector3 worldScale)
    {
        Vector3 p = t.parent ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(
            worldScale.x / Mathf.Max(Mathf.Abs(p.x), 0.0001f),
            worldScale.y / Mathf.Max(Mathf.Abs(p.y), 0.0001f),
            worldScale.z / Mathf.Max(Mathf.Abs(p.z), 0.0001f));
    }

    // ---------------- Severed limbs ----------------

    // Cuts the part of the zombie's mesh skinned to 'chain' (a bone and everything below it)
    // out into a separate physics object. Call before hiding the bone.
    public static GameObject SeveredLimb(SkinnedMeshRenderer[] renderers, HashSet<Transform> chain,
                                         Vector3 velocity, Vector3 angularVelocity)
    {
        GameObject limb = null;
        Bounds worldBounds = default;
        bool hasBounds = false;

        foreach (SkinnedMeshRenderer smr in renderers)
        {
            if (!smr || !smr.sharedMesh || !smr.enabled) continue;
            Transform[] bones = smr.bones;
            if (bones == null || bones.Length == 0) continue;

            bool[] inChain = new bool[bones.Length];
            bool any = false;
            for (int i = 0; i < bones.Length; i++)
            {
                inChain[i] = bones[i] && chain.Contains(bones[i]);
                any |= inChain[i];
            }
            if (!any) continue;

            BoneWeight[] weights = smr.sharedMesh.boneWeights;
            if (weights == null || weights.Length == 0) continue;

            // skin the mesh ourselves, straight into world space (bone matrices x bind poses), so the cut-off
            // part lands exactly where it was on the body whatever scale or rotation the model was imported with
            Mesh baked = smr.sharedMesh;
            Vector3[] local = baked.vertices;
            Vector3[] localN = baked.normals;
            Vector2[] uvs = baked.uv;
            Matrix4x4[] bind = baked.bindposes;
            if (weights.Length != local.Length || bind.Length != bones.Length) continue;
            var skin = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                skin[i] = (bones[i] ? bones[i].localToWorldMatrix : smr.transform.localToWorldMatrix) * bind[i];
            Vector3[] verts = new Vector3[local.Length];
            Vector3[] norms = new Vector3[localN.Length == local.Length ? local.Length : 0];
            for (int v = 0; v < local.Length; v++)
            {
                BoneWeight w = weights[v];
                Vector3 pos = skin[w.boneIndex0].MultiplyPoint3x4(local[v]) * w.weight0
                            + skin[w.boneIndex1].MultiplyPoint3x4(local[v]) * w.weight1
                            + skin[w.boneIndex2].MultiplyPoint3x4(local[v]) * w.weight2
                            + skin[w.boneIndex3].MultiplyPoint3x4(local[v]) * w.weight3;
                float total = w.weight0 + w.weight1 + w.weight2 + w.weight3;
                verts[v] = total > 0.0001f ? pos / total : smr.transform.TransformPoint(local[v]);
                if (norms.Length > 0)
                {
                    Vector3 n = skin[w.boneIndex0].MultiplyVector(localN[v]) * w.weight0
                              + skin[w.boneIndex1].MultiplyVector(localN[v]) * w.weight1
                              + skin[w.boneIndex2].MultiplyVector(localN[v]) * w.weight2
                              + skin[w.boneIndex3].MultiplyVector(localN[v]) * w.weight3;
                    norms[v] = n.sqrMagnitude > 0f ? n.normalized : Vector3.up;
                }
            }

            // a vertex belongs to the limb if most of its weight is on bones in the chain
            bool[] vIn = new bool[verts.Length];
            for (int v = 0; v < verts.Length; v++)
            {
                BoneWeight w = weights[v];
                float inside = 0f;
                if (inChain[w.boneIndex0]) inside += w.weight0;
                if (inChain[w.boneIndex1]) inside += w.weight1;
                if (inChain[w.boneIndex2]) inside += w.weight2;
                if (inChain[w.boneIndex3]) inside += w.weight3;
                vIn[v] = inside >= 0.5f;
            }

            var remap = new Dictionary<int, int>();
            var newVerts = new List<Vector3>();
            var newNorms = new List<Vector3>();
            var newUvs = new List<Vector2>();
            var subTris = new List<List<int>>();
            var subMats = new List<Material>();
            Material[] mats = smr.sharedMaterials;

            for (int sub = 0; sub < baked.subMeshCount; sub++)
            {
                int[] tris = baked.GetTriangles(sub);
                List<int> keep = null;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    int count = (vIn[a] ? 1 : 0) + (vIn[b] ? 1 : 0) + (vIn[c] ? 1 : 0);
                    if (count < 2) continue;
                    if (keep == null) keep = new List<int>();
                    keep.Add(Remap(a, remap, newVerts, newNorms, newUvs, verts, norms, uvs));
                    keep.Add(Remap(b, remap, newVerts, newNorms, newUvs, verts, norms, uvs));
                    keep.Add(Remap(c, remap, newVerts, newNorms, newUvs, verts, norms, uvs));
                }
                if (keep == null) continue;
                subTris.Add(keep);
                subMats.Add(mats.Length > 0 ? mats[Mathf.Min(sub, mats.Length - 1)] : FleshMaterial());
            }

            if (subTris.Count == 0) continue;

            Mesh m = new Mesh { name = "Severed Limb" };
            if (newVerts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(newVerts);
            if (newNorms.Count == newVerts.Count) m.SetNormals(newNorms);
            if (newUvs.Count == newVerts.Count) m.SetUVs(0, newUvs);
            m.subMeshCount = subTris.Count;
            for (int i = 0; i < subTris.Count; i++) m.SetTriangles(subTris[i], i);
            if (newNorms.Count != newVerts.Count) m.RecalculateNormals();
            m.RecalculateBounds();

            if (!limb) limb = new GameObject("Severed Limb");

            GameObject part = new GameObject(smr.name);   // the mesh is already in world space
            part.transform.SetParent(limb.transform, true);
            part.AddComponent<MeshFilter>().sharedMesh = m;
            MeshRenderer mr = part.AddComponent<MeshRenderer>();
            mr.sharedMaterials = subMats.ToArray();
            mr.shadowCastingMode = smr.shadowCastingMode;

            Bounds wb = TransformBounds(m.bounds, part.transform);
            if (!hasBounds) { worldBounds = wb; hasBounds = true; }
            else worldBounds.Encapsulate(wb);
        }

        if (!limb) return null;

        // centre the root on the limb so it spins around its middle
        Vector3 centre = worldBounds.center;
        var children = new List<Transform>();
        foreach (Transform c in limb.transform) children.Add(c);
        foreach (Transform c in children) c.SetParent(null, true);
        limb.transform.position = centre;
        foreach (Transform c in children) c.SetParent(limb.transform, true);

        BoxCollider box = limb.AddComponent<BoxCollider>();
        box.size = Vector3.Max(worldBounds.size * 0.85f, Vector3.one * 0.05f);

        // it starts inside the body it came off (and the other limbs coming off with it): don't let the physics
        // shove them apart at huge speed, which fired limbs off through the walls
        ZombieAI owner = null;
        foreach (SkinnedMeshRenderer smr in renderers) if (smr) { owner = smr.GetComponentInParent<ZombieAI>(); break; }
        if (owner)
            foreach (Collider c in owner.GetComponentsInChildren<Collider>(true))
                if (c && c != box) Physics.IgnoreCollision(box, c);
        recentLimbs.RemoveAll(x => !x.col || Time.time - x.time > 0.3f);
        foreach (var other in recentLimbs) Physics.IgnoreCollision(box, other.col);
        recentLimbs.Add((box, Time.time));
        IgnorePlayer(box);   // you walk straight through cut-off limbs

        Rigidbody rb = limb.AddComponent<Rigidbody>();
        rb.maxDepenetrationVelocity = 1.5f;
        rb.mass = 2.5f;
        rb.angularDamping = 0.8f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        rb.linearVelocity = velocity;
        rb.angularVelocity = angularVelocity;
        limb.AddComponent<ImpactClink>(); // bullets pass through it
        Track(limb);
        return limb;
    }

    static int Remap(int i, Dictionary<int, int> remap, List<Vector3> newVerts, List<Vector3> newNorms, List<Vector2> newUvs,
                     Vector3[] verts, Vector3[] norms, Vector2[] uvs)
    {
        if (remap.TryGetValue(i, out int n)) return n;
        n = newVerts.Count;
        remap[i] = n;
        newVerts.Add(verts[i]);
        if (norms != null && norms.Length == verts.Length) newNorms.Add(norms[i]);
        if (uvs != null && uvs.Length == verts.Length) newUvs.Add(uvs[i]);
        return n;
    }

    static Bounds TransformBounds(Bounds b, Transform t)
    {
        Vector3 c = t.TransformPoint(b.center);
        Vector3 e = b.extents;
        Vector3 ax = t.TransformVector(e.x, 0f, 0f), ay = t.TransformVector(0f, e.y, 0f), az = t.TransformVector(0f, 0f, e.z);
        Vector3 size = new Vector3(
            Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x),
            Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
            Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
        return new Bounds(c, size * 2f);
    }

    static void Track(GameObject g)
    {
        Object.Destroy(g, gibLifetime);
        gibs.Enqueue(g);
        while (gibs.Count > maxGibs)
        {
            GameObject old = gibs.Dequeue();
            if (old) Object.Destroy(old);
        }
    }

    // ---------------- Meshes & materials ----------------

    // A few lumpy, flat-shaded low-poly chunks.
    static Mesh ChunkMesh()
    {
        if (chunkMeshes == null)
        {
            chunkMeshes = new Mesh[4];
            Random.State saved = Random.state;
            Random.InitState(1234);
            for (int i = 0; i < chunkMeshes.Length; i++) chunkMeshes[i] = BuildChunk();
            Random.state = saved;
        }
        return chunkMeshes[Random.Range(0, chunkMeshes.Length)];
    }

    static Mesh BuildChunk()
    {
        // an octahedron with jittered points, flat shaded (no shared vertices)
        Vector3[] p =
        {
            new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1, 0),
            new Vector3(0, -1, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1)
        };
        for (int i = 0; i < p.Length; i++) p[i] = p[i] * Random.Range(0.35f, 0.6f) + Random.insideUnitSphere * 0.12f;
        int[] f = { 0, 2, 4, 4, 2, 1, 1, 2, 5, 5, 2, 0, 4, 3, 0, 1, 3, 4, 5, 3, 1, 0, 3, 5 };

        var v = new Vector3[f.Length];
        var t = new int[f.Length];
        for (int i = 0; i < f.Length; i++) { v[i] = p[f[i]]; t[i] = i; }
        Mesh m = new Mesh { name = "Gib" };
        m.vertices = v;
        m.triangles = t;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static Material FleshMaterial() => fleshMat ? fleshMat : (fleshMat = Lit(new Color(0.42f, 0.05f, 0.05f)));
    static Material DarkMaterial() => darkMat ? darkMat : (darkMat = Lit(new Color(0.13f, 0.01f, 0.01f)));
    static Material BoneMaterial() => boneMat ? boneMat : (boneMat = Lit(new Color(0.75f, 0.7f, 0.6f)));

    static Material BloodParticleMaterial()
    {
        if (bloodParticleMat) return bloodParticleMat;
        bloodParticleMat = new Material(Shader.Find("Sprites/Default"));
        bloodParticleMat.color = Color.white;
        return bloodParticleMat;
    }

    static Material Lit(Color c)
    {
        Shader s = Shader.Find("PS1/Lit");
        if (!s) s = Shader.Find("Universal Render Pipeline/Lit");
        if (!s) s = Shader.Find("Standard");
        Material m = new Material(s);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.3f);
        return m;
    }
}
