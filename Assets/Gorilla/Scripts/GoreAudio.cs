using UnityEngine;

public enum GoreSound { Crack, Tear, Squelch, Squirt, Splat, Drip, Thud, Crunch }

/// <summary>
/// Gore sound effects built at startup from physical sound models (no audio files):
/// wet sounds are clouds of ringing air bubbles (Minnaert resonance, the way liquid really sounds),
/// bone is a sharp fracture exciting stiff resonances plus splinters and crunch, tearing flesh is
/// fibres snapping faster and faster over a wet, low stretch. Everything gets a short room reverb
/// and a little saturation so it sounds recorded instead of synthetic. Several variants each.
/// </summary>
public static class GoreAudio
{
    const int Rate = 44100;
    const int Variants = 3;
    const int Kinds = 8;
    static AudioClip[][] s_Banks, s_Recorded;
    static AudioClip s_Creak;
    static readonly float[] s_Tmp = new float[Rate];
    static readonly int[] s_Last = new int[Kinds];
    static readonly string[] s_Prefix = { "crack_", "tear_", "squelch_", "squirt_", "splat_", "drip_", "thud_", "crunch_" };

    /// <summary>A real recording when there is one (Resources/GoreFoley), otherwise a synthesized variant.</summary>
    public static AudioClip Get(GoreSound kind)
    {
        if (s_Recorded == null) LoadRecorded();
        var rec = s_Recorded[(int)kind];
        if (rec.Length > 0)
        {
            int i = Random.Range(0, rec.Length);
            if (rec.Length > 1 && i == s_Last[(int)kind]) i = (i + 1) % rec.Length;   // never the same one twice
            s_Last[(int)kind] = i;
            return rec[i];
        }
        if (s_Banks == null) Build();
        var bank = s_Banks[(int)kind];
        return bank[Random.Range(0, bank.Length)];
    }

    public static AudioClip CreakLoop
    {
        get
        {
            if (s_Recorded == null) LoadRecorded();
            if (!s_Creak) s_Creak = MakeCreak();
            return s_Creak;
        }
    }

    /// <summary>Loads the recordings and builds the synthesized sounds now, not in the middle of the first rip.</summary>
    public static void Prewarm()
    {
        if (s_Recorded == null) LoadRecorded();
        if (s_Banks == null) Build();
        _ = CreakLoop;
    }

    // Recorded gore foley (free pack by icysoap, itch.io): crack_*, crunch_*, tear_*, creak_loop.
    static void LoadRecorded()
    {
        var lists = new System.Collections.Generic.List<AudioClip>[Kinds];
        for (int k = 0; k < Kinds; k++) lists[k] = new System.Collections.Generic.List<AudioClip>();
        foreach (var clip in Resources.LoadAll<AudioClip>("GoreFoley"))
        {
            if (clip.name == "creak_loop") s_Creak = clip;
            for (int k = 0; k < Kinds; k++)
                if (clip.name.StartsWith(s_Prefix[k])) lists[k].Add(clip);
        }
        s_Recorded = new AudioClip[Kinds][];
        for (int k = 0; k < Kinds; k++) s_Recorded[k] = lists[k].ToArray();
    }

    static void Build()
    {
        s_Banks = new AudioClip[Kinds][];
        for (int k = 0; k < Kinds; k++)
        {
            s_Banks[k] = new AudioClip[Variants];
            for (int v = 0; v < Variants; v++)
            {
                var rng = new System.Random(1000 * k + v * 37 + 11);
                float[] data = (GoreSound)k switch
                {
                    GoreSound.Crack => Crack(rng),
                    GoreSound.Tear => Tear(rng),
                    GoreSound.Squelch => Squelch(rng),
                    GoreSound.Squirt => Squirt(rng),
                    GoreSound.Splat => Splat(rng),
                    GoreSound.Drip => Drip(rng),
                    GoreSound.Crunch => Crack(rng),
                    _ => Thud(rng),
                };
                s_Banks[k][v] = ToClip("Gore_" + (GoreSound)k + v, data);
            }
        }
    }

