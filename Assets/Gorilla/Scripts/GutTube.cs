using UnityEngine;

/// <summary>
/// A wet, bulging tube (intestine, spinal cord) drawn smoothly through a chain of physics links: a curve through
/// the links, swelling and narrowing like real guts. If a stretch between two points gets too long it tears there.
/// </summary>
public class GutTube : MonoBehaviour
{
    public Transform[] points;
    public float radius = 0.028f;
    public float bulge = 0.2f;
    public float maxGap = 0.3f;

    const int Ring = 8, PerLink = 4;
    Mesh m_Mesh;
    Vector3[] m_V, m_N, m_C;
    int m_Count = -1;

    public static GutTube Create(Transform[] pts, float radius, Material mat, float bulge, float maxGap = 0.3f)
    {
        var go = new GameObject("Gut Tube");
        var t = go.AddComponent<GutTube>();
        t.points = pts;
        t.radius = radius;
        t.bulge = bulge;
        t.maxGap = maxGap;
        go.AddComponent<MeshFilter>();
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(go, 240f);
        return t;
    }

    static bool Broken(Transform a, Transform b, float gap) => !a || !b || (gap > 0f && (a.position - b.position).sqrMagnitude > gap * gap);

    void LateUpdate()
    {
        int lo = 0, hi = points.Length - 1;
        while (lo < hi && Broken(points[lo], points[lo + 1], maxGap)) lo++;      // torn away at either end
        while (hi > lo && Broken(points[hi], points[hi - 1], maxGap)) hi--;
        if (hi - lo < 1)
        {
            Destroy(gameObject);
            return;
        }
        if (lo > 0 || hi < points.Length - 1)
        {
            var keep = new Transform[hi - lo + 1];
            System.Array.Copy(points, lo, keep, 0, keep.Length);
            points = keep;
        }
        int n = (points.Length - 1) * PerLink + 1;
        if (n != m_Count) Allocate(n);

        for (int s = 0; s < n; s++)
        {
            float t = s / (float)PerLink;
            int i = Mathf.Min((int)t, points.Length - 2);
            float f = t - i;
            Vector3 p0 = points[Mathf.Max(i - 1, 0)].position, p1 = points[i].position, p2 = points[i + 1].position;
            Vector3 p3 = points[Mathf.Min(i + 2, points.Length - 1)].position;
            m_C[s] = 0.5f * (2f * p1 + (p2 - p0) * f + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f * f + (3f * p1 - p0 - 3f * p2 + p3) * f * f * f);
        }
        Vector3 nrm = Vector3.zero;
        for (int s = 0; s < n; s++)
        {
            Vector3 tan = (m_C[Mathf.Min(s + 1, n - 1)] - m_C[Mathf.Max(s - 1, 0)]);
            tan = tan.sqrMagnitude > 1e-10f ? tan.normalized : Vector3.up;
            nrm = Vector3.ProjectOnPlane(s == 0 ? Vector3.Cross(tan, Vector3.up + Vector3.right * 0.3f) : nrm, tan);
            if (nrm.sqrMagnitude < 1e-8f) nrm = Vector3.Cross(tan, Vector3.forward);
            nrm.Normalize();
            Vector3 bin = Vector3.Cross(tan, nrm);
            float rad = radius * (1f + bulge * Mathf.Sin(s * Mathf.PI * 2f / PerLink)) * (s == 0 || s == n - 1 ? 0.7f : 1f);
            for (int k = 0; k < Ring; k++)
            {
                float a = k * Mathf.PI * 2f / Ring;
                Vector3 dir = nrm * Mathf.Cos(a) + bin * Mathf.Sin(a);
                m_V[s * Ring + k] = m_C[s] + dir * rad;
                m_N[s * Ring + k] = dir;
            }
        }
        m_Mesh.vertices = m_V;
        m_Mesh.normals = m_N;
        m_Mesh.RecalculateBounds();
    }

    void Allocate(int n)
    {
        m_Count = n;
        m_V = new Vector3[n * Ring];
        m_N = new Vector3[n * Ring];
        m_C = new Vector3[n];
        var uv = new Vector2[n * Ring];
        var tris = new int[(n - 1) * Ring * 6];
        int q = 0;
        for (int s = 0; s < n; s++)
            for (int k = 0; k < Ring; k++)
            {
                uv[s * Ring + k] = new Vector2(k / (float)Ring, s * 0.25f);
                if (s == n - 1) continue;
                int a = s * Ring + k, b = s * Ring + (k + 1) % Ring, c = (s + 1) * Ring + k, d = (s + 1) * Ring + (k + 1) % Ring;
                tris[q++] = a; tris[q++] = b; tris[q++] = c;
                tris[q++] = b; tris[q++] = d; tris[q++] = c;
            }
        if (!m_Mesh)
        {
            m_Mesh = new Mesh { name = "Gut Tube" };
            m_Mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;
        }
        m_Mesh.Clear();
        m_Mesh.vertices = m_V;
        m_Mesh.uv = uv;
        m_Mesh.triangles = tris;
    }
}
