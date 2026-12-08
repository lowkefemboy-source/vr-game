using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The shapes of the mine's items, made in code. A piece of each ore: an angular coal lump, a rusty iron lump, a
/// smooth gold nugget, a cluster of crystals, a cut ruby, a cut diamond, a coiled fossil shell and a bone. Ore pieces
/// fit in a ball one unit across (scale them to size). Also the parts the tools and gear are built from (in metres): a
/// curved pickaxe head, a wooden handle and its leather grip, rounded boxes, tubes and turned shapes.
/// </summary>
public static class ItemMeshes
{
    static readonly Mesh[] s_Ore = new Mesh[8];

    /// <summary>The piece of ore you pick up (and see on the screens).</summary>
    public static Mesh OrePiece(Ore kind)
    {
        int i = (int)kind;
        if (s_Ore[i]) return s_Ore[i];
        Mesh m;
        switch (kind)
        {
            case Ore.Coal: m = Lump("Item_Coal", 11, 1, 0.16f, new Vector3(1f, 0.74f, 0.9f), true, 6, 0.22f); break;
            case Ore.Iron: m = Lump("Item_Iron", 23, 1, 0.08f, new Vector3(1f, 0.8f, 0.86f), true, 9, 0.2f); break;
            case Ore.Gold: m = Lump("Item_Gold", 37, 2, 0.015f, new Vector3(1f, 0.66f, 0.82f), false, 8, 0.3f); break;
            case Ore.Crystal: m = Crystals("Item_Crystal"); break;
            case Ore.Ruby: m = Gem("Item_Ruby", 6, 0.5f, 0.3f, 0.2f, 0.4f, 1.22f); break;
            case Ore.Diamond: m = Gem("Item_Diamond", 8, 0.5f, 0.28f, 0.17f, 0.44f, 1f); break;
            case Ore.Fossil: m = Fossil("Item_Fossil"); break;
            default: m = Bone("Item_Bones"); break;
        }
        s_Ore[i] = m;
        return m;
    }

    // ------------------------------------------------------------------ a mesh builder
    sealed class Build
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector2> U = new List<Vector2>();
        public readonly List<int> T = new List<int>();
        bool m_HasNormals;

        public int Add(Vector3 p) => Add(p, Vector3.zero, new Vector2(p.x + p.z * 0.5f, p.y + p.z * 0.5f));

        public int Add(Vector3 p, Vector3 n, Vector2 uv)
        {
            V.Add(p);
            N.Add(n);
            U.Add(uv);
            if (n != Vector3.zero) m_HasNormals = true;
            return V.Count - 1;
        }

        /// <summary>A triangle, wound so it faces 'outward'.</summary>
        public void Tri(int a, int b, int c, Vector3 outward)
        {
            if (Vector3.Dot(Vector3.Cross(V[b] - V[a], V[c] - V[a]), outward) < 0f) (b, c) = (c, b);
            T.Add(a);
            T.Add(b);
            T.Add(c);
        }

