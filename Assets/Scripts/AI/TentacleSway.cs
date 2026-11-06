using System.Collections.Generic;
using UnityEngine;

// Slow, wavy idle sway for the head tentacles, done in code (no animation clip needed).
// Put this on the boss (the object with the Animator). It finds the tentacle bones by itself.
// Each tentacle sways on its own timing. The motion runs down the tentacle like a wave, and the tips move the most.
//
// Other scripts (BossAI) can also make a tentacle reach out: SetReach(index, amount, target, bend).
// The tentacle then stretches out along a curve so its tip lands on the target, as long as it needs to be.
[DefaultExecutionOrder(100)]   // after the Animator has posed the body
public class TentacleSway : MonoBehaviour
{
    [Header("Bones (found by name if empty)")]
    [Tooltip("The tentacle armature, or the bone all the tentacles grow from ('Base' in your model).")]
    public Transform tentacleRig;
    [Tooltip("Only needed if the tentacles are a separate armature: the bone they ride on (the head).")]
    public Transform head;

    [Header("Sway")]
    [Tooltip("How far each bone bends (degrees). Bones toward the tip bend more.")]
    public float swayAmount = 9f;
    [Tooltip("How fast they sway.")]
    public float speed = 0.35f;
    [Tooltip("How much the tips move compared to the base.")]
    public float tipBoost = 2f;
    [Tooltip("How far behind each bone is from the one before it, so the motion rolls down the tentacle.")]
    [Range(0f, 1f)] public float waveDelay = 0.18f;
    [Tooltip("Random wobble on top of the smooth sway.")]
    [Range(0f, 1f)] public float wobble = 0.5f;

    [Header("Agitation")]
    [Tooltip("0 = calm idle, 1 = writhing. The boss raises this when he attacks or gets hurt.")]
    [Range(0f, 1f)] public float agitation = 0f;
    [Tooltip("Speed and size multiplier at full agitation.")]
    public float agitatedSpeed = 3f;
    public float agitatedAmount = 1.8f;

    [Header("Reaching")]
    [Tooltip("How much a reaching tentacle snakes from side to side (metres).")]
    public float reachWiggle = 0.12f;
    [Tooltip("Reaching tentacles keep at least this far from obstacles (pillars), bending around them.")]
    public float avoidMargin = 0.35f;

    // Obstacles reaching tentacles bend around (filled in by BossAI with the pillars).
    [System.NonSerialized] public readonly List<Collider> avoid = new List<Collider>();

    public class Bone
    {
        public Transform t;
        public Quaternion rest;
        public Vector3 restPos;
        public float depth;   // 0 at the base of the tentacle, 1 at the tip
        public int index;     // how many bones from the base
        public float seed;    // per tentacle, so they don't move together
    }

    public class Tentacle
    {
        public readonly List<Bone> chain = new List<Bone>();   // base to tip
        public float seed;
        public float reach;      // 0 = just swaying, 1 = fully stretched out to the target
        public Vector3 target;   // world point the tip reaches for
        public Vector3 bend;     // world offset that bows the middle out to the side
        public float wiggle = 1f;
        public readonly List<Bone> all = new List<Bone>();      // every bone in it, branches too
    }

    private readonly List<Bone> bones = new List<Bone>();
    private readonly List<Tentacle> tentacles = new List<Tentacle>();
    private Vector3 offsetPos;
    private Quaternion offsetRot;
    private float clock;
    private Vector3[] joints = new Vector3[16];

    public int Count => tentacles.Count;
    // The bone all the tentacles grow from. Scaling it makes them all bigger.
    public Transform Hub { get; private set; }
    // How many real tentacles the model has (copies made by AddClones come after these).
    public int OriginalCount { get; private set; }
    public Tentacle Get(int i) => tentacles[i];

