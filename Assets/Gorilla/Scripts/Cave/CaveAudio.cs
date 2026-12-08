using UnityEngine;

public enum CaveSound { Clink, Thud, Break, Pickup, Grind, Coins, Nope, Buy, Rumble, Click }

/// <summary>
/// The mine's sounds, made in code: a pickaxe clinking on ore, a dull fist thud, rock cracking apart, a bright
/// two-note chime when ore goes in your backpack, the crusher grinding, coins, a low "can't" buzz, a purchase jingle,
/// a deep rumble and a crisp button click. Played from a few pooled 3D sources.
/// </summary>
public static class CaveAudio
{
    const int Rate = 32000;
    static AudioClip[] s_Clips;
    static AudioSource[] s_Pool;
    static int s_Next;

    public static AudioClip Get(CaveSound s)
    {
        if (s_Clips == null)
        {
            s_Clips = new AudioClip[10];
            s_Clips[(int)CaveSound.Clink] = Make("Clink", 0.25f, Clink);
            s_Clips[(int)CaveSound.Thud] = Make("Thud", 0.22f, Thud);
            s_Clips[(int)CaveSound.Break] = Make("Break", 0.7f, Break);
            s_Clips[(int)CaveSound.Pickup] = Make("Pickup", 0.35f, Pickup);
            s_Clips[(int)CaveSound.Grind] = Make("Grind", 2.2f, Grind);
            s_Clips[(int)CaveSound.Coins] = Make("Coins", 0.9f, Coins);
            s_Clips[(int)CaveSound.Nope] = Make("Nope", 0.3f, Nope);
            s_Clips[(int)CaveSound.Buy] = Make("Buy", 0.6f, Buy);
            s_Clips[(int)CaveSound.Rumble] = Make("Rumble", 2.5f, Rumble);
            s_Clips[(int)CaveSound.Click] = Make("Click", 0.08f, Click);
        }
        return s_Clips[(int)s];
    }

    public static void Play(CaveSound s, Vector3 at, float volume = 1f, float pitch = 1f)
    {
        if (s_Pool == null)
        {
            var go = new GameObject("Cave Audio");
            Object.DontDestroyOnLoad(go);
            s_Pool = new AudioSource[12];
            for (int i = 0; i < s_Pool.Length; i++)
            {
                var c = new GameObject("voice").AddComponent<AudioSource>();
                c.transform.SetParent(go.transform, false);
                c.spatialBlend = 1f;
                c.minDistance = 1f;
                c.maxDistance = 30f;
                c.rolloffMode = AudioRolloffMode.Logarithmic;
                c.playOnAwake = false;
                s_Pool[i] = c;
            }
        }
        var src = s_Pool[s_Next];
        s_Next = (s_Next + 1) % s_Pool.Length;
        src.transform.position = at;
        src.pitch = pitch * Random.Range(0.94f, 1.06f);
        src.PlayOneShot(Get(s), volume);
    }

    // ------------------------------------------------------------------ the sounds
    delegate float Wave(float t, System.Random rng);

