using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the test map: a small forest clearing with a treehouse, campfire, pond, rock pile, fallen log,
/// stumps, climbable trees, bushes, grass, flowers and mushrooms, closed in by hills and forest.
/// Everything is low-poly with vertex colours, merged into a few meshes with one material (cheap on Quest).
/// </summary>
public static class GorillaMap
{
    const string Dir = "Assets/Gorilla/Map";
    const float Half = 34f;          // terrain half size
    const float Fence = 18.5f;       // invisible wall radius
    const int IgnoreRaycast = 2;
    static readonly Vector2 Pond = new Vector2(6.2f, 7.2f);
    static readonly Vector3 HouseTree = new Vector3(-8f, 0f, 5f);
    static readonly Vector3 FireAt = new Vector3(-3.6f, 0f, -2.6f);
    static readonly Vector3 RocksAt = new Vector3(7f, 0f, -6f);
    static readonly Vector2[][] Paths =
    {
        new[] { new Vector2(0f, -0.8f), new Vector2(-3.4f, -2.5f), new Vector2(-6.7f, -2.6f) },   // campfire, treehouse ramp
        new[] { new Vector2(0.6f, 0.2f), new Vector2(3.4f, 4.2f), new Vector2(4.6f, 5.6f) },      // pond
        new[] { new Vector2(0.8f, -0.8f), new Vector2(4.6f, -3.6f), new Vector2(5.8f, -4.6f) },   // rocks
    };
    static readonly Color[] Petals =
    {
        new Color(0.95f, 0.95f, 0.9f), new Color(0.98f, 0.85f, 0.2f), new Color(0.75f, 0.45f, 0.9f),
        new Color(0.95f, 0.5f, 0.65f), new Color(0.98f, 0.55f, 0.15f), new Color(0.5f, 0.65f, 1f),
    };

    enum Shade { Flat, Smooth, Up }

    struct TreeSpec
    {
        public Vector3 pos;
        public float height, trunk, branchMin;
        public bool pine, collide, climb;
    }

    static System.Random s_R;
    static Geo s_Solid, s_Leaves, s_Detail;
    static List<Mesh> s_Meshes;
    static Transform s_Root, s_Cols;
    static Material s_Mat;
    static readonly List<Vector3> s_Trunks = new List<Vector3>();

