using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The mine's shop. On the counter, a touch screen with four cards: the next pickaxe, a bigger backpack, the head
/// lamp (the cave is dark without one) and the next level. Each card has the real item turning on it, what it does,
/// its price and a BUY button. On the wall behind is the level board: what each level opens and the ore you'll find
/// there. Each level opens the next part of the mine; the last one opens buying in the monster lab.
/// </summary>
public class CaveShop : CavePanel
{
    public PickaxeRack rack;
    [Tooltip("The middle of the level board on the back wall (it faces the same way as this).")]
    public Transform boardAnchor;
    [Tooltip("The level board's size in millimetres.")]
    public Vector2 boardSize = new Vector2(1560f, 520f);

    string m_Note = "";
    Color m_NoteColor;
    float m_NoteUntil;

    static readonly CaveSave.Item[] Lines = { CaveSave.Item.Tool, CaveSave.Item.Pack, CaveSave.Item.Lamp, CaveSave.Item.Level };
    static readonly string[] Kinds = { "PICKAXE", "BACKPACK", "HEAD LAMP", "NEXT LEVEL" };
    static readonly string[] AreaNames = { "", "THE NORTH MINE", "THE CRYSTAL CAVES", "THE LAVA DEPTHS", "THE DEEP", "THE MONSTERS" };
    /// <summary>The ore in each part of the mine (levels 1 to 4; level 5 is the monsters).</summary>
    static readonly Ore[][] AreaOres =
    {
        new Ore[0],
        new[] { Ore.Coal, Ore.Iron, Ore.Bones },
        new[] { Ore.Crystal, Ore.Gold, Ore.Iron },
        new[] { Ore.Ruby, Ore.Gold, Ore.Crystal },
        new[] { Ore.Diamond, Ore.Fossil, Ore.Bones, Ore.Gold },
        new Ore[0],
    };
    static readonly Color StarInk = new Color32(112, 66, 12, 255);

    // the counter screen
    Text m_Money, m_Level, m_NoteText, m_LevelNum;
    Image m_Coin, m_LevelStar;
    readonly Text[] m_Name = new Text[4], m_Desc = new Text[4], m_Price = new Text[4];
    readonly Image[] m_PriceIcon = new Image[4], m_Lock = new Image[4];
    readonly ScreenItem[] m_Item = new ScreenItem[4];
    readonly ScreenItem[,] m_Small = new ScreenItem[4, 4];
    readonly UiKey[] m_Buy = new UiKey[4];
    float m_CardW;
    // the level board
    Text m_BoardLevel;
    readonly Image[] m_LvCard = new Image[6], m_LvBadge = new Image[6], m_LvPill = new Image[6];
    readonly Text[] m_LvNum = new Text[6], m_LvPrice = new Text[6], m_LvState = new Text[6];
    readonly ScreenItem[,] m_LvOres = new ScreenItem[6, 4];

    public override void Press(string key)
    {
        if (!key.StartsWith("BUY") || key.Length < 4) return;
        int i = key[3] - '0';
        if (i < 0 || i >= Lines.Length) return;
        var item = Lines[i];
        string why = CaveSave.WhyNot(item, out int cost, out _);
        if (why.Length > 0)
        {
            Note(why.StartsWith("NEEDS $") ? "YOU NEED " + MineUI.Money(cost - CaveSave.Money) + " MORE" : why, MineUI.Bad);
            CaveAudio.Play(CaveSound.Nope, transform.position, 0.6f);
        }
        else if (CaveSave.Buy(item))
        {
            CaveAudio.Play(CaveSound.Buy, transform.position, 0.9f);
            switch (item)
            {
                case CaveSave.Item.Tool:
                    Note(CaveSave.ToolNames[CaveSave.Tool] + "! IT'S ON THE TOOL TABLE", MineUI.Good);
                    if (rack) rack.Refresh();
                    break;
                case CaveSave.Item.Pack: Note("YOUR BACKPACK HOLDS " + CaveSave.Capacity + " NOW", MineUI.Good); break;
                case CaveSave.Item.Lamp: Note("HEAD LAMP ON! THE DARK CAN'T STOP YOU NOW", MineUI.Good); break;
                default:
                    int lv = CaveSave.Level;
                    Note("LEVEL " + lv + "! " + (lv >= 5 ? "THE MONSTER LAB IS OPEN: BUY A MONSTER!" : AreaNames[lv] + (lv == 4 ? " IS OPEN" : " ARE OPEN")), MineUI.Good);
                    break;
            }
        }
        Redraw();
    }

    void Note(string text, Color color)
    {
        m_Note = text;
        m_NoteColor = color;
        m_NoteUntil = Time.time + 4f;
    }

    void Update()
    {
        if (m_Note.Length > 0 && Time.time > m_NoteUntil)
        {
            m_Note = "";
            Redraw();
        }
    }

