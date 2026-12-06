using UnityEngine;

/// <summary>
/// A dying fluorescent tube: stays lit for a while, stutters, and sometimes goes dark for a few seconds.
/// Swaps the tube's glowing material, drives a realtime light, buzzes while lit and ticks when it catches.
/// </summary>
public class FlickerLight : MonoBehaviour
{
    public Light lamp;
    public Renderer tube;
    public Material onMaterial, offMaterial;
    [Range(0f, 1f)] public float brokenness = 0.5f;

    enum Phase { Steady, Stutter, Dead }

    Phase m_Phase;
    float m_Base, m_Until;
    int m_Toggles;
    bool m_On = true;
    AudioSource m_Buzz, m_Tick;

    void Start()
    {
        if (!lamp) lamp = GetComponent<Light>();
        m_Base = lamp ? lamp.intensity : 1f;
        m_Buzz = Source(HorrorAudio.Buzz, true, 0.16f);
        m_Tick = Source(null, false, 0.5f);
        m_Buzz.Play();
        m_Until = Time.time + Random.Range(0.5f, 3f);
    }

    AudioSource Source(AudioClip clip, bool loop, float volume)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = loop;
        s.volume = volume;
        s.spatialBlend = 1f;
        s.minDistance = 0.5f;
        s.maxDistance = 10f;
        s.dopplerLevel = 0f;
        s.playOnAwake = false;
        return s;
    }

    void Update()
    {
        if (Time.time >= m_Until) Next();
        if (lamp) lamp.intensity = m_On ? m_Base * (0.9f + 0.1f * Mathf.PerlinNoise(Time.time * 25f, 0.3f)) : 0f;
        m_Buzz.volume = m_On ? 0.16f : 0f;
    }

    void Next()
    {
        switch (m_Phase)
        {
            case Phase.Steady:
                m_Phase = Phase.Stutter;
                m_Toggles = Random.Range(3, 10);
                m_Until = Time.time;
                break;
            case Phase.Stutter:
                Set(!m_On);
                if (--m_Toggles > 0)
                {
                    m_Until = Time.time + Random.Range(0.03f, 0.14f);
                }
                else if (Random.value < brokenness)
                {
                    Set(false);
                    m_Phase = Phase.Dead;
                    m_Until = Time.time + Random.Range(0.5f, 3.5f);
                }
                else
                {
                    Set(true);
                    m_Phase = Phase.Steady;
                    m_Until = Time.time + Random.Range(1.5f, 7f) * (1.3f - brokenness);
                }
                break;
            default:
                Set(true);
                m_Phase = Phase.Steady;
                m_Until = Time.time + Random.Range(1.5f, 7f) * (1.3f - brokenness);
                break;
        }
    }

    void Set(bool on)
    {
        if (on == m_On) return;
        m_On = on;
        if (tube && onMaterial && offMaterial) tube.sharedMaterial = on ? onMaterial : offMaterial;
        if (on)
        {
            m_Tick.pitch = Random.Range(0.8f, 1.3f);
            m_Tick.PlayOneShot(HorrorAudio.Tick, 0.4f);
        }
    }
}