    // ------------------------------------------------------------------ sounds
    // Bone breaking: a sharp snap, a few splinters, gristly crunch, the thump of the body, a little wetness.
    static float[] Crack(System.Random r)
    {
        var d = Buf(0.45f);
        float pitch = U(r, 0.8f, 1.2f), t = 0.004f;
        Burst(d, r, t, 1f, 0.0006f, 3500f, 0.5f);
        Modes(d, r, t, 0.9f, pitch);
        int splinters = 2 + r.Next(4);
        for (int s = 0; s < splinters; s++)
        {
            t += U(r, 0.006f, 0.03f);
            float a = U(r, 0.25f, 0.7f);
            Burst(d, r, t, a, U(r, 0.0004f, 0.001f), U(r, 2000f, 5000f), 0.7f);
            Modes(d, r, t, a * 0.6f, pitch * U(r, 0.9f, 1.4f));
        }
        for (int c = 0, n = 30 + r.Next(30); c < n; c++)
        {
            float ct = 0.01f + 0.16f * Mathf.Pow((float)r.NextDouble(), 1.6f);
            Burst(d, r, ct, U(r, 0.05f, 0.3f) * (1f - ct * 4f), U(r, 0.0003f, 0.0012f), U(r, 1200f, 4500f), 1.2f);
        }
        Thump(d, 0.006f, 0.6f, U(r, 130f, 160f), U(r, 60f, 75f), 0.05f);
        Bubbles(d, r, 0.02f, 0.22f, 12, 0.0008f, 0.004f, 0.07f, 0.2f, 1.5f);
        Drive(d, 2f);
        return Room(d, 0.1f);
    }

    // Flesh tearing: fibres popping faster and faster, wet bubbling and a low stretching groan.
    static float[] Tear(System.Random r)
    {
        float len = U(r, 0.55f, 0.8f), peakAt = U(r, 0.12f, 0.22f);
        var d = Buf(len);
        float Env(float x) => Mathf.Clamp01(x / peakAt) * Mathf.Clamp01((len - 0.04f - x) / (len - 0.04f - peakAt));
        for (float x = 0f; ;)
        {
            float e = Env(x);
            x += -Mathf.Log(1f - (float)r.NextDouble() * 0.999f) / (60f + 1100f * e * e);
            if (x >= len) break;
            float a = U(r, 0.1f, 1f);
            Burst(d, r, x, a * a * (0.25f + 0.75f * Env(x)) * 0.9f, U(r, 0.0003f, 0.0015f), U(r, 1300f, 5000f), 1.1f);
        }
        for (int i = 0, n = (int)(len * 220f); i < n; i++)
        {
            float x = U(r, 0f, len);
            if (r.NextDouble() > Env(x)) continue;
            float rad = Mathf.Exp(U(r, Mathf.Log(0.0006f), Mathf.Log(0.005f)));
            Bubble(d, x, rad, 0.22f * Mathf.Pow(rad / 0.003f, 0.7f) * U(r, 0.3f, 1f), U(r, 0.05f, 0.3f));
        }
        var lp = Biquad.Low(380f);
        var hp = Biquad.High(2800f);
        for (int i = 0; i < d.Length; i++)
        {
            float e = Env(i / (float)Rate), n = N(r);
            d[i] += lp.Run(n) * e * 2.5f + hp.Run(n) * e * 0.08f;
        }
        return Room(d, 0.1f);
    }

    // Wet squelch: a fleshy slap, a gush of bubbles, a low slosh.
    static float[] Squelch(System.Random r)
    {
        var d = Buf(0.42f);
        Burst(d, r, 0.002f, 0.8f, 0.004f, U(r, 700f, 1100f), 0.8f);
        Noise(d, r, 0f, 0.6f, 0.006f, 0.08f, Biquad.Low(U(r, 220f, 320f)));
        Bubbles(d, r, 0.003f, 0.35f, 55 + r.Next(30), 0.001f, 0.008f, 0.3f, 0.15f, 2.2f);
        return Room(d, 0.09f);
    }

    // Arterial squirt: a pressurised hiss with a fizz of tiny bubbles and a gurgle underneath.
    static float[] Squirt(System.Random r)
    {
        float len = U(r, 0.22f, 0.32f);
        var d = Buf(len);
        var bp = Biquad.Band(U(r, 2800f, 4200f), 0.6f);
        var lo = Biquad.Low(900f);
        for (int i = 0; i < d.Length; i++)
        {
            float x = i / (float)Rate;
            float env = Mathf.Clamp01(x / 0.012f) * Mathf.Clamp01((len - x) / 0.08f) * (0.8f + 0.2f * Mathf.Sin(x * 160f));
            float n = N(r);
            d[i] = (bp.Run(n) * 0.35f + lo.Run(n) * 0.6f) * env;
        }
        Bubbles(d, r, 0f, len * 0.9f, 70, 0.0004f, 0.0014f, 0.14f, 0.4f, 1f);
        Bubbles(d, r, 0.01f, len * 0.9f, 8, 0.003f, 0.007f, 0.3f, 0.1f, 1f);
        return Room(d, 0.07f);
    }

