using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Builds a low-poly, PS1-era style pump shotgun (and its shells) out of flat-shaded meshes
// with tiny point-filtered textures. Used by the Shotgun when no model prefab is assigned.
// Model space: +Z forward, bore line at y = 0, receiver centred on the origin.
public static class PS1ShotgunModel
{
    // ======================================================================
    // Shotgun
    // ======================================================================

    public static void Build(Transform model, out Transform pump, out Transform muzzle,
                             out Transform ejectPort, out Transform loadPort)
    {
        Material blued = Mat("Blued Steel", Tex.Metal(new Color(0.17f, 0.18f, 0.21f), 11), 0.45f, 0.35f);
        Material darkMetal = Mat("Dark Steel", Tex.Metal(new Color(0.09f, 0.09f, 0.1f), 12), 0.3f, 0.25f);
        Material silver = Mat("Bright Steel", Tex.Metal(new Color(0.62f, 0.62f, 0.64f), 13), 0.6f, 0.5f);
        Material wood = Mat("Walnut", Tex.Wood(new Color(0.52f, 0.3f, 0.14f), new Color(0.3f, 0.15f, 0.06f), 14), 0f, 0.25f);
        Material darkWood = Mat("Walnut Dark", Tex.Wood(new Color(0.26f, 0.13f, 0.05f), new Color(0.14f, 0.07f, 0.03f), 15), 0f, 0.2f);
        Material rubber = Mat("Rubber", Tex.Ridges(new Color(0.06f, 0.06f, 0.06f)), 0f, 0.1f);
        Material spacer = Mat("Spacer", Tex.Flat(new Color(0.85f, 0.84f, 0.78f)), 0f, 0.2f);
        Material hole = Mat("Hole", Tex.Flat(new Color(0.015f, 0.015f, 0.015f)), 0f, 0f);
        Material bead = Unlit("Bead", new Color(1f, 0.92f, 0.62f));

        var body = new Builder();
        var slide = new Builder();

        // ---------------- receiver ----------------
        Vector2[] receiver =
        {
            new Vector2(-0.022f, -0.042f), new Vector2(0.022f, -0.042f), new Vector2(0.022f, 0.008f),
            new Vector2(0.015f, 0.018f), new Vector2(-0.015f, 0.018f), new Vector2(-0.022f, 0.008f)
        };
        body.ExtrudeZ(blued, receiver, -0.1f, 0.1f);
        body.Prism(blued, new Vector3(0f, 0f, 0.1075f), Axis.Z, 0.0145f, 0.015f);          // barrel shank collar

        // ejection port with the bolt showing through it
        body.Box(hole, new Vector3(0.0221f, -0.002f, 0.012f), new Vector3(0.001f, 0.02f, 0.06f));
        body.Box(silver, new Vector3(0.0228f, -0.001f, 0.006f), new Vector3(0.0008f, 0.012f, 0.034f));

        // loading port underneath, with the shell lifter
        body.Box(hole, new Vector3(0f, -0.0426f, 0.025f), new Vector3(0.024f, 0.001f, 0.075f));
        body.Box(silver, new Vector3(0f, -0.0434f, 0.02f), new Vector3(0.014f, 0.0008f, 0.05f));

        // trigger group pins
        body.Prism(silver, new Vector3(0f, -0.028f, -0.07f), Axis.X, 0.0028f, 0.047f);
        body.Prism(silver, new Vector3(0f, -0.028f, 0.075f), Axis.X, 0.0028f, 0.047f);

        // ---------------- trigger group ----------------
        body.Box(darkMetal, new Vector3(0f, -0.048f, -0.045f), new Vector3(0.03f, 0.012f, 0.1f));      // trigger plate
        body.Box(darkMetal, new Vector3(0f, -0.077f, -0.045f), new Vector3(0.012f, 0.005f, 0.064f));   // guard bottom
        body.Box(darkMetal, new Vector3(0f, -0.066f, -0.013f), new Vector3(0.012f, 0.021f, 0.005f));   // guard front
        body.Box(darkMetal, new Vector3(0f, -0.066f, -0.077f), new Vector3(0.012f, 0.021f, 0.005f));   // guard rear
        body.Box(silver, new Vector3(0f, -0.061f, -0.04f), new Vector3(0.005f, 0.014f, 0.005f), new Vector3(-10f, 0f, 0f));
        body.Box(silver, new Vector3(0f, -0.069f, -0.043f), new Vector3(0.005f, 0.008f, 0.005f), new Vector3(-35f, 0f, 0f));
        body.Prism(silver, new Vector3(0f, -0.05f, -0.086f), Axis.X, 0.003f, 0.036f);                // cross-bolt safety

        // ---------------- barrel ----------------
        body.Prism(blued, new Vector3(0f, 0f, 0.335f), Axis.Z, 0.0115f, 0.44f);
        body.Prism(blued, new Vector3(0f, 0f, 0.5605f), Axis.Z, 0.0125f, 0.011f);                     // muzzle crown
        body.Prism(hole, new Vector3(0f, 0f, 0.5664f), Axis.Z, 0.0085f, 0.0008f);                     // bore

        // ventilated rib with posts, and the bead
        body.Box(blued, new Vector3(0f, 0.0145f, 0.335f), new Vector3(0.008f, 0.003f, 0.43f));
        for (float z = 0.14f; z <= 0.54f; z += 0.05f)
            body.Box(blued, new Vector3(0f, 0.0117f, z), new Vector3(0.005f, 0.0026f, 0.006f));
        body.Box(bead, new Vector3(0f, 0.0175f, 0.547f), new Vector3(0.0035f, 0.004f, 0.0035f));

        // ---------------- magazine tube ----------------
        body.Prism(darkMetal, new Vector3(0f, -0.029f, 0.3f), Axis.Z, 0.0125f, 0.4f);
        body.Prism(blued, new Vector3(0f, -0.029f, 0.511f), Axis.Z, 0.0142f, 0.022f);                 // cap nut
        body.Prism(blued, new Vector3(0f, -0.029f, 0.5245f), Axis.Z, 0.006f, 0.005f);
        body.Box(blued, new Vector3(0f, -0.012f, 0.49f), new Vector3(0.018f, 0.042f, 0.012f));          // barrel clamp
        body.Box(darkMetal, new Vector3(0f, -0.047f, 0.508f), new Vector3(0.004f, 0.006f, 0.004f));     // sling swivel
        body.Box(darkMetal, new Vector3(0f, -0.053f, 0.508f), new Vector3(0.004f, 0.004f, 0.016f));

        // ---------------- pump (forend) ----------------
        Vector2 forendCentre = new Vector2(0f, -0.03f);
        Vector2[] forend =
        {
            new Vector2(-0.016f, -0.0525f), new Vector2(0.016f, -0.0525f), new Vector2(0.025f, -0.043f),
            new Vector2(0.025f, -0.017f), new Vector2(0.017f, -0.008f), new Vector2(-0.017f, -0.008f),
            new Vector2(-0.025f, -0.017f), new Vector2(-0.025f, -0.043f)
        };
        slide.ExtrudeZ(wood, forend, 0.18f, 0.36f);
        slide.ExtrudeZ(wood, Scale(forend, 0.88f, forendCentre), forend, 0.17f, 0.18f);
        slide.ExtrudeZ(wood, forend, Scale(forend, 0.86f, forendCentre), 0.36f, 0.376f);
        for (int i = 0; i < 7; i++)
        {
            float z = 0.198f + i * 0.022f;
            slide.ExtrudeZ(darkWood, Scale(forend, 1.012f, forendCentre), z, z + 0.004f);           // grip grooves
        }
        slide.Box(darkMetal, new Vector3(0.019f, -0.017f, 0.13f), new Vector3(0.003f, 0.005f, 0.1f));    // action bars
        slide.Box(darkMetal, new Vector3(-0.019f, -0.017f, 0.13f), new Vector3(0.003f, 0.005f, 0.1f));

        // ---------------- stock (mostly behind the camera) ----------------
        Vector2[] stock =
        {
            new Vector2(-0.1f, 0.012f), new Vector2(-0.1f, -0.042f), new Vector2(-0.125f, -0.07f),
            new Vector2(-0.16f, -0.085f), new Vector2(-0.4f, -0.1f), new Vector2(-0.4f, 0f)
        };
        body.ExtrudeX(wood, stock, -0.02f, 0.02f);
        body.Box(darkWood, new Vector3(0.0204f, -0.045f, -0.135f), new Vector3(0.001f, 0.03f, 0.035f));   // checkering
        body.Box(darkWood, new Vector3(-0.0204f, -0.045f, -0.135f), new Vector3(0.001f, 0.03f, 0.035f));

        Vector2[] spacerProfile = { new Vector2(-0.4f, 0f), new Vector2(-0.4f, -0.1f), new Vector2(-0.402f, -0.1f), new Vector2(-0.402f, 0f) };
        Vector2[] padProfile = { new Vector2(-0.402f, 0.001f), new Vector2(-0.402f, -0.101f), new Vector2(-0.418f, -0.102f), new Vector2(-0.418f, 0.002f) };
        body.ExtrudeX(spacer, spacerProfile, -0.0202f, 0.0202f);
        body.ExtrudeX(rubber, padProfile, -0.0206f, 0.0206f);

        // ---------------- assemble ----------------
        pump = new GameObject("Pump").transform;
        pump.SetParent(model, false);

        body.Flush(model, "Shotgun Body", false);
        slide.Flush(pump, "Forend", false);

        muzzle = Point("Muzzle", model, new Vector3(0f, 0f, 0.567f));
        ejectPort = Point("EjectPort", model, new Vector3(0.03f, 0f, 0.012f));
        loadPort = Point("LoadPort", model, new Vector3(0f, -0.045f, 0.025f));
    }

