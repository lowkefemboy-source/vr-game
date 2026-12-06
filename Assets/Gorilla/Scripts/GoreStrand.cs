using UnityEngine;

/// <summary>
/// A torn vessel / spinal cord strand: a sagging rope between two body parts (verlet simulation).
/// It stretches as the parts separate, then snaps and dangles from one end, dripping.
/// </summary>
[RequireComponent(typeof(LineRenderer))]
public class GoreStrand : MonoBehaviour
{
    public Transform endA, endB;
    public float snapLength = 0.35f;
    public float thickness = 0.008f;
    public GorillaNPC npc;

    const int Points = 12;
    readonly Vector3[] m_Pos = new Vector3[Points];
    readonly Vector3[] m_Prev = new Vector3[Points];
    LineRenderer m_Line;
    float m_Rest, m_Span0;
    bool m_Snapped;
    float m_Life = 12f;

    public static GoreStrand Create(GorillaNPC npc, Transform a, Transform b, float thickness, float snapLength, Material material)
    {
        var go = new GameObject("Gore Strand");
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.positionCount = Points;
        line.numCapVertices = 2;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var s = go.AddComponent<GoreStrand>();
        s.npc = npc;
        s.endA = a;
        s.endB = b;
        s.thickness = thickness;
        s.snapLength = snapLength;
        return s;
    }

    void Start()
    {
        m_Line = GetComponent<LineRenderer>();
        m_Line.widthCurve = new AnimationCurve(new Keyframe(0, 1f), new Keyframe(0.5f, 0.55f), new Keyframe(1, 1f));
        m_Line.widthMultiplier = thickness;
        Vector3 a = endA.position, b = endB.position;
        for (int i = 0; i < Points; i++)
            m_Pos[i] = m_Prev[i] = Vector3.Lerp(a, b, i / (Points - 1f));
        m_Rest = Mathf.Max((b - a).magnitude, 0.03f) / (Points - 1f);
        m_Span0 = Mathf.Max((b - a).magnitude, 0.05f);
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.03f);
        Vector3 g = Physics.gravity * dt * dt;
        for (int i = 0; i < Points; i++)
        {
            Vector3 p = m_Pos[i];
            m_Pos[i] += (p - m_Prev[i]) * 0.985f + g;
            m_Prev[i] = p;
        }
        if (!m_Snapped)
        {
            float span = (endB.position - endA.position).magnitude;
            m_Rest = Mathf.Max(m_Rest, span * 0.9f / (Points - 1f));    // tissue stretches out
            m_Line.widthMultiplier = thickness * Mathf.Clamp(Mathf.Sqrt(m_Span0 / Mathf.Max(span, 0.05f)), 0.22f, 1f);   // and thins like cheese
            if (span > snapLength) Snap();
        }
        for (int iter = 0; iter < 8; iter++)
        {
            if (endA) m_Pos[0] = endA.position;
            if (!m_Snapped && endB) m_Pos[Points - 1] = endB.position;
            for (int i = 0; i < Points - 1; i++)
            {
                Vector3 d = m_Pos[i + 1] - m_Pos[i];
                float len = d.magnitude;
                if (len < 1e-6f) continue;
                Vector3 fix = d * (0.5f * (len - m_Rest) / len);
                bool pinA = i == 0;
                bool pinB = i + 1 == Points - 1 && !m_Snapped;
                if (pinA && pinB) continue;
                if (pinA) m_Pos[i + 1] -= fix * 2f;
                else if (pinB) m_Pos[i] += fix * 2f;
                else { m_Pos[i] += fix; m_Pos[i + 1] -= fix; }
            }
        }
        m_Line.SetPositions(m_Pos);
        if (m_Snapped)
        {
            m_Life -= Time.deltaTime;
            if (m_Life <= 0f || !endA) Destroy(gameObject);
        }
    }

    void Snap()
    {
        m_Snapped = true;
        m_Rest *= 0.45f;                                     // recoils
        if (Random.value < 0.5f && endB)                     // and stays hanging from either side
        {
            (endA, endB) = (endB, endA);
            System.Array.Reverse(m_Pos);
            System.Array.Reverse(m_Prev);
        }
        if (npc)
        {
            Vector3 tip = m_Pos[Points - 1];
            npc.Bleed(null, tip, Vector3.down, 1.2f, false);
            npc.PlayAt(GoreSound.Squelch, tip, 0.6f, 1.15f);
        }
    }
}
