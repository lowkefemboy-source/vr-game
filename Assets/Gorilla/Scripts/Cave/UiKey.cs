using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A button on a mine screen. Poke it with your pointer finger: it sinks in, lights up, clicks and buzzes your hand.
/// Its poke box reaches a couple of centimetres out of the screen, so a light touch is enough.
/// </summary>
public class UiKey : MonoBehaviour
{
    public string key;
    public CavePanel panel;

    Image m_Face;
    Text m_Label;
    Color m_Color = Color.white;
    Vector2 m_Rest;
    float m_Ready, m_Up;

    public void Setup(CavePanel owner, string id, Image face, Text label)
    {
        panel = owner;
        key = id;
        m_Face = face;
        m_Label = label;
        m_Color = face.color;
        m_Rest = face.rectTransform.anchoredPosition;
    }

    /// <summary>Its colour and words (a held-down button keeps lit until it pops back up).</summary>
    public void Show(Color color, string label = null)
    {
        m_Color = color;
        if (m_Up <= 0f && m_Face && m_Face.color != color) m_Face.color = color;
        if (label != null && m_Label && m_Label.text != label) m_Label.text = label;
    }

    void OnTriggerEnter(Collider other)
    {
        if (Time.time < m_Ready || !panel || !m_Face) return;
        var tip = other.GetComponent<Fingertip>();
        if (!tip || !tip.Pointing) return;
        m_Ready = Time.time + 0.3f;
        m_Up = Time.time + 0.15f;
        m_Face.rectTransform.anchoredPosition = m_Rest + new Vector2(0f, -5f);    // sinks toward its shadow
        m_Face.color = Color.Lerp(m_Color, Color.white, 0.4f);
        tip.Tap();
        CaveAudio.Play(CaveSound.Click, transform.position, 0.5f);
        panel.Press(key);
    }

    void Update()
    {
        if (m_Up <= 0f || Time.time < m_Up) return;
        m_Up = 0f;
        m_Face.rectTransform.anchoredPosition = m_Rest;
        m_Face.color = m_Color;
    }
}
