using UnityEngine;

/// <summary>
/// A pickaxe: swing its head into a vein to mine it. Better pickaxes hit much harder and can break the hard ores
/// (gold and crystal need stone, ruby and fossils iron, diamonds gold). Only the pointed head mines; the handle just
/// knocks. Left lying around, it goes back to its place on the rack.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class MiningTool : MonoBehaviour
{
    [Range(1, 4)] public int tier = 1;
    public Transform tip;
    public float tipReach = 0.16f;
    public Transform home;
    [System.NonSerialized] public HandGrabber wielder;

    Rigidbody m_Body;
    float m_Ready, m_Idle;

    void Awake() => m_Body = GetComponent<Rigidbody>();

    void OnCollisionEnter(Collision c)
    {
        if (!wielder || Time.time < m_Ready || c.contactCount == 0 || !CaveWorld.Instance) return;
        var node = c.collider.GetComponentInParent<OreNode>();
        if (!node || node.Broken) return;
        float speed = Mathf.Max(m_Body.linearVelocity.magnitude, c.relativeVelocity.magnitude) / Mathf.Max(wielder.Scale, 0.01f);
        if (speed < 1.2f) return;
        var cp = c.GetContact(0);
        bool head = !tip || Vector3.Distance(cp.point, tip.position) < tipReach;
        m_Ready = Time.time + 0.22f;
        bool tooHard = CaveSave.ToolNeeded[(int)node.ore] > tier;
        node.Chip(cp.point, speed * (head ? 1.4f : 0.6f), tooHard || !head);
        wielder.Buzz(tooHard ? 0.3f : 0.4f + Mathf.Clamp01(speed / 6f) * 0.6f);
        if (tooHard)
        {
            CaveWrist.Flash("TOO HARD: NEEDS A " + CaveSave.ToolNames[CaveSave.ToolNeeded[(int)node.ore]]);
            return;
        }
        CaveWorld.Instance.Hit(node, speed * CaveSave.ToolPower[tier] * (head ? 1f : 0.3f));
    }

    void Update()
    {
        // dropped somewhere: after a while it goes back to the rack
        if (!home) return;
        if (wielder) { m_Idle = 0f; return; }
        if ((transform.position - home.position).sqrMagnitude < 0.25f) { m_Idle = 0f; return; }
        m_Idle += Time.deltaTime;
        if (m_Idle < 12f) return;
        m_Idle = 0f;
        m_Body.linearVelocity = Vector3.zero;
        m_Body.angularVelocity = Vector3.zero;
        m_Body.position = home.position;
        m_Body.rotation = home.rotation;
        transform.SetPositionAndRotation(home.position, home.rotation);
    }
}
