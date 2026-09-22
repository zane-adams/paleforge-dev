using UnityEngine;
using UnityEngine.UI;

// Heart monitor trace drawn as a UI mesh. A bright head sweeps left to right,
// writing a PQRST heartbeat, with an older trace fading out behind it.
[RequireComponent(typeof(CanvasRenderer))]
public class EcgGraph : MaskableGraphic
{
    [Header("Sweep")]
    public int columns = 220;
    public float sweepSeconds = 2.6f;
    [Tooltip("Blank columns just ahead of the head, like a real monitor.")]
    public int gapColumns = 8;
    [Tooltip("Higher fades the old trace out faster.")]
    public float trailFade = 1.4f;

    [Header("Line")]
    public float lineThickness = 2.5f;
    public float headDotSize = 7f;

    [Header("Grid")]
    public bool drawGrid = true;
    public Color gridColor = new Color(1f, 1f, 1f, 0.06f);
    public int gridColumns = 10;
    public int gridRows = 4;

    [Header("Heart (set by HealthHUD)")]
    public float bpm = 70f;
    [Tooltip("Height of the R spike as a fraction of half the graph height.")]
    public float amplitude = 0.85f;
    public float noise = 0.01f;
    [Tooltip("0 = perfectly regular, higher = erratic beat timing and height.")]
    public float irregularity = 0f;

    private float[] values;
    private int head;
    private float columnAccum;
    private float beatTime;
    private float beatLength = 1f;
    private float beatAmp = 1f;

    private const int SubSamples = 4;

    // Starts a new beat immediately (used when the player is hit).
    public void TriggerBeat()
    {
        beatTime = 0f;
        NextBeat();
    }

    void EnsureBuffer()
    {
        if (values == null || values.Length != columns)
        {
            values = new float[Mathf.Max(columns, 2)];
            head = 0;
        }
    }

    void Update()
    {
        if (!Application.isPlaying) return;
        EnsureBuffer();

        float columnsPerSecond = columns / Mathf.Max(sweepSeconds, 0.1f);
        float columnTime = 1f / columnsPerSecond;
        float subTime = columnTime / SubSamples;

        columnAccum += Time.unscaledDeltaTime * columnsPerSecond;
        int steps = Mathf.Min((int)columnAccum, columns);
        columnAccum -= (int)columnAccum;

        for (int s = 0; s < steps; s++)
        {
            // keep the most extreme sub-sample so thin spikes are never skipped
            float best = 0f;
            for (int k = 0; k < SubSamples; k++)
            {
                beatTime += subTime;
                if (beatTime >= beatLength)
                {
                    beatTime -= beatLength;
                    NextBeat();
                }
                float v = Waveform(beatTime) * beatAmp;
                if (Mathf.Abs(v) > Mathf.Abs(best)) best = v;
            }

            head = (head + 1) % values.Length;
            values[head] = best + (Random.value - 0.5f) * 2f * noise;
        }

        if (steps > 0) SetVerticesDirty();
    }

    void NextBeat()
    {
        float baseLength = 60f / Mathf.Max(bpm, 1f);
        beatLength = baseLength * (1f + Random.Range(-irregularity, irregularity));
        beatAmp = amplitude * (1f + Random.Range(-irregularity, irregularity) * 0.6f);
    }

    // One heartbeat, time in seconds since the beat started (fixed shape at any heart rate).
    static float Waveform(float t)
    {
        return Bump(t, 0.08f, 0.022f, 0.12f)    // P
             + Bump(t, 0.155f, 0.008f, -0.14f)  // Q
             + Bump(t, 0.175f, 0.009f, 1f)      // R
             + Bump(t, 0.195f, 0.010f, -0.3f)   // S
             + Bump(t, 0.32f, 0.035f, 0.22f);   // T
    }

    static float Bump(float x, float center, float width, float height)
    {
        float d = (x - center) / width;
        return height * Mathf.Exp(-d * d);
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();

        if (drawGrid) DrawGrid(vh, r);

        EnsureBuffer();
        int n = values.Length;
        float dx = r.width / (n - 1);
        float midY = r.center.y;
        float halfH = r.height * 0.5f;

        for (int i = 0; i < n - 1; i++)
        {
            int ahead = (i - head + n) % n;
            if (ahead <= gapColumns) continue; // gap in front of the sweep

            float age = ((head - i + n) % n) / (float)n; // 0 = newest
            Color c = color;
            c.a *= Mathf.Pow(1f - age, trailFade);

            Vector2 a = new Vector2(r.xMin + i * dx, midY + values[i] * halfH);
            Vector2 b = new Vector2(r.xMin + (i + 1) * dx, midY + values[i + 1] * halfH);
            AddLine(vh, a, b, lineThickness, c);
        }

        // bright dot at the sweep head
        Vector2 h = new Vector2(r.xMin + head * dx, midY + values[head] * halfH);
        AddQuad(vh, h, headDotSize, color);
    }

    void DrawGrid(VertexHelper vh, Rect r)
    {
        for (int x = 0; x <= gridColumns; x++)
        {
            float px = r.xMin + r.width * x / gridColumns;
            AddLine(vh, new Vector2(px, r.yMin), new Vector2(px, r.yMax), 1f, gridColor);
        }
        for (int y = 0; y <= gridRows; y++)
        {
            float py = r.yMin + r.height * y / gridRows;
            AddLine(vh, new Vector2(r.xMin, py), new Vector2(r.xMax, py), 1f, gridColor);
        }
    }

    static void AddLine(VertexHelper vh, Vector2 a, Vector2 b, float thickness, Color c)
    {
        Vector2 dir = b - a;
        if (dir.sqrMagnitude < 0.0001f) return;
        dir.Normalize();

        // extend slightly so neighbouring segments overlap without gaps
        a -= dir * thickness * 0.5f;
        b += dir * thickness * 0.5f;
        Vector2 n = new Vector2(-dir.y, dir.x) * thickness * 0.5f;

        int i = vh.currentVertCount;
        vh.AddVert(a - n, c, Vector4.zero);
        vh.AddVert(a + n, c, Vector4.zero);
        vh.AddVert(b + n, c, Vector4.zero);
        vh.AddVert(b - n, c, Vector4.zero);
        vh.AddTriangle(i, i + 1, i + 2);
        vh.AddTriangle(i + 2, i + 3, i);
    }

    static void AddQuad(VertexHelper vh, Vector2 center, float size, Color c)
    {
        float h = size * 0.5f;
        int i = vh.currentVertCount;
        vh.AddVert(center + new Vector2(-h, -h), c, Vector4.zero);
        vh.AddVert(center + new Vector2(-h, h), c, Vector4.zero);
        vh.AddVert(center + new Vector2(h, h), c, Vector4.zero);
        vh.AddVert(center + new Vector2(h, -h), c, Vector4.zero);
        vh.AddTriangle(i, i + 1, i + 2);
        vh.AddTriangle(i + 2, i + 3, i);
    }
}
