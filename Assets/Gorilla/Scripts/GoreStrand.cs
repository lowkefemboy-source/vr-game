using UnityEngine;

/// <summary>
/// A torn string of tissue (vessel, spinal cord, muscle fibre, fat, a sheet of membrane) between two body
/// parts: a round, wet tube that sags (verlet rope). It stretches and thins as the parts separate, then snaps,
/// recoils and dangles from one end, dripping.
/// </summary>
public class GoreStrand : MonoBehaviour
{
    public Transform endA, endB;
    public float snapLength = 0.35f;
    public float thickness = 0.008f;
    [Tooltip("1 = round; less = a flat ribbon (a sheet of membrane).")]
    public float flat = 1f;
    public GorillaNPC npc;

    const int Points = 12, Ring = 6;
    readonly Vector3[] m_Pos = new Vector3[Points];
    readonly Vector3[] m_Prev = new Vector3[Points];
    Mesh m_Mesh;
    Vector3[] m_V, m_N;
    Vector4[] m_T;
    float m_Rest, m_Span0, m_Thin = 1f, m_Twist;
    bool m_Snapped;
    float m_Life = 12f;

    public static GoreStrand Create(GorillaNPC npc, Transform a, Transform b, float thickness, float snapLength, Material material, float flat = 1f)
    {
        var go = new GameObject("Gore Strand");
        go.AddComponent<MeshFilter>();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.BlendProbes;
        var s = go.AddComponent<GoreStrand>();
        s.npc = npc;
        s.endA = a;
        s.endB = b;
        s.thickness = thickness;
        s.snapLength = snapLength;
        s.flat = Mathf.Clamp(flat, 0.1f, 1f);
        return s;
    }

    void Start()
    {
        Vector3 a = endA ? endA.position : transform.position, b = endB ? endB.position : a;
        for (int i = 0; i < Points; i++)
            m_Pos[i] = m_Prev[i] = Vector3.Lerp(a, b, i / (Points - 1f));
        m_Rest = Mathf.Max((b - a).magnitude, 0.03f) / (Points - 1f);
        m_Span0 = Mathf.Max((b - a).magnitude, 0.05f);
        m_Twist = Random.Range(0f, Mathf.PI);
        BuildMesh();
    }

    void LateUpdate()
    {
        if (!endA)
        {
            Destroy(gameObject);
            return;
        }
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
            if (!endB) { Snap(); }
            else
            {
                float span = (endB.position - endA.position).magnitude;
                m_Rest = Mathf.Max(m_Rest, span * 0.97f / (Points - 1f));       // tissue stretches out, sagging a little
                m_Thin = Mathf.Clamp(Mathf.Sqrt(m_Span0 / Mathf.Max(span, 0.05f)), 0.38f, 1f);   // and thins like cheese
                if (span > snapLength) Snap();
            }
        }
        for (int iter = 0; iter < 8; iter++)
        {
            m_Pos[0] = endA.position;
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
        UpdateMesh();
        if (m_Snapped)
        {
            m_Life -= Time.deltaTime;
            if (m_Life <= 0f) Destroy(gameObject);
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

    // ------------------------------------------------------------------ the tube
    void BuildMesh()
    {
        m_Mesh = new Mesh { name = "Gore Strand" };
        m_Mesh.MarkDynamic();
        int n = Points * (Ring + 1);
        m_V = new Vector3[n];
        m_N = new Vector3[n];
        m_T = new Vector4[n];
        var uv = new Vector2[n];
        var tris = new int[(Points - 1) * Ring * 6];
        int q = 0;
        for (int s = 0; s < Points; s++)
            for (int k = 0; k <= Ring; k++)
            {
                uv[s * (Ring + 1) + k] = new Vector2((float)k / Ring, s / (Points - 1f) * 2f);
                if (s == Points - 1 || k == Ring) continue;
                int a = s * (Ring + 1) + k, b = a + 1, c = a + Ring + 1, d = c + 1;
                tris[q++] = a; tris[q++] = b; tris[q++] = c;
                tris[q++] = b; tris[q++] = d; tris[q++] = c;
            }
        m_Mesh.vertices = m_V;
        m_Mesh.uv = uv;
        m_Mesh.triangles = tris;
        GetComponent<MeshFilter>().sharedMesh = m_Mesh;
        UpdateMesh();
    }

    void UpdateMesh()
    {
        if (!m_Mesh) return;
        // Everything is drawn in world space; the object itself stays at the origin.
        transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Vector3 ref0 = Vector3.Cross(m_Pos[Points - 1] - m_Pos[0], Vector3.up);
        if (ref0.sqrMagnitude < 1e-8f) ref0 = Vector3.right;
        Vector3 nrm = ref0.normalized;
        float baseR = thickness * 0.5f * m_Thin;
        for (int s = 0; s < Points; s++)
        {
            Vector3 tan = m_Pos[Mathf.Min(s + 1, Points - 1)] - m_Pos[Mathf.Max(s - 1, 0)];
            tan = tan.sqrMagnitude > 1e-10f ? tan.normalized : Vector3.up;
            nrm = Vector3.ProjectOnPlane(nrm, tan);
            if (nrm.sqrMagnitude < 1e-8f) nrm = Vector3.Cross(tan, Vector3.forward);
            nrm.Normalize();
            Vector3 bin = Vector3.Cross(tan, nrm);
            float t = s / (Points - 1f);
            float profile = Mathf.Lerp(0.5f, 1f, Mathf.Abs(t - 0.5f) * 2f);      // thin in the middle, thick at the roots
            if (m_Snapped && s == Points - 1) profile *= 0.4f;                    // a torn, pointed end
            float r = baseR * profile;
            for (int k = 0; k <= Ring; k++)
            {
                float a = 2f * Mathf.PI * k / Ring + m_Twist;
                float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                int i = s * (Ring + 1) + k;
                m_V[i] = m_Pos[s] + (nrm * ca + bin * sa * flat) * r;
                m_N[i] = (nrm * ca * flat + bin * sa).normalized;
                m_T[i] = new Vector4(tan.x, tan.y, tan.z, 1f);
            }
        }
        m_Mesh.vertices = m_V;
        m_Mesh.normals = m_N;
        m_Mesh.tangents = m_T;
        m_Mesh.RecalculateBounds();
    }
}