    void Awake()
    {
        Animator anim = GetComponentInChildren<Animator>();
        if (!anim) anim = GetComponentInParent<Animator>();
        Transform top = anim ? anim.transform : transform.root;
        if (!tentacleRig) tentacleRig = Find(transform, "tentacles") ?? Find(top, "tentacles") ?? Find(transform.root, "tentacles");
        if (!tentacleRig) tentacleRig = Find(top, "Base") ?? Find(transform.root, "Base");
        if (!head)
        {
            if (anim && anim.isHuman) head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (!head) head = Find(top, "spine.006") ?? Find(transform.root, "spine.006");
        }
        if (!tentacleRig) { Debug.LogWarning($"TentacleSway on '{name}': couldn't find the tentacles. Drag the tentacle base bone into Tentacle Rig.", this); enabled = false; return; }

        // once the rigs are merged, the tentacles are already a child of the head and follow it by themselves
        if (head && tentacleRig.IsChildOf(head)) head = null;
        if (head)
        {
            offsetRot = Quaternion.Inverse(head.rotation) * tentacleRig.rotation;
            offsetPos = head.InverseTransformPoint(tentacleRig.position);
        }

        // the bone holding all the tentacles, then each child of it is one tentacle
        Transform hub = tentacleRig;
        while (hub.childCount == 1) hub = hub.GetChild(0);
        Hub = hub;
        int n = 0;
        foreach (Transform root in hub)
        {
            if (root.name.EndsWith("_end")) continue;
            var tent = new Tentacle { seed = n * 7.31f + 1.7f };
            var all = new List<Bone>();
            Register(root, tent, all);
            n++;
        }
        OriginalCount = tentacles.Count;
        if (bones.Count == 0) Debug.LogWarning($"TentacleSway on '{name}': no tentacle bones found under '{hub.name}'.", this);
        else Debug.Log($"TentacleSway on '{name}': {n} tentacles ({bones.Count} bones) under '{hub.name}'.", this);
        clock = Random.Range(0f, 100f);
    }

    void Register(Transform root, Tentacle tent, List<Bone> all)
    {
        Collect(root, 0, all, tent.seed, tent, true);
        int longest = 1;
        foreach (Bone b in all) longest = Mathf.Max(longest, b.index + 1);
        foreach (Bone b in all) b.depth = longest > 1 ? b.index / (float)(longest - 1) : 1f;
        tent.all.AddRange(all);
        bones.AddRange(all);
        tentacles.Add(tent);
    }

    // Makes extra copies of every tentacle (bones and mesh), for a denser mass.
    // The copies sit exactly on the originals until something moves them (SetReach).
    // Needs Read/Write turned on in the model's import settings. Returns how many were made.
    public int AddClones(int copies)
    {
        if (copies <= 0 || tentacles.Count == 0) return 0;
        Transform top = transform.root;
        SkinnedMeshRenderer[] skins = top.GetComponentsInChildren<SkinnedMeshRenderer>();
        int originals = tentacles.Count, made = 0;
        var meshCache = new Dictionary<(SkinnedMeshRenderer, int), Mesh>();
        bool warned = false;

        for (int ti = 0; ti < originals; ti++)
        {
            Tentacle src = tentacles[ti];
            Transform srcRoot = src.chain[0].t;
            var inTentacle = new HashSet<Transform>();
            foreach (Bone b in src.all) inTentacle.Add(b.t);

            for (int c = 0; c < copies; c++)
            {
                GameObject cloneRoot = Instantiate(srcRoot.gameObject, srcRoot.parent);
                cloneRoot.name = srcRoot.name + " Copy " + (c + 1);
                var map = new Dictionary<Transform, Transform>();
                MapBones(srcRoot, cloneRoot.transform, map);

                foreach (SkinnedMeshRenderer smr in skins)
                {
                    if (!smr || smr.name.EndsWith(" Copy")) continue;
                    Transform[] boneArr = smr.bones;
                    bool any = false;
                    foreach (Transform bt in boneArr) if (bt && inTentacle.Contains(bt)) { any = true; break; }
                    if (!any) continue;
                    Mesh srcMesh = smr.sharedMesh;
                    if (!srcMesh) continue;
                    if (!srcMesh.isReadable)
                    {
                        if (!warned) Debug.LogWarning($"TentacleSway: can't copy tentacles, '{srcMesh.name}' isn't readable. Turn on Read/Write in the model's import settings (Model tab).", this);
                        warned = true;
                        continue;
                    }

                    if (!meshCache.TryGetValue((smr, ti), out Mesh part))
                    {
                        part = TentaclePart(srcMesh, boneArr, inTentacle);
                        meshCache[(smr, ti)] = part;
                    }
                    if (!part) continue;

                    var go = new GameObject(smr.name + " Copy");
                    go.transform.SetParent(smr.transform.parent, false);
                    go.transform.localPosition = smr.transform.localPosition;
                    go.transform.localRotation = smr.transform.localRotation;
                    go.transform.localScale = smr.transform.localScale;
                    SkinnedMeshRenderer copy = go.AddComponent<SkinnedMeshRenderer>();
                    copy.sharedMesh = part;
                    copy.sharedMaterials = smr.sharedMaterials;
                    var newBones = (Transform[])boneArr.Clone();
                    for (int k = 0; k < newBones.Length; k++)
                        if (newBones[k] && map.TryGetValue(newBones[k], out Transform cb)) newBones[k] = cb;
                    copy.bones = newBones;
                    copy.rootBone = smr.rootBone;
                    copy.quality = smr.quality;
                    copy.shadowCastingMode = smr.shadowCastingMode;
                    copy.receiveShadows = smr.receiveShadows;
                    copy.updateWhenOffscreen = true;   // they stretch far, so don't let them get culled
                }

                var tent = new Tentacle { seed = (originals + made) * 7.31f + 3.1f };
                Register(cloneRoot.transform, tent, new List<Bone>());
                // copies were made mid-sway, so give them the original's true rest pose
                var byT = new Dictionary<Transform, Bone>();
                foreach (Bone cb in tent.all) byT[cb.t] = cb;
                foreach (Bone sb in src.all)
                    if (map.TryGetValue(sb.t, out Transform ct) && byT.TryGetValue(ct, out Bone cbone))
                    {
                        cbone.rest = sb.rest;
                        cbone.restPos = sb.restPos;
                    }
                made++;
            }
        }
        foreach (SkinnedMeshRenderer smr in skins) if (smr) smr.updateWhenOffscreen = true;
        return made;
    }