    // ------------------------------------------------------------------ building the screens
    // MINE SHOP ........ (message) ........ (star) LV 2   (coin) $1,234
    // four cards: [PICKAXE / the item, turning / its name / what it does / small ores / price / BUY]
    protected override void Build()
    {
        float W = uiSize.x, H = uiSize.y;
        MineUI.Img(Root, "Panel", 0f, 0f, W, H, Color.white);
        MineUI.Img(Root, "Button", 10f, 10f, W - 20f, 62f, MineUI.Header);
        MineUI.Txt(Root, "MINE SHOP", 28f, 10f, 260f, 62f, 34, MineUI.Gold);
        m_NoteText = MineUI.Txt(Root, "", 290f, 10f, W - 290f - 470f, 62f, 24, MineUI.Amber, TextAnchor.MiddleCenter, true);
        MineUI.Img(Root, "Star", W - 456f, 15f, 52f, 52f, Color.white);
        m_Level = MineUI.Txt(Root, "", W - 400f, 10f, 130f, 62f, 28, MineUI.Ink);
        m_Money = MineUI.Txt(Root, "", W - 268f, 10f, 242f, 62f, 32, MineUI.Gold, TextAnchor.MiddleRight);
        m_Coin = MineUI.Img(Root, "Coin", 0f, 17f, 48f, 48f, Color.white);
        float cw = (W - 20f - 3f * 12f) / 4f, ch = H - 92f;
        m_CardW = cw;
        for (int i = 0; i < 4; i++)
        {
            float x = 10f + i * (cw + 12f), y = 82f;
            MineUI.Img(Root, "Card", x, y, cw, ch, Color.white);
            MineUI.Txt(Root, Kinds[i], x, y + 6f, cw, 28f, 19, MineUI.Dim, TextAnchor.MiddleCenter);
            MineUI.Img(Root, "Glow", x + cw * 0.5f - 110f, y + 30f, 220f, 170f, new Color(1f, 0.82f, 0.5f, 0.2f));   // soft light behind the item
            if (Lines[i] == CaveSave.Item.Level)
            {
                m_LevelStar = MineUI.Img(Root, "Star", x + cw * 0.5f - 74f, y + 40f, 148f, 148f, Color.white);
                m_LevelNum = MineUI.Txt(Root, "", x + cw * 0.5f - 74f, y + 58f, 148f, 128f, 54, StarInk, TextAnchor.MiddleCenter);
            }
            else m_Item[i] = MineUI.Item(Root, x + cw * 0.5f - 88f, y + 28f, 176f, 176f);
            m_Lock[i] = MineUI.Img(Root, "Lock", x + cw - 68f, y + 38f, 54f, 54f, Color.white);
            m_Name[i] = MineUI.Txt(Root, "", x + 8f, y + 198f, cw - 16f, 38f, 28, MineUI.Ink, TextAnchor.MiddleCenter, true);
            m_Desc[i] = MineUI.Txt(Root, "", x + 10f, y + 236f, cw - 20f, 30f, 19, MineUI.Dim, TextAnchor.MiddleCenter, true);
            for (int k = 0; k < 4; k++) m_Small[i, k] = MineUI.Item(Root, x, y + 270f, 48f, 48f);
            m_PriceIcon[i] = MineUI.Img(Root, "Coin", 0f, y + 324f, 38f, 38f, Color.white);
            m_Price[i] = MineUI.Txt(Root, "", 0f, y + 320f, 230f, 46f, 32, MineUI.Good);
            m_Buy[i] = Button(Root, "BUY" + i, "BUY", x + 14f, y + 370f, cw - 28f, 78f, MineUI.Green, null, 30);
        }
        if (boardAnchor) BuildBoard();
    }

