using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Shapes for the insides, built once in code: a heart, a lung, a liver, a stomach and a kidney (lumpy, with
/// texture coordinates that wrap round them for the Gore_Organ_* textures), and a broken rib end with a
/// splintered tip. Sizes are real sizes in metres for the gore gorilla.
/// </summary>
public static class GoreMeshes
{
    public enum Organ { Heart, Lung, Liver, Stomach, Kidney }

    static readonly Dictionary<Organ, Mesh> s_Organs = new Dictionary<Organ, Mesh>();
    static Mesh s_Rib;

    public static Mesh Get(Organ kind)
    {
        if (s_Organs.TryGetValue(kind, out var m) && m) return m;
        m = kind switch
        {
            Organ.Heart => Blob("Heart", 18, 14, Heart, 0.0035f, 11f),
            Organ.Lung => Blob("Lung", 18, 14, Lung, 0.003f, 23f),
            Organ.Liver => Blob("Liver", 20, 12, Liver, 0.0025f, 37f),
            Organ.Stomach => Blob("Stomach", 18, 12, Stomach, 0.003f, 41f),
            _ => Blob("Kidney", 14, 10, Kidney, 0.0015f, 53f),
        };
        s_Organs[kind] = m;
        return m;
    }

    // ------------------------------------------------------------------ organ shapes (unit sphere point -> shape)
    static Vector3 Heart(Vector3 p)
    {
        float t = (p.y + 1f) * 0.5f;                             // 0 at the pointed bottom, 1 at the top
        float r = Mathf.Lerp(0.28f, 1f, Mathf.Sqrt(t)) * (t > 0.85f ? Mathf.Lerp(1f, 0.82f, (t - 0.85f) / 0.15f) : 1f);
        var q = new Vector3(p.x * r * 0.042f, p.y * 0.053f, p.z * r * 0.037f);
        q.x += (1f - t) * 0.012f;                                // the point leans to one side
        return Quaternion.Euler(0f, 0f, 18f) * q;
    }

    static Vector3 Lung(Vector3 p)
    {
        float x = p.x < 0f ? p.x * 0.38f : p.x;                   // flat on the side that faced the heart
        float top = Mathf.Clamp01(p.y);
        float w = Mathf.Lerp(1f, 0.45f, top * top);               // narrow at the top
        float y = p.y < -0.55f ? -0.55f + (p.y + 0.55f) * 0.35f : p.y;   // hollowed base on the diaphragm
        var q = new Vector3(x * w * 0.048f, y * 0.1f, p.z * w * 0.06f);
        float groove = Mathf.Abs(p.y * 0.7f + p.z * 0.7f - 0.05f);  // the slit between two lobes
        if (groove < 0.12f && p.x > -0.2f) q -= new Vector3(p.x, 0f, p.z).normalized * (0.12f - groove) * 0.05f;
        return q;
    }

    static Vector3 Liver(Vector3 p)
    {
        float side = (p.x + 1f) * 0.5f;                           // thick on one side, a thin edge on the other
        float y = p.y < 0f ? p.y * 0.55f : p.y;
        y *= Mathf.Lerp(1f, 0.28f, side * side);
        return new Vector3(p.x * 0.095f, y * 0.045f, p.z * 0.062f * Mathf.Lerp(1f, 0.75f, side));
    }

    static Vector3 Stomach(Vector3 p)
    {
        // a J-shaped bag: a fat body curving round into a narrow end
        float a = p.x * 1.15f;
        float r = Mathf.Lerp(0.035f, 0.016f, Mathf.Clamp01((p.x + 0.2f) / 1.2f));
        var center = new Vector3(Mathf.Sin(a) * 0.05f, -Mathf.Cos(a) * 0.035f + 0.02f, 0f);
        float yz = Mathf.Sqrt(Mathf.Max(0f, 1f - p.x * p.x));
        var off = new Vector3(0f, p.y, p.z);
        off = yz > 1e-4f ? off / yz : off;
        return center + new Vector3(0f, off.y * r * yz, off.z * r * yz * 1.1f) + new Vector3(p.x * 0.012f, 0f, 0f);
    }

    static Vector3 Kidney(Vector3 p)
    {
        var q = new Vector3(p.x * 0.021f, p.y * 0.04f, p.z * 0.016f);
        if (p.x < 0f) q.x += 0.012f * Mathf.Exp(-p.y * p.y * 6f) * -p.x;   // the dent where the vessels go in
        return q;
    }

    /// <summary>A sphere reshaped by <paramref name="shape"/>, made lumpy, with wrap-around texture coordinates.</summary>
    static Mesh Blob(string name, int lon, int lat, System.Func<Vector3, Vector3> shape, float lump, float seed)
    {
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tri = new List<int>();
        for (int j = 0; j <= lat; j++)
        {
            float th = Mathf.PI * j / lat;
            for (int i = 0; i <= lon; i++)
            {
                float ph = 2f * Mathf.PI * i / lon;
                var p = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), -Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                var q = shape(p);
                float n = Mathf.PerlinNoise(seed + p.x * 2.1f + p.z * 1.3f, seed * 0.7f + p.y * 2.3f) - 0.5f;
                q += q.normalized * n * lump * 2f;
                v.Add(q);
                uv.Add(new Vector2((float)i / lon, (float)j / lat));
            }
        }
        for (int j = 0; j < lat; j++)
            for (int i = 0; i < lon; i++)
            {
                int a = j * (lon + 1) + i, b = a + 1, c = a + lon + 1, d = c + 1;
                tri.Add(a); tri.Add(c); tri.Add(b);
                tri.Add(b); tri.Add(c); tri.Add(d);
            }
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetUVs(0, uv);
        m.SetTriangles(tri, 0);
        m.RecalculateNormals();
        var nrm = m.normals;
        for (int j = 0; j <= lat; j++)                            // no hard line down the texture seam
        {
            int a = j * (lon + 1), b = a + lon;
            var s = (nrm[a] + nrm[b]).normalized;
            nrm[a] = nrm[b] = s;
        }
        for (int k = 0; k < 2; k++)                               // nor at the poles
        {
            int row = k == 0 ? 0 : lat * (lon + 1);
            var s = Vector3.zero;
            for (int i = 0; i <= lon; i++) s += nrm[row + i];
            s.Normalize();
            for (int i = 0; i <= lon; i++) nrm[row + i] = s;
        }
        m.normals = nrm;
        m.RecalculateTangents();
        m.RecalculateBounds();
        return m;
    }

    // ------------------------------------------------------------------ rib end
    /// <summary>A broken rib end, 1 m long along +Y from its base (scale it): flat oval, a little bent, splintered at the tip.</summary>
    public static Mesh Rib()
    {
        if (s_Rib) return s_Rib;
        const int Sides = 7, Segs = 5;
        var v = new List<Vector3>();
        var uv = new List<Vector2>();
        var tri = new List<int>();
        var rng = new System.Random(5);
        for (int s = 0; s <= Segs; s++)
        {
            float t = (float)s / Segs;
            float bend = t * t * 0.18f;
            for (int k = 0; k <= Sides; k++)
            {
                float a = 2f * Mathf.PI * k / Sides;
                float r = 1f - 0.18f * t;
                float y = t;
                if (s == Segs)                                        // jagged splinters at the break
                    y = 1f - 0.35f * (float)rng.NextDouble() + (k % 3 == 0 ? 0.25f : 0f);
                v.Add(new Vector3(Mathf.Cos(a) * r + bend, y, Mathf.Sin(a) * r * 0.55f));
                uv.Add(new Vector2((float)k / Sides, t));
            }
        }
        for (int s = 0; s < Segs; s++)
            for (int k = 0; k < Sides; k++)
            {
                int a = s * (Sides + 1) + k, b = a + 1, c = a + Sides + 1, d = c + 1;
                tri.Add(a); tri.Add(c); tri.Add(b);
                tri.Add(b); tri.Add(c); tri.Add(d);
            }
        int tip = v.Count;                                            // a cap over the broken end
        v.Add(new Vector3(0.12f, 0.92f, 0f));
        uv.Add(new Vector2(0.5f, 1f));
        int top = Segs * (Sides + 1);
        for (int k = 0; k < Sides; k++)
        {
            tri.Add(top + k); tri.Add(tip); tri.Add(top + k + 1);
        }
        s_Rib = new Mesh { name = "Rib End" };
        s_Rib.SetVertices(v);
        s_Rib.SetUVs(0, uv);
        s_Rib.SetTriangles(tri, 0);
        s_Rib.RecalculateNormals();
        s_Rib.RecalculateTangents();
        s_Rib.RecalculateBounds();
        return s_Rib;
    }
}
