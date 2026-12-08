using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The tool table in the hub: every pickaxe you own lies here ready to grab (they come back here if you leave them
/// lying around). A new one appears the moment you buy it. Under each spot a little plate says whose it is: YOURS,
/// or its price in the shop (and the level it needs). Only you see your own pickaxes.
/// </summary>
public class PickaxeRack : MonoBehaviour
{
    [Tooltip("Pickaxe prefabs by tier: stone, iron, gold, diamond.")]
    public GameObject[] pickaxes;
    [Tooltip("Where each tier lies on the table.")]
    public Transform[] slots;
    [Tooltip("The middle of each tier's nameplate on the board (facing like the table).")]
    public Transform[] plateAnchors;

    readonly GameObject[] m_Spawned = new GameObject[5];
    Text[] m_Status;
    Image[] m_Icon, m_Back;

    void Start() => Refresh();

    void OnEnable() => CaveSave.Changed += Refresh;
    void OnDisable() => CaveSave.Changed -= Refresh;

    void BuildPlates()
    {
        if (m_Status != null || plateAnchors == null) return;
        int n = plateAnchors.Length;
        m_Status = new Text[n];
        m_Icon = new Image[n];
        m_Back = new Image[n];
        for (int i = 0; i < n; i++)
        {
            if (!plateAnchors[i]) continue;
            var root = MineUI.Screen(plateAnchors[i], new Vector2(470f, 130f));
            m_Back[i] = MineUI.Img(root, "Card", 0f, 0f, 470f, 130f, Color.white);
            MineUI.Txt(root, CaveSave.ToolNames[i + 1].Replace(" PICKAXE", ""), 20f, 6f, 430f, 60f, 36, MineUI.Ink);
            m_Icon[i] = MineUI.Img(root, "Tick", 18f, 72f, 46f, 46f, Color.white);
            m_Status[i] = MineUI.Txt(root, "", 72f, 66f, 380f, 58f, 28, MineUI.Good, TextAnchor.MiddleLeft, true);
        }
    }

    public void Refresh()
    {
        if (pickaxes == null || slots == null) return;
        BuildPlates();
        for (int tier = 1; tier <= 4 && tier - 1 < pickaxes.Length && tier - 1 < slots.Length; tier++)
        {
            bool owned = CaveSave.Tool >= tier;
            int i = tier - 1;
            if (m_Status != null && i < m_Status.Length && m_Status[i])
            {
                if (owned)
                {
                    m_Icon[i].sprite = MineUI.Get("Tick");
                    MineUI.Set(m_Status[i], "YOURS", MineUI.Good);
                    m_Back[i].color = Color.white;
                }
                else
                {
                    bool needLevel = CaveSave.Level < CaveSave.ToolLevel[tier];
                    m_Icon[i].sprite = MineUI.Get(needLevel ? "Lock" : "Coin");
                    MineUI.Set(m_Status[i], needLevel ? "LEVEL " + CaveSave.ToolLevel[tier] + " - " + MineUI.Money(CaveSave.ToolCost[tier]) : "IN THE SHOP " + MineUI.Money(CaveSave.ToolCost[tier]),
                               needLevel ? MineUI.Dim : MineUI.Gold);
                    m_Back[i].color = new Color(0.8f, 0.8f, 0.82f, 1f);
                }
            }
            if (owned && !m_Spawned[tier] && pickaxes[i] && slots[i] && Application.isPlaying)
            {
                var slot = slots[i];
                var go = Instantiate(pickaxes[i], slot.position, slot.rotation, transform.parent);
                go.name = CaveSave.ToolNames[tier];
                var tool = go.GetComponent<MiningTool>();
                if (tool) tool.home = slot;
                m_Spawned[tier] = go;
            }
        }
    }
}
