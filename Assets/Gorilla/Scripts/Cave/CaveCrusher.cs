using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The crusher by the mine's hub. Press its big red button: everything in your backpack pours into the hopper, the
/// rollers grind it up, and the screen shows what each kind of ore paid, what this load made, and your money counting
/// up. While it's idle the screen shows what's in your backpack and what it's worth (and what each ore pays).
/// </summary>
public class CaveCrusher : CavePanel
{
    public Transform hopper;
    public Transform[] rollers;
    public Transform spout;
    [Tooltip("Spins while it crushes (its axis is its local up).")]
    public Transform flywheel;
    [Tooltip("Flashes while it crushes.")]
    public Renderer beacon;
    public Material beaconOn;
    Material m_BeaconOff;

    readonly int[] m_Sold = new int[8];
    int m_LastTotal = -1;                 // -1 idle, -2 "backpack empty", 0+ what the last load paid
    Vector3 m_Rest;
    bool m_HasRest;
    float m_Grinding, m_ShowUntil;
    long m_MoneyFrom, m_MoneyTo;
    float m_Count = 1f;                   // 0..1 while the money counts up after a load
    ParticleSystem m_Dust;

    // the screen
    Text m_Money, m_BagText, m_FootText, m_Press;
    Image m_Coin, m_BagFill, m_Foot, m_Arrow;
    ScreenItem m_BagItem;
    readonly ScreenItem[] m_TileItem = new ScreenItem[8];
    readonly Text[] m_TileCount = new Text[8], m_TileValue = new Text[8];

    public override void Press(string key)
    {
        if (key != "CRUSH" || m_Grinding > 0f) return;
        if (CaveSave.BagCount == 0)
        {
            CaveAudio.Play(CaveSound.Nope, transform.position, 0.6f);
            m_LastTotal = -2;
            m_ShowUntil = Time.time + 3f;
            Redraw();
            return;
        }
        var counts = new int[8];
        for (int i = 0; i < 8; i++) counts[i] = CaveSave.Bag((Ore)i);
        m_MoneyFrom = CaveSave.Money;
        m_LastTotal = CaveSave.SellBag(m_Sold);                          // paid and saved in one step
        m_MoneyTo = CaveSave.Money;
        m_Count = -0.9f;                                                   // starts counting once the grinding's done
        m_ShowUntil = Time.time + 12f;
        StartCoroutine(Crush(counts));
        Redraw();
    }

    IEnumerator Crush(int[] counts)
    {
        m_Grinding = 2.2f;
        CaveAudio.Play(CaveSound.Grind, transform.position, 1f);
        // the ore pours in from above the hopper
        var world = CaveWorld.Instance;
        int shown = 0;
        for (int i = 0; i < 8 && world; i++)
            for (int k = 0; k < Mathf.Min(counts[i], 6) && shown < 24; k++, shown++)
            {
                var c = OreChunk.Spawn(-1, (Ore)i, hopper.position + Vector3.up * 1.1f + Random.insideUnitSphere * 0.25f, Vector3.down * 0.5f, world);
                c.GetComponent<Collider>().enabled = false;
                Destroy(c.gameObject, 0.6f);
                yield return new WaitForSeconds(0.04f);
            }
        if (!m_Dust) m_Dust = MakeDust();
        m_Dust.Play();
        yield return new WaitForSeconds(1.6f);
        m_Dust.Stop();
        CaveAudio.Play(CaveSound.Coins, spout ? spout.position : transform.position, 1f);
    }

    void Update()
    {
        if (!m_HasRest) { m_Rest = transform.localPosition; m_HasRest = true; }
        if (beacon && !m_BeaconOff) m_BeaconOff = beacon.sharedMaterial;
        if (m_Grinding > 0f)
        {
            m_Grinding -= Time.deltaTime;
            foreach (var r in rollers) if (r) r.Rotate(Vector3.up, 720f * Time.deltaTime, Space.Self);
            if (flywheel) flywheel.Rotate(Vector3.up, 400f * Time.deltaTime, Space.Self);
            if (beacon && beaconOn) beacon.sharedMaterial = Mathf.Repeat(Time.time, 0.5f) < 0.25f ? beaconOn : m_BeaconOff;
            transform.localPosition = m_Rest + Random.insideUnitSphere * 0.004f;           // it shakes while it grinds
            if (m_Grinding <= 0f)
            {
                transform.localPosition = m_Rest;
                if (beacon) beacon.sharedMaterial = m_BeaconOff;
                Redraw();
            }
        }
        if (m_Count < 1f && m_Money)
        {
            m_Count = Mathf.Min(1f, m_Count + Time.deltaTime / 1.3f);
            ShowMoney();
        }
        if (m_LastTotal != -1 && Time.time > m_ShowUntil)
        {
            m_LastTotal = -1;
            Redraw();
        }
    }

    ParticleSystem MakeDust()
    {
        var go = new GameObject("Crusher Dust");
        go.transform.SetParent(transform, false);
        go.transform.position = hopper ? hopper.position : transform.position;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.startLifetime = 1.4f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startColor = new Color(0.45f, 0.42f, 0.38f, 0.35f);
        main.gravityModifier = -0.05f;
        var em = ps.emission;
        em.rateOverTime = 30f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = CaveWorld.Instance ? CaveWorld.Instance.chipMaterial : null;
        return ps;
    }