    // Blood landing on the floor: a soft wet slap and a quick patter of bubbles.
    static float[] Splat(System.Random r)
    {
        var d = Buf(0.2f);
        Burst(d, r, 0.001f, 0.7f, 0.003f, U(r, 600f, 1000f), 0.7f);
        Burst(d, r, 0.001f, 0.25f, 0.0008f, U(r, 2500f, 4000f), 1f);
        Bubbles(d, r, 0.002f, 0.09f, 14 + r.Next(14), 0.0007f, 0.004f, 0.28f, 0.2f, 1.6f);
        return Room(d, 0.07f);
    }

    // A drop falling into blood: a tiny tick and the rising "plink".
    static float[] Drip(System.Random r)
    {
        var d = Buf(0.15f);
        Burst(d, r, 0.0005f, 0.12f, 0.0005f, 4000f, 1f);
        Bubble(d, 0.003f, U(r, 0.0025f, 0.0045f), 0.9f, U(r, 0.25f, 0.45f));
        if (r.NextDouble() < 0.6) Bubble(d, U(r, 0.02f, 0.05f), U(r, 0.0012f, 0.002f), 0.25f, 0.2f);
        return Room(d, 0.15f);
    }

    // A heavy body part hitting the ground: deep thump, skin slap, wet smack.
    static float[] Thud(System.Random r)
    {
        var d = Buf(0.4f);
        Thump(d, 0.001f, 1f, U(r, 120f, 150f), U(r, 50f, 62f), 0.07f);
        Burst(d, r, 0.001f, 0.7f, 0.005f, U(r, 1400f, 2200f), 0.6f);
        Noise(d, r, 0f, 0.5f, 0.002f, 0.03f, Biquad.Low(450f));
        Bubbles(d, r, 0.004f, 0.12f, 18, 0.001f, 0.006f, 0.22f, 0.15f, 1.8f);
        Drive(d, 1.6f);
        return Room(d, 0.1f);
    }

    /// <summary>Seamless 2 s loop of sinew and skin stretching: rubbery stick-slip, fibre ticks, wet clicks.</summary>
    static AudioClip MakeCreak()
    {
        var r = new System.Random(77);
        float total = 2.25f, loop = 2.0f;
        var d = Buf(total);
        var res1 = Biquad.Band(210f, 7f);
        var res2 = Biquad.Band(640f, 5f);
        var imp = new float[d.Length];
        for (float x = 0f; x < total - 0.01f; x += U(r, 0.014f, 0.04f))
            imp[(int)(x * Rate)] = U(r, 0.5f, 1.4f);
        for (int i = 0; i < d.Length; i++)
            d[i] = res1.Run(imp[i]) + res2.Run(imp[i]) * 0.6f;
        Normalize(d, 0.8f);
        for (float x = 0f; x < total - 0.01f; x += U(r, 0.02f, 0.09f))
            Burst(d, r, x, U(r, 0.05f, 0.25f), 0.0006f, U(r, 2000f, 4500f), 1.2f);
        Bubbles(d, r, 0f, total - 0.02f, 40, 0.001f, 0.003f, 0.12f, 0.2f, 1f);

        int n = Mathf.CeilToInt(loop * Rate), xf = d.Length - n;      // crossfade the tail into the head
        var o = new float[n];
        for (int i = 0; i < n; i++) o[i] = d[i];
        for (int i = 0; i < xf; i++)
        {
            float w = i / (float)xf;
            o[i] = d[n + i] * (1f - w) + d[i] * w;
        }
        Normalize(o, 0.9f);
        var clip = AudioClip.Create("Gore_Creak", n, 1, Rate, false);
        clip.SetData(o, 0);
        return clip;
    }

