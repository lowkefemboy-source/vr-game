using UnityEngine;

/// <summary>
/// The words painted on a sign in the mine: a title, an optional second line, a LEVEL badge with a lock for a part
/// of the mine you have to unlock, and real pieces of the ore you'll find that way. Built as UI when the game starts,
/// facing the same way as this object (its back, -Z, toward whoever reads it).
/// </summary>
public class MineSign : MonoBehaviour
{
    public string title = "";
    public string subtitle = "";
    [Tooltip("Shows a LEVEL badge when it's 2 or more.")]
    public int level;
    public Ore[] ores = new Ore[0];
    [Tooltip("Size in millimetres.")]
    public Vector2 size = new Vector2(1000f, 300f);
    public Color color = new Color(1f, 0.88f, 0.62f);
    [Tooltip("A dark panel with an amber rim behind the words.")]
    public bool panel;
    bool m_Built;

    void Start() => Build();

    public void Build()
    {
        if (m_Built) return;
        m_Built = true;
        float W = size.x, H = size.y;
        var root = MineUI.Screen(transform, size, 2f);
        if (panel) MineUI.Img(root, "Panel", 0f, 0f, W, H, Color.white);
        float pad = Mathf.Min(W, H) * 0.08f;
        bool hasSub = subtitle.Length > 0, hasOres = ores != null && ores.Length > 0, badge = level >= 2;
        bool row = hasOres || badge;                                        // a bottom row: ore at the left, the level badge at the right
        float titleH = hasSub || row ? H * (hasSub && row ? 0.38f : 0.5f) : H - pad * 2f;
        MineUI.Txt(root, title, pad, pad, W - pad * 2f, titleH, Mathf.RoundToInt(titleH * 0.76f), color,
                   hasSub || row ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, true);
        float y = pad + titleH;
        if (hasSub)
        {
            float subH = H * (row ? 0.2f : 0.28f);
            MineUI.Txt(root, subtitle, pad, y, W - pad * 2f, subH, Mathf.RoundToInt(subH * 0.76f), MineUI.Amber, TextAnchor.MiddleLeft, true);
            y += subH;
        }
        if (!row) return;
        float rowH = H - y - pad * 0.6f;
        if (hasOres)                                                       // real pieces of the ore found that way
            for (int k = 0; k < ores.Length; k++) MineUI.Item(root, pad + k * rowH * 1.05f, y, rowH, rowH).ShowOre(ores[k], 1f);
        if (badge)                                                         // LEVEL 2 with a lock, at the bottom right
        {
            float bh = Mathf.Min(rowH * 0.8f, H * 0.3f), bw = bh * 3.2f, by = y + (rowH - bh) * 0.5f;
            MineUI.Img(root, "Pill", W - pad - bw, by, bw, bh, new Color32(150, 40, 28, 255));
            MineUI.Img(root, "Lock", W - pad - bw + bh * 0.14f, by + bh * 0.1f, bh * 0.8f, bh * 0.8f, Color.white);
            MineUI.Txt(root, "LEVEL " + level, W - pad - bw + bh * 0.95f, by, bw - bh * 1.1f, bh, Mathf.RoundToInt(bh * 0.52f), Color.white, TextAnchor.MiddleCenter, true);
        }
    }
}
