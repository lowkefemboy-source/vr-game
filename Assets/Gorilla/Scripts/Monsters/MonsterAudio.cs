using UnityEngine;

public enum MonsterSound { SawEngine, DrillMotor, Smash, Slash, Cut }

/// <summary>
/// The monster weapons' sounds, made in code like the mine's: a two-stroke chainsaw engine and a drill motor (both
/// loop seamlessly; the weapon raises their pitch as it revs), a heavy stone smash, a claw swish and a wet cut.
/// </summary>
public static class MonsterAudio
{
    const int Rate = 32000;
    static AudioClip[] s_Clips;

    public static AudioClip Get(MonsterSound s)
    {
        if (s_Clips == null)
        {
            s_Clips = new AudioClip[5];
            s_Clips[(int)MonsterSound.SawEngine] = Loop("SawEngine", 1f, Saw);
            s_Clips[(int)MonsterSound.DrillMotor] = Loop("DrillMotor", 1f, Drill);
            s_Clips[(int)MonsterSound.Smash] = Shot("Smash", 0.6f, Smash);
            s_Clips[(int)MonsterSound.Slash] = Shot("Slash", 0.28f, Slash);
            s_Clips[(int)MonsterSound.Cut] = Shot("Cut", 0.35f, Cut);
        }
        return s_Clips[(int)s];
    }

    public static void Play(MonsterSound s, Vector3 at, float volume = 1f)
    {
        CaveAudioShim.PlayClip(Get(s), at, volume);
    }

    delegate float Wave(float t, System.Random rng);

    static AudioClip Loop(string name, float seconds, Wave w) => Make(name, seconds, w, false);
    static AudioClip Shot(string name, float seconds, Wave w) => Make(name, seconds, w, true);

    static AudioClip Make(string name, float seconds, Wave wave, bool fade)
    {
        int n = Mathf.CeilToInt(seconds * Rate);
        var d = new float[n];
        var rng = new System.Random(name.GetHashCode());
        float peak = 1e-4f;
        for (int i = 0; i < n; i++)
        {
            d[i] = wave(i / (float)Rate, rng);
            if (fade) d[i] *= Mathf.Clamp01((n - i) / (Rate * 0.05f));
            peak = Mathf.Max(peak, Mathf.Abs(d[i]));
        }
        for (int i = 0; i < n; i++) d[i] *= 0.85f / peak;
        var clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(d, 0);
        return clip;
    }

    // Whole numbers of cycles per second, so the loops join without a click.
    static float Saw(float t, System.Random r)
    {
        float f = 42f;                                                       // firing rate
        float ph = t * f % 1f;
        float pop = Mathf.Exp(-ph * 9f) * Mathf.Sin(2 * Mathf.PI * 180f * t);
        float buzz = (t * 126f % 1f) * 2f - 1f;                              // a rasping sawtooth
        float chain = ((float)r.NextDouble() * 2f - 1f) * (0.35f + 0.25f * Mathf.Sin(2 * Mathf.PI * 21f * t));
        return pop * 0.9f + buzz * 0.35f + chain * 0.3f;
    }

    static float Drill(float t, System.Random r)
    {
        float whine = Mathf.Sin(2 * Mathf.PI * 220f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 440f * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 663f * t);
        float grind = ((float)r.NextDouble() * 2f - 1f) * (0.4f + 0.4f * Mathf.Sin(2 * Mathf.PI * 30f * t));
        float hum = Mathf.Sin(2 * Mathf.PI * 55f * t);
        return whine * 0.35f + grind * 0.35f + hum * 0.4f;
    }

    static float Smash(float t, System.Random r)
    {
        float boom = Mathf.Sin(2 * Mathf.PI * (55f - 30f * t) * t) * Mathf.Exp(-t * 7f);
        float crack = ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 18f);
        float rubble = ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 5f) * (r.NextDouble() < 0.03 ? 1f : 0.25f);
        return boom * 1.2f + crack * 0.8f + rubble * 0.5f;
    }

    static float Slash(float t, System.Random r)
    {
        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.28f));
        float hiss = ((float)r.NextDouble() * 2f - 1f);
        float ring = Mathf.Sin(2 * Mathf.PI * (2400f + 1800f * t) * t) * Mathf.Exp(-t * 12f);
        return hiss * env * 0.7f + ring * 0.3f;
    }

    static float Cut(float t, System.Random r)
    {
        float squelch = ((float)r.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 10f) * (0.6f + 0.4f * Mathf.Sin(2 * Mathf.PI * 90f * t));
        float thump = Mathf.Sin(2 * Mathf.PI * 120f * t) * Mathf.Exp(-t * 16f);
        return squelch * 0.8f + thump * 0.6f;
    }
}

/// <summary>A few pooled 3D sources for one-shot clips (shared with nothing else, so it never steals the mine's).</summary>
public static class CaveAudioShim
{
    static AudioSource[] s_Pool;
    static int s_Next;

    public static void PlayClip(AudioClip clip, Vector3 at, float volume)
    {
        if (s_Pool == null)
        {
            var go = new GameObject("Monster Audio");
            Object.DontDestroyOnLoad(go);
            s_Pool = new AudioSource[8];
            for (int i = 0; i < s_Pool.Length; i++)
            {
                var c = new GameObject("voice").AddComponent<AudioSource>();
                c.transform.SetParent(go.transform, false);
                c.spatialBlend = 1f;
                c.minDistance = 1.2f;
                c.maxDistance = 30f;
                c.rolloffMode = AudioRolloffMode.Logarithmic;
                c.playOnAwake = false;
                s_Pool[i] = c;
            }
        }
        var src = s_Pool[s_Next];
        s_Next = (s_Next + 1) % s_Pool.Length;
        src.transform.position = at;
        src.pitch = Random.Range(0.93f, 1.07f);
        src.PlayOneShot(clip, volume);
    }
}