    // ------------------------------------------------------------------ building blocks
    /// <summary>One air bubble ringing in liquid: a damped sine that rises in pitch. radius in metres.</summary>
    static void Bubble(float[] d, float t, float radius, float amp, float rise)
    {
        float f0 = 3.26f / radius;
        int start = (int)(t * Rate);
        if (f0 > 15000f || start < 0 || start >= d.Length) return;
        float damp = 0.13f * f0 + 0.0072f * Mathf.Pow(f0, 1.5f);
        int len = Mathf.Min((int)(6f / damp * Rate), d.Length - start);
        float k = Mathf.Exp(-damp / Rate), env = amp, phase = 0f;
        for (int i = 0; i < len; i++)
        {
            phase += 2f * Mathf.PI * f0 * (1f + rise * damp * i / Rate) / Rate;
            d[start + i] += env * Mathf.Sin(phase);
            env *= k;
        }
    }

    /// <summary>A cloud of bubbles with sizes spread log-evenly, bunched toward the start.</summary>
    static void Bubbles(float[] d, System.Random r, float t0, float t1, int count, float rMin, float rMax, float amp, float rise, float bunch)
    {
        for (int i = 0; i < count; i++)
        {
            float t = t0 + (t1 - t0) * Mathf.Pow((float)r.NextDouble(), bunch);
            float rad = Mathf.Exp(U(r, Mathf.Log(rMin), Mathf.Log(rMax)));
            Bubble(d, t, rad, amp * Mathf.Pow(rad / 0.003f, 0.7f) * U(r, 0.3f, 1f), rise * U(r, 0.5f, 1.5f));
        }
    }

    /// <summary>Stiff resonances struck by a fracture (bone / cartilage).</summary>
    static void Modes(float[] d, System.Random r, float t, float amp, float pitch)
    {
        float[] f = { 1150f, 2300f, 3650f, 5100f, 7300f };
        float[] dec = { 0.014f, 0.008f, 0.005f, 0.0035f, 0.002f };
        int start = (int)(t * Rate);
        for (int m = 0; m < f.Length; m++)
        {
            float w = 2f * Mathf.PI * Mathf.Min(f[m] * pitch * U(r, 0.85f, 1.15f), 16000f) / Rate;
            float k = Mathf.Exp(-1f / (dec[m] * Rate)), env = amp * U(r, 0.4f, 1f) / (1f + m * 0.4f), ph = U(r, 0f, 6.283f);
            int len = Mathf.Min((int)(dec[m] * 7f * Rate), d.Length - start);
            for (int i = 0; i < len; i++)
            {
                d[start + i] += env * Mathf.Sin(ph + w * i);
                env *= k;
            }
        }
    }

    /// <summary>Short band-limited noise burst peaking at amp (a snap, slap or fibre popping).</summary>
    static void Burst(float[] d, System.Random r, float t, float amp, float decay, float freq, float q)
    {
        var bp = Biquad.Band(freq, q);
        int start = (int)(t * Rate), len = Mathf.Min((int)(decay * 8f * Rate) + 2, d.Length - start, s_Tmp.Length);
        if (start < 0 || len <= 0) return;
        float peak = 1e-6f;
        for (int i = 0; i < len; i++)
        {
            s_Tmp[i] = bp.Run(N(r) * Mathf.Exp(-i / (decay * Rate)));
            peak = Mathf.Max(peak, Mathf.Abs(s_Tmp[i]));
        }
        float g = amp / peak;
        for (int i = 0; i < len; i++) d[start + i] += s_Tmp[i] * g;
    }

    /// <summary>Filtered noise with an attack and decay, peaking at amp (slosh, body).</summary>
    static void Noise(float[] d, System.Random r, float t, float amp, float attack, float decay, Biquad filter)
    {
        int start = (int)(t * Rate), len = Mathf.Min((int)((attack + decay * 7f) * Rate), d.Length - start, s_Tmp.Length);
        if (start < 0 || len <= 0) return;
        float peak = 1e-6f;
        for (int i = 0; i < len; i++)
        {
            float x = i / (float)Rate;
            s_Tmp[i] = filter.Run(N(r)) * Mathf.Min(1f, x / attack) * Mathf.Exp(-Mathf.Max(0f, x - attack) / decay);
            peak = Mathf.Max(peak, Mathf.Abs(s_Tmp[i]));
        }
        float g = amp / peak;
        for (int i = 0; i < len; i++) d[start + i] += s_Tmp[i] * g;
    }

