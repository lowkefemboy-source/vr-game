using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The mine's rules, in one place. Hands and pickaxes report hits here; one machine decides (you, on your own, or
/// the room's master client online): how much a vein has taken, when it breaks (once), which numbered pieces of ore
/// fall out, and who gets each piece (the first to ask; nobody else). Everyone sees the same breaks and pickups, and
/// a piece can only end up in one backpack. Veins grow back after a while.
/// Also switches the world when you go in or out: the forest is hidden in the cave and the cave in the forest,
/// with the cave's own fog and darkness.
/// </summary>
public class CaveWorld : MonoBehaviour
{
    public OreNode[] nodes;
    [Tooltip("The little rock chips that fly off a vein you hit.")]
    public Mesh chunkMesh;
    [Tooltip("Each ore's material, in the order of the Ore list (its pieces are shaped by ItemMeshes).")]
    public Material[] oreMaterials;
    public Material chipMaterial;
    [Header("Item models shown on the screens")]
    public GameObject backpackModel;
    public GameObject lampModel;
    [Tooltip("Stone, iron, gold, diamond.")]
    public GameObject[] pickaxeModels;
    public float respawnSeconds = 150f;
    public float pieceSeconds = 120f;
    [Tooltip("Shown while you are in the forest (everything outside the cave).")]
    public GameObject[] forestRoots;
    public Color caveFog = new Color(0.035f, 0.03f, 0.028f);
    public float caveFogDensity = 0.018f;
    public Transform hub;
    [Tooltip("Where you come in (and land if you ever fall out of the rock).")]
    public Transform arrive;
    [Tooltip("The physics layer the ore veins' reach triggers are on.")]
    public int oreLayer;

    public static CaveWorld Instance { get; private set; }
    public bool Inside { get; private set; }

    readonly Dictionary<int, OreChunk> m_Pieces = new Dictionary<int, OreChunk>();
    readonly HashSet<int> m_Open = new HashSet<int>();         // authority: pieces nobody has taken yet
    float[] m_Hp;
    float[] m_GrowAt;
    int m_Counter;
    ApeLocomotion m_Loco;
    Color m_ForestFog;
    float m_ForestFogDensity;
    bool m_Started;

    static bool Online => CaveNet.Instance && CaveNet.Instance.Object && CaveNet.Instance.Object.IsValid;
    static bool Authority => !Online || CaveNet.Instance.HasStateAuthority;

