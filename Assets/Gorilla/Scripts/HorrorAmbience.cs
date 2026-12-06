using System.Collections;
using UnityEngine;

/// <summary>
/// Creepy background for the school: a low droning room tone, and every so often a sound somewhere
/// in the building - a door creaking, slow knocking, footsteps, a locker slamming far away - or a
/// whisper right behind you.
/// </summary>
public class HorrorAmbience : MonoBehaviour
{
    public float droneVolume = 0.32f;
    public Vector2 gap = new Vector2(8f, 20f);

    Transform m_Listener;

    void Start()
    {
        var drone = gameObject.AddComponent<AudioSource>();
        drone.clip = HorrorAudio.Drone;
        drone.loop = true;
        drone.spatialBlend = 0f;
        drone.volume = droneVolume;
        drone.Play();
        StartCoroutine(Events());
    }

    IEnumerator Events()
    {
        yield return new WaitForSeconds(5f);
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(gap.x, gap.y));
            if (!m_Listener)
            {
                var l = FindAnyObjectByType<AudioListener>();
                if (!l) continue;
                m_Listener = l.transform;
            }
            int k = Random.Range(0, 5);
            Vector3 pos;
            if (k == 4)                                                     // whisper right behind you
            {
                Vector3 back = -m_Listener.forward;
                back.y = 0f;
                pos = m_Listener.position + back.normalized * Random.Range(0.8f, 1.6f) + m_Listener.right * Random.Range(-0.5f, 0.5f);
            }
            else
            {
                Vector2 d = Random.insideUnitCircle.normalized * Random.Range(5f, 11f);
                pos = m_Listener.position + new Vector3(d.x, Random.Range(-0.5f, 1f), d.y);
            }
            var go = new GameObject("Something");
            go.transform.position = pos;
            var s = go.AddComponent<AudioSource>();
            s.clip = HorrorAudio.Event(k);
            s.spatialBlend = 1f;
            s.minDistance = k == 4 ? 0.4f : 1.5f;
            s.maxDistance = 30f;
            s.dopplerLevel = 0f;
            s.volume = k == 4 ? 0.45f : 0.8f;
            s.Play();
            Destroy(go, s.clip.length + 0.2f);
        }
    }
}

/// <summary>Horror sounds synthesised at startup (no audio files).</summary>
public static class HorrorAudio
{
    const int Rate = 32000;
    static AudioClip s_Buzz, s_Tick, s_Drone;
    static AudioClip[] s_Events;

    public static AudioClip Buzz => s_Buzz ? s_Buzz : (s_Buzz = Clip("Buzz", MakeBuzz(), 0.8f));
    public static AudioClip Tick => s_Tick ? s_Tick : (s_Tick = Clip("Tick", MakeTick(), 0.9f));
    public static AudioClip Drone => s_Drone ? s_Drone : (s_Drone = Clip("Drone", MakeDrone(), 0.85f));

    public static AudioClip Event(int k)
    {
        if (s_Events == null)
            s_Events = new[]
            {
                Clip("Creak", Room(MakeCreak(), 0.3f), 0.9f), Clip("Knock", Room(MakeKnock(), 0.35f), 0.9f),
                Clip("Steps", Room(MakeSteps(), 0.3f), 0.9f), Clip("Bang", Room(MakeBang(), 0.45f), 0.9f),
                Clip("Whisper", Room(MakeWhisper(), 0.12f), 0.9f),
            };
        return s_Events[Mathf.Clamp(k, 0, s_Events.Length - 1)];
    }

