using UnityEngine;

// Default gun sounds. The gunshots are made in code; everything else (reloads, pump, dry fire, casings, draw)
// is real recordings in Audio/Resources/Guns (see the CREDITS.txt there).
// Assign your own clips on the Pistol / Shotgun and these are ignored.
public static class GunAudio
{
    // Real recordings, loaded once. Where there are a few takes, a random one is picked each time.
    static readonly System.Collections.Generic.Dictionary<string, AudioClip[]> real = new System.Collections.Generic.Dictionary<string, AudioClip[]>();

    static AudioClip[] RealSet(string name)
    {
        if (real.TryGetValue(name, out AudioClip[] set) && set.Length > 0 && set[0]) return set;
        var list = new System.Collections.Generic.List<AudioClip>();
        AudioClip single = Resources.Load<AudioClip>("Guns/" + name);
        if (single) list.Add(single);
        for (int i = 1; i <= 8; i++)
        {
            AudioClip c = Resources.Load<AudioClip>("Guns/" + name + "_" + i);
            if (c) list.Add(c);
        }
        set = list.ToArray();
        real[name] = set;
        return set;
    }

    static AudioClip Real(string name)
    {
        AudioClip[] set = RealSet(name);
        return set.Length > 0 ? set[Random.Range(0, set.Length)] : null;
    }

    const int Rate = 44100;

    static AudioClip fire, dryFire, magOut, magIn, slide, draw;
    static AudioClip[] shells;
    static AudioClip shotgunFire, pumpBack, pumpForward, shellInsert;
    static AudioClip[] hulls;

    public static AudioClip Fire => fire ? fire : (fire = MakeFire());
    public static AudioClip DryFire => Real("shotgun_dry_fire") ?? (dryFire ? dryFire : (dryFire = MakeDryFire()));
    public static AudioClip MagOut => Real("pistol_mag_out") ?? (magOut ? magOut : (magOut = MakeMagOut()));
    public static AudioClip MagIn => Real("pistol_mag_in") ?? (magIn ? magIn : (magIn = MakeMagIn()));
    public static AudioClip Slide => Real("pistol_slide") ?? (slide ? slide : (slide = MakeSlide()));
    public static AudioClip Draw => Real("draw") ?? (draw ? draw : (draw = MakeDraw()));
    public static AudioClip ShotgunFire => shotgunFire ? shotgunFire : (shotgunFire = MakeShotgunFire());
    public static AudioClip PumpBack => Real("shotgun_pump_back") ?? (pumpBack ? pumpBack : (pumpBack = MakePumpBack()));
    public static AudioClip PumpForward => Real("shotgun_pump_forward") ?? (pumpForward ? pumpForward : (pumpForward = MakePumpForward()));
    public static AudioClip ShellInsert => Real("shotgun_shell_insert") ?? (shellInsert ? shellInsert : (shellInsert = MakeShellInsert()));

    // Plastic shotgun hulls hitting the floor: duller than brass.
    public static AudioClip[] Hulls
    {
        get
        {
            if (hulls == null || hulls.Length == 0 || !hulls[0])
            {
                hulls = RealSet("hull");
                if (hulls.Length == 0) hulls = new[] { MakeHull(900f, 31), MakeHull(1050f, 32), MakeHull(1200f, 33) };
            }
            return hulls;
        }
    }

    // Builds every clip up front, so the first shot or reload doesn't hitch while sounds generate.
    public static void Warmup()
    {
        _ = Fire; _ = DryFire; _ = MagOut; _ = MagIn; _ = Slide; _ = Draw; _ = Shells;
    }

    public static void WarmupShotgun()
    {
        _ = ShotgunFire; _ = PumpBack; _ = PumpForward; _ = ShellInsert; _ = DryFire; _ = Draw;
    }

    public static AudioClip[] Shells
    {
        get
        {
            if (shells == null || shells.Length == 0 || !shells[0])
            {
                shells = RealSet("brass");
                if (shells.Length == 0) shells = new[] { MakeShell(2600f, 11), MakeShell(3050f, 12), MakeShell(3500f, 13) };
            }
            return shells;
        }
    }

    // ---------------- Clips ----------------

