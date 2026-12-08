using UnityEngine;

/// <summary>
/// Punch ore with your bare hand: a fast empty-handed swing into a vein chips it (fists are weak, and the hard ores
/// just thud: you need a pickaxe for those). The harder you swing, the more it takes and the more you feel it.
/// Sits next to the HandGrabber on each hand.
/// </summary>
[RequireComponent(typeof(HandGrabber))]
public class HandMiner : MonoBehaviour
{
    public float minSpeed = 1.6f;
    public float radius = 0.09f;
    public LayerMask oreLayers;

    HandGrabber m_Hand;
    float m_Ready, m_Peak;
    readonly Collider[] m_Hits = new Collider[6];

    void Awake() => m_Hand = GetComponent<HandGrabber>();

    void FixedUpdate()
    {
        if (!m_Hand || m_Hand.Holding || !CaveWorld.Instance || !CaveWorld.Instance.Inside) return;
        float scale = m_Hand.Scale;
        float speed = m_Hand.Velocity.magnitude / Mathf.Max(scale, 0.01f);
        m_Peak = Mathf.Max(speed, m_Peak - Time.fixedDeltaTime * 12f);     // the speed it had just before it stopped on the rock
        if (Time.time < m_Ready || m_Peak < minSpeed) return;
        int n = Physics.OverlapSphereNonAlloc(transform.position, radius * scale, m_Hits, oreLayers, QueryTriggerInteraction.Collide);
        for (int i = 0; i < n; i++)
        {
            var node = m_Hits[i].GetComponentInParent<OreNode>();
            if (!node || node.Broken) continue;
            m_Ready = Time.time + 0.28f;
            Vector3 p = m_Hits[i].ClosestPoint(transform.position);
            bool tooHard = CaveSave.ToolNeeded[(int)node.ore] > 0;
            float dmg = m_Peak * CaveSave.ToolPower[0];
            node.Chip(p, m_Peak, tooHard);
            m_Hand.Buzz(tooHard ? 0.25f : 0.35f + Mathf.Clamp01(m_Peak / 7f) * 0.5f);
            if (tooHard) CaveWrist.Flash("TOO HARD: NEEDS A " + CaveSave.ToolNames[CaveSave.ToolNeeded[(int)node.ore]]);
            else CaveWorld.Instance.Hit(node, dmg);
            m_Peak = 0f;
            return;
        }
    }
}