    // ======================================================================
    // 12 gauge shell: red plastic hull on a brass base, length along local Y
    // ======================================================================

    public static GameObject BuildShell(string name, Transform parent, bool castShadows)
    {
        Material hullMat = Mat("Hull", Tex.Hull(new Color(0.62f, 0.07f, 0.06f)), 0f, 0.4f);
        Material brass = Mat("Brass", Tex.Metal(new Color(0.8f, 0.6f, 0.25f), 16), 0.8f, 0.6f);

        var b = new Builder();
        b.Prism(hullMat, new Vector3(0f, 0.0075f, 0f), Axis.Y, 0.00925f, 0.055f);
        b.Prism(brass, new Vector3(0f, -0.0275f, 0f), Axis.Y, 0.00975f, 0.015f);
        b.Prism(brass, new Vector3(0f, -0.0348f, 0f), Axis.Y, 0.0105f, 0.0016f); // rim

        GameObject shell = new GameObject(name);
        if (parent) shell.transform.SetParent(parent, false);
        b.Flush(shell.transform, "Mesh", castShadows);
        return shell;
    }

    // ======================================================================
    // Mesh building: flat-shaded, planar UVs, one mesh per material
    // ======================================================================

    enum Axis { X, Y, Z }

    class Builder
    {
        class Part
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<int> t = new List<int>();
        }