    // ------------------------------------------------------------------ the screen
    // ORE CRUSHER ................ (coin) $1,234
    // (backpack) [=========-----]  12/25
    // [coal x5 $20] [iron x3 $27] [gold ...] [crystal ...]
    // [ruby ...   ] [diamond ... ] [fossil ] [bones ...  ]
    // [ WORTH $47 - PRESS THE RED BUTTON           (v) ]
    protected override void Build()
    {
        float W = uiSize.x, H = uiSize.y;
        MineUI.Img(Root, "Panel", 0f, 0f, W, H, Color.white);
        MineUI.Img(Root, "Button", 10f, 10f, W - 20f, 62f, MineUI.Header);
        MineUI.Txt(Root, "ORE CRUSHER", 26f, 10f, 320f, 62f, 32, MineUI.Gold);
        m_Money = MineUI.Txt(Root, "", W - 330f, 10f, 304f, 62f, 32, MineUI.Gold, TextAnchor.MiddleRight);
        m_Coin = MineUI.Img(Root, "Coin", 0f, 17f, 48f, 48f, Color.white);
        m_BagItem = MineUI.Item(Root, 18f, 77f, 46f, 46f);
        m_BagFill = MineUI.Bar(Root, 68f, 88f, W - 214f, 26f, MineUI.Good);
        m_BagText = MineUI.Txt(Root, "", W - 140f, 78f, 122f, 44f, 26, MineUI.Ink, TextAnchor.MiddleRight);
        float tw = (W - 20f - 3f * 8f) / 4f, th = 112f;
        for (int i = 0; i < 8; i++)
        {
            float x = 10f + i % 4 * (tw + 8f), y = 130f + i / 4 * (th + 8f);
            MineUI.Img(Root, "Card", x, y, tw, th, Color.white);
            m_TileItem[i] = MineUI.Item(Root, x + (tw - 72f) * 0.5f, y - 2f, 72f, 72f);
            m_TileCount[i] = MineUI.Txt(Root, "", x + 4f, y + 64f, tw - 8f, 26f, 26, MineUI.Ink, TextAnchor.MiddleCenter, true);
            m_TileValue[i] = MineUI.Txt(Root, "", x + 4f, y + 88f, tw - 8f, 22f, 19, MineUI.Gold, TextAnchor.MiddleCenter, true);
        }
        m_Foot = MineUI.Img(Root, "Button", 10f, H - 76f, W - 20f, 64f, MineUI.Gray);
        m_FootText = MineUI.Txt(m_Foot.transform, "", 22f, 0f, W - 210f, 64f, 28, Color.white, TextAnchor.MiddleLeft, true);
        m_Press = MineUI.Txt(m_Foot.transform, "PRESS", W - 20f - 180f, 0f, 100f, 64f, 22, Color.white, TextAnchor.MiddleRight);
        m_Arrow = MineUI.Img(m_Foot.transform, "Arrow", W - 20f - 74f, 6f, 52f, 52f, Color.white);
    }

    void ShowMoney()
    {
        long shown = m_Count < 1f ? m_MoneyFrom + (long)((m_MoneyTo - m_MoneyFrom) * Mathf.Clamp01(m_Count)) : CaveSave.Money;
        MineUI.Set(m_Money, MineUI.Money(shown), m_Count < 1f && m_Count > 0f ? MineUI.Good : MineUI.Gold);
        MineUI.IconBefore(m_Coin, m_Money);
    }

    protected override void Draw()
    {
        ShowMoney();
        var world = MineUI.World;
        m_BagItem.Show("backpack", () => MineUI.Copy(world ? world.backpackModel : null), ScreenItem.Motion.Sway, Quaternion.identity);
        bool result = m_LastTotal >= 0;
        int n = CaveSave.BagCount, cap = CaveSave.Capacity;
        MineUI.SetBar(m_BagFill, n / (float)cap, n >= cap ? MineUI.Bad : MineUI.Good);
        MineUI.Set(m_BagText, n + "/" + cap, n >= cap ? MineUI.Bad : MineUI.Ink);
        for (int i = 0; i < 8; i++)
        {
            int count = result ? m_Sold[i] : CaveSave.Bag((Ore)i);
            bool has = count > 0;
            m_TileItem[i].ShowOre((Ore)i, 1f);
            m_TileItem[i].SetDim(!has);
            if (has)
            {
                MineUI.Set(m_TileCount[i], "x" + count, MineUI.Ink);
                MineUI.Set(m_TileValue[i], (result ? "+" : "") + MineUI.Money(count * CaveSave.Price[i]), result ? MineUI.Good : MineUI.Gold);
            }
            else
            {
                MineUI.Set(m_TileCount[i], CaveSave.Names[i], MineUI.Dim);
                MineUI.Set(m_TileValue[i], MineUI.Money(CaveSave.Price[i]) + " EACH", MineUI.Dim);
            }
        }
        if (m_Grinding > 0f) Foot(MineUI.Amber, "CRUSHING...", false);
        else if (result) Foot(MineUI.Green, "THIS LOAD PAID  +" + MineUI.Money(m_LastTotal), false);
        else if (m_LastTotal == -2) Foot(MineUI.Red, "YOUR BACKPACK IS EMPTY - GO MINE!", false);
        else if (n == 0) Foot(MineUI.Gray, "MINE ORE, THEN CRUSH IT FOR MONEY", false);
        else Foot(MineUI.Green, "CRUSH IT ALL FOR " + MineUI.Money(CaveSave.BagValue), true);
    }

    void Foot(Color color, string text, bool arrow)
    {
        m_Foot.color = color;
        MineUI.Set(m_FootText, text, Color.white);
        m_Arrow.enabled = arrow;
        m_Press.enabled = arrow;
    }
}
