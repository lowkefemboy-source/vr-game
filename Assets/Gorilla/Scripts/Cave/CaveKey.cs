using UnityEngine;

/// <summary>A real 3D button on a mine machine (the crusher's big red one). Poke it with your pointer finger: it clicks down and lights up.</summary>
public class CaveKey : MonoBehaviour
{
    public string key;
    public CavePanel panel;
    public Material litMaterial;

    Vector3 m_Rest;
    float m_Up, m_Ready;
    Renderer m_Renderer;
    Material m_Normal;

    void Start()
    {
        m_Rest = transform.localPosition;
        m_Renderer = GetComponent<Renderer>();
        if (m_Renderer) m_Normal = m_Renderer.sharedMaterial;
    }

    void OnTriggerEnter(Collider other)
    {
        if (Time.time < m_Ready || !panel) return;
        var tip = other.GetComponent<Fingertip>();
        if (!tip || !tip.Pointing) return;
        m_Ready = Time.time + 0.3f;
        m_Up = Time.time + 0.16f;
        transform.localPosition = m_Rest + transform.localRotation * Vector3.forward * 0.012f;      // pushed in, away from you
        if (m_Renderer && litMaterial) m_Renderer.sharedMaterial = litMaterial;
        tip.Tap(0.5f);
        CaveAudio.Play(CaveSound.Click, transform.position, 0.7f, 0.7f);
        panel.Press(key);
    }

    void Update()
    {
        if (m_Up > 0f && Time.time >= m_Up)
        {
            m_Up = 0f;
            transform.localPosition = m_Rest;
            if (m_Renderer && m_Normal) m_Renderer.sharedMaterial = m_Normal;
        }
    }
}