        const float UvScale = 7f; // one texture repeat every ~14 cm: chunky PS1 texels
        readonly Dictionary<Material, Part> parts = new Dictionary<Material, Part>();

        Part Get(Material m)
        {
            if (!parts.TryGetValue(m, out Part p)) parts[m] = p = new Part();
            return p;
        }

        // A convex polygon facing roughly 'outward'. Gets its own vertices so edges stay hard.
        public void Face(Material m, IList<Vector3> pts, Vector3 outward)
        {
            int count = pts.Count;
            Vector3 normal = Vector3.zero;
            for (int i = 1; i < count - 1; i++) normal += Vector3.Cross(pts[i] - pts[0], pts[i + 1] - pts[0]);
            if (normal.sqrMagnitude < 1e-14f) return;

            bool flip = Vector3.Dot(normal, outward) < 0f;
            if (flip) normal = -normal;
            normal.Normalize();

            Part p = Get(m);
            int start = p.v.Count;
            float ax = Mathf.Abs(normal.x), ay = Mathf.Abs(normal.y), az = Mathf.Abs(normal.z);

            for (int k = 0; k < count; k++)
            {
                Vector3 q = pts[flip ? count - 1 - k : k];
                p.v.Add(q);
                p.n.Add(normal);
                Vector2 uv = ax >= ay && ax >= az ? new Vector2(q.y, q.z)
                           : ay >= az ? new Vector2(q.x, q.z)
                           : new Vector2(q.x, q.y);
                p.uv.Add(uv * UvScale);
            }
            for (int k = 1; k < count - 1; k++)
            {
                p.t.Add(start);
                p.t.Add(start + k);
                p.t.Add(start + k + 1);
            }
        }

