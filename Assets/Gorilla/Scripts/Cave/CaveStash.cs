using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Your stash chest by the crusher: keep ore here instead of selling it (it's safe from the crawlers, which take
/// whatever is in your backpack). Each ore has its own card with how many you carry and how many are kept, and PUT /
/// TAKE buttons; the big buttons at the bottom move everything at once.
/// </summary>
public class CaveStash : CavePanel
{
    public Transform lid;
    float m_Open;
    string m_Note = "";
    Color m_NoteColor;
    float m_NoteUntil;

    // the screen
    Text m_Kept, m_BagText, m_NoteText;
    Image m_BagFill;
    ScreenItem m_BagItem;
    readonly ScreenItem[] m_Item = new ScreenItem[8];
    readonly Text[] m_InBag = new Text[8], m_InStash = new Text[8];
    readonly UiKey[] m_Put = new UiKey[8], m_Take = new UiKey[8];
    UiKey m_PutAll, m_TakeAll;

    public override void Press(string key)
    {
        bool put = key.StartsWith("PUT");
        if (!put && !key.StartsWith("TAKE")) return;
        int moved, kind = -1;
        if (key == "PUTALL") moved = CaveSave.BagToStash();
        else if (key == "TAKEALL") moved = CaveSave.StashToBag();
        else
        {
            kind = key[key.Length - 1] - '0';
            if (kind < 0 || kind > 7) return;
            moved = put ? CaveSave.BagToStash(kind) : CaveSave.StashToBag(kind);
        }
        string what = kind >= 0 ? CaveSave.Names[kind] : "ORE";
        if (moved > 0) Note((put ? "PUT " : "TOOK ") + moved + " " + what + (put ? " IN THE STASH" : " OUT OF THE STASH"), MineUI.Good);
        else if (!put && CaveSave.BagCount >= CaveSave.Capacity) Note("YOUR BACKPACK IS FULL", MineUI.Bad);
        else if (put) Note(kind >= 0 ? "NO " + what + " IN YOUR BACKPACK" : "YOUR BACKPACK IS EMPTY", MineUI.Bad);
        else Note(kind >= 0 ? "NO " + what + " IN THE STASH" : "THE STASH IS EMPTY", MineUI.Bad);
        CaveAudio.Play(moved > 0 ? CaveSound.Pickup : CaveSound.Nope, transform.position, 0.6f, moved > 0 ? 0.8f : 1f);
        m_Open = 1.5f;
        Redraw();
    }

    void Note(string text, Color color)
    {
        m_Note = text;
        m_NoteColor = color;
        m_NoteUntil = Time.time + 3f;
    }

    void Update()
    {
        if (m_Note.Length > 0 && Time.time > m_NoteUntil)
        {
            m_Note = "";
            Redraw();
        }
        if (!lid) return;
        m_Open = Mathf.Max(0f, m_Open - Time.deltaTime);
        float a = Mathf.Lerp(lid.localEulerAngles.x > 180f ? lid.localEulerAngles.x - 360f : lid.localEulerAngles.x, m_Open > 0f ? -70f : 0f, Time.deltaTime * 6f);
        lid.localEulerAngles = new Vector3(a, 0f, 0f);
    }

    // ------------------------------------------------------------------ the screen
    // STASH ..... (backpack) [=====-----] 12/25 ..... KEPT 40
    // four cards a row: [the ore, turning / NAME / IN BAG 5 / KEPT 12 / PUT  TAKE]
    // a line for messages, then  [ PUT ALL IN STASH ]  [ TAKE ALL OUT ]
    protected override void Build()
    {
        float W = uiSize.x, H = uiSize.y;
        MineUI.Img(Root, "Panel", 0f, 0f, W, H, Color.white);
        MineUI.Img(Root, "Button", 10f, 10f, W - 20f, 66f, MineUI.Header);
        MineUI.Txt(Root, "STASH", 28f, 10f, 250f, 66f, 38, MineUI.Gold);
        m_BagItem = MineUI.Item(Root, 288f, 13f, 60f, 60f);
        m_BagFill = MineUI.Bar(Root, 352f, 30f, 300f, 26f, MineUI.Good);
        m_BagText = MineUI.Txt(Root, "", 662f, 10f, 110f, 66f, 26, MineUI.Ink);
        m_Kept = MineUI.Txt(Root, "", W - 230f, 10f, 204f, 66f, 26, MineUI.Ink, TextAnchor.MiddleRight);
        float cw = (W - 20f - 3f * 12f) / 4f, ch = 236f;
        float bw = (cw - 24f) * 0.5f;
        for (int i = 0; i < 8; i++)
        {
            float x = 10f + i % 4 * (cw + 12f), y = 88f + i / 4 * (ch + 12f);
            MineUI.Img(Root, "Card", x, y, cw, ch, Color.white);
            MineUI.Txt(Root, CaveSave.Names[i], x + 12f, y + 4f, cw - 24f, 34f, 26, MineUI.Gold, TextAnchor.MiddleLeft, true);
            m_Item[i] = MineUI.Item(Root, x + 2f, y + 36f, 110f, 110f);
            MineUI.Txt(Root, "IN BAG", x + 116f, y + 38f, cw - 124f, 22f, 18, MineUI.Dim);
            m_InBag[i] = MineUI.Txt(Root, "", x + 116f, y + 56f, cw - 124f, 38f, 38, MineUI.Ink);
            MineUI.Txt(Root, "KEPT", x + 116f, y + 92f, cw - 124f, 22f, 18, MineUI.Dim);
            m_InStash[i] = MineUI.Txt(Root, "", x + 116f, y + 110f, cw - 124f, 38f, 38, MineUI.Ink);
            m_Put[i] = Button(Root, "PUT" + i, "PUT", x + 8f, y + 152f, bw, 74f, MineUI.Blue);
            m_Take[i] = Button(Root, "TAKE" + i, "TAKE", x + 16f + bw, y + 152f, bw, 74f, MineUI.Green);
        }
        m_NoteText = MineUI.Txt(Root, "", 10f, 584f, W - 20f, 36f, 24, MineUI.Dim, TextAnchor.MiddleCenter, true);
        float half = (W - 20f - 12f) * 0.5f;
        m_PutAll = Button(Root, "PUTALL", "PUT ALL IN THE STASH", 10f, 626f, half, 98f, MineUI.Blue, null, 32);
        m_TakeAll = Button(Root, "TAKEALL", "TAKE ALL OUT", 22f + half, 626f, half, 98f, MineUI.Green, null, 32);
    }

    protected override void Draw()
    {
        int n = CaveSave.BagCount, cap = CaveSave.Capacity;
        bool full = n >= cap;
        var world = MineUI.World;
        m_BagItem.Show("backpack", () => MineUI.Copy(world ? world.backpackModel : null), ScreenItem.Motion.Sway, Quaternion.identity);
        MineUI.SetBar(m_BagFill, n / (float)cap, full ? MineUI.Bad : MineUI.Good);
        MineUI.Set(m_BagText, n + "/" + cap, full ? MineUI.Bad : MineUI.Ink);
        MineUI.Set(m_Kept, "KEPT " + CaveSave.StashCount, MineUI.Ink);
        for (int i = 0; i < 8; i++)
        {
            int b = CaveSave.Bag((Ore)i), s = CaveSave.Stash((Ore)i);
            MineUI.Set(m_InBag[i], b.ToString(), b > 0 ? MineUI.Ink : MineUI.Dim);
            MineUI.Set(m_InStash[i], s.ToString(), s > 0 ? MineUI.Ink : MineUI.Dim);
            m_Item[i].ShowOre((Ore)i, 1f);
            m_Item[i].SetDim(b + s == 0);
            m_Put[i].Show(b > 0 ? MineUI.Blue : MineUI.Gray);
            m_Take[i].Show(s > 0 && !full ? MineUI.Green : MineUI.Gray);
        }
        m_PutAll.Show(n > 0 ? MineUI.Blue : MineUI.Gray);
        m_TakeAll.Show(CaveSave.StashCount > 0 && !full ? MineUI.Green : MineUI.Gray);
        if (m_Note.Length > 0) MineUI.Set(m_NoteText, m_Note, m_NoteColor);
        else MineUI.Set(m_NoteText, "SAFE HERE: CRAWLERS ONLY TAKE WHAT'S IN YOUR BACKPACK", MineUI.Dim);
    }
}