    // MINE LEVELS .................................. YOU ARE LEVEL 2
    // five cards: [star or lock with the number / LEVEL 3 / THE LAVA DEPTHS / its ores, turning / $1,900 / YOU ARE HERE]
    void BuildBoard()
    {
        var B = MineUI.Screen(boardAnchor, boardSize);
        MineUI.DisplayLight(boardAnchor, boardSize, 1.2f);
        float W = boardSize.x, H = boardSize.y;
        MineUI.Img(B, "Panel", 0f, 0f, W, H, Color.white);
        MineUI.Img(B, "Button", 10f, 10f, W - 20f, 74f, MineUI.Header);
        MineUI.Txt(B, "MINE LEVELS", 30f, 10f, 520f, 74f, 42, MineUI.Gold);
        m_BoardLevel = MineUI.Txt(B, "", W - 560f, 10f, 530f, 74f, 30, MineUI.Ink, TextAnchor.MiddleRight);
        float tw = (W - 20f - 4f * 12f) / 5f, th = H - 104f;
        for (int L = 1; L <= 5; L++)
        {
            float x = 10f + (L - 1) * (tw + 12f), y = 94f;
            m_LvCard[L] = MineUI.Img(B, "Card", x, y, tw, th, Color.white);
            m_LvBadge[L] = MineUI.Img(B, "Star", x + tw * 0.5f - 56f, y + 6f, 112f, 112f, Color.white);
            m_LvNum[L] = MineUI.Txt(B, L.ToString(), x + tw * 0.5f - 56f, y + 20f, 112f, 96f, 42, StarInk, TextAnchor.MiddleCenter);
            MineUI.Txt(B, "LEVEL " + L, x, y + 120f, tw, 38f, 30, MineUI.Ink, TextAnchor.MiddleCenter);
            MineUI.Txt(B, AreaNames[L], x + 10f, y + 156f, tw - 20f, 48f, 26, MineUI.Amber, TextAnchor.MiddleCenter, true);
            var ores = AreaOres[L];
            float size = 72f, gap = 4f, total = ores.Length * size + Mathf.Max(0, ores.Length - 1) * gap;
            for (int k = 0; k < ores.Length; k++)
            {
                m_LvOres[L, k] = MineUI.Item(B, x + (tw - total) * 0.5f + k * (size + gap), y + 206f, size, size);
                m_LvOres[L, k].ShowOre(ores[k], 1f);
            }
            if (ores.Length == 0) MineUI.Txt(B, "BUY 4 MONSTERS", x, y + 222f, tw, 40f, 24, MineUI.Amber, TextAnchor.MiddleCenter);
            m_LvPrice[L] = MineUI.Txt(B, "", x, y + 282f, tw, 42f, 32, MineUI.Gold, TextAnchor.MiddleCenter);
            m_LvPill[L] = MineUI.Img(B, "Pill", x + 18f, y + 334f, tw - 36f, 54f, MineUI.Gray);
            m_LvState[L] = MineUI.Txt(B, "", x + 24f, y + 334f, tw - 48f, 54f, 24, Color.white, TextAnchor.MiddleCenter, true);
        }
    }

    // ------------------------------------------------------------------ filling them in
    protected override void Draw()
    {
        MineUI.Set(m_Money, MineUI.Money(CaveSave.Money), MineUI.Gold);
        MineUI.IconBefore(m_Coin, m_Money);
        MineUI.Set(m_Level, "LV " + CaveSave.Level, MineUI.Ink);
        if (m_Note.Length > 0) MineUI.Set(m_NoteText, m_Note, m_NoteColor);
        else MineUI.Set(m_NoteText, "POKE BUY TO GET IT", MineUI.Dim);
        var world = MineUI.World;
        for (int i = 0; i < 4; i++) DrawCard(i, world);
        if (m_BoardLevel) DrawBoard();
    }