    // ------------------------------------------------------------------ sounds
    static float[] MakeBuzz()                       // mains hum of a failing ballast, loops seamlessly (2 s)
    {
        var r = new System.Random(5);
        var d = new float[Rate * 2];
        var hiss = Biquad.Band(4200f, 0.8f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate, s = 0f;
            for (int h = 1; h <= 8; h++) s += Mathf.Sin(2f * Mathf.PI * 120f * h * t) / (0.6f * h * h + 0.4f) * (h % 2 == 0 ? 1.2f : 0.8f);
            s *= 0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 1.5f * t);
            float crackle = r.NextDouble() < 0.002 ? N(r) * 4f : 0f;
            d[i] = s * 0.3f + hiss.Run(N(r) * 0.12f + crackle);
        }
        return d;
    }

    static float[] MakeTick()                       // the tube catching: click + glassy ping
    {
        var r = new System.Random(6);
        var d = new float[(int)(0.25f * Rate)];
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            d[i] = (i < 40 ? N(r) * (1f - i / 40f) : 0f) + Mathf.Sin(2f * Mathf.PI * 1650f * t) * Mathf.Exp(-t * 30f) * 0.4f
                   + Mathf.Sin(2f * Mathf.PI * 120f * t) * Mathf.Exp(-t * 12f) * 0.3f;
        }
        return d;
    }

    static float[] MakeDrone()                      // 12 s loop: rumble, dissonant low tones, wind
    {
        var r = new System.Random(7);
        float total = 13f, loop = 12f;
        var d = new float[(int)(total * Rate)];
        var lp = Biquad.Low(90f);
        var wind = Biquad.Band(500f, 3f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate;
            float tones = Mathf.Sin(2f * Mathf.PI * 41.2f * t) * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.07f * t))
                        + Mathf.Sin(2f * Mathf.PI * 43.6f * t) * 0.6f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.05f * t + 1f))
                        + Mathf.Sin(2f * Mathf.PI * 61.7f * t) * 0.35f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.11f * t + 2f));
            if (i % 64 == 0) wind = Biquad.Band(350f + 250f * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 0.09f * t)), 3f).WithState(wind);
            float w = wind.Run(N(r)) * (0.3f + 0.7f * Mathf.PerlinNoise(t * 0.3f, 1.7f));
            d[i] = lp.Run(N(r)) * 1.6f * 0.5f + tones * 0.25f + w * 0.6f;
        }
        int n = (int)(loop * Rate), xf = d.Length - n;
        var o = new float[n];
        for (int i = 0; i < n; i++) o[i] = d[i];
        for (int i = 0; i < xf; i++)
        {
            float k = i / (float)xf;
            o[i] = d[n + i] * (1f - k) + d[i] * k;
        }
        return o;
    }

    static float[] MakeCreak()                      // a door slowly swinging on a rusty hinge
    {
        var r = new System.Random(8);
        float len = 1.8f;
        var d = new float[(int)(len * Rate)];
        var a = Biquad.Band(600f, 12f);
        var b = Biquad.Band(1250f, 10f);
        float next = 0.02f;
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate, env = Mathf.Sin(Mathf.PI * t / len);
            float imp = 0f;
            if (t >= next)
            {
                imp = U(r, 0.6f, 1.2f) * env;
                next = t + 1f / (25f + 70f * env) * U(r, 0.8f, 1.2f);
            }
            if (i % 64 == 0)
            {
                float f = 430f + 260f * Mathf.Sin(Mathf.PI * t / len * 1.3f);
                a = Biquad.Band(f, 12f).WithState(a);
                b = Biquad.Band(f * 2.07f, 10f).WithState(b);
            }
            d[i] = a.Run(imp) + b.Run(imp) * 0.6f;
        }
        return d;
    }

    static float[] MakeKnock()                      // three slow knocks on a door
    {
        var r = new System.Random(9);
        var d = new float[(int)(1.6f * Rate)];
        var body = Biquad.Band(230f, 6f);
        foreach (float t0 in new[] { 0.02f, 0.42f, 0.86f })
        {
            int s0 = (int)(t0 * Rate);
            for (int i = 0; i < 0.12f * Rate && s0 + i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[s0 + i] += Mathf.Sin(2f * Mathf.PI * 105f * t) * Mathf.Exp(-t * 35f) + N(r) * Mathf.Exp(-t * 160f) * 0.6f;
            }
        }
        for (int i = 0; i < d.Length; i++) d[i] += body.Run(d[i]) * 2f;
        return d;
    }

    static float[] MakeSteps()                      // someone walking slowly in another room
    {
        var r = new System.Random(10);
        var d = new float[(int)(2.6f * Rate)];
        var grit = Biquad.Band(2400f, 1.2f);
        for (int k = 0; k < 4; k++)
        {
            float t0 = 0.05f + k * U(r, 0.55f, 0.65f), vol = 1f - k * 0.15f;
            foreach (var (dt, amp) in new[] { (0f, 1f), (0.08f, 0.5f) })
            {
                int s0 = (int)((t0 + dt) * Rate);
                for (int i = 0; i < 0.15f * Rate && s0 + i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    d[s0 + i] += vol * amp * (Mathf.Sin(2f * Mathf.PI * 72f * t) * Mathf.Exp(-t * 28f) + grit.Run(N(r)) * Mathf.Exp(-t * 22f) * 0.5f);
                }
            }
        }
        return d;
    }

    static float[] MakeBang()                       // a locker door slammed somewhere far away
    {
        var r = new System.Random(11);
        var d = new float[(int)(1.8f * Rate)];
        float[] f = { 262f, 431f, 668f, 941f, 1307f, 1822f };
        var lp = Biquad.Low(2200f);
        for (int i = 0; i < d.Length; i++)
        {
            float t = i / (float)Rate, s = 0f;
            for (int m = 0; m < f.Length; m++) s += Mathf.Sin(2f * Mathf.PI * f[m] * t + m) * Mathf.Exp(-t * (3f + m * 1.8f)) / (1f + m * 0.5f);
            s += Mathf.Sin(2f * Mathf.PI * 80f * t) * Mathf.Exp(-t * 18f) * 1.5f + N(r) * Mathf.Exp(-t * 60f) * 0.8f;
            d[i] = lp.Run(s);
        }
        return d;
    }

    static float[] MakeWhisper()                    // unintelligible breathy syllables
    {
        var r = new System.Random(12);
        var d = new float[(int)(2.2f * Rate)];
        float t0 = 0.05f;
        for (int syl = 0, count = 5 + r.Next(3); syl < count && t0 < 1.9f; syl++)
        {
            float len = U(r, 0.12f, 0.3f);
            var f1 = Biquad.Band(U(r, 450f, 900f), 4f);
            var f2 = Biquad.Band(U(r, 1300f, 2600f), 5f);
            var sh = Biquad.High(4500f);
            bool hiss = r.NextDouble() < 0.4;
            int s0 = (int)(t0 * Rate);
            for (int i = 0; i < len * Rate && s0 + i < d.Length; i++)
            {
                float t = i / (float)Rate, env = Mathf.Sin(Mathf.PI * t / len);
                float n = N(r);
                float v = f1.Run(n) * 1.4f + f2.Run(n) * 1.1f;
                if (hiss && t < len * 0.4f) v += sh.Run(n) * 0.7f * (1f - t / (len * 0.4f));
                d[s0 + i] += v * env * env;
            }
            t0 += len + U(r, 0.04f, 0.16f);
        }
        return d;
    }

    // ------------------------------------------------------------------ DSP
    static float[] Room(float[] dry, float wet)
    {
        int[] cl = { 1557, 1617, 1491, 1422 }, al = { 225, 556 };
        var o = new float[dry.Length + Rate];
        var cb = new float[4][];
        var ci = new int[4];
        var cs = new float[4];
        for (int c = 0; c < 4; c++) cb[c] = new float[cl[c]];
        var ab = new float[2][];
        var ai = new int[2];
        for (int a = 0; a < 2; a++) ab[a] = new float[al[a]];
        for (int i = 0; i < o.Length; i++)
        {
            float x = i < dry.Length ? dry[i] : 0f, acc = 0f;
            for (int c = 0; c < 4; c++)
            {
                float y = cb[c][ci[c]];
                cs[c] = y * 0.55f + cs[c] * 0.45f;
                cb[c][ci[c]] = x * 0.25f + cs[c] * 0.8f;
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

    static AudioClip Clip(string name, float[] d, float peak)
    {
        float m = 1e-6f;
        foreach (var x in d) m = Mathf.Max(m, Mathf.Abs(x));
        for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        var clip = AudioClip.Create("Horror_" + name, d.Length, 1, Rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    static float N(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
    static float U(System.Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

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

        public static Biquad Low(float f)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / 1.414f, c = Mathf.Cos(w);
            return Make((1f - c) / 2f, 1f - c, (1f - c) / 2f, 1f + al, -2f * c, 1f - al);
        }

        public static Biquad High(float f)
        {
            float w = 2f * Mathf.PI * Mathf.Clamp(f, 20f, Rate * 0.45f) / Rate, al = Mathf.Sin(w) / 1.414f, c = Mathf.Cos(w);
            return Make((1f + c) / 2f, -(1f + c), (1f + c) / 2f, 1f + al, -2f * c, 1f - al);
        }

        public Biquad WithState(Biquad previous)
        {
            z1 = previous.z1;
            z2 = previous.z2;
            return this;
        }

        public float Run(float x)
        {
            float y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;
            return y;
        }
    }
}