    void Awake() => Instance = this;

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        m_Hp = new float[nodes.Length];
        m_GrowAt = new float[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i].id = i;
            m_Hp[i] = CaveSave.Hardness[(int)nodes[i].ore];
        }
        m_Loco = FindAnyObjectByType<ApeLocomotion>();
        if (m_Loco)                                                      // your hands can punch ore, a lamp, a wrist display
        {
            foreach (var g in m_Loco.GetComponentsInChildren<HandGrabber>(true))
            {
                var miner = g.GetComponent<HandMiner>();
                if (!miner) miner = g.gameObject.AddComponent<HandMiner>();
                miner.oreLayers = 1 << oreLayer;
            }
            HeadLamp.Ensure(m_Loco.head);
            CaveWrist.Create(m_Loco.leftHand);
        }
        m_ForestFog = RenderSettings.fogColor;
        m_ForestFogDensity = RenderSettings.fogDensity;
        SetInside(false);
        m_Started = true;
    }

    // ------------------------------------------------------------------ going in and out
    public void SetInside(bool inside)
    {
        if (m_Started && inside == Inside) return;
        Inside = inside;
        foreach (var r in forestRoots) if (r) r.SetActive(!inside);
        foreach (Transform child in transform) child.gameObject.SetActive(inside);
        foreach (var c in m_Pieces.Values)
            if (c && c.TryGetComponent(out Rigidbody rb) && !rb.isKinematic == !inside) rb.isKinematic = !inside;
        if (inside)
        {
            if (!Mathf.Approximately(RenderSettings.fogDensity, caveFogDensity))
            {
                m_ForestFog = RenderSettings.fogColor;
                m_ForestFogDensity = RenderSettings.fogDensity;
            }
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = caveFog;
            RenderSettings.fogDensity = caveFogDensity;
        }
        else
        {
            RenderSettings.fogColor = m_ForestFog;
            RenderSettings.fogDensity = m_ForestFogDensity;
            var air = FindAnyObjectByType<ForestAtmosphere>();
            if (air) air.Apply();
        }
    }

    // ------------------------------------------------------------------ hits
    /// <summary>A hand or pickaxe on this machine hit a vein this hard (already checked it can mine it).</summary>
    public void Hit(OreNode node, float damage)
    {
        if (!node || node.Broken) return;
        if (Online && !Authority) CaveNet.Instance.RPC_Hit((short)node.id, damage);
        else ApplyHit(node.id, damage);
    }

    /// <summary>Authority: the vein takes the damage; at zero it breaks, once, and its pieces get numbers.</summary>
    public void ApplyHit(int id, float damage)
    {
        if (id < 0 || id >= nodes.Length || nodes[id].Broken) return;
        m_Hp[id] -= damage;
        if (m_Hp[id] > 0f) return;
        m_Hp[id] = CaveSave.Hardness[(int)nodes[id].ore];
        m_GrowAt[id] = Time.time + respawnSeconds * Random.Range(0.85f, 1.25f);
        var ore = nodes[id].ore;
        int count = ore == Ore.Diamond || ore == Ore.Fossil ? 1 : ore == Ore.Coal || ore == Ore.Bones ? Random.Range(2, 4) : Random.Range(1, 3);
        int me = Online ? CaveNet.Instance.Runner.LocalPlayer.PlayerId : 0;
        int first = (me & 1023) << 20 | (m_Counter & 0xFFFFF);   // numbers never clash, even when the master changes
        m_Counter += count;
        int seed = Random.Range(1, int.MaxValue);
        for (int k = 0; k < count; k++) m_Open.Add(first + k);
        if (Online)
        {
            CaveNet.Instance.SetGone(id, true);
            CaveNet.Instance.RPC_Broken((short)id, first, (byte)count, seed);
        }
        else OnBroken(id, first, count, seed);
    }

    /// <summary>Everyone: the vein cracks apart and its pieces tumble out.</summary>
    public void OnBroken(int id, int first, int count, int seed)
    {
        if (id < 0 || id >= nodes.Length) return;
        var node = nodes[id];
        node.ShowBroken(true);
        var rng = new System.Random(seed);
        for (int k = 0; k < count; k++)
        {
            if (m_Pieces.ContainsKey(first + k)) continue;
            Vector3 dir = (node.Out + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() * 0.6f, (float)rng.NextDouble() - 0.5f)).normalized;
            Vector3 at = node.transform.position + node.Out * 0.35f + dir * 0.05f;
            var piece = OreChunk.Spawn(first + k, node.ore, at, dir * (1.4f + (float)rng.NextDouble()), this);
            if (!Inside) piece.GetComponent<Rigidbody>().isKinematic = true;     // the cave isn't loaded here: wait in place
            m_Pieces[first + k] = piece;
        }
    }

    /// <summary>Everyone: a vein grew back.</summary>
    public void OnRespawn(int id)
    {
        if (id >= 0 && id < nodes.Length) nodes[id].ShowIntact();
    }

    /// <summary>Late joiners and missed messages: match the veins to the room's record of which are mined out.</summary>
    public void SyncGone(CaveNet net)
    {
        if (Authority || m_Hp == null) return;                   // the authority's own veins are right already
        m_Mismatch ??= new float[nodes.Length];
        for (int i = 0; i < nodes.Length; i++)
        {
            bool gone = net.IsGone(i);
            if (gone == nodes[i].Broken)
            {
                m_Mismatch[i] = 0f;
                continue;
            }
            // the messages (with their sounds and pieces) and the record arrive at slightly different times:
            // only put a vein right if they still disagree a moment later (a message got lost, or we joined late)
            if (m_Mismatch[i] <= 0f) m_Mismatch[i] = Time.time;
            else if (Time.time - m_Mismatch[i] > 1.5f)
            {
                if (gone) nodes[i].ShowBroken(false);
                else nodes[i].ShowIntact();
                m_Mismatch[i] = 0f;
            }
        }
    }

    float[] m_Mismatch;

    /// <summary>For the rules test: mined-out veins grow back right away.</summary>
    public void RegrowSoonForTest()
    {
        for (int i = 0; i < nodes.Length; i++) m_GrowAt[i] = Time.time;
    }

    // ------------------------------------------------------------------ pieces
    /// <summary>Authority: someone asked for a piece. The first asker gets it; it's gone for everyone else.</summary>
    public void Claim(int piece, Fusion.PlayerRef who)
    {
        if (!m_Open.Remove(piece)) return;
        if (Online) CaveNet.Instance.RPC_Taken(piece, who);
        else OnTaken(piece, true);
    }

    /// <summary>Everyone: a piece was taken (into this player's backpack if it's mine).</summary>
    public void OnTaken(int piece, bool mine)
    {
        if (!m_Pieces.TryGetValue(piece, out var c)) return;
        m_Pieces.Remove(piece);
        if (!c) return;
        if (mine && CaveSave.AddToBag(c.ore, out int dropped))
        {
            CaveAudio.Play(CaveSound.Pickup, c.transform.position, 0.7f, 1f + Mathf.Min(CaveSave.Price[(int)c.ore], 260) / 400f);
            if (dropped >= 0) CaveWrist.Flash("DROPPED " + CaveSave.Names[dropped] + " FOR " + CaveSave.Names[(int)c.ore]);
            if (m_Loco) c.FlyTo(m_Loco.head);
            else Destroy(c.gameObject);
            return;
        }
        Destroy(c.gameObject);
    }

    void Update()
    {
        CavePortal.Heal();                                              // a door's fade can never stay stuck
        if (!m_Started) return;
        if (Authority)
        {
            for (int i = 0; i < nodes.Length; i++)                       // veins grow back
            {
                if (!nodes[i].Broken || Time.time < m_GrowAt[i]) continue;
                if (Online)
                {
                    CaveNet.Instance.SetGone(i, false);
                    CaveNet.Instance.RPC_Respawn((short)i);
                }
                else OnRespawn(i);
            }
        }
        if (!Inside || !m_Loco) return;
        if (arrive && m_Loco.head.position.y < transform.position.y - 70f) m_Loco.Teleport(arrive.position);   // fell out of the rock
        // reach for a piece and it's yours (asks the authority; nothing goes in the backpack until it says yes)
        Vector3 l = m_Loco.leftHand.position, r = m_Loco.rightHand.position, h = m_Loco.head.position;
        float reach = 0.32f * m_Loco.transform.lossyScale.x;
        List<int> old = null, want = null;
        foreach (var kv in m_Pieces)
        {
            var c = kv.Value;
            if (!c) { (old ??= new List<int>()).Add(kv.Key); continue; }
            if (c.Age > pieceSeconds + (Authority ? 0f : 5f)) { (old ??= new List<int>()).Add(kv.Key); continue; }
            if (Time.time < c.pendingUntil) continue;
            Vector3 p = c.transform.position;
            if ((p - l).sqrMagnitude > reach * reach && (p - r).sqrMagnitude > reach * reach && (p - h).sqrMagnitude > reach * reach * 2.5f) continue;
            if (!CaveSave.CanTake(c.ore))
            {
                c.pendingUntil = Time.time + 1.5f;
                CaveWrist.Flash("BACKPACK FULL");
                CaveAudio.Play(CaveSound.Nope, p, 0.5f);
                continue;
            }
            c.pendingUntil = Time.time + 1.5f;
            (want ??= new List<int>()).Add(kv.Key);
        }
        if (want != null)                                                // asked after looking, so taking one can't upset the list
            foreach (int id in want)
            {
                if (Online && !Authority) CaveNet.Instance.RPC_Claim(id);
                else Claim(id, Online ? CaveNet.Instance.Runner.LocalPlayer : Fusion.PlayerRef.None);
            }
        if (old == null) return;
        foreach (int id in old)                                          // crumbled away, untaken
        {
            if (m_Pieces.TryGetValue(id, out var c) && c) Destroy(c.gameObject);
            m_Pieces.Remove(id);
            m_Open.Remove(id);
        }
    }
}