    static AudioClip MakeFire()
    {
        var rng = new System.Random(1);
        float[] d = new float[(int)(Rate * 0.8f)];
        float body = 0f, rumble = 0f;

        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float n = Noise(rng);
            body += (n - body) * 0.25f;     // low-passed noise: the blast
            rumble += (n - rumble) * 0.05f; // heavier low-pass: room echo

            float crack = n * Mathf.Exp(-t * 110f);
            float blast = body * Mathf.Exp(-t * 20f) * 2.2f;
            float boom = Mathf.Sin(2f * Mathf.PI * 55f * t * (1f - t * 0.6f)) * Mathf.Exp(-t * 13f) * 0.9f;
            float tail = rumble * Mathf.Exp(-t * 4.5f) * 4f;

            d[i] = crack * 0.8f + blast + boom + tail;
        }
        return Finish("Pistol Fire (generated)", d, 0.95f);
    }

    static AudioClip MakeDryFire()
    {
        var rng = new System.Random(2);
        float[] d = new float[(int)(Rate * 0.1f)];
        Click(d, 0f, 1f, 420f, 3300f, rng);
        Click(d, 0.011f, 0.45f, 520f, 2500f, rng);
        return Finish("Dry Fire (generated)", d, 0.8f);
    }

    static AudioClip MakeMagOut()
    {
        var rng = new System.Random(3);
        float[] d = new float[(int)(Rate * 0.26f)];
        Click(d, 0f, 1f, 300f, 1900f, rng);
        Scrape(d, 0.02f, 0.13f, 0.18f, rng);
        Click(d, 0.12f, 0.35f, 400f, 1400f, rng);
        return Finish("Mag Out (generated)", d, 0.75f);
    }

    static AudioClip MakeMagIn()
    {
        var rng = new System.Random(4);
        float[] d = new float[(int)(Rate * 0.22f)];
        Scrape(d, 0f, 0.05f, 0.12f, rng);
        Click(d, 0.05f, 1f, 240f, 1500f, rng);
        Thunk(d, 0.05f, 0.7f, 170f, 55f);
        return Finish("Mag In (generated)", d, 0.85f);
    }

    static AudioClip MakeSlide()
    {
        var rng = new System.Random(5);
        float[] d = new float[(int)(Rate * 0.36f)];
        Click(d, 0f, 0.6f, 350f, 1700f, rng);
        Scrape(d, 0.01f, 0.09f, 0.2f, rng);
        Click(d, 0.12f, 1f, 260f, 2100f, rng);
        Click(d, 0.132f, 0.55f, 320f, 2900f, rng);
        Thunk(d, 0.12f, 0.4f, 210f, 50f);
        return Finish("Slide (generated)", d, 0.85f);
    }

    static AudioClip MakeDraw()
    {
        var rng = new System.Random(6);
        float[] d = new float[(int)(Rate * 0.32f)];
        float lp = 0f;
        int end = (int)(Rate * 0.2f);
        for (int i = 0; i < end; i++)
        {
            float x = i / (float)end;
            lp += (Noise(rng) - lp) * 0.08f;
            d[i] += lp * Mathf.Sin(x * Mathf.PI) * 0.6f; // cloth swish
        }
        Click(d, 0.22f, 0.5f, 380f, 2200f, rng);
        return Finish("Draw (generated)", d, 0.6f);
    }

    // Bigger, lower and longer than the pistol.
    static AudioClip MakeShotgunFire()
    {
        var rng = new System.Random(21);
        float[] d = new float[(int)(Rate * 1.3f)];
        float body = 0f, rumble = 0f;

        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float n = Noise(rng);
            body += (n - body) * 0.18f;
            rumble += (n - rumble) * 0.03f;

            float crack = n * Mathf.Exp(-t * 80f);
            float blast = body * Mathf.Exp(-t * 11f) * 2.8f;
            float boom = Mathf.Sin(2f * Mathf.PI * 42f * t * (1f - t * 0.5f)) * Mathf.Exp(-t * 8f) * 1.3f;
            float tail = rumble * Mathf.Exp(-t * 2.8f) * 6f;

            d[i] = crack + blast + boom + tail;
        }
        return Finish("Shotgun Fire (generated)", d, 0.97f);
    }

    static AudioClip MakePumpBack()
    {
        var rng = new System.Random(22);
        float[] d = new float[(int)(Rate * 0.26f)];
        Click(d, 0f, 0.7f, 300f, 1400f, rng);
        Scrape(d, 0.01f, 0.12f, 0.28f, rng);
        Click(d, 0.12f, 0.9f, 220f, 1100f, rng);
        Thunk(d, 0.12f, 0.5f, 160f, 45f);
        return Finish("Pump Back (generated)", d, 0.85f);
    }

    static AudioClip MakePumpForward()
    {
        var rng = new System.Random(23);
        float[] d = new float[(int)(Rate * 0.24f)];
        Scrape(d, 0f, 0.08f, 0.25f, rng);
        Click(d, 0.08f, 1f, 230f, 1300f, rng);
        Click(d, 0.09f, 0.5f, 300f, 2200f, rng);
        Thunk(d, 0.08f, 0.6f, 140f, 40f);
        return Finish("Pump Forward (generated)", d, 0.9f);
    }

    static AudioClip MakeShellInsert()
    {
        var rng = new System.Random(24);
        float[] d = new float[(int)(Rate * 0.2f)];
        Scrape(d, 0f, 0.06f, 0.16f, rng);
        Click(d, 0.06f, 0.9f, 280f, 1700f, rng);
        Thunk(d, 0.06f, 0.3f, 220f, 60f);
        return Finish("Shell Insert (generated)", d, 0.75f);
    }

    static AudioClip MakeHull(float baseFreq, int seed)
    {
        var rng = new System.Random(seed);
        float[] d = new float[(int)(Rate * 0.18f)];
        float[] ratio = { 1f, 1.8f, 2.9f };
        float[] decay = { 55f, 75f, 110f };
        float[] amp = { 1f, 0.5f, 0.25f };

        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float v = 0f;
            for (int k = 0; k < ratio.Length; k++)
                v += Mathf.Sin(2f * Mathf.PI * baseFreq * ratio[k] * t) * Mathf.Exp(-t * decay[k]) * amp[k];
            v += Noise(rng) * Mathf.Exp(-t * 400f) * 0.6f;                                   // plastic tock
            v += Mathf.Sin(2f * Mathf.PI * 3800f * t) * Mathf.Exp(-t * 40f) * 0.15f;          // brass base tick
            d[i] = v;
        }
        return Finish("Shotgun Hull (generated)", d, 0.65f);
    }

    // A small brass casing bouncing: a few ringing metallic partials.
    static AudioClip MakeShell(float baseFreq, int seed)
    {
        var rng = new System.Random(seed);
        float[] d = new float[(int)(Rate * 0.4f)];
        float[] ratio = { 1f, 1.47f, 2.09f, 2.76f, 3.51f };
        float[] decay = { 14f, 19f, 26f, 34f, 45f };
        float[] amp = { 1f, 0.6f, 0.45f, 0.28f, 0.18f };

        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float v = 0f;
            for (int k = 0; k < ratio.Length; k++)
                v += Mathf.Sin(2f * Mathf.PI * baseFreq * ratio[k] * t) * Mathf.Exp(-t * decay[k]) * amp[k];
            v += Noise(rng) * Mathf.Exp(-t * 600f) * 0.8f; // initial tick
            d[i] = v;
        }
        return Finish("Shell Casing (generated)", d, 0.7f);
    }

    // ---------------- Building blocks ----------------

    static float Noise(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);

    // Sharp mechanical click: high-passed noise plus a short metallic ping.
    static void Click(float[] d, float at, float amp, float decay, float tone, System.Random rng)
    {
        int start = (int)(at * Rate);
        int len = (int)(Rate * 0.04f);
        float prev = 0f;
        for (int i = 0; i < len && start + i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float n = Noise(rng);
            float hp = n - prev;
            prev = n;
            d[start + i] += (hp * 0.6f + Mathf.Sin(2f * Mathf.PI * tone * t) * 0.6f) * Mathf.Exp(-t * decay) * amp;
        }
    }

    // Metal sliding against metal.
    static void Scrape(float[] d, float from, float to, float amp, System.Random rng)
    {
        int a = (int)(from * Rate), b = Mathf.Min((int)(to * Rate), d.Length);
        float prev = 0f;
        for (int i = a; i < b; i++)
        {
            float x = (i - a) / (float)Mathf.Max(b - a, 1);
            float n = Noise(rng);
            d[i] += (n - prev) * Mathf.Sin(x * Mathf.PI) * amp;
            prev = n;
        }
    }

    // Low body thump.
    static void Thunk(float[] d, float at, float amp, float freq, float decay)
    {
        int start = (int)(at * Rate);
        for (int i = 0; start + i < d.Length && i < Rate / 5; i++)
        {
            float t = i / (float)Rate;
            d[start + i] += Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-t * decay) * amp;
        }
    }

    // Normalise, soften the edges, and turn into an AudioClip.
    static AudioClip Finish(string name, float[] d, float peak)
    {
        float max = 0.0001f;
        foreach (float v in d) max = Mathf.Max(max, Mathf.Abs(v));
        float gain = peak / max;

        int fadeIn = Mathf.Min(40, d.Length);
        int fadeOut = Mathf.Min(Rate / 50, d.Length);
        for (int i = 0; i < d.Length; i++)
        {
            float g = gain;
            if (i < fadeIn) g *= i / (float)fadeIn;
            int fromEnd = d.Length - 1 - i;
            if (fromEnd < fadeOut) g *= fromEnd / (float)fadeOut;
            d[i] = Mathf.Clamp(d[i] * g, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create(name, d.Length, 1, Rate, false);
        clip.SetData(d, 0);
        return clip;
    }
}