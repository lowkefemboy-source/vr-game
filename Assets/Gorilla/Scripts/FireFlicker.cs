using UnityEngine;

/// <summary>Makes a light flicker like a campfire.</summary>
[RequireComponent(typeof(Light))]
public class FireFlicker : MonoBehaviour
{
    public float baseIntensity = 1.6f;
    [Range(0f, 1f)] public float amount = 0.45f;
    public float speed = 7f;

    Light m_Light;
    float m_Seed;

    void Awake()
    {
        m_Light = GetComponent<Light>();
        m_Seed = Random.value * 100f;
    }

    void Update()
    {
        float t = Time.time * speed;
        float n = Mathf.PerlinNoise(m_Seed, t) * 0.7f + Mathf.PerlinNoise(m_Seed + 7f, t * 2.3f) * 0.3f;
        m_Light.intensity = baseIntensity * (1f - amount * 0.5f + amount * n);
    }
}