        // Closed solid between two rings with the same number of points.
        public void Solid(Material m, Vector3[] ring0, Vector3[] ring1)
        {
            int n = ring0.Length;
            Vector3 centre = Vector3.zero;
            for (int i = 0; i < n; i++) centre += ring0[i] + ring1[i];
            centre /= 2 * n;

            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3[] quad = { ring0[i], ring0[j], ring1[j], ring1[i] };
                Face(m, quad, (quad[0] + quad[1] + quad[2] + quad[3]) * 0.25f - centre);
            }
            Face(m, ring0, Centroid(ring0) - centre);
            Face(m, ring1, Centroid(ring1) - centre);
        }

        public void ExtrudeZ(Material m, Vector2[] section, float z0, float z1) => ExtrudeZ(m, section, section, z0, z1);

        public void ExtrudeZ(Material m, Vector2[] section0, Vector2[] section1, float z0, float z1)
        {
            Vector3[] a = new Vector3[section0.Length], b = new Vector3[section1.Length];
            for (int i = 0; i < a.Length; i++)
            {
                a[i] = new Vector3(section0[i].x, section0[i].y, z0);
                b[i] = new Vector3(section1[i].x, section1[i].y, z1);
            }
            Solid(m, a, b);
        }

        // Side profile (z, y) pushed out sideways from x0 to x1.
        public void ExtrudeX(Material m, Vector2[] profileZY, float x0, float x1)
        {
            Vector3[] a = new Vector3[profileZY.Length], b = new Vector3[profileZY.Length];
            for (int i = 0; i < a.Length; i++)
            {
                a[i] = new Vector3(x0, profileZY[i].y, profileZY[i].x);
                b[i] = new Vector3(x1, profileZY[i].y, profileZY[i].x);
            }
            Solid(m, a, b);
        }

        public void Box(Material m, Vector3 centre, Vector3 size, Vector3 euler = default)
        {
            Quaternion r = Quaternion.Euler(euler);
            Vector3 h = size * 0.5f;
            Vector3[] a = new Vector3[4], b = new Vector3[4];
            Vector2[] corners = { new Vector2(-h.x, -h.y), new Vector2(h.x, -h.y), new Vector2(h.x, h.y), new Vector2(-h.x, h.y) };
            for (int i = 0; i < 4; i++)
            {
                a[i] = centre + r * new Vector3(corners[i].x, corners[i].y, -h.z);
                b[i] = centre + r * new Vector3(corners[i].x, corners[i].y, h.z);
            }
            Solid(m, a, b);
        }

        // Octagonal "cylinder", the classic low-poly barrel.
        public void Prism(Material m, Vector3 centre, Axis axis, float radius, float length, int sides = 8)
        {
            Quaternion r = axis == Axis.Z ? Quaternion.identity
                         : axis == Axis.X ? Quaternion.Euler(0f, 90f, 0f)
                         : Quaternion.Euler(-90f, 0f, 0f);
            Vector3[] a = new Vector3[sides], b = new Vector3[sides];
            float offset = Mathf.PI / sides; // flat top and bottom
            for (int i = 0; i < sides; i++)
            {
                float ang = offset + i * Mathf.PI * 2f / sides;
                Vector3 p = new Vector3(Mathf.Cos(ang) * radius, Mathf.Sin(ang) * radius, 0f);
                a[i] = centre + r * (p + Vector3.back * (length * 0.5f));
                b[i] = centre + r * (p + Vector3.forward * (length * 0.5f));
            }
            Solid(m, a, b);
        }

        public void Flush(Transform parent, string name, bool castShadows)
        {
            foreach (KeyValuePair<Material, Part> kv in parts)
            {
                Part p = kv.Value;
                Mesh mesh = new Mesh { name = name + " (" + kv.Key.name + ")" };
                mesh.SetVertices(p.v);
                mesh.SetNormals(p.n);
                mesh.SetUVs(0, p.uv);
                mesh.SetTriangles(p.t, 0);
                mesh.RecalculateBounds();

                GameObject go = new GameObject(name + " - " + kv.Key.name);
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = kv.Key;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }
            parts.Clear();
        }

        static Vector3 Centroid(Vector3[] pts)
        {
            Vector3 c = Vector3.zero;
            foreach (Vector3 p in pts) c += p;
            return c / pts.Length;
        }
    }

    static Vector2[] Scale(Vector2[] pts, float s, Vector2 centre)
    {
        Vector2[] r = new Vector2[pts.Length];
        for (int i = 0; i < pts.Length; i++) r[i] = centre + (pts[i] - centre) * s;
        return r;
    }

    static Transform Point(string name, Transform parent, Vector3 localPos)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    // ======================================================================
    // Materials: tiny textures, point filtered (no smoothing), like 1998
    // ======================================================================

    static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    static Shader litShader;

    static Material Mat(string name, Texture2D tex, float metallic, float smoothness)
    {
        if (materials.TryGetValue(name, out Material cached) && cached) return cached;

        if (!litShader)
        {
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            if (!rp) litShader = Shader.Find("Standard");
            else if (rp.GetType().Name.Contains("HDRender")) litShader = Shader.Find("HDRP/Lit");
            else litShader = Shader.Find("PS1/Lit") ?? Shader.Find("Universal Render Pipeline/Lit"); // PS1 shader if it's in the project
            if (!litShader) litShader = Shader.Find("Sprites/Default");
        }

        Material m = new Material(litShader) { name = name };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", tex);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        materials[name] = m;
        return m;
    }

    static Material Unlit(string name, Color color)
    {
        if (materials.TryGetValue(name, out Material cached) && cached) return cached;
        Material m = new Material(Shader.Find("Sprites/Default")) { name = name };
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);
        materials[name] = m;
        return m;
    }

    static class Tex
    {
        public static Texture2D Metal(Color c, int seed)
        {
            var rng = new System.Random(seed);
            const int size = 16;
            Color[] px = new Color[size * size];
            for (int i = 0; i < px.Length; i++)
            {
                float v = 0.85f + (float)rng.NextDouble() * 0.3f;
                if (rng.NextDouble() < 0.04) v += 0.35f; // worn spots
                px[i] = new Color(c.r * v, c.g * v, c.b * v, 1f);
            }
            return Make("Metal", size, size, px);
        }

        // Grain runs along V, which the UVs line up with the length of the gun.
        public static Texture2D Wood(Color light, Color dark, int seed)
        {
            var rng = new System.Random(seed);
            const int w = 16, h = 64;
            float[] offset = new float[w];
            for (int x = 0; x < w; x++) offset[x] = (float)rng.NextDouble();

            Color[] px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float grain = Mathf.Sin((x + Mathf.Sin(y * 0.18f + offset[x]) * 1.5f) * 1.4f) * 0.5f + 0.5f;
                    float t = Mathf.Clamp01(grain * 0.75f + (float)rng.NextDouble() * 0.25f);
                    px[y * w + x] = Color.Lerp(dark, light, t);
                }
            return Make("Wood", w, h, px);
        }

        public static Texture2D Ridges(Color c)
        {
            const int size = 8;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = y % 2 == 0 ? 1.4f : 0.7f;
                    px[y * size + x] = new Color(c.r * v, c.g * v, c.b * v, 1f);
                }
            return Make("Ridges", size, size, px);
        }

        public static Texture2D Hull(Color c)
        {
            var rng = new System.Random(17);
            const int size = 16;
            Color[] px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float v = 0.9f + (float)rng.NextDouble() * 0.2f;
                    bool print = x >= 5 && x <= 10 && (y == 6 || y == 9); // printed markings
                    Color col = print ? new Color(0.9f, 0.8f, 0.5f) : c * v;
                    col.a = 1f;
                    px[y * size + x] = col;
                }
            return Make("Hull", size, size, px);
        }

        public static Texture2D Flat(Color c)
        {
            Color[] px = new Color[4];
            for (int i = 0; i < 4; i++) px[i] = c;
            return Make("Flat", 2, 2, px);
        }

        static Texture2D Make(string name, int w, int h, Color[] px)
        {
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            t.SetPixels(px);
            t.Apply(false);
            return t;
        }
    }
}