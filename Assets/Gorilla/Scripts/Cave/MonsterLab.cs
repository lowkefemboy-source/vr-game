using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The monster lab's touch board: a card for each monster (the beast everyone has, then RIPSAW, QUAKE, BORER and
/// STALKER) with the monster itself turning on the card, its weapon, what it does and its price. BUY needs mine level 5
/// and the money; WEAR picks one you own; TRY lets anyone be that monster for a minute, free.
/// </summary>
public class MonsterLab : CavePanel
{
    [Tooltip("Posed statues of each monster (index = kind), shown turning on the cards.")]
    public GameObject[] statues;

    const float W = 1560f, H = 600f;
    const int N = MonsterKinds.Count;
    Text m_Money, m_NoteText;
    Image m_Coin;
    readonly Image[] m_Lock = new Image[N], m_PriceIcon = new Image[N], m_Card = new Image[N];
    readonly Text[] m_Price = new Text[N];
    readonly UiKey[] m_Main = new UiKey[N], m_Try = new UiKey[N];
    readonly ScreenItem[] m_Item = new ScreenItem[N];
    string m_Note = "";
    Color m_NoteColor;
    float m_NoteUntil, m_NextTick;

    protected override void Build()
    {
        MineUI.Img(Root, "Panel", 0f, 0f, W, H, Color.white);
        MineUI.Img(Root, "Button", 10f, 10f, W - 20f, 70f, new Color32(92, 30, 36, 255));
        MineUI.Txt(Root, "MONSTER LAB", 28f, 10f, 330f, 70f, 38, MineUI.Gold);
        m_NoteText = MineUI.Txt(Root, "", 360f, 10f, W - 360f - 300f, 70f, 22, MineUI.Amber, TextAnchor.MiddleCenter, true);
        m_Money = MineUI.Txt(Root, "", W - 280f, 10f, 254f, 70f, 32, MineUI.Gold, TextAnchor.MiddleRight);
        m_Coin = MineUI.Img(Root, "Coin", 0f, 21f, 48f, 48f, Color.white);
        float cw = 292f, gap = 14f, ch = 486f, y = 96f;
        for (int k = 0; k < N; k++)
        {
            float x = 20f + k * (cw + gap);
            m_Card[k] = MineUI.Img(Root, "Card", x, y, cw, ch, Color.white);
            MineUI.Txt(Root, MonsterKinds.Names[k], x, y + 6f, cw, 36f, 28, MineUI.Ink, TextAnchor.MiddleCenter, true);
            MineUI.Txt(Root, MonsterKinds.Weapons[k], x, y + 40f, cw, 26f, 18, MineUI.Amber, TextAnchor.MiddleCenter, true);
            MineUI.Img(Root, "Glow", x + cw * 0.5f - 120f, y + 70f, 240f, 200f, new Color(1f, 0.4f, 0.3f, 0.18f));
            m_Item[k] = MineUI.Item(Root, x + 16f, y + 66f, cw - 32f, 214f);
            m_Lock[k] = MineUI.Img(Root, "Lock", x + cw - 60f, y + 72f, 46f, 46f, Color.white);
            MineUI.Txt(Root, MonsterKinds.Powers[k], x + 12f, y + 282f, cw - 24f, 54f, 17, MineUI.Dim, TextAnchor.MiddleCenter, true);
            m_PriceIcon[k] = MineUI.Img(Root, "Coin", 0f, y + 344f, 34f, 34f, Color.white);
            m_Price[k] = MineUI.Txt(Root, "", x, y + 338f, cw, 44f, 28, MineUI.Good, TextAnchor.MiddleCenter);
            m_Main[k] = Button(Root, (k == 0 ? "WEAR" : "BUY") + k, "", x + 14f, y + 386f, cw - 28f, 52f, MineUI.Green, null, 22);
            if (k > 0) m_Try[k] = Button(Root, "TRY" + k, "TRY 1 MIN FREE", x + 14f, y + 442f, cw - 28f, 36f, MineUI.Blue, null, 18);
        }
    }