    /// <summary>Low body thump whose pitch drops, like weight landing.</summary>
    static void Thump(float[] d, float t, float amp, float fStart, float fEnd, float decay)
    {
        int start = (int)(t * Rate), len = Mathf.Min((int)(decay * 8f * Rate), d.Length - start);
        float ph = 0f;
        for (int i = 0; i < len; i++)
        {
            float x = i / (float)Rate;
            ph += 2f * Mathf.PI * (fEnd + (fStart - fEnd) * Mathf.Exp(-x / 0.02f)) / Rate;
            d[start + i] += amp * Mathf.Sin(ph) * Mathf.Exp(-x / decay) * Mathf.Clamp01(i / 30f);
        }
    }

    /// <summary>Soft saturation: thicker, punchier transients.</summary>
    static void Drive(float[] d, float amount)
    {
        Normalize(d, 1f);
        float norm = 1f / (float)System.Math.Tanh(amount);
        for (int i = 0; i < d.Length; i++) d[i] = (float)System.Math.Tanh(d[i] * amount) * norm;
    }

    /// <summary>Short room reverb (Schroeder: 4 damped combs + 2 allpasses) so sounds sit in a space.</summary>
    static float[] Room(float[] dry, float wet)
    {
        int[] cl = { 1116, 1188, 1277, 1356 }, al = { 556, 441 };
        var o = new float[dry.Length + (int)(0.35f * Rate)];
        var cb = new float[4][];
        var ci = new int[4];
        var cs = new float[4];
        for (int c = 0; c < 4; c++) cb[c] = new float[cl[c]];
        var ab = new float[2][];
        var ai = new int[2];
        for (int a = 0; a < 2; a++) ab[a] = new float[al[a]];
        Normalize(dry, 1f);
        for (int i = 0; i < o.Length; i++)
        {
            float x = i < dry.Length ? dry[i] : 0f, acc = 0f;
            for (int c = 0; c < 4; c++)
            {
                float y = cb[c][ci[c]];
                cs[c] = y * 0.6f + cs[c] * 0.4f;
                cb[c][ci[c]] = x * 0.3f + cs[c] * 0.74f;
                if (++ci[c] >= cl[c]) ci[c] = 0;
                acc += y;
            }
            for (int a = 0; a < 2; a++)
            {
                float b = ab[a][ai[a]];
                ab[a][ai[a]] = acc + b * 0.5f;
                acc = b - acc;
                if (++ai[a] >= al[a]) ai[a] = 0;
            }
            o[i] = x + acc * wet;
        }
        return o;
    }

    // ------------------------------------------------------------------ DSP helpers
    struct Biquad
    {
        float b0, b1, b2, a1, a2, z1, z2;

        static Biquad Make(float b0, float b1, float b2, float a0, float a1, float a2) =>
            new Biquad { b0 = b0 / a0, b1 = b1 / a0, b2 = b2 / a0, a1 = a1 / a0, a2 = a2 / a0 };

        public static Biquad Band(float f, float q)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w);
            return Make(al, 0f, -al, 1f + al, -2f * c, 1f - al);
        }

        public static Biquad Low(float f, float q = 0.707f)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w);
            return Make((1f - c) / 2f, 1f - c, (1f - c) / 2f, 1f + al, -2f * c, 1f - al);
        }

        public static Biquad High(float f, float q = 0.707f)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / (2f * q), c = Mathf.Cos(w);
            return Make((1f + c) / 2f, -(1f + c), (1f + c) / 2f, 1f + al, -2f * c, 1f - al);
        }

        public float Run(float x)
        {
            float y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;
            return y;
        }
    }

    static float N(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
    static float U(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
    static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

    static void Normalize(float[] d, float peak)
    {
        float m = 1e-6f;
        foreach (var x in d) m = Mathf.Max(m, Mathf.Abs(x));
        float g = peak / m;
        for (int i = 0; i < d.Length; i++) d[i] *= g;
    }

    static AudioClip ToClip(string name, float[] d)
    {
        Normalize(d, 0.92f);
        int fade = Mathf.Min(400, d.Length / 4);                    // no click at the end
        for (int i = 0; i < fade; i++) d[d.Length - 1 - i] *= i / (float)fade;
        var clip = AudioClip.Create(name, d.Length, 1, Rate, false);
        clip.SetData(d, 0);
        return clip;
    }
}