    // A loose copy of one tentacle (bones and mesh), in its rest shape, not attached to him.
    // Used for pieces that break off. Returns the new object; its first child is the tentacle's root bone.
    public GameObject Detach(int index, Vector3 at)
    {
        if (index < 0 || index >= OriginalCount) return null;
        Tentacle src = tentacles[index];
        Transform srcRoot = src.chain[0].t;
        var inTentacle = new HashSet<Transform>();
        foreach (Bone b in src.all) inTentacle.Add(b.t);

        GameObject boneCopy = Instantiate(srcRoot.gameObject, srcRoot.parent);
        var map = new Dictionary<Transform, Transform>();
        MapBones(srcRoot, boneCopy.transform, map);
        foreach (Bone sb in src.all)
            if (map.TryGetValue(sb.t, out Transform ct)) { ct.localRotation = sb.rest; ct.localPosition = sb.restPos; }
        foreach (Collider c in boneCopy.GetComponentsInChildren<Collider>()) Destroy(c);   // no leftover hitboxes

        var holder = new GameObject("Shed Tentacle");
        holder.transform.position = at;
        boneCopy.transform.SetParent(holder.transform, true);
        boneCopy.transform.position = at;
        boneCopy.name = srcRoot.name;

        bool made = false;
        foreach (SkinnedMeshRenderer smr in transform.root.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!smr || smr.name.EndsWith(" Copy") || !smr.sharedMesh || !smr.sharedMesh.isReadable) continue;
            Transform[] boneArr = smr.bones;
            int rootIndex = -1;
            for (int k = 0; k < boneArr.Length; k++)
                if (boneArr[k] && inTentacle.Contains(boneArr[k]) && (rootIndex < 0 || boneArr[k] == srcRoot)) rootIndex = k;
            if (rootIndex < 0) continue;
            Mesh part = TentaclePart(smr.sharedMesh, boneArr, inTentacle);
            if (!part) continue;
            bool In(int k) => k < boneArr.Length && boneArr[k] && inTentacle.Contains(boneArr[k]);

            // any weight on bones outside the tentacle (head, base) goes to its root, so it's fully loose
            BoneWeight[] w = part.boneWeights;
            for (int v = 0; v < w.Length; v++)
            {
                BoneWeight bw = w[v];
                if (!In(bw.boneIndex0)) bw.boneIndex0 = rootIndex;
                if (!In(bw.boneIndex1)) bw.boneIndex1 = rootIndex;
                if (!In(bw.boneIndex2)) bw.boneIndex2 = rootIndex;
                if (!In(bw.boneIndex3)) bw.boneIndex3 = rootIndex;
                w[v] = bw;
            }
            part.boneWeights = w;

            var go = new GameObject("Shed Tentacle Mesh");
            go.transform.SetParent(holder.transform, false);
            SkinnedMeshRenderer copy = go.AddComponent<SkinnedMeshRenderer>();
            copy.sharedMesh = part;
            copy.sharedMaterials = smr.sharedMaterials;
            var newBones = (Transform[])boneArr.Clone();
            for (int k = 0; k < newBones.Length; k++)
                if (newBones[k] && map.TryGetValue(newBones[k], out Transform cb)) newBones[k] = cb;
            copy.bones = newBones;
            copy.rootBone = boneCopy.transform;
            copy.quality = smr.quality;
            copy.updateWhenOffscreen = true;
            made = true;
        }
        if (!made) { Destroy(holder); return null; }
        return holder;
    }

    static void MapBones(Transform a, Transform b, Dictionary<Transform, Transform> map)
    {
        map[a] = b;
        for (int k = 0; k < a.childCount && k < b.childCount; k++) MapBones(a.GetChild(k), b.GetChild(k), map);
    }

    // A copy of the mesh with only the triangles that belong to one tentacle.
    static Mesh TentaclePart(Mesh src, Transform[] boneArr, HashSet<Transform> inTentacle)
    {
        var isT = new bool[boneArr.Length];
        for (int k = 0; k < boneArr.Length; k++) isT[k] = boneArr[k] && inTentacle.Contains(boneArr[k]);
        BoneWeight[] w = src.boneWeights;
        if (w == null || w.Length == 0) return null;
        var share = new float[w.Length];
        for (int v = 0; v < w.Length; v++)
        {
            BoneWeight bw = w[v];
            float s = 0f;
            if (bw.boneIndex0 < isT.Length && isT[bw.boneIndex0]) s += bw.weight0;
            if (bw.boneIndex1 < isT.Length && isT[bw.boneIndex1]) s += bw.weight1;
            if (bw.boneIndex2 < isT.Length && isT[bw.boneIndex2]) s += bw.weight2;
            if (bw.boneIndex3 < isT.Length && isT[bw.boneIndex3]) s += bw.weight3;
            share[v] = s;
        }
        Mesh m = Instantiate(src);
        m.name = src.name + " Tentacle";
        int kept = 0;
        for (int sub = 0; sub < src.subMeshCount; sub++)
        {
            int[] tri = src.GetTriangles(sub);
            var keep = new List<int>();
            for (int k = 0; k + 2 < tri.Length; k += 3)
            {
                if ((share[tri[k]] + share[tri[k + 1]] + share[tri[k + 2]]) / 3f < 0.5f) continue;
                keep.Add(tri[k]); keep.Add(tri[k + 1]); keep.Add(tri[k + 2]);
            }
            m.SetTriangles(keep, sub);
            kept += keep.Count;
        }
        if (kept == 0) { Destroy(m); return null; }
        return m;
    }

    void Collect(Transform t, int index, List<Bone> list, float seed, Tentacle tent, bool mainLine)
    {
        if (t.name.EndsWith("_end")) return;   // end markers don't bend anything
        var b = new Bone { t = t, rest = t.localRotation, restPos = t.localPosition, index = index, seed = seed };
        list.Add(b);
        if (mainLine) tent.chain.Add(b);
        bool first = true;
        foreach (Transform c in t)
        {
            if (c.name.EndsWith("_end")) continue;
            Collect(c, index + 1, list, seed, tent, mainLine && first);   // the first child carries on the main line
            first = false;
        }
    }

    // amount 0..1 blends from swaying to stretched out with the tip on target.
    // bend pushes the middle of the tentacle out sideways, so several can fan out.
    public void SetReach(int i, float amount, Vector3 target, Vector3 bend)
    {
        if (i < 0 || i >= tentacles.Count) return;
        Tentacle t = tentacles[i];
        t.reach = Mathf.Clamp01(amount);
        t.target = target;
        t.bend = bend;
    }

    // Where a tentacle's tip is right now.
    public Vector3 TipPosition(int i)
    {
        Tentacle t = tentacles[i];
        Bone last = t.chain[t.chain.Count - 1];
        return last.t.position + last.t.up * TipLength(t);
    }

    public Vector3 RootPosition(int i) => tentacles[i].chain[0].t.position;

    // Every tentacle as a list of line segments (joint to joint, out to the tip), for touch checks.
    public void GatherSegments(List<Vector3> starts, List<Vector3> ends)
    {
        foreach (Tentacle t in tentacles)
        {
            int n = t.chain.Count;
            for (int k = 0; k < n; k++)
            {
                Transform a = t.chain[k].t;
                if (!a) continue;
                Vector3 b = k < n - 1 && t.chain[k + 1].t ? t.chain[k + 1].t.position : a.position + a.up * TipLength(t);
                starts.Add(a.position);
                ends.Add(b);
            }
        }
    }

    // Every joint of every tentacle, plus the tips, for touch checks. 'step' skips bones to save time.
    public void GatherPoints(List<Vector3> into, int step = 1)
    {
        foreach (Tentacle t in tentacles)
        {
            for (int k = 0; k < t.chain.Count; k += Mathf.Max(1, step))
                if (t.chain[k].t) into.Add(t.chain[k].t.position);
            Bone last = t.chain[t.chain.Count - 1];
            if (last.t) into.Add(last.t.position + last.t.up * TipLength(t));
        }
    }
    public Transform TipBone(int i) => tentacles[i].chain[tentacles[i].chain.Count - 1].t;
    public Transform MidBone(int i) => tentacles[i].chain[tentacles[i].chain.Count / 2].t;

    // Length of the tentacle at rest (metres).
    public float RestLength(int i) => RestLength(tentacles[i]);

    float RestLength(Tentacle t)
    {
        float sum = 0f;
        for (int k = 0; k < t.chain.Count - 1; k++) sum += SegLength(t, k);
        return sum + TipLength(t);
    }

    float SegLength(Tentacle t, int k) => t.chain[k + 1].restPos.magnitude * t.chain[k].t.lossyScale.x;

    float TipLength(Tentacle t)
    {
        int n = t.chain.Count;
        return n >= 2 ? SegLength(t, n - 2) : 0.2f;   // the last bone has no child to measure, so use the one before it
    }

    void LateUpdate()
    {
        // ride on the head (only when the tentacles are a separate armature)
        if (head)
            tentacleRig.SetPositionAndRotation(head.TransformPoint(offsetPos), head.rotation * offsetRot);

        float spd = speed * Mathf.Lerp(1f, agitatedSpeed, agitation);
        float amt = swayAmount * Mathf.Lerp(1f, agitatedAmount, agitation);
        clock += Time.deltaTime * spd;
        const float TwoPi = Mathf.PI * 2f;

        foreach (Bone b in bones)
        {
            if (!b.t) continue;
            float t = clock - b.index * waveDelay;
            float a = amt * Mathf.Lerp(1f, tipBoost, b.depth);
            float x = Mathf.Sin(TwoPi * t + b.seed);
            float z = Mathf.Sin(TwoPi * t * 0.73f + b.seed * 1.9f + 1.3f);
            if (wobble > 0f)
            {
                x += wobble * (Mathf.PerlinNoise(t * 0.9f, b.seed) - 0.5f) * 2f;
                z += wobble * (Mathf.PerlinNoise(b.seed, t * 0.9f) - 0.5f) * 2f;
            }
            // the bones run along their own Y axis, so bend around X and Z
            b.t.localRotation = b.rest * Quaternion.Euler(x * a, 0f, z * a);
            b.t.localPosition = b.restPos;
        }

        foreach (Tentacle t in tentacles)
            if (t.reach > 0.001f) Reach(t);
    }

    // Lay the tentacle along a curve from its base to the target, stretching the bones apart as needed.
    void Reach(Tentacle t)
    {
        int n = t.chain.Count;
        if (n == 0) return;
        if (joints.Length < n + 1) joints = new Vector3[n + 1];

        Vector3 p0 = t.chain[0].t.position;
        Vector3 end = t.target;
        Vector3 span = end - p0;
        float dist = span.magnitude;
        if (dist < 0.001f) return;
        Vector3 control = p0 + t.chain[0].t.up * dist * 0.35f + span * 0.25f + t.bend;

        // a pillar in the way: curve around it (the curve passes beside it halfway along)
        if (avoid.Count > 0 && Blocker(p0, end, out Vector3 detour))
            control = 2f * detour - 0.5f * (p0 + end);

        // where each joint goes: spaced along the curve like the bones are spaced at rest
        // The last bone keeps its own length and lands exactly on the target.
        // Everything before it stretches along the curve to make up the distance.
        float tipLen = TipLength(t);
        Vector3 approach = end - control;
        approach = approach.sqrMagnitude > 0.0001f ? approach.normalized : span / dist;
        Vector3 tipStart = end - approach * Mathf.Min(tipLen, dist * 0.5f);

        float inner = 0f;
        for (int k = 0; k < n - 1; k++) inner += SegLength(t, k);
        float along = 0f;
        Vector3 side = Vector3.Cross(span, Vector3.up);
        if (side.sqrMagnitude < 0.0001f) side = Vector3.right;
        side.Normalize();
        Vector3 up2 = Vector3.Cross(side, span).normalized;
        for (int k = 0; k < n; k++)
        {
            float f = inner > 0f ? Mathf.Clamp01(along / inner) : (n > 1 ? k / (float)(n - 1) : 0f);
            Vector3 p = Bezier(p0, control, tipStart, f);
            float bow = Mathf.Sin(f * Mathf.PI);   // no wiggle at the base or the tip
            float w = clock * 5f + t.seed - f * 6f;
            p += (side * Mathf.Sin(w) + up2 * Mathf.Cos(w * 0.8f)) * (reachWiggle * t.wiggle * bow);
            if (k > 0) p = PushOut(p);   // never through a pillar
            joints[k] = p;
            if (k < n - 1) along += SegLength(t, k);
        }
        joints[n] = PushOut(end);

        for (int k = 0; k < n; k++)
        {
            Bone b = t.chain[k];
            if (k > 0)
            {
                // pull this bone away from its parent so the segment is as long as the curve needs
                Bone parent = t.chain[k - 1];
                float scale = Mathf.Max(0.0001f, parent.t.lossyScale.x);
                float want = Vector3.Distance(joints[k], joints[k - 1]) / scale;
                float restLen = b.restPos.magnitude;
                if (restLen > 0.0001f)
                    b.t.localPosition = b.restPos / restLen * Mathf.Lerp(restLen, want, t.reach);
            }
            Vector3 dir = joints[k + 1] - b.t.position;
            if (dir.sqrMagnitude < 0.000001f) continue;
            Quaternion now = b.t.rotation;
            Quaternion aim = Quaternion.FromToRotation(now * Vector3.up, dir) * now;
            b.t.rotation = Quaternion.Slerp(now, aim, t.reach);
        }
    }

    // The nearest obstacle the straight line from a to b goes through, and a point to curve around it.
    bool Blocker(Vector3 a, Vector3 b, out Vector3 detour)
    {
        detour = default;
        Vector3 d = b - a;
        float len = d.magnitude;
        if (len < 0.01f) return false;
        var ray = new Ray(a, d / len);
        float best = float.MaxValue;
        Collider hit = null;
        foreach (Collider c in avoid)
        {
            if (!c || !c.enabled) continue;
            Bounds bb = c.bounds;
            bb.Expand(avoidMargin * 2f);
            if (bb.Contains(a)) continue;   // starting next to it: the push-out handles that
            if (bb.IntersectRay(ray, out float at) && at < len && at < best) { best = at; hit = c; }
        }
        if (!hit) return false;

        Bounds hb = hit.bounds;
        Vector3 center = hb.center;
        // the point on the line closest to the pillar's middle, then out to the side it's already leaning toward
        float tt = Mathf.Clamp(Vector3.Dot(center - a, d) / (len * len), 0f, 1f);
        Vector3 onLine = a + d * tt;
        Vector3 side = onLine - center;
        side.y = 0f;
        if (side.sqrMagnitude < 0.0001f) side = Vector3.Cross(Vector3.up, d);
        side.y = 0f;
        float radius = Mathf.Max(hb.extents.x, hb.extents.z) + avoidMargin * 2f;
        detour = new Vector3(center.x, onLine.y, center.z) + side.normalized * radius;
        return true;
    }

    // Moves a point out of any obstacle, keeping the margin.
    Vector3 PushOut(Vector3 p)
    {
        foreach (Collider c in avoid)
        {
            if (!c || !c.enabled) continue;
            Bounds bb = c.bounds;
            bb.Expand(avoidMargin * 2f);
            if (!bb.Contains(p)) continue;
            Vector3 cp = (c is MeshCollider mc && !mc.convex) ? c.bounds.ClosestPoint(p) : c.ClosestPoint(p);
            Vector3 away = p - cp;
            if (away.sqrMagnitude < 0.000001f)   // inside it: push straight out sideways
            {
                away = p - c.bounds.center;
                away.y = 0f;
                if (away.sqrMagnitude < 0.0001f) away = Vector3.right;
                float r = Mathf.Max(c.bounds.extents.x, c.bounds.extents.z);
                p = new Vector3(c.bounds.center.x, p.y, c.bounds.center.z) + away.normalized * (r + avoidMargin);
            }
            else if (away.magnitude < avoidMargin) p = cp + away.normalized * avoidMargin;
        }
        return p;
    }

    static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
    {
        float u = 1f - t;
        return u * u * a + 2f * u * t * b + t * t * c;
    }

    static Transform Find(Transform t, string n)
    {
        if (t.name == n) return t;
        foreach (Transform c in t)
        {
            Transform f = Find(c, n);
            if (f) return f;
        }
        return null;
    }
}
