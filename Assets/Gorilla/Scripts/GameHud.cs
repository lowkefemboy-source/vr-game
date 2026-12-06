using UnityEngine;

/// <summary>Text floating low in front of your eyes: the game mode, the round clock, what you are, and big news.</summary>
public class GameHud : MonoBehaviour
{
    public string Line { get; set; } = "";

    TextMesh m_Text;
    string m_Flash = "";
    float m_FlashUntil;

    public static GameHud Create(Transform head)
    {
        var go = new GameObject("Game HUD");
        go.transform.SetParent(head, false);
        go.transform.localPosition = new Vector3(0f, -0.17f, 0.6f);
        go.transform.localRotation = Quaternion.identity;
        var hud = go.AddComponent<GameHud>();
        var t = go.AddComponent<TextMesh>();
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.font = font;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        t.fontSize = 48;
        t.characterSize = 0.0045f;
        t.anchor = TextAnchor.MiddleCenter;
        t.alignment = TextAlignment.Center;
        t.richText = true;
        t.color = new Color(1f, 0.93f, 0.86f, 0.9f);
        hud.m_Text = t;
        return hud;
    }

    /// <summary>Show something big for a few seconds (round started, who won).</summary>
    public void Flash(string text, float seconds)
    {
        m_Flash = text;
        m_FlashUntil = Time.time + seconds;
    }

    void LateUpdate()
    {
        string s = Time.time < m_FlashUntil && m_Flash.Length > 0 ? "<size=70><b>" + m_Flash + "</b></size>\n" + Line : Line;
        if (m_Text.text != s) m_Text.text = s;
    }
}