    static AudioClip Make(string name, float seconds, Wave wave)
    {
        int n = Mathf.CeilToInt(seconds * Rate);
        var d = new float[n];
        var rng = new System.Random(name.GetHashCode());
        float peak = 1e-4f;
        for (int i = 0; i < n; i++)
        {
            d[i] = wave(i / (float)Rate, rng);
            peak = Mathf.Max(peak, Mathf.Abs(d[i]));
        }
        for (int i = 0; i < n; i++) d[i] *= 0.85f / peak;
        var clip = AudioClip.Create("Cave_" + name, n, 1, Rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    static float Noise(System.Random r) => (float)(r.NextDouble() * 2 - 1);

    static float Clink(float t, System.Random r)
    {
        float env = Mathf.Exp(-t * 30f);
        return env * (Mathf.Sin(t * 2 * Mathf.PI * 2350f) * 0.5f + Mathf.Sin(t * 2 * Mathf.PI * 3720f) * 0.3f + Mathf.Sin(t * 2 * Mathf.PI * 5110f) * 0.15f)
               + Noise(r) * Mathf.Exp(-t * 90f) * 0.6f;
    }

    static float Thud(float t, System.Random r) => Mathf.Exp(-t * 26f) * (Mathf.Sin(t * 2 * Mathf.PI * (95f - 40f * t)) + Noise(r) * 0.35f * Mathf.Exp(-t * 60f));

    static float Break(float t, System.Random r)
    {
        float crack = Noise(r) * Mathf.Exp(-t * 14f);
        float gravel = Noise(r) * 0.4f * Mathf.Exp(-t * 4f) * (0.5f + 0.5f * Mathf.Sin(t * 230f + Mathf.Sin(t * 37f) * 4f));
        return crack + gravel + Mathf.Sin(t * 2 * Mathf.PI * 70f) * Mathf.Exp(-t * 9f) * 0.7f;
    }

    static float Pickup(float t, System.Random r)
    {
        float f = t < 0.09f ? 1046f : 1568f;
        float local = t < 0.09f ? t : t - 0.09f;
        return Mathf.Sin(t * 2 * Mathf.PI * f) * Mathf.Exp(-local * 14f) * 0.8f + Mathf.Sin(t * 2 * Mathf.PI * f * 2f) * Mathf.Exp(-local * 25f) * 0.2f;
    }

    static float Grind(float t, System.Random r)
    {
        float env = Mathf.Clamp01(t * 8f) * Mathf.Clamp01((2.2f - t) * 3f);
        float motor = Mathf.Sin(t * 2 * Mathf.PI * 52f) * 0.5f + Mathf.Sin(t * 2 * Mathf.PI * 104f) * 0.25f;
        float crunch = Noise(r) * (0.4f + 0.6f * Mathf.Abs(Mathf.Sin(t * 19f)));
        return env * (motor + crunch * 0.6f);
    }

    static float Coins(float t, System.Random r)
    {
        float s = 0f;
        for (int k = 0; k < 6; k++)
        {
            float t0 = k * 0.11f + (k % 2) * 0.03f;
            if (t < t0) continue;
            float lt = t - t0;
            s += Mathf.Sin(lt * 2 * Mathf.PI * (2900f + k * 310f)) * Mathf.Exp(-lt * 22f) * 0.5f;
        }
        return s;
    }

    static float Nope(float t, System.Random r) => Mathf.Sign(Mathf.Sin(t * 2 * Mathf.PI * 110f)) * 0.4f * Mathf.Exp(-t * 6f) * (t < 0.12f || t > 0.17f ? 1f : 0f);

    static float Buy(float t, System.Random r)
    {
        float[] notes = { 784f, 988f, 1175f, 1568f };
        int k = Mathf.Min(3, (int)(t / 0.1f));
        float lt = t - k * 0.1f;
        return Mathf.Sin(t * 2 * Mathf.PI * notes[k]) * Mathf.Exp(-lt * 8f) * 0.7f;
    }

    static float Click(float t, System.Random r)      // a short tick and a tiny two-tone blip, like a good switch
    {
        float tick = Noise(r) * Mathf.Exp(-t * 900f);
        float blip = Mathf.Sin(t * 2 * Mathf.PI * (t < 0.025f ? 1800f : 2400f)) * Mathf.Exp(-t * 70f) * 0.5f;
        return tick + blip;
    }

    static float Rumble(float t, System.Random r)
    {
        float env = Mathf.Clamp01(t * 2f) * Mathf.Clamp01((2.5f - t) * 1.5f);
        return env * (Mathf.Sin(t * 2 * Mathf.PI * 38f) * 0.6f + Noise(r) * 0.5f * (0.6f + 0.4f * Mathf.Sin(t * 11f)));
    }
}