        public void Quad(int a, int b, int c, int d, Vector3 outward)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        /// <summary>A flat triangle with its own corners, so the facet stays sharp.</summary>
        public void Facet(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, outward) < 0f)
            {
                (b, c) = (c, b);
                n = -n;
            }
            n.Normalize();
            int i = Add(a, n, new Vector2(a.x + a.z * 0.5f, a.y + a.z * 0.5f));
            Add(b, n, new Vector2(b.x + b.z * 0.5f, b.y + b.z * 0.5f));
            Add(c, n, new Vector2(c.x + c.z * 0.5f, c.y + c.z * 0.5f));
            T.Add(i);
            T.Add(i + 1);
            T.Add(i + 2);
        }

        /// <summary>Centres it and sizes it to fit a ball of this radius.</summary>
        public Build Fit(float radius)
        {
            var b = new Bounds(V[0], Vector3.zero);
            foreach (var p in V) b.Encapsulate(p);
            Vector3 c = b.center;
            float r = 1e-5f;
            foreach (var p in V) r = Mathf.Max(r, (p - c).magnitude);
            float s = radius / r;
            for (int i = 0; i < V.Count; i++)
            {
                V[i] = (V[i] - c) * s;
                U[i] *= s;
            }
            return this;
        }

        public Mesh Done(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(V);
            m.SetUVs(0, U);
            m.SetTriangles(T, 0);
            if (m_HasNormals) m.SetNormals(N);
            else m.RecalculateNormals();
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    static Vector3 RandomDir(System.Random r)
    {
        while (true)
        {
            var v = new Vector3((float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f, (float)r.NextDouble() * 2f - 1f);
            float m = v.sqrMagnitude;
            if (m > 0.01f && m <= 1f) return v / Mathf.Sqrt(m);
        }
    }

    // ------------------------------------------------------------------ lumps (coal, iron, gold)
    static (List<Vector3> v, List<int> t) Icosphere(int subdivisions)
    {
        float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var v = new List<Vector3>
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
            new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
            new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        var t = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int s = 0; s < subdivisions; s++)
        {
            var cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int m)) return m;
                v.Add(((v[a] + v[b]) * 0.5f).normalized);
                cache[key] = v.Count - 1;
                return v.Count - 1;
            }
            var nt = new List<int>(t.Count * 4);
            for (int i = 0; i < t.Count; i += 3)
            {
                int a = t[i], b = t[i + 1], c = t[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            t = nt;
        }
        return (v, t);
    }

    /// <summary>A rock-like lump: broad bumps and dents, a little roughness on every corner, squashed a bit.</summary>
    static Mesh Lump(string name, int seed, int subdiv, float rough, Vector3 squash, bool faceted, int bumps, float bumpSize)
    {
        var (v, t) = Icosphere(subdiv);
        var rng = new System.Random(seed);
        var dirs = new Vector3[bumps];
        var amps = new float[bumps];
        for (int k = 0; k < bumps; k++)
        {
            dirs[k] = RandomDir(rng);
            amps[k] = ((float)rng.NextDouble() * 2f - 1f) * bumpSize;
        }
        for (int i = 0; i < v.Count; i++)
        {
            Vector3 d = v[i];
            float r = 1f;
            for (int k = 0; k < bumps; k++) r += amps[k] * Mathf.Exp(-(d - dirs[k]).sqrMagnitude * 3f);
            r += ((float)rng.NextDouble() * 2f - 1f) * rough;
            v[i] = Vector3.Scale(d * r, squash);
        }
        var b = new Build();
        if (faceted)
            for (int i = 0; i < t.Count; i += 3) b.Facet(v[t[i]], v[t[i + 1]], v[t[i + 2]], v[t[i]] + v[t[i + 1]] + v[t[i + 2]]);
        else
        {
            foreach (var p in v) b.Add(p);
            for (int i = 0; i < t.Count; i += 3) b.Tri(t[i], t[i + 1], t[i + 2], v[t[i]] + v[t[i + 1]] + v[t[i + 2]]);
        }
        return b.Fit(0.5f).Done(name);
    }

    // ------------------------------------------------------------------ crystals
    /// <summary>Five six-sided crystals with pointed tips, fanning out of one root.</summary>
    static Mesh Crystals(string name)
    {
        var b = new Build();
        var specs = new (float len, float rad, float tilt, float yaw, float spin)[]
        {
            (1.0f, 0.16f, 6f, 0f, 0f), (0.72f, 0.13f, 30f, 35f, 12f), (0.64f, 0.12f, 33f, 160f, 25f),
            (0.5f, 0.1f, 38f, 255f, 5f), (0.4f, 0.085f, 44f, 315f, 40f),
        };
        foreach (var s in specs)
        {
            Quaternion q = Quaternion.Euler(0f, s.yaw, 0f) * Quaternion.Euler(s.tilt, 0f, 0f) * Quaternion.Euler(0f, s.spin, 0f);
            Vector3 axis = q * Vector3.up, u = q * Vector3.right, w = q * Vector3.forward;
            Vector3 root = new Vector3(axis.x, 0f, axis.z) * 0.12f;
            float tipH = s.rad * 1.5f;
            var ring0 = new Vector3[6];
            var ring1 = new Vector3[6];
            for (int j = 0; j < 6; j++)
            {
                float a = j * Mathf.PI / 3f;
                Vector3 off = (u * Mathf.Cos(a) + w * Mathf.Sin(a)) * s.rad;
                ring0[j] = root + off;
                ring1[j] = root + axis * s.len + off;
            }
            Vector3 apex = root + axis * (s.len + tipH);
            for (int j = 0; j < 6; j++)
            {
                int k = (j + 1) % 6;
                float mid = (j + 0.5f) * Mathf.PI / 3f;
                Vector3 radial = u * Mathf.Cos(mid) + w * Mathf.Sin(mid);
                b.Facet(ring0[j], ring0[k], ring1[k], radial);
                b.Facet(ring0[j], ring1[k], ring1[j], radial);
                b.Facet(ring1[j], ring1[k], apex, radial + axis * 0.8f);
                b.Facet(root, ring0[k], ring0[j], -axis);
            }
        }
        return b.Fit(0.5f).Done(name);
    }

    // ------------------------------------------------------------------ cut gems
    /// <summary>
    /// A cut gem: a flat table on top, a ring of crown facets down to the girdle (its widest edge), and a pointed
    /// pavilion underneath. Stretch makes it oval.
    /// </summary>
    static Mesh Gem(string name, int sides, float girdle, float table, float crown, float pavilion, float stretch)
    {
        var b = new Build();
        int n = sides;
        Vector3 G(int k)
        {
            float a = k * Mathf.PI / n;
            return new Vector3(Mathf.Cos(a) * girdle * stretch, 0f, Mathf.Sin(a) * girdle);
        }
        Vector3 Tb(int k)
        {
            float a = (2 * k + 1) * Mathf.PI / n;
            return new Vector3(Mathf.Cos(a) * table * stretch, crown, Mathf.Sin(a) * table);
        }
        Vector3 top = new Vector3(0f, crown, 0f), culet = new Vector3(0f, -pavilion, 0f);
        Vector3 band = new Vector3(0f, 0.035f, 0f);                         // the girdle is a thin band, not a knife edge
        for (int k = 0; k < n; k++)
        {
            Vector3 t0 = Tb(k), t1 = Tb(k + 1);
            Vector3 g0 = G(2 * k) + band, g1 = G(2 * k + 1) + band, g2 = G(2 * k + 2) + band;
            b.Facet(top, t0, t1, Vector3.up);
            b.Facet(g0, g1, t0, (g0 + g1 + t0) / 3f);
            b.Facet(g1, g2, t0, (g1 + g2 + t0) / 3f);
            b.Facet(t0, t1, g2, (t0 + t1 + g2) / 3f);
        }
        for (int i = 0; i < 2 * n; i++)
        {
            Vector3 a0 = G(i), a1 = G(i + 1);
            b.Facet(a0 + band, a1 + band, a1, (a0 + a1) * 0.5f);              // the girdle band
            b.Facet(a0 + band, a1, a0, (a0 + a1) * 0.5f);
            b.Facet(a0, a1, culet, (a0 + a1 + culet) / 3f);                  // the pavilion
        }
        return b.Fit(0.5f).Done(name);
    }

    // ------------------------------------------------------------------ fossil
    /// <summary>An ammonite: a ribbed tube coiled in a widening spiral, each turn resting on the one inside it.</summary>
    static Mesh Fossil(string name)
    {
        var b = new Build();
        float a0 = 0.05f, k = Mathf.Log(1.9f) / (2f * Mathf.PI);
        float gap = 1f - Mathf.Exp(-2f * Mathf.PI * k);
        const int steps = 150, ring = 14;
        float th1 = 3.3f * 2f * Mathf.PI;
        var centers = new List<Vector3>();
        var tangents = new List<Vector3>();
        for (int i = 0; i <= steps; i++)
        {
            float th = th1 * i / steps;
            float r = a0 * Mathf.Exp(k * th);
            Vector3 radial = new Vector3(Mathf.Cos(th), Mathf.Sin(th), 0f);
            Vector3 c = radial * r;
            centers.Add(c);
            tangents.Add(new Vector3(-Mathf.Sin(th), Mathf.Cos(th), 0f) + radial * k);
            float rib = 1f + 0.08f * Mathf.Pow(Mathf.Abs(Mathf.Sin(th * 7f)), 4f);
            float rho = 0.5f * r * gap * 1.1f;
            for (int j = 0; j < ring; j++)
            {
                float ph = j * 2f * Mathf.PI / ring;
                float out01 = Mathf.Max(0f, Mathf.Cos(ph));                    // ribs stand out on the outer side
                Vector3 p = c + radial * (Mathf.Cos(ph) * rho * (1f + (rib - 1f) * out01)) + Vector3.forward * (Mathf.Sin(ph) * rho * 0.8f);
                b.Add(p, Vector3.zero, new Vector2(j / (float)ring, i / (float)steps * 6f));
            }
        }
        for (int i = 0; i < steps; i++)
            for (int j = 0; j < ring; j++)
            {
                int p0 = i * ring + j, p1 = i * ring + (j + 1) % ring, q0 = p0 + ring, q1 = p1 + ring;
                b.Quad(p0, q0, q1, p1, b.V[p0] - centers[i]);
            }
        int endC = b.Add(centers[steps]);                                      // the shell's mouth, closed
        for (int j = 0; j < ring; j++) b.Tri(endC, steps * ring + j, steps * ring + (j + 1) % ring, tangents[steps]);
        int startC = b.Add(centers[0]);
        for (int j = 0; j < ring; j++) b.Tri(startC, j, (j + 1) % ring, -tangents[0]);
        return b.Fit(0.5f).Done(name);
    }

    // ------------------------------------------------------------------ bone
    /// <summary>A long bone: a slim, slightly bent shaft swelling into rounded ends, each with two knobs.</summary>
    static Mesh Bone(string name)
    {
        var b = new Build();
        const int steps = 48, ring = 16;
        const float shaftEnd = 0.42f, endR = 0.16f;
        var centers = new List<Vector3>();
        for (int i = 0; i <= steps; i++)
        {
            float s = i / (float)steps;
            float side = s < 0.5f ? -1f : 1f;
            float e = Mathf.Abs(2f * s - 1f);
            float x, cap = 1f;
            if (e <= 0.88f) x = side * shaftEnd * e / 0.88f;
            else
            {
                float al = (e - 0.88f) / 0.12f * Mathf.PI * 0.5f;                 // a rounded end
                x = side * (shaftEnd + endR * Mathf.Sin(al));
                cap = Mathf.Cos(al);
            }
            float shaft = 0.062f + (endR - 0.062f) * Smooth(0.45f, 0.88f, e);
            float lobe = Smooth(0.62f, 0.9f, e) * 0.4f;
            Vector3 c = new Vector3(x, 0.04f * Mathf.Sin(s * Mathf.PI), 0f);
            centers.Add(c);
            for (int j = 0; j < ring; j++)
            {
                float ph = j * 2f * Mathf.PI / ring;
                float r = shaft * cap * (1f + lobe * Mathf.Cos(2f * ph));
                b.Add(c + new Vector3(0f, Mathf.Cos(ph) * r, Mathf.Sin(ph) * r * 0.85f));
            }
        }
        for (int i = 0; i < steps; i++)
            for (int j = 0; j < ring; j++)
            {
                int p0 = i * ring + j, p1 = i * ring + (j + 1) % ring, q0 = p0 + ring, q1 = p1 + ring;
                Vector3 outward = b.V[p0] + b.V[q1] - centers[i] - centers[i + 1];
                if (outward.sqrMagnitude < 1e-8f) outward = centers[i] - centers[steps / 2];   // at the very tips
                b.Quad(p0, q0, q1, p1, outward);
            }
        return b.Fit(0.5f).Done(name);
    }

    // ------------------------------------------------------------------ tool and gear parts (metres)
    /// <summary>
    /// A pickaxe head: a curved bar with a six-sided section, thick in the middle and drawn out to a point at both
    /// ends, its middle at the origin and its ends drooping by 'drop'. Each side keeps a crisp edge.
    /// </summary>
    public static Mesh PickHead(float span, float height, float depth, float drop)
    {
        var b = new Build();
        const int steps = 32;
        float half = span * 0.5f;
        float R = (half * half + drop * drop) / (2f * drop);
        float phi0 = Mathf.Asin(half / R);
        var sec = new Vector2[] { new Vector2(0f, 1f), new Vector2(0.9f, 0.42f), new Vector2(0.9f, -0.42f), new Vector2(0f, -1f), new Vector2(-0.9f, -0.42f), new Vector2(-0.9f, 0.42f) };
        for (int j = 0; j < 6; j++)
        {
            Vector2 s0 = sec[j], s1 = sec[(j + 1) % 6];
            Vector2 e = new Vector2((s1.x - s0.x) * depth, (s1.y - s0.y) * height);
            Vector2 n2 = new Vector2(e.y, -e.x).normalized;                   // the side's normal, in (depth, height)
            if (Vector2.Dot(n2, s0 + s1) < 0f) n2 = -n2;
            int first = b.V.Count;
            for (int i = 0; i <= steps; i++)
            {
                float u = Mathf.Lerp(-1f, 1f, i / (float)steps);
                float phi = u * phi0;
                Vector3 c = new Vector3(R * Mathf.Sin(phi), R * (Mathf.Cos(phi) - 1f), 0f);
                Vector3 up = new Vector3(Mathf.Sin(phi), Mathf.Cos(phi), 0f);
                float taper = Mathf.Max(0.03f, Mathf.Pow(1f - Mathf.Abs(u), 0.7f));
                float hh = height * 0.5f * taper, dd = depth * 0.5f * taper;
                Vector3 n = (Vector3.forward * n2.x + up * n2.y).normalized;
                b.Add(c + up * s0.y * hh + Vector3.forward * s0.x * dd, n, new Vector2(u, j));
                b.Add(c + up * s1.y * hh + Vector3.forward * s1.x * dd, n, new Vector2(u, j + 1));
            }
            for (int i = 0; i < steps; i++)
            {
                int a = first + i * 2, c2 = a + 2;
                b.Quad(a, c2, c2 + 1, a + 1, b.N[a]);
            }
        }
        return b.Done("Item_PickHead");
    }

    /// <summary>A shape turned on a lathe round the Y axis: profile points are (height, radius), bottom to top.</summary>
    public static Mesh Lathe(string name, IList<Vector2> profile, int ring = 20)
    {
        var b = new Build();
        int rows = profile.Count;
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < ring; j++)
            {
                float a = j * 2f * Mathf.PI / ring;
                b.Add(new Vector3(Mathf.Cos(a) * profile[i].y, profile[i].x, Mathf.Sin(a) * profile[i].y), Vector3.zero, new Vector2(j / (float)ring, profile[i].x * 4f));
            }
        for (int i = 0; i < rows - 1; i++)
            for (int j = 0; j < ring; j++)
            {
                int p0 = i * ring + j, p1 = i * ring + (j + 1) % ring, q0 = p0 + ring, q1 = p1 + ring;
                float a = (j + 0.5f) * 2f * Mathf.PI / ring;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float dy = profile[i + 1].x - profile[i].x, dr = profile[i + 1].y - profile[i].y;
                Vector3 outward = radial * dy - Vector3.up * dr;                // the profile's outer side
                if (outward.sqrMagnitude < 1e-10f) outward = radial;
                b.Quad(p0, q0, q1, p1, outward);
            }
        return b.Done(name);
    }

    /// <summary>A box with rounded edges and corners (size is the whole box, radius the rounding).</summary>
    public static Mesh RoundedBox(string name, Vector3 size, float radius, int seg = 6)
    {
        var b = new Build();
        Vector3 h = size * 0.5f;
        radius = Mathf.Min(radius, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.999f);
        Vector3 inner = h - Vector3.one * radius;
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        int n = seg * 2;
        foreach (var f in normals)
        {
            Vector3 a = new Vector3(f.y, f.z, f.x), c = Vector3.Cross(f, a);
            int first = b.V.Count;
            for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n; j++)
                {
                    Vector3 cube = f + a * (i / (float)n * 2f - 1f) + c * (j / (float)n * 2f - 1f);   // a point on the unit cube's face
                    Vector3 p = Vector3.Scale(cube, h);
                    Vector3 core = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    Vector3 dir = p - core;
                    Vector3 nrm = dir.sqrMagnitude > 1e-12f ? dir.normalized : f;
                    b.Add(core + nrm * radius, nrm, new Vector2(i / (float)n, j / (float)n));
                }
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    int p0 = first + i * (n + 1) + j;
                    b.Quad(p0, p0 + 1, p0 + n + 2, p0 + n + 1, f);
                }
        }
        return b.Done(name);
    }

    /// <summary>A tube along a path with an oval section: 'wide' across the path (sideways), 'tall' along 'up'.</summary>
    public static Mesh Tube(string name, IList<Vector3> path, float wide, float tall, Vector3 up, bool closed, int ring = 10)
    {
        var b = new Build();
        int count = path.Count;
        for (int i = 0; i < count; i++)
        {
            Vector3 prev = path[closed ? (i - 1 + count) % count : Mathf.Max(0, i - 1)];
            Vector3 next = path[closed ? (i + 1) % count : Mathf.Min(count - 1, i + 1)];
            Vector3 t = (next - prev).normalized;
            Vector3 side = Vector3.Cross(up, t).normalized;
            Vector3 u = Vector3.Cross(t, side).normalized;
            for (int j = 0; j < ring; j++)
            {
                float a = j * 2f * Mathf.PI / ring;
                b.Add(path[i] + side * Mathf.Cos(a) * wide + u * Mathf.Sin(a) * tall, Vector3.zero, new Vector2(j / (float)ring, i / (float)count * 4f));
            }
        }
        int segs = closed ? count : count - 1;
        for (int i = 0; i < segs; i++)
        {
            int i1 = (i + 1) % count;
            for (int j = 0; j < ring; j++)
            {
                int p0 = i * ring + j, p1 = i * ring + (j + 1) % ring, q0 = i1 * ring + j, q1 = i1 * ring + (j + 1) % ring;
                b.Quad(p0, q0, q1, p1, b.V[p0] - path[i]);
            }
        }
        if (!closed)
            for (int e = 0; e < 2; e++)
            {
                int row = e == 0 ? 0 : count - 1;
                Vector3 dir = e == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2];
                int cIdx = b.Add(path[row]);
                for (int j = 0; j < ring; j++) b.Tri(cIdx, row * ring + j, row * ring + (j + 1) % ring, dir);
            }
        return b.Done(name);
    }
}
