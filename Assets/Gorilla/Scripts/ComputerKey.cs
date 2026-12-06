using UnityEngine;

/// <summary>One key on the in-game computer. Poke it with your pointer finger: it clicks down and lights up.</summary>
public class ComputerKey : MonoBehaviour
{
    public string key;
    public GorillaComputer computer;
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
        if (Time.time < m_Ready || !computer) return;
        var tip = other.GetComponent<Fingertip>();
        if (!tip || !tip.Pointing) return;
        m_Ready = Time.time + 0.22f;
        m_Up = Time.time + 0.14f;
        transform.localPosition = m_Rest - Vector3.up * 0.006f;
        if (m_Renderer && litMaterial) m_Renderer.sharedMaterial = litMaterial;
        tip.Tap();
        computer.Press(key, transform.position);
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