    protected override void Draw()
    {
        MineUI.Set(m_Money, MineUI.Money(CaveSave.Money), MineUI.Gold);
        MineUI.IconBefore(m_Coin, m_Money);
        var role = PlayerRole.Local;
        int wearing = CaveSave.MonsterKind;
        int trying = role ? role.TryingKind : -1;
        for (int k = 0; k < N; k++)
        {
            if (statues != null && k < statues.Length && statues[k] && m_Item[k])
            {
                var src = statues[k];
                m_Item[k].Show("monster" + k, () => MineUI.Copy(src), ScreenItem.Motion.Spin, Quaternion.identity, 0.95f);
            }
            bool owned = CaveSave.OwnsMonster(k);
            bool locked = !owned && CaveSave.Level < CaveSave.MaxLevel;
            m_Lock[k].enabled = locked;
            if (owned)
            {
                MineUI.Set(m_Price[k], k == 0 ? "FREE" : "YOURS", MineUI.Good);
                m_PriceIcon[k].enabled = false;
                bool on = wearing == k;
                m_Main[k].Show(on ? MineUI.Gray : MineUI.Green, on ? "WEARING" : "WEAR");
            }
            else
            {
                string why = CaveSave.WhyNotMonster(k);
                MineUI.Set(m_Price[k], MineUI.Money(MonsterKinds.Price[k]).Substring(1), why == "" ? MineUI.Gold : MineUI.Bad);
                m_PriceIcon[k].enabled = true;
                MineUI.IconBefore(m_PriceIcon[k], m_Price[k]);
                m_Main[k].Show(why == "" ? MineUI.Green : MineUI.Gray,
                               locked ? "NEEDS LEVEL " + CaveSave.MaxLevel : why == "" ? "BUY" : "NEED " + MineUI.Money(MonsterKinds.Price[k] - CaveSave.Money) + " MORE");
            }
            if (m_Try[k])
            {
                m_Try[k].gameObject.SetActive(!owned);
                m_Try[k].Show(trying == k ? MineUI.Amber : MineUI.Blue, trying == k ? "TRYING: " + Mathf.CeilToInt(role.TryLeft) + "s" : "TRY 1 MIN FREE");
            }
        }
        if (m_Note.Length > 0) MineUI.Set(m_NoteText, m_Note, m_NoteColor);
        else if (trying > 0) MineUI.Set(m_NoteText, "YOU ARE " + MonsterKinds.Names[trying] + " FOR " + Mathf.CeilToInt(role.TryLeft) + "s", MineUI.Amber);
        else MineUI.Set(m_NoteText, CaveSave.Level < CaveSave.MaxLevel ? "LEVEL " + CaveSave.MaxLevel + " UNLOCKS BUYING. TRY ANY FOR FREE!" : "PICK YOUR MONSTER", MineUI.Dim);
    }

    public override void Press(string key)
    {
        var role = PlayerRole.Local;
        if (key.StartsWith("BUY") && int.TryParse(key.Substring(3), out int owned) && CaveSave.OwnsMonster(owned))
            key = "WEAR" + owned;                                          // the button says WEAR once it's yours
        if (key.StartsWith("BUY") && int.TryParse(key.Substring(3), out int b))
        {
            if (CaveSave.BuyMonster(b))
            {
                CaveAudio.Play(CaveSound.Buy, transform.position + Vector3.up);
                Note(MonsterKinds.Names[b] + " IS YOURS! " + (role && role.isMonster ? "YOU ARE IT NOW" : "BE THE MONSTER TO USE IT"), MineUI.Good);
            }
            else
            {
                CaveAudio.Play(CaveSound.Nope, transform.position + Vector3.up);
                Note(CaveSave.WhyNotMonster(b), MineUI.Bad);
            }
        }
        else if (key.StartsWith("WEAR") && int.TryParse(key.Substring(4), out int w))
        {
            if (role && role.Wear(w)) Note("YOU WEAR " + MonsterKinds.Names[w] + (role.isMonster ? "" : " WHEN YOU'RE THE MONSTER"), MineUI.Good);
        }
        else if (key.StartsWith("TRY") && int.TryParse(key.Substring(3), out int t))
        {
            if (role && role.Try(t))
            {
                CaveAudio.Play(CaveSound.Buy, transform.position + Vector3.up, 0.6f, 1.3f);
                Note("YOU ARE " + MonsterKinds.Names[t] + " FOR A MINUTE! " + Hint(t), MineUI.Amber);
            }
            else
            {
                CaveAudio.Play(CaveSound.Nope, transform.position + Vector3.up);
                Note("THE GAME MODE PICKS THE MONSTER: TRY IT WHEN YOU ARE ONE", MineUI.Bad);
            }
        }
        Redraw();
    }

    static string Hint(int k) => k == 1 || k == 3 ? "HOLD THE TRIGGER" : k == 2 ? "PUNCH HARD" : "SWIPE FAST";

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
        else if (PlayerRole.Local && PlayerRole.Local.TryingKind >= 0 && Time.time >= m_NextTick)
        {
            m_NextTick = Time.time + 1f;
            Redraw();
        }
    }
}