    // ================================================================== entry points
    public static void Build(Transform parent, Texture2D softDot)
    {
        s_R = new System.Random(20261206);
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Gorilla", "Map");
        s_Root = new GameObject("Map").transform;
        s_Root.SetParent(parent, false);
        s_Cols = new GameObject("Colliders").transform;
        s_Cols.SetParent(s_Root, false);
        s_Solid = new Geo();
        s_Leaves = new Geo();
        s_Detail = new Geo();
        s_Meshes = new List<Mesh>();
        s_Trunks.Clear();
        s_Mat = Mat("Map_VertexColor", "Gorilla/MapVertexColor");
        var water = Mat("Map_Water", "Standard");
        water.SetColor("_Color", new Color(0.13f, 0.25f, 0.27f));
        water.SetFloat("_Glossiness", 0.94f);
        var flame = Mat("Map_Flame", "Legacy Shaders/Particles/Additive");
        flame.SetTexture("_MainTex", softDot);
        flame.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        var smoke = Mat("Map_Smoke", "Legacy Shaders/Particles/Alpha Blended");
        smoke.SetTexture("_MainTex", softDot);
        smoke.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));

        var trees = LayoutTrees();       // first: the ground gets darker under them
        Terrain();
        foreach (var t in trees)
            if (t.pine) Pine(t); else RoundTree(t);
        Treehouse();
        Campfire(flame, smoke);
        Rocks();
        PondArea(water);
        Log(new Vector3(-1f, 0.31f, -7.4f), new Vector3(1f, 0f, -0.3f).normalized, 4.6f, 0.34f, true);
        for (int i = 0; i < 3; i++) Mushroom(new Vector3(-1.9f + i * 0.55f, 0.6f, -7.15f - i * 0.17f), U(0.07f, 0.11f));
        Stump(new Vector2(4.3f, -2.2f), 0.36f, 0.5f);
        Stump(new Vector2(-6.2f, -5.6f), 0.42f, 0.4f);
        Scatter();

        Emit("Map Solid", s_Solid, true);
        Emit("Map Foliage", s_Leaves, true);
        Emit("Map Details", s_Detail, false);
        Boundary();
        Pollen(flame);
        var probe = new GameObject("Reflection Probe").AddComponent<ReflectionProbe>();
        probe.transform.SetParent(s_Root, false);
        probe.transform.position = new Vector3(0f, 2f, 0f);
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        probe.resolution = 64;
        probe.size = new Vector3(70f, 30f, 70f);
        SaveMeshes();
    }

    /// <summary>Batch entry: rebuild everything, save a preview picture of the map, then build the APK.</summary>
    public static void PreviewAndBuild()
    {
        GorillaSetup.BuildAll();
        Capture(System.IO.Path.GetFullPath("Ape_PlayerModel/renders/map_preview.png"), new Vector3(10f, 4.2f, -9.5f), new Vector3(-3f, 1.2f, 3f));
        GorillaBuild.BuildQuest();
    }

    static void Capture(string path, Vector3 from, Vector3 to)
    {
        foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None)) ps.Simulate(3f, true, true);
        var cam = new GameObject("Preview Camera").AddComponent<Camera>();
        cam.transform.position = from;
        cam.transform.LookAt(to);
        cam.fieldOfView = 64f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 300f;
        var rt = new RenderTexture(1280, 720, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        ShaderUtil.allowAsyncCompilation = false;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(cam.gameObject);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Debug.Log("[GorillaMap] Preview saved: " + path);
    }

    // ================================================================== ground
    static float H(float x, float z)
    {
        float r = Mathf.Sqrt(x * x + z * z);
        float hill = Smooth(11f, 26f, r) * (1.5f + 5.5f * Mathf.PerlinNoise(x * 0.05f + 3f, z * 0.05f + 7f));
        float bumps = Smooth(8.5f, 13f, r) * 0.4f * (Mathf.PerlinNoise(x * 0.22f + 1f, z * 0.22f + 2f) - 0.5f);
        float pond = -0.6f * Smooth(3.4f, 1.2f, Vector2.Distance(new Vector2(x, z), Pond));
        return hill + bumps + pond;
    }

    static Color GroundColor(float x, float z)
    {
        float g = Mathf.PerlinNoise(x * 0.13f + 5f, z * 0.13f + 9f), g2 = Mathf.PerlinNoise(x * 0.7f + 2f, z * 0.7f + 4f);
        var c = Color.Lerp(new Color(0.2f, 0.36f, 0.13f), new Color(0.4f, 0.56f, 0.2f), g * 0.75f + g2 * 0.25f);
        c = Color.Lerp(c, new Color(0.55f, 0.53f, 0.24f), Smooth(0.6f, 0.78f, Mathf.PerlinNoise(x * 0.08f + 20f, z * 0.08f + 3f)) * 0.55f);
        float path = Smooth(1.1f, 0.45f, PathDistance(x, z) + (g2 - 0.5f) * 0.5f);
        c = Color.Lerp(c, Color.Lerp(new Color(0.4f, 0.3f, 0.19f), new Color(0.52f, 0.41f, 0.27f), g2), path);
        c = Color.Lerp(c, new Color(0.26f, 0.22f, 0.15f), Smooth(3.9f, 2.6f, Vector2.Distance(new Vector2(x, z), Pond)));   // mud bank
        float slope = new Vector2(H(x + 0.3f, z) - H(x - 0.3f, z), H(x, z + 0.3f) - H(x, z - 0.3f)).magnitude / 0.6f;
        c = Color.Lerp(c, new Color(0.38f, 0.34f, 0.27f), Smooth(0.45f, 0.9f, slope));
        foreach (var t in s_Trunks)                                                   // shade under trees
            c *= Mathf.Lerp(0.7f, 1f, Smooth(0.6f, 3.2f, Vector2.Distance(new Vector2(x, z), XZ(t))));
        return c;
    }

    static void Terrain()
    {
        const int n = 96;
        var p = new Piece();
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float x = -Half + 2f * Half * i / n, z = -Half + 2f * Half * j / n;
                p.Add(new Vector3(x, H(x, z), z), GroundColor(x, z));
            }
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1;
                p.Tri(a, c, d);
                p.Tri(a, d, b);
            }
        var g = new Geo();
        g.Add(p, Matrix4x4.identity, Shade.Smooth);
        var go = Emit("Map Ground", g, true);
        go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
    }

    static float PathDistance(float x, float z)
    {
        var p = new Vector2(x, z);
        float best = float.MaxValue;
        foreach (var path in Paths)
            for (int i = 0; i < path.Length - 1; i++)
            {
                Vector2 a = path[i], ab = path[i + 1] - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
        return best;
    }

    // ================================================================== trees
    static List<TreeSpec> LayoutTrees()
    {
        var list = new List<TreeSpec>();
        s_Trunks.Add(new Vector3(HouseTree.x, 0f, HouseTree.z));
        void Put(Vector2 p, float h, float tr, bool pine, bool collide, bool climb)
        {
            var pos = new Vector3(p.x, H(p.x, p.y) - 0.05f, p.y);
            list.Add(new TreeSpec { pos = pos, height = h, trunk = tr, pine = pine, collide = collide, climb = climb, branchMin = 0.55f });
            s_Trunks.Add(pos);
        }
        for (int tries = 0, placed = 0; placed < 14 && tries < 800; tries++)        // climbable trees round the clearing
        {
            float a = U(0f, Mathf.PI * 2f), r = U(9.5f, 17f);
            var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (!Free(p, 3.4f)) continue;
            Put(p, U(6.5f, 9.5f), U(0.3f, 0.48f), s_R.NextDouble() < 0.2, true, placed % 3 == 0);
            placed++;
        }
        for (int tries = 0, placed = 0; placed < 44 && tries < 2000; tries++)       // forest wall past the boundary
        {
            float a = U(0f, Mathf.PI * 2f), r = U(19.5f, 31f);
            var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (!Free(p, 2.8f)) continue;
            Put(p, U(7f, 13f), U(0.3f, 0.55f), s_R.NextDouble() < 0.55, false, false);
            placed++;
        }
        return list;
    }

    static bool Free(Vector2 p, float spacing)
    {
        if (p.magnitude < 9f || PathDistance(p.x, p.y) < 1.6f) return false;
        if (Vector2.Distance(p, Pond) < 4.4f || Vector2.Distance(p, XZ(HouseTree)) < 4.8f || Vector2.Distance(p, XZ(RocksAt)) < 3.8f) return false;
        foreach (var t in s_Trunks)
            if (Vector2.Distance(p, XZ(t)) < spacing) return false;
        return true;
    }

    static void RoundTree(TreeSpec t)
    {
        float crownY = t.height * 0.58f;
        var lean = new Vector3(U(-0.5f, 0.5f), 0f, U(-0.5f, 0.5f));
        Vector3 Trunk(float s) => t.pos + Vector3.up * (crownY * s) + lean * (s * s);
        var bark = Color.Lerp(new Color(0.3f, 0.21f, 0.14f), new Color(0.42f, 0.3f, 0.2f), U(0f, 1f));
        s_Solid.Add(Tube(Trunk, s => t.trunk * (1f + 0.8f * Mathf.Exp(-s * 9f)) * (1f - 0.4f * s), 9, 6,
                         (s, o) => BarkColor(bark, s, o)), Matrix4x4.identity, Shade.Flat, 0.07f);
        if (t.collide) CapsuleCol(t.pos, Trunk(1f), t.trunk * 1.05f);

        int branches = t.climb ? 4 : t.collide ? 2 + s_R.Next(2) : 2;
        for (int b = 0; b < branches; b++)
        {
            bool low = t.climb && b < 2;                                               // low branches to climb on
            float s0 = low ? U(0.3f, 0.42f) : U(t.branchMin, 0.92f);
            float a = b * 2.4f + U(-0.5f, 0.5f);
            var dir = new Vector3(Mathf.Cos(a), low ? U(0.05f, 0.2f) : U(0.35f, 0.75f), Mathf.Sin(a)).normalized;
            Vector3 p0 = Trunk(s0), p1 = p0 + dir * (low ? U(1.6f, 2.3f) : U(1.1f, 2f));
            float r0 = t.trunk * 0.38f;
            s_Solid.Add(Tube(s => Vector3.Lerp(p0, p1, s) + Vector3.up * (Mathf.Sin(s * 3.1f) * 0.12f), s => r0 * (1f - 0.55f * s), 6, 3,
                             (s, o) => BarkColor(bark, s, o), true), Matrix4x4.identity, Shade.Flat, 0.07f);
            if (t.collide) CapsuleCol(p0, p1, r0 * 0.9f);
            Canopy(p1 + Vector3.up * 0.25f, U(0.6f, 0.95f), t.collide ? 2 : 1, t.collide);
        }
        Canopy(Trunk(1f) + Vector3.up * 0.6f, t.height * 0.2f, t.collide ? 5 : 3, t.collide);
    }

    static void Canopy(Vector3 center, float size, int blobs, bool collide)
    {
        var baseCol = Color.Lerp(new Color(0.16f, 0.36f, 0.13f), new Color(0.3f, 0.5f, 0.17f), U(0f, 1f));
        for (int i = 0; i < blobs; i++)
        {
            Vector3 off = i == 0 ? Vector3.zero : new Vector3(U(-1f, 1f), U(-0.2f, 0.6f), U(-1f, 1f)) * size * 0.85f;
            float r = size * (i == 0 ? 1f : U(0.6f, 0.85f));
            s_Leaves.Add(Blob(1, new Vector3(r, r * 0.82f, r), 0.18f, n => LeafColor(baseCol, n)), Matrix4x4.Translate(center + off), Shade.Flat, 0.1f);
            if (collide) SphereCol(center + off, r * 0.82f);
        }
    }

    static void Pine(TreeSpec t)
    {
        var bark = new Color(0.33f, 0.24f, 0.17f);
        s_Solid.Add(Tube(s => t.pos + Vector3.up * (t.height * 0.5f * s), s => t.trunk * (1f + 0.5f * Mathf.Exp(-s * 8f)) * (1f - 0.5f * s), 7, 3,
                         (s, o) => BarkColor(bark, s, o)), Matrix4x4.identity, Shade.Flat, 0.06f);
        var green = Color.Lerp(new Color(0.1f, 0.28f, 0.14f), new Color(0.18f, 0.38f, 0.18f), U(0f, 1f));
        for (int k = 0; k < 4; k++)
        {
            float y0 = t.height * (0.22f + 0.17f * k), rad = t.height * 0.27f * (1f - k * 0.18f), hgt = t.height * 0.34f;
            Vector3 b0 = t.pos + Vector3.up * y0;
            s_Leaves.Add(Tube(s => b0 + Vector3.up * (hgt * s), s => Mathf.Max(0.03f, rad * (1f - s)) * (1f + 0.08f * Mathf.Sin(s * 20f)), 8, 2,
                              (s, o) => Color.Lerp(green * 0.7f, green * 1.2f, s * 0.6f + o.y * 0.3f + 0.2f)), Matrix4x4.identity, Shade.Flat, 0.08f);
            s_Leaves.Add(Disc(rad, 8, green * 0.55f), Matrix4x4.TRS(b0, Quaternion.Euler(90f, 0f, 0f), Vector3.one), Shade.Flat);
        }
        if (t.collide) CapsuleCol(t.pos, t.pos + Vector3.up * t.height * 0.9f, t.height * 0.12f);
    }

    static Color BarkColor(Color bark, float s, Vector3 o)
    {
        float streak = Mathf.PerlinNoise(Mathf.Atan2(o.z, o.x) * 2.2f + 10f, s * 3f);
        return Color.Lerp(bark * 0.7f, bark * 1.25f, streak) * (s < 0.08f ? 0.85f : 1f);
    }

    static Color LeafColor(Color b, Vector3 n) => Color.Lerp(b * 0.62f, b * 1.25f, n.y * 0.5f + 0.5f + U(-0.12f, 0.12f));

    // ================================================================== landmarks
    static void Treehouse()
    {
        var spec = new TreeSpec { pos = new Vector3(HouseTree.x, H(HouseTree.x, HouseTree.z) - 0.05f, HouseTree.z), height = 13f, trunk = 0.7f, collide = true, branchMin = 0.88f };
        RoundTree(spec);
        Vector3 c = spec.pos + Vector3.up * 3f;                                   // top of the floor
        Color W(float k) => new Color(0.5f, 0.35f, 0.21f) * k;
        foreach (float x in new[] { -1.7f, 1.7f })
            Plank(c + new Vector3(x, -0.17f, 0f), new Vector3(0.18f, 0.18f, 5f), Quaternion.identity, W(0.75f));
        for (int k = 0; k < 10; k++)
            Plank(c + new Vector3(U(-0.05f, 0.05f), -0.04f, -2.25f + k * 0.5f), new Vector3(5.1f + U(-0.15f, 0.15f), 0.08f, 0.46f),
                  Quaternion.Euler(0f, U(-1f, 1f), 0f), W(U(0.85f, 1.12f)));
        BoxCol(c + Vector3.down * 0.05f, new Vector3(5.1f, 0.14f, 5f), Quaternion.identity);
        foreach (var corner in new[] { new Vector3(-1.8f, 0f, -1.8f), new Vector3(1.8f, 0f, -1.8f), new Vector3(-1.8f, 0f, 1.8f), new Vector3(1.8f, 0f, 1.8f) })
        {
            Vector3 a = c + corner.normalized * 0.55f + Vector3.down * 1.7f, b = c + corner + Vector3.down * 0.2f;
            s_Solid.Add(Tube(s => Vector3.Lerp(a, b, s), s => 0.07f, 6, 1, (s, o) => W(0.7f)), Matrix4x4.identity, Shade.Flat, 0.05f);
        }

        const float e = 2.45f;                                                     // posts, rails (gap for the ramp)
        foreach (var p in new[] { new Vector3(-e, 0, -e), new Vector3(e, 0, -e), new Vector3(-e, 0, e), new Vector3(e, 0, e),
                                  new Vector3(-e, 0, 0), new Vector3(e, 0, 0), new Vector3(0, 0, e), new Vector3(0.55f, 0, -e) })
            Beam(c + p, c + p + Vector3.up * 1.4f, 0.13f, W(0.7f), true);
        void Rail(Vector3 a, Vector3 b)
        {
            foreach (float h in new[] { 0.5f, 0.95f }) Beam(c + a + Vector3.up * h, c + b + Vector3.up * h, 0.08f, W(0.85f), true);
        }
        Rail(new Vector3(-e, 0, e), new Vector3(e, 0, e));
        Rail(new Vector3(-e, 0, -e), new Vector3(-e, 0, e));
        Rail(new Vector3(e, 0, -e), new Vector3(e, 0, e));
        Rail(new Vector3(-e, 0, -e), new Vector3(0.55f, 0, -e));

        float slope = Mathf.Atan2(1.15f, 2.8f) * Mathf.Rad2Deg;                      // thatched roof, 4 strips a side
        foreach (int side in new[] { -1, 1 })
            for (int k = 0; k < 4; k++)
            {
                float f = (k + 0.5f) / 4f;
                var pos = c + new Vector3(0f, 2.5f - 1.15f * f, side * 2.8f * f);
                var rot = Quaternion.Euler(side * slope, 0f, 0f);
                Plank(pos + Vector3.up * 0.03f * k, new Vector3(5.8f, 0.09f, 0.85f), rot,
                      Color.Lerp(new Color(0.55f, 0.45f, 0.24f), new Color(0.7f, 0.58f, 0.32f), U(0f, 1f)));
            }
        foreach (int side in new[] { -1, 1 })
            BoxCol(c + new Vector3(0f, 1.95f, side * 1.4f), new Vector3(5.8f, 0.12f, 3.05f), Quaternion.Euler(side * slope, 0f, 0f));

        Vector3 top = c + new Vector3(1.25f, -0.04f, -2.5f);                         // ramp up to the floor
        var foot = new Vector3(top.x, H(top.x, top.z - 5f) + 0.02f, top.z - 5f);
        var rampRot = Quaternion.LookRotation((foot - top).normalized, Vector3.up);
        float len = (foot - top).magnitude;
        Plank((top + foot) * 0.5f, new Vector3(1.2f, 0.08f, len), rampRot, W(0.95f));
        BoxCol((top + foot) * 0.5f, new Vector3(1.2f, 0.1f, len), rampRot);
        for (float q = 0.06f; q < 0.97f; q += 0.09f)
            Plank(Vector3.Lerp(top, foot, q) + rampRot * Vector3.up * 0.06f, new Vector3(1.1f, 0.05f, 0.07f), rampRot, W(0.7f));
    }

    static void Campfire(Material flame, Material smoke)
    {
        var c = new Vector3(FireAt.x, H(FireAt.x, FireAt.z), FireAt.z);
        s_Detail.Add(Disc(0.5f, 12, new Color(0.16f, 0.14f, 0.13f)), Matrix4x4.TRS(c + Vector3.up * 0.015f, Quaternion.Euler(-90f, 0f, 0f), Vector3.one), Shade.Up);
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.PI * 0.2f;
            Rock(c + new Vector3(Mathf.Cos(a) * 0.62f, 0.05f, Mathf.Sin(a) * 0.62f), new Vector3(0.16f, 0.12f, 0.14f) * U(0.85f, 1.2f), false, 1);
        }
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f + 0.4f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 a0 = c + dir * 0.36f + Vector3.up * 0.04f, a1 = c + Vector3.up * 0.5f + dir * 0.04f;
            s_Solid.Add(Tube(s => Vector3.Lerp(a0, a1, s), s => 0.055f, 6, 2,
                (s, o) => s < 0.3f ? Color.Lerp(new Color(0.9f, 0.35f, 0.08f), new Color(0.12f, 0.08f, 0.06f), s / 0.3f) : new Color(0.2f, 0.13f, 0.09f), true),
                Matrix4x4.identity, Shade.Flat, 0.08f);
        }
        foreach (float a in new[] { 0.9f, 3.0f, 5.1f })                                // log benches
            Log(c + new Vector3(Mathf.Cos(a) * 1.9f, 0.2f, Mathf.Sin(a) * 1.9f), new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)), 1.7f, 0.21f, false);
        FireFX(c, flame, smoke);
    }

    static void Rocks()
    {
        Vector2 c = XZ(RocksAt);
        Rock(At(c, 0f, 0f, 0.55f), new Vector3(1.5f, 1.25f, 1.3f), true, 2);
        Rock(At(c, 1.3f, 0.9f, 0.45f), new Vector3(1f, 0.95f, 1.1f), true, 2);
        Rock(At(c, -1.2f, 0.6f, 0.4f), new Vector3(0.9f, 0.7f, 0.8f), true, 1);
        Rock(At(c, 0.4f, -1.4f, 0.35f), new Vector3(0.75f, 0.6f, 0.7f), true, 1);
        Rock(At(c, 0.6f, 0.3f, 1.55f), new Vector3(0.7f, 0.55f, 0.65f), true, 1);
        for (int i = 0; i < 6; i++)
        {
            float a = U(0f, Mathf.PI * 2f), r = U(1.9f, 2.8f);
            Rock(At(c, Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.08f), new Vector3(1f, 0.75f, 0.9f) * U(0.2f, 0.4f), true, 1);
        }
        for (int i = 0; i < 12; i++)                                                  // loose stones around the map
        {
            float a = U(0f, Mathf.PI * 2f), r = U(5f, 17f);
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            if (Blocked(x, z, 0.5f)) continue;
            Rock(new Vector3(x, H(x, z) + 0.05f, z), new Vector3(1f, 0.7f, 0.85f) * U(0.15f, 0.45f), true, 1);
        }
    }

    static void PondArea(Material water)
    {
        var g = new Geo();
        g.Add(Disc(3.1f, 28, Color.white), Matrix4x4.TRS(new Vector3(Pond.x, -0.2f, Pond.y), Quaternion.Euler(-90f, 0f, 0f), Vector3.one), Shade.Flat);
        var go = new GameObject("Pond Water");
        go.transform.SetParent(s_Root, false);
        var mesh = g.ToMesh("Pond Water");
        s_Meshes.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = water;
        mr.shadowCastingMode = ShadowCastingMode.Off;

        var lily = new Color(0.2f, 0.45f, 0.15f);
        for (int i = 0; i < 7; i++)
        {
            Vector2 p = Pond + Random.insideUnitCircle * 1.8f;
            s_Detail.Add(Disc(U(0.15f, 0.26f), 10, lily * U(0.85f, 1.15f)),
                Matrix4x4.TRS(new Vector3(p.x, -0.188f, p.y), Quaternion.Euler(-90f, 0f, U(0f, 360f)), Vector3.one), Shade.Flat);
            if (i < 2) s_Detail.Add(Blob(0, new Vector3(0.05f, 0.035f, 0.05f), 0.1f, n => n.y > 0.6f ? new Color(1f, 0.85f, 0.3f) : new Color(0.95f, 0.55f, 0.75f)),
                                    Matrix4x4.Translate(new Vector3(p.x, -0.16f, p.y)), Shade.Flat);
        }
        for (int i = 0; i < 46; i++)                                                  // reeds and cattails on the bank
        {
            float a = U(0f, Mathf.PI * 2f), r = U(2.4f, 3.3f);
            float x = Pond.x + Mathf.Cos(a) * r, z = Pond.y + Mathf.Sin(a) * r;
            if (PathDistance(x, z) < 0.8f) continue;
            var basePos = new Vector3(x, H(x, z), z);
            float h = U(0.5f, 1.05f);
            var tipPos = new Vector3(U(-0.08f, 0.08f), h, U(-0.08f, 0.08f));
            var blade = new Piece();
            int i0 = blade.Add(new Vector3(-0.022f, 0f, 0f), new Color(0.16f, 0.3f, 0.1f));
            int i1 = blade.Add(new Vector3(0.022f, 0f, 0f), new Color(0.16f, 0.3f, 0.1f));
            int i2 = blade.Add(tipPos, new Color(0.4f, 0.52f, 0.2f));
            blade.Tri(i0, i1, i2);
            blade.Tri(i0, i2, i1);
            s_Detail.Add(blade, Matrix4x4.TRS(basePos, Quaternion.Euler(0f, U(0f, 360f), 0f), Vector3.one), Shade.Up);
            if (i % 4 == 0)
            {
                Vector3 t0 = basePos + tipPos * 0.82f, t1 = basePos + tipPos * 0.97f;
                s_Detail.Add(Tube(s => Vector3.Lerp(t0, t1, s), s => 0.024f, 5, 1, (s, o) => new Color(0.36f, 0.22f, 0.12f), true, true), Matrix4x4.identity, Shade.Flat);
            }
        }
        for (int i = 0; i < 8; i++)
        {
            float a = U(0f, Mathf.PI * 2f), r = U(2.5f, 3.2f);
            float x = Pond.x + Mathf.Cos(a) * r, z = Pond.y + Mathf.Sin(a) * r;
            Rock(new Vector3(x, H(x, z) + 0.02f, z), new Vector3(1f, 0.6f, 0.85f) * U(0.18f, 0.35f), false, 1);
        }
    }

    static void Log(Vector3 center, Vector3 axis, float length, float radius, bool moss)
    {
        Vector3 a = center - axis * (length * 0.5f), b = center + axis * (length * 0.5f);
        var bark = new Color(0.36f, 0.25f, 0.16f);
        s_Solid.Add(Tube(s => Vector3.Lerp(a, b, s), s => radius * (1f + 0.05f * Mathf.Sin(s * 19f)), 9, 5, (s, o) =>
        {
            var col = BarkColor(bark, s, o);
            if (moss && o.y > 0.35f && Mathf.PerlinNoise(s * 6f + 3f, o.x * 3f) > 0.45f) col = Color.Lerp(col, new Color(0.28f, 0.44f, 0.16f), 0.75f);
            return col;
        }), Matrix4x4.identity, Shade.Flat, 0.06f);
        var ends = Rings(radius * 0.98f, 9, new Color(0.72f, 0.56f, 0.36f), new Color(0.58f, 0.42f, 0.26f), bark);
        s_Solid.Add(ends, Matrix4x4.TRS(b, Quaternion.LookRotation(axis), Vector3.one), Shade.Flat, 0.03f);
        s_Solid.Add(ends, Matrix4x4.TRS(a, Quaternion.LookRotation(-axis), Vector3.one), Shade.Flat, 0.03f);
        CapsuleCol(a + axis * radius, b - axis * radius, radius);
    }

    static void Stump(Vector2 at, float radius, float height)
    {
        var p = new Vector3(at.x, H(at.x, at.y) - 0.03f, at.y);
        var bark = new Color(0.34f, 0.24f, 0.15f);
        s_Solid.Add(Tube(s => p + Vector3.up * (height * s), s => radius * (1f + 0.45f * Mathf.Exp(-s * 6f)), 10, 3, (s, o) => BarkColor(bark, s, o)),
                    Matrix4x4.identity, Shade.Flat, 0.06f);
        s_Solid.Add(Rings(radius, 10, new Color(0.74f, 0.58f, 0.38f), new Color(0.6f, 0.44f, 0.27f), bark),
                    Matrix4x4.TRS(p + Vector3.up * height, Quaternion.Euler(-90f, 0f, 0f), Vector3.one), Shade.Flat, 0.03f);
        CapsuleCol(p, p + Vector3.up * (height - radius), radius);
        for (int i = 0; i < 3; i++)
        {
            float a = U(0f, Mathf.PI * 2f);
            Mushroom(p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (radius + U(0.1f, 0.3f)), U(0.06f, 0.1f));
        }
    }

    // ================================================================== small stuff
    static void Scatter()
    {
        for (int tries = 0, placed = 0; placed < 950 && tries < 8000; tries++)
        {
            float a = U(0f, Mathf.PI * 2f), r = Mathf.Sqrt(U(0f, 1f)) * 19f;
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            if (Blocked(x, z, 0.25f)) continue;
            Tuft(new Vector3(x, H(x, z), z));
            placed++;
        }
        for (int tries = 0, placed = 0; placed < 170 && tries < 3000; tries++)
        {
            float a = U(0f, Mathf.PI * 2f), r = Mathf.Sqrt(U(0f, 1f)) * 16f;
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            if (Blocked(x, z, 0.3f)) continue;
            Flower(new Vector3(x, H(x, z), z));
            placed++;
        }
        for (int tries = 0, placed = 0; placed < 20 && tries < 2000; tries++)
        {
            float a = U(0f, Mathf.PI * 2f), r = U(6.5f, 17.5f);
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            if (Blocked(x, z, 1f) || Vector2.Distance(new Vector2(x, z), XZ(HouseTree)) < 3.2f) continue;
            Bush(new Vector3(x, H(x, z) - 0.05f, z), U(0.7f, 1.2f));
            placed++;
        }
        foreach (var t in s_Trunks)                                                   // mushrooms at tree feet
        {
            if (XZ(t).magnitude > 18f || s_R.NextDouble() < 0.35) continue;
            float a = U(0f, Mathf.PI * 2f);
            for (int i = 0, n = 2 + s_R.Next(2); i < n; i++)
            {
                var p = t + new Vector3(Mathf.Cos(a + i * 0.4f), 0f, Mathf.Sin(a + i * 0.4f)) * U(0.65f, 1.1f);
                Mushroom(new Vector3(p.x, H(p.x, p.z), p.z), U(0.06f, 0.12f));
            }
        }
    }

    static bool Blocked(float x, float z, float pad)
    {
        var p = new Vector2(x, z);
        if (p.magnitude < 1.2f || PathDistance(x, z) < 0.7f + pad || Vector2.Distance(p, Pond) < 3f + pad) return true;
        if (Mathf.Abs(x) < 1.6f && Mathf.Abs(z - 2.6f) < 0.7f) return true;           // mirror
        if (Vector2.Distance(p, new Vector2(2.4f, 2f)) < 0.9f) return true;          // gorilla
        return Vector2.Distance(p, XZ(FireAt)) < 1.2f + pad;
    }

    static void Tuft(Vector3 pos)
    {
        var p = new Piece();
        var dark = new Color(0.17f, 0.33f, 0.11f);
        var tip = Color.Lerp(new Color(0.42f, 0.6f, 0.22f), new Color(0.58f, 0.6f, 0.28f), U(0f, 0.6f));
        for (int b = 0, blades = 4 + s_R.Next(4); b < blades; b++)
        {
            float a = U(0f, Mathf.PI * 2f), h = U(0.16f, 0.4f), w = U(0.022f, 0.04f);
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var side = new Vector3(-dir.z, 0f, dir.x);
            var o = dir * U(0f, 0.07f);
            int i0 = p.Add(o - side * w, dark), i1 = p.Add(o + side * w, dark), i2 = p.Add(o + Vector3.up * h + dir * U(0.03f, 0.16f), tip);
            p.Tri(i0, i1, i2);
            p.Tri(i0, i2, i1);
        }
        s_Detail.Add(p, Matrix4x4.Translate(pos), Shade.Up);
    }

    static void Flower(Vector3 pos)
    {
        var stem = new Piece();
        var green = new Color(0.22f, 0.42f, 0.14f);
        var top = new Vector3(U(-0.03f, 0.03f), U(0.15f, 0.32f), U(-0.03f, 0.03f));
        int i0 = stem.Add(new Vector3(-0.008f, 0f, 0f), green), i1 = stem.Add(new Vector3(0.008f, 0f, 0f), green), i2 = stem.Add(top, green);
        stem.Tri(i0, i1, i2);
        stem.Tri(i0, i2, i1);
        s_Detail.Add(stem, Matrix4x4.Translate(pos), Shade.Up);
        var petal = Petals[s_R.Next(Petals.Length)];
        float r = U(0.03f, 0.05f);
        s_Detail.Add(Blob(0, new Vector3(r, r * 0.45f, r), 0.1f, n => n.y > 0.6f ? new Color(0.95f, 0.8f, 0.2f) : petal), Matrix4x4.Translate(pos + top), Shade.Flat, 0.05f);
    }

    static void Mushroom(Vector3 pos, float size)
    {
        float h = size * U(0.8f, 1.3f);
        var cream = new Color(0.9f, 0.85f, 0.72f);
        s_Detail.Add(Tube(s => pos + Vector3.up * (h * s), s => size * 0.22f * (1f - 0.25f * s), 6, 1, (s, o) => cream), Matrix4x4.identity, Shade.Flat);
        bool red = s_R.NextDouble() < 0.6;
        var cap = red ? new Color(0.78f, 0.1f, 0.07f) : new Color(0.55f, 0.36f, 0.2f);
        float seed = U(0f, 50f);
        s_Detail.Add(Blob(1, new Vector3(size * 0.6f, size * 0.38f, size * 0.6f), 0.06f,
                          n => n.y < 0.05f ? cream * 0.9f : red && Noise3(n * 4f + Vector3.one * seed) > 0.56f ? Color.white : cap),
                     Matrix4x4.Translate(pos + Vector3.up * h), Shade.Flat, 0.04f);
    }

    static void Bush(Vector3 pos, float size)
    {
        var baseCol = Color.Lerp(new Color(0.14f, 0.33f, 0.12f), new Color(0.28f, 0.48f, 0.16f), U(0f, 1f));
        for (int i = 0, count = 3 + s_R.Next(3); i < count; i++)
        {
            var off = new Vector3(U(-0.5f, 0.5f), U(0.15f, 0.45f), U(-0.5f, 0.5f)) * size;
            float r = size * U(0.4f, 0.62f);
            s_Leaves.Add(Blob(1, new Vector3(r, r * 0.85f, r), 0.22f, nn => LeafColor(baseCol, nn)), Matrix4x4.Translate(pos + off), Shade.Flat, 0.12f);
        }
        if (s_R.NextDouble() < 0.45)
            for (int i = 0; i < 7; i++)
            {
                var d = new Vector3(U(-1f, 1f), U(0.1f, 0.9f), U(-1f, 1f)).normalized;
                s_Detail.Add(Blob(0, Vector3.one * 0.03f, 0f, nn => new Color(0.75f, 0.06f, 0.12f)),
                             Matrix4x4.Translate(pos + Vector3.up * size * 0.35f + d * size * 0.55f), Shade.Flat);
            }
    }

    static void Rock(Vector3 pos, Vector3 size, bool collide, int sub)
    {
        var tint = Color.Lerp(new Color(0.46f, 0.45f, 0.42f), new Color(0.58f, 0.56f, 0.5f), U(0f, 1f));
        float mossy = U(0.3f, 1f);
        var piece = Blob(sub, size, 0.16f, n => RockColor(tint, n, mossy));
        var m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, U(0f, 360f), 0f), Vector3.one);
        s_Solid.Add(piece, m, Shade.Flat, 0.07f);
        if (!collide) return;
        var hull = sub > 1 ? Blob(1, size * 0.95f, 0f, n => Color.white) : piece;     // keep convex hulls small
        var mesh = new Mesh { name = "RockCollider" + s_Meshes.Count };
        mesh.SetVertices(hull.v);
        mesh.SetTriangles(hull.t, 0);
        mesh.RecalculateBounds();
        s_Meshes.Add(mesh);
        var go = new GameObject("Rock Collider");
        go.transform.SetParent(s_Cols, false);
        go.transform.SetPositionAndRotation(pos, m.rotation);
        var mc = go.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = true;
    }

    static Color RockColor(Color tint, Vector3 n, float mossy)
    {
        float k = Noise3(n * 2.3f + new Vector3(4f, 9f, 1f));
        var c = Color.Lerp(tint * 0.75f, tint * 1.15f, (k - 0.3f) * 2.5f);
        if (n.y < -0.3f) c *= 0.75f;
        float moss = Mathf.Clamp01((n.y - 0.35f) * 2.5f) * mossy * Mathf.Clamp01((k - 0.4f) * 5f);
        return Color.Lerp(c, new Color(0.3f, 0.45f, 0.18f), moss);
    }

    // ================================================================== effects + bounds
    static void FireFX(Vector3 c, Material flame, Material smoke)
    {
        var root = new GameObject("Campfire FX").transform;
        root.SetParent(s_Root, false);

        var f = MakePS("Flames", root, c + Vector3.up * 0.06f, flame);
        var fm = f.main;
        fm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
        fm.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
        fm.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.3f);
        fm.startColor = new Color(1f, 0.75f, 0.35f, 0.9f);
        fm.maxParticles = 150;
        var fe = f.emission;
        fe.rateOverTime = 60f;
        var fs = f.shape;
        fs.shapeType = ParticleSystemShapeType.Cone;
        fs.angle = 10f;
        fs.radius = 0.15f;
        var fc = f.colorOverLifetime;
        fc.enabled = true;
        fc.color = Fade(new Color(1f, 0.85f, 0.45f), new Color(1f, 0.45f, 0.1f), new Color(0.5f, 0.08f, 0.02f), 1f);
        var fz = f.sizeOverLifetime;
        fz.enabled = true;
        fz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.25f));

        var em = MakePS("Embers", root, c + Vector3.up * 0.15f, flame);
        var mm = em.main;
        mm.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
        mm.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.3f);
        mm.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.025f);
        mm.startColor = new Color(1f, 0.55f, 0.15f, 1f);
        var me = em.emission;
        me.rateOverTime = 9f;
        var ms = em.shape;
        ms.shapeType = ParticleSystemShapeType.Cone;
        ms.angle = 20f;
        ms.radius = 0.2f;
        var mn = em.noise;
        mn.enabled = true;
        mn.strength = 0.5f;
        mn.frequency = 1.5f;

        var sm = MakePS("Smoke", root, c + Vector3.up * 0.55f, smoke);
        var sMain = sm.main;
        sMain.startLifetime = new ParticleSystem.MinMaxCurve(3f, 4.5f);
        sMain.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
        sMain.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.4f);
        sMain.startColor = new Color(0.45f, 0.45f, 0.45f, 1f);
        var se = sm.emission;
        se.rateOverTime = 5f;
        var ss = sm.shape;
        ss.shapeType = ParticleSystemShapeType.Cone;
        ss.angle = 8f;
        ss.radius = 0.1f;
        var sc = sm.colorOverLifetime;
        sc.enabled = true;
        sc.color = Fade(Color.white, Color.white, Color.white, 0.35f);
        var sz = sm.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(3.5f, AnimationCurve.Linear(0f, 0.3f, 1f, 1f));
        var sn = sm.noise;
        sn.enabled = true;
        sn.strength = 0.15f;

        var light = new GameObject("Campfire Light").AddComponent<Light>();
        light.transform.SetParent(root, false);
        light.transform.position = c + Vector3.up * 0.6f;
        light.type = LightType.Point;
        light.color = new Color(1f, 0.6f, 0.28f);
        light.range = 6f;
        light.intensity = 1.6f;
        light.renderMode = LightRenderMode.ForceVertex;
        light.shadows = LightShadows.None;
        light.gameObject.AddComponent<FireFlicker>();
    }

    static void Pollen(Material mat)
    {
        var po = MakePS("Pollen", s_Root, new Vector3(0f, 1.6f, 1f), mat);
        po.transform.rotation = Quaternion.identity;
        var pm = po.main;
        pm.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
        pm.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
        pm.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.032f);
        pm.startColor = new Color(1f, 0.95f, 0.75f, 0.45f);
        pm.maxParticles = 250;
        var pe = po.emission;
        pe.rateOverTime = 16f;
        var sh = po.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(26f, 3f, 26f);
        var pn = po.noise;
        pn.enabled = true;
        pn.strength = 0.12f;
        pn.frequency = 0.25f;
    }

    static ParticleSystem MakePS(string name, Transform parent, Vector3 pos, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(-90f, 0f, 0f));      // cone points up
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        return ps;
    }

    static Gradient Fade(Color a, Color b, Color c, float alpha)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 0.45f), new GradientColorKey(c, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(alpha, 0.12f), new GradientAlphaKey(alpha * 0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    /// <summary>Invisible wall round the play area (on Ignore Raycast so hands don't grip it and blood ignores it).</summary>
    static void Boundary()
    {
        for (int i = 0; i < 36; i++)
        {
            float a = i * Mathf.PI * 2f / 36f;
            var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            BoxCol(d * (Fence + 0.5f) + Vector3.up * 12f, new Vector3(3.4f, 40f, 1f), Quaternion.LookRotation(d)).layer = IgnoreRaycast;
        }
    }

    // ================================================================== colliders
    static GameObject Col(Vector3 pos, Quaternion rot)
    {
        var go = new GameObject("Collider");
        go.transform.SetParent(s_Cols, false);
        go.transform.SetPositionAndRotation(pos, rot);
        return go;
    }

    static void CapsuleCol(Vector3 a, Vector3 b, float radius)
    {
        var c = Col((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, (b - a).normalized)).AddComponent<CapsuleCollider>();
        c.radius = radius;
        c.height = (b - a).magnitude + radius * 2f;
    }

    static void SphereCol(Vector3 p, float radius) => Col(p, Quaternion.identity).AddComponent<SphereCollider>().radius = radius;

    static GameObject BoxCol(Vector3 center, Vector3 size, Quaternion rot)
    {
        var go = Col(center, rot);
        go.AddComponent<BoxCollider>().size = size;
        return go;
    }

    // ================================================================== geometry
    class Piece
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Color> c = new List<Color>();
        public readonly List<int> t = new List<int>();

        public int Add(Vector3 p, Color col)
        {
            v.Add(p);
            c.Add(col);
            return v.Count - 1;
        }

        public void Tri(int a, int b, int d)
        {
            t.Add(a);
            t.Add(b);
            t.Add(d);
        }

        /// <summary>A quad wound so its front faces `outward`.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 outward, Color col)
        {
            int i = Add(a, col), j = Add(b, col), k = Add(cc, col), l = Add(d, col);
            if (Vector3.Dot(Vector3.Cross(b - a, cc - a), outward) >= 0f) { Tri(i, j, k); Tri(i, k, l); }
            else { Tri(i, k, j); Tri(i, l, k); }
        }
    }

    /// <summary>Accumulates pieces into one big mesh (flat-shaded facets, smooth, or grass-style up normals).</summary>
    class Geo
    {
        readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        readonly List<Color> C = new List<Color>();
        readonly List<int> T = new List<int>();

        public void Add(Piece p, Matrix4x4 m, Shade shade, float jitter = 0f)
        {
            if (shade == Shade.Flat)
            {
                for (int i = 0; i < p.t.Count; i += 3)
                {
                    int i0 = p.t[i], i1 = p.t[i + 1], i2 = p.t[i + 2];
                    Vector3 a = m.MultiplyPoint3x4(p.v[i0]), b = m.MultiplyPoint3x4(p.v[i1]), d = m.MultiplyPoint3x4(p.v[i2]);
                    Vector3 n = Vector3.Cross(b - a, d - a);
                    if (n.sqrMagnitude < 1e-14f) continue;
                    n.Normalize();
                    float k = 1f + jitter * U(-1f, 1f);                                  // faceted colour variation
                    int s = V.Count;
                    V.Add(a); V.Add(b); V.Add(d);
                    N.Add(n); N.Add(n); N.Add(n);
                    C.Add(p.c[i0] * k); C.Add(p.c[i1] * k); C.Add(p.c[i2] * k);
                    T.Add(s); T.Add(s + 1); T.Add(s + 2);
                }
                return;
            }
            var nrm = new Vector3[p.v.Count];
            if (shade == Shade.Smooth)
                for (int i = 0; i < p.t.Count; i += 3)
                {
                    int i0 = p.t[i], i1 = p.t[i + 1], i2 = p.t[i + 2];
                    Vector3 fn = Vector3.Cross(p.v[i1] - p.v[i0], p.v[i2] - p.v[i0]);
                    nrm[i0] += fn;
                    nrm[i1] += fn;
                    nrm[i2] += fn;
                }
            var nm = m.inverse.transpose;
            int s0 = V.Count;
            for (int i = 0; i < p.v.Count; i++)
            {
                V.Add(m.MultiplyPoint3x4(p.v[i]));
                N.Add(shade == Shade.Up ? Vector3.up : nm.MultiplyVector(nrm[i]).normalized);
                C.Add(p.c[i]);
            }
            foreach (int i in p.t) T.Add(s0 + i);
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(V);
            mesh.SetNormals(N);
            bool linear = PlayerSettings.colorSpace == ColorSpace.Linear;
            var cols = new List<Color>(C.Count);
            foreach (var col in C)
            {
                var k = linear ? col.linear : col;
                k.a = 1f;
                cols.Add(k);
            }
            mesh.SetColors(cols);
            mesh.SetTriangles(T, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static GameObject Emit(string name, Geo g, bool shadows)
    {
        var go = new GameObject(name);
        go.transform.SetParent(s_Root, false);
        var mesh = g.ToMesh(name);
        s_Meshes.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = s_Mat;
        mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go;
    }

    /// <summary>A tube along a curve (trunks, branches, logs, stems, cones). color(s along, outward dir).</summary>
    static Piece Tube(System.Func<float, Vector3> curve, System.Func<float, float> radius, int seg, int rings,
                      System.Func<float, Vector3, Color> color, bool capEnd = false, bool capStart = false)
    {
        var p = new Piece();
        Vector3 dir = (curve(1f) - curve(0f)).normalized;
        Vector3 refAxis = Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.forward;
        for (int k = 0; k <= rings; k++)
        {
            float s = k / (float)rings;
            Vector3 c = curve(s);
            Vector3 tan = (curve(Mathf.Min(1f, s + 0.02f)) - curve(Mathf.Max(0f, s - 0.02f))).normalized;
            Vector3 u = Vector3.Cross(tan, refAxis).normalized, w = Vector3.Cross(u, tan);
            float r = radius(s);
            for (int j = 0; j < seg; j++)
            {
                float a = j * Mathf.PI * 2f / seg;
                Vector3 o = Mathf.Cos(a) * u + Mathf.Sin(a) * w;
                p.Add(c + o * r, color(s, o));
            }
        }
        for (int k = 0; k < rings; k++)
            for (int j = 0; j < seg; j++)
            {
                int a = k * seg + j, b = a + seg, c = (k + 1) * seg + (j + 1) % seg, d = k * seg + (j + 1) % seg;
                p.Tri(a, b, c);
                p.Tri(a, c, d);
            }
        if (capEnd)
        {
            int ci = p.Add(curve(1f), color(1f, dir)), last = rings * seg;
            for (int j = 0; j < seg; j++) p.Tri(ci, last + (j + 1) % seg, last + j);
        }
        if (capStart)
        {
            int ci = p.Add(curve(0f), color(0f, -dir));
            for (int j = 0; j < seg; j++) p.Tri(ci, j, (j + 1) % seg);
        }
        return p;
    }

    /// <summary>Lumpy ball from an icosphere. color(unit direction).</summary>
    static Piece Blob(int sub, Vector3 scale, float lumpy, System.Func<Vector3, Color> color)
    {
        Icosphere(sub, out var vs, out var ts);
        float seed = U(0f, 100f);
        var p = new Piece();
        foreach (var n in vs)
        {
            float k = 1f + lumpy * (Noise3(n * 1.6f + new Vector3(seed, seed * 0.7f, seed * 1.3f)) - 0.5f) * 3f;
            p.Add(Vector3.Scale(n * k, scale), color(n));
        }
        p.t.AddRange(ts);
        return p;
    }

    /// <summary>Flat disc facing +Z.</summary>
    static Piece Disc(float radius, int seg, Color col)
    {
        var p = new Piece();
        int c = p.Add(Vector3.zero, col);
        for (int j = 0; j < seg; j++)
        {
            float a = j * Mathf.PI * 2f / seg;
            p.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius, col);
        }
        for (int j = 0; j < seg; j++) p.Tri(c, 1 + j, 1 + (j + 1) % seg);
        return p;
    }

    /// <summary>Cut wood end with growth rings, facing +Z.</summary>
    static Piece Rings(float radius, int seg, Color light, Color dark, Color bark)
    {
        float[] rr = { 0.22f, 0.45f, 0.66f, 0.86f, 1f };
        Color[] cc = { dark, light, dark, light, bark };
        var p = new Piece();
        int center = p.Add(Vector3.zero, light), prev = -1;
        for (int k = 0; k < rr.Length; k++)
        {
            int first = p.v.Count;
            for (int j = 0; j < seg; j++)
            {
                float a = j * Mathf.PI * 2f / seg;
                p.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * radius * rr[k], cc[k]);
            }
            for (int j = 0; j < seg; j++)
            {
                int jn = (j + 1) % seg;
                if (prev < 0) p.Tri(center, first + j, first + jn);
                else
                {
                    p.Tri(prev + j, first + j, first + jn);
                    p.Tri(prev + j, first + jn, prev + jn);
                }
            }
            prev = first;
        }
        return p;
    }

    static Piece Box(Vector3 size, Color col)
    {
        var p = new Piece();
        Vector3 h = size * 0.5f;
        foreach (var f in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
        {
            Vector3 u = Mathf.Abs(f.y) > 0.5f ? Vector3.right : Vector3.up, w = Vector3.Cross(f, u);
            Vector3 c = Vector3.Scale(f, h), du = Vector3.Scale(u, h), dw = Vector3.Scale(w, h);
            p.Quad(c - du - dw, c + du - dw, c + du + dw, c - du + dw, f, col);
        }
        return p;
    }

    static void Plank(Vector3 pos, Vector3 size, Quaternion rot, Color col) =>
        s_Solid.Add(Box(size, col), Matrix4x4.TRS(pos, rot, Vector3.one), Shade.Flat, 0.05f);

    static void Beam(Vector3 a, Vector3 b, float thick, Color col, bool collide)
    {
        Vector3 d = b - a;
        var rot = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.95f ? Vector3.forward : Vector3.up);
        var size = new Vector3(thick, thick, d.magnitude);
        Plank((a + b) * 0.5f, size, rot, col);
        if (collide) BoxCol((a + b) * 0.5f, size, rot);
    }

    static void Icosphere(int sub, out List<Vector3> verts, out List<int> tris)
    {
        float g = (1f + Mathf.Sqrt(5f)) / 2f;
        var vs = new List<Vector3>
        {
            new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0),
            new Vector3(0, -1, g), new Vector3(0, 1, g), new Vector3(0, -1, -g), new Vector3(0, 1, -g),
            new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
        };
        for (int i = 0; i < vs.Count; i++) vs[i] = vs[i].normalized;
        var ts = new List<int> { 0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                                 3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1 };
        for (int s = 0; s < sub; s++)
        {
            var cache = new Dictionary<long, int>();
            var nt = new List<int>(ts.Count * 4);
            for (int i = 0; i < ts.Count; i += 3)
            {
                int a = ts[i], b = ts[i + 1], c = ts[i + 2];
                int ab = Mid(vs, cache, a, b), bc = Mid(vs, cache, b, c), ca = Mid(vs, cache, c, a);
                nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            ts = nt;
        }
        verts = vs;
        tris = ts;
    }

    static int Mid(List<Vector3> vs, Dictionary<long, int> cache, int a, int b)
    {
        long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        if (cache.TryGetValue(key, out int m)) return m;
        vs.Add(((vs[a] + vs[b]) * 0.5f).normalized);
        cache[key] = vs.Count - 1;
        return vs.Count - 1;
    }

    // ================================================================== helpers
    static Material Mat(string name, string shader)
    {
        string path = Dir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find(shader);
        EditorUtility.SetDirty(m);
        return m;
    }

    static void SaveMeshes()
    {
        string path = Dir + "/MapMeshes.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(s_Meshes[0], path);
        for (int i = 1; i < s_Meshes.Count; i++) AssetDatabase.AddObjectToAsset(s_Meshes[i], path);
        AssetDatabase.SaveAssets();
    }

    static Vector3 At(Vector2 c, float dx, float dz, float up) => new Vector3(c.x + dx, H(c.x + dx, c.y + dz) + up, c.y + dz);
    static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
    static float U(float a, float b) => a + (float)s_R.NextDouble() * (b - a);
    static float Noise3(Vector3 q) =>
        (Mathf.PerlinNoise(q.x, q.y) + Mathf.PerlinNoise(q.y + 31.7f, q.z + 3.1f) + Mathf.PerlinNoise(q.z + 17.3f, q.x + 5.1f)) / 3f;

    static float Smooth(float a, float b, float x)
    {
        float t = Mathf.Clamp01((x - a) / (b - a));
        return t * t * (3f - 2f * t);
    }
}
