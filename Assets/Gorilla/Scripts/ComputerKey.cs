using UnityEngine;

/// <summary>One key on the in-game computer. Poke it with a fingertip.</summary>
public class ComputerKey : MonoBehaviour
{
    public string key;
    public GorillaComputer computer;

    Vector3 m_Rest;
    float m_Up, m_Ready;

    void Start() => m_Rest = transform.localPosition;

    void OnTriggerEnter(Collider other)
    {
        if (Time.time < m_Ready || !computer) return;
        var tip = other.GetComponent<Fingertip>();
        if (!tip) return;
        m_Ready = Time.time + 0.25f;
        m_Up = Time.time + 0.12f;
        transform.localPosition = m_Rest - Vector3.up * 0.006f;
        tip.Tap();
        computer.Press(key, transform.position);
    }

    void Update()
    {
        if (m_Up > 0f && Time.time >= m_Up)
        {
            m_Up = 0f;
            transform.localPosition = m_Rest;
        }
    }
}
