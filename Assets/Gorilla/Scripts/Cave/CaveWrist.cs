using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A little screen on the back of your left wrist while you're in the mine: your money, and a backpack with a bar
/// that fills up as you mine (red when it's full). Short messages pop up under it ("BACKPACK FULL", "TOO HARD: NEEDS
/// A STONE PICKAXE"). Only you see it.
/// </summary>
public class CaveWrist : MonoBehaviour
{
    Canvas m_Canvas;
    Text m_Money, m_Bag, m_Flash;
    Image m_Coin, m_Fill, m_FlashBack;
    ScreenItem m_Pack;
    string m_FlashText = "";
    float m_FlashUntil;
    static CaveWrist s_Instance;

    public static void Create(Transform hand)
    {
        if (s_Instance || !hand) return;
        var go = new GameObject("Mine Wrist Display");
        go.transform.SetParent(hand, false);
        go.transform.localPosition = new Vector3(0f, 0.045f, -0.06f);
        go.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);
        s_Instance = go.AddComponent<CaveWrist>();
        s_Instance.Build();
        CaveSave.Changed += s_Instance.Redraw;
        s_Instance.Redraw();
    }

    // [ (coin) $1,234 | (backpack) 12/25 ]
    // [ ====bar====                       ]
    // [ BACKPACK FULL                      ]   (only while there's a message)
    void Build()
    {
        const float W = 150f;
        var root = MineUI.Screen(transform, new Vector2(W, 70f), 7f);
        m_Canvas = root.GetComponentInParent<Canvas>();
        MineUI.Img(root, "Panel", 0f, 0f, W, 44f, Color.white);
        m_Coin = MineUI.Img(root, "Coin", 6f, 8f, 28f, 28f, Color.white);
        m_Money = MineUI.Txt(root, "", 38f, 0f, 62f, 32f, 15, MineUI.Gold, TextAnchor.MiddleLeft, true);
        m_Pack = MineUI.Item(root, 98f, 3f, 24f, 24f);
        m_Bag = MineUI.Txt(root, "", 120f, 0f, 28f, 30f, 10, MineUI.Ink, TextAnchor.MiddleCenter, true);
        m_Fill = MineUI.Bar(root, 38f, 30f, 106f, 9f, MineUI.Good);
        m_FlashBack = MineUI.Img(root, "Button", 0f, 48f, W, 22f, new Color(0.08f, 0.07f, 0.06f, 0.92f));
        m_Flash = MineUI.Txt(root, "", 4f, 48f, W - 8f, 22f, 10, MineUI.Amber, TextAnchor.MiddleCenter, true);
    }

    /// <summary>A short message under the wrist screen (a couple of seconds).</summary>
    public static void Flash(string message)
    {
        if (!s_Instance) return;
        if (message == s_Instance.m_FlashText && Time.time < s_Instance.m_FlashUntil - 1.5f) return;
        s_Instance.m_FlashText = message;
        s_Instance.m_FlashUntil = Time.time + 2.2f;
        s_Instance.Redraw();
    }

    void OnDestroy()
    {
        CaveSave.Changed -= Redraw;
        if (s_Instance == this) s_Instance = null;
    }

    void Update()
    {
        bool show = CaveWorld.Instance && CaveWorld.Instance.Inside;
        if (m_Canvas && m_Canvas.gameObject.activeSelf != show) m_Canvas.gameObject.SetActive(show);
        if (m_FlashText.Length > 0 && Time.time > m_FlashUntil)
        {
            m_FlashText = "";
            Redraw();
        }
    }

    void Redraw()
    {
        if (!m_Money) return;
        int n = CaveSave.BagCount, cap = CaveSave.Capacity;
        bool full = n >= cap;
        MineUI.Set(m_Money, MineUI.Money(CaveSave.Money), MineUI.Gold);
        MineUI.Set(m_Bag, n + "/" + cap, full ? MineUI.Bad : MineUI.Ink);
        MineUI.SetBar(m_Fill, n / (float)cap, full ? MineUI.Bad : MineUI.Good);
        var world = CaveWorld.Instance;
        m_Pack.Show("backpack", () => MineUI.Copy(world ? world.backpackModel : null), ScreenItem.Motion.Still, Quaternion.identity);
        bool flash = m_FlashText.Length > 0;
        m_FlashBack.enabled = flash;
        m_Flash.enabled = flash;
        if (flash) MineUI.Set(m_Flash, m_FlashText, MineUI.Amber);
    }
}