    void DrawCard(int i, CaveWorld world)
    {
        var item = Lines[i];
        string why = CaveSave.WhyNot(item, out int cost, out int needLevel);
        bool done = why.StartsWith("YOU ");
        bool locked = why.StartsWith("NEEDS LEVEL");
        bool poor = why.StartsWith("NEEDS $");
        float x = 10f + i * (m_CardW + 12f), mid = x + m_CardW * 0.5f;
        string name, desc;
        Ore[] small = null;
        switch (item)
        {
            case CaveSave.Item.Tool:
            {
                int t = Mathf.Min(CaveSave.Tool + 1, 4);
                if (done) t = 4;
                name = CaveSave.ToolNames[t];
                int newOres = 0;
                for (int o = 0; o < 8; o++) if (CaveSave.ToolNeeded[o] == t) newOres++;
                small = new Ore[newOres];
                newOres = 0;
                for (int o = 0; o < 8; o++) if (CaveSave.ToolNeeded[o] == t) small[newOres++] = (Ore)o;
                desc = done ? "THE BEST PICKAXE THERE IS" : small.Length > 0 ? "NEW ORE IT CAN MINE:" : "HITS " + (CaveSave.ToolPower[t] / CaveSave.ToolPower[t - 1]).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "X HARDER";
                if (done) small = new Ore[0];
                var prefab = world && world.pickaxeModels != null && world.pickaxeModels.Length >= t ? world.pickaxeModels[t - 1] : null;
                m_Item[i].Show("pick" + t, () => MineUI.Copy(prefab), ScreenItem.Motion.Sway, Quaternion.Euler(0f, 0f, -38f), 0.94f);
                break;
            }
            case CaveSave.Item.Pack:
            {
                int p = Mathf.Min(CaveSave.PackTier + 1, CaveSave.PackSize.Length - 1);
                name = done ? "BACKPACK " + CaveSave.Capacity : "BACKPACK " + CaveSave.PackSize[p];
                desc = done ? "THE BIGGEST ONE" : "HOLDS " + CaveSave.PackSize[p] + " (YOURS HOLDS " + CaveSave.Capacity + ")";
                m_Item[i].Show("backpack", () => MineUI.Copy(world ? world.backpackModel : null), ScreenItem.Motion.Sway, Quaternion.Euler(0f, -20f, 0f), 0.95f);
                break;
            }
            case CaveSave.Item.Lamp:
                name = "HEAD LAMP";
                desc = done ? "YOU HAVE ONE - IT'S ON" : "LIGHTS UP THE DARK CAVES";
                m_Item[i].Show("lamp", () => MineUI.Copy(world ? world.lampModel : null), ScreenItem.Motion.Sway, Quaternion.Euler(14f, 38f, 0f), 1f);
                break;
            default:
            {
                int lv = done ? CaveSave.Level : CaveSave.Level + 1;
                name = "LEVEL " + lv;
                desc = done ? "YOU'RE AT THE TOP!" : lv >= 5 ? "UNLOCKS THE MONSTERS" : "OPENS " + AreaNames[lv];
                small = done ? new Ore[0] : AreaOres[lv];
                MineUI.Set(m_LevelNum, lv.ToString(), StarInk);
                break;
            }
        }
        MineUI.Set(m_Name[i], name, MineUI.Ink);
        MineUI.Set(m_Desc[i], desc, MineUI.Dim);
        m_Lock[i].enabled = locked;
        if (m_Item[i]) m_Item[i].SetDim(locked);
        if (m_LevelStar && item == CaveSave.Item.Level) m_LevelStar.color = locked ? MineUI.Faded : Color.white;
        // the small ores: what the pickaxe can newly mine, or what's in the next level's part of the mine
        int count = small?.Length ?? 0;
        float size = 48f, gap = 8f, total = count * size + Mathf.Max(0, count - 1) * gap;
        for (int k = 0; k < 4; k++)
        {
            var s = m_Small[i, k];
            bool on = k < count;
            s.SetVisible(on);
            if (!on) continue;
            ((RectTransform)s.transform).anchoredPosition = new Vector2(mid - total * 0.5f + k * (size + gap), -(82f + 270f));
            s.ShowOre(small[k], 1f);
        }
        // the price, and the button
        if (done)
        {
            m_PriceIcon[i].sprite = MineUI.Get("Tick");
            MineUI.Set(m_Price[i], item == CaveSave.Item.Lamp ? "OWNED" : "MAXED", MineUI.Good);
            m_Buy[i].Show(MineUI.Gray, item == CaveSave.Item.Lamp ? "OWNED" : "MAXED");
        }
        else
        {
            m_PriceIcon[i].sprite = MineUI.Get("Coin");
            MineUI.Set(m_Price[i], MineUI.Money(cost), locked || poor ? MineUI.Bad : MineUI.Good);
            if (locked) m_Buy[i].Show(MineUI.Gray, "NEEDS LEVEL " + needLevel);
            else if (poor) m_Buy[i].Show(MineUI.Gray, "NEED " + MineUI.Money(cost - CaveSave.Money) + " MORE");
            else m_Buy[i].Show(MineUI.Green, "BUY");
        }
        MineUI.CenterPair(m_PriceIcon[i], m_Price[i], mid);
    }

    void DrawBoard()
    {
        int level = CaveSave.Level;
        MineUI.Set(m_BoardLevel, "YOU ARE LEVEL " + level, MineUI.Ink);
        for (int L = 1; L <= 5; L++)
        {
            bool open = level >= L, next = L == level + 1;
            m_LvBadge[L].sprite = MineUI.Get(open ? "Star" : "Lock");
            m_LvNum[L].enabled = open;
            m_LvCard[L].color = open || next ? Color.white : new Color(0.72f, 0.72f, 0.74f, 1f);
            MineUI.Set(m_LvPrice[L], L == 1 ? "FREE" : MineUI.Money(CaveSave.LevelCost[L]), open ? MineUI.Dim : MineUI.Gold);
            for (int k = 0; k < 4; k++) if (m_LvOres[L, k]) m_LvOres[L, k].SetDim(!open && !next);
            if (L == level) { m_LvPill[L].color = MineUI.Green; MineUI.Set(m_LvState[L], "YOU ARE HERE", Color.white); }
            else if (open) { m_LvPill[L].color = new Color32(46, 96, 58, 255); MineUI.Set(m_LvState[L], "OPEN", Color.white); }
            else if (next) { m_LvPill[L].color = MineUI.Header; MineUI.Set(m_LvState[L], "NEXT", Color.white); }
            else { m_LvPill[L].color = MineUI.Gray; MineUI.Set(m_LvState[L], "LOCKED", MineUI.Dim); }
        }
    }
}
