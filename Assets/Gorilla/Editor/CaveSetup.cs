using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Puts the mine (Assets/Gorilla/Cave, made by Ape_PlayerModel/cave_blender/build_cave.py) into the Big Forest scene,
/// far below the forest: the rock (three-way projected, lightmapped, solid), props, crystals, lava and daylight, the
/// baked lights, light and reflection probes, every ore vein, the hub's crusher, stash chest, shop board and
/// pickaxe table, the plank gates that open with levels, the four pickaxes, and the two doors: the dark mine
/// entrance at the back of the forest's rock cave, and the daylight at the end of the mine's entrance tunnel.
/// </summary>
public static class CaveSetup
{
    const string Dir = "Assets/Gorilla/Cave";
    public static readonly Vector3 Offset = new Vector3(0f, -400f, 0f);
    static readonly string[] OreTypes = { "Coal", "Iron", "Gold", "Crystal", "Ruby", "Diamond", "Fossil", "Bones" };

    [Serializable]
    class MatSpec
    {
        public string name, tex;
        public float[] color, emission;
        public float metal, smooth;
    }

    [Serializable]
    class MatList
    {
        public MatSpec[] items;
    }

    static Dictionary<string, Vector3> s_Marks;
    static Matrix4x4 s_M;          // Blender directions -> Unity
    static Vector3 s_O;            // where Blender's origin landed
    static int s_GrabLayer, s_OreLayer;
    static Font s_Font;
    static Material s_Lit, s_KeyMat, s_ScreenMat, s_Wood, s_Steel, s_Red, s_Bulb, s_Paint, s_Hazard, s_Iron, s_Gold, s_Green, s_Cream, s_Outline, s_Beacon, s_BeaconOn;
    static Material s_Pack, s_Leather, s_LampBody, s_Fabric, s_Fossil;

    public static void Build(Transform env, int grabLayer, int oreLayer)
    {
        if (!File.Exists(Dir + "/Cave.fbx"))
        {
            Debug.LogWarning("[CaveSetup] no mine yet (run build_cave.py)");
            return;
        }
        s_GrabLayer = grabLayer;
        s_OreLayer = oreLayer;
        s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        MoteTexture();
        ImportTextures();
        ImportUiSheet();
        var specs = JsonUtility.FromJson<MatList>(File.ReadAllText(Dir + "/Cave_Materials.json")).items;
        var mats = MakeMaterials(specs);
        if (mats.TryGetValue("M_Basalt", out var basalt))                 // the lava cavern's bridge read as a black hole
        {
            basalt.color = new Color(0.26f, 0.24f, 0.23f);
            EditorUtility.SetDirty(basalt);
        }
        MachineMaterials();

        string path = Dir + "/Cave.fbx";
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.globalScale = 1f;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.generateSecondaryUV = true;
        mi.secondaryUVHardAngle = 70f;
        mi.secondaryUVPackMargin = 4f;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();

        var root = new GameObject("Cave").transform;
        root.SetParent(env, false);
        root.position = Offset;
        var world = root.gameObject.AddComponent<CaveWorld>();
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Mine";
        go.transform.SetParent(root, false);

        s_Marks = new Dictionary<string, Vector3>();
        var protos = new Dictionary<string, (Mesh, Material[])>();
        var dead = new List<GameObject>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            if (t == go.transform) continue;
            string n = t.name;
            var r = t.GetComponent<MeshRenderer>();
            if (!r)
            {
                if (t.childCount == 0) s_Marks[n] = t.position;
                continue;
            }
            var mesh = t.GetComponent<MeshFilter>().sharedMesh;
            if (n.StartsWith("P_"))
            {
                protos[n] = (mesh, r.sharedMaterials);
                dead.Add(t.gameObject);
                continue;
            }
            var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic;
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags);
            if (n.StartsWith("S_Rock"))
            {
                t.gameObject.AddComponent<MeshCollider>();
                r.shadowCastingMode = ShadowCastingMode.TwoSided;          // a closed shell: no sun gets in
                Scale(r, 0.3f);
            }
            else if (n.StartsWith("S_Props"))
            {
                t.gameObject.AddComponent<MeshCollider>();
                Scale(r, 0.6f);
            }
            else if (n.StartsWith("S_Crystal") || n.StartsWith("X_"))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                Scale(r, 0.3f);
            }
            else if (n.StartsWith("W_Lava"))
            {
                t.gameObject.AddComponent<MeshCollider>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                Scale(r, 0.2f);
            }
        }
        foreach (var d in dead) Object.DestroyImmediate(d);
        s_O = Mark("CAL_O");
        s_M = Matrix4x4.identity;
        s_M.SetColumn(0, Mark("CAL_X") - s_O);
        s_M.SetColumn(1, Mark("CAL_Y") - s_O);
        s_M.SetColumn(2, Mark("CAL_Z") - s_O);
        Debug.Log("[CaveSetup] markers " + s_Marks.Count + ", prototypes " + protos.Count);

        string json = File.ReadAllText(Dir + "/Cave_Layout.json");
        Lights(root, ParseRows(json, "lights"));
        if (s_Marks.ContainsKey("BRIDGE"))
            foreach (float side in new[] { -2.2f, 2.2f })
            {
                var glow = new GameObject("Bridge Glow").AddComponent<Light>();
                glow.transform.SetParent(root, false);
                glow.transform.position = Mark("BRIDGE") + Vector3.up * 2.4f + Vector3.right * side;
                glow.type = LightType.Point;
                glow.color = new Color(1f, 0.5f, 0.2f);
                glow.range = 7f;
                glow.intensity = 1.3f;
                glow.lightmapBakeType = LightmapBakeType.Baked;
                glow.shadows = LightShadows.None;
            }
        var nodes = Ores(root, ParseRows(json, "ores"), protos);
        var pathNodes = ParseRows(json, "nodes");
        FillLights(root, pathNodes);
        Probes(root, pathNodes);
        Gates(root, ParseRows(json, "gates"));
        var rack = Hub(root);
        MonsterLab(root, pathNodes);
        Dressing(root, pathNodes);
        Doors(env, root);

        world.nodes = nodes.ToArray();
        world.chunkMesh = protos.TryGetValue("P_OreStub", out var stub) ? stub.Item1 : null;
        world.chipMaterial = mats.TryGetValue("M_OreRock", out var chip) ? chip : null;
        world.oreMaterials = ItemMaterials();
        world.pickaxeModels = rack.pickaxes;
        world.backpackModel = BuildBackpack();
        world.lampModel = BuildLamp();
        world.oreLayer = s_OreLayer;
        world.arrive = MarkerTransform(root, "Arrive Point", Mark("ARRIVE"), Mark("ARRIVE_LOOK"));
        var roots = new List<GameObject>();
        foreach (Transform child in env)
            if (child != root) roots.Add(child.gameObject);
        world.forestRoots = roots.ToArray();
        Debug.Log("[CaveSetup] mine built: " + nodes.Count + " veins");
    }

    static Vector3 Mark(string n) => s_Marks.TryGetValue(n, out var v) ? v : Offset;
    static Vector3 B2U(float x, float y, float z) => s_O + (Vector3)(s_M * new Vector4(x, y, z, 0f));
    static Vector3 Dir3(float x, float y, float z) => ((Vector3)(s_M * new Vector4(x, y, z, 0f))).normalized;

    static void Scale(Renderer r, float s)
    {
        var so = new SerializedObject(r);
        so.FindProperty("m_ScaleInLightmap").floatValue = s;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Transform MarkerTransform(Transform parent, string name, Vector3 at, Vector3 look)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, true);
        Vector3 f = look - at;
        f.y = 0f;
        t.SetPositionAndRotation(at, Quaternion.LookRotation(f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward, Vector3.up));
        return t;
    }

    // ------------------------------------------------------------------ light
    static void Lights(Transform root, List<float[]> rows)
    {
        var holder = new GameObject("Mine Lights").transform;
        holder.SetParent(root, false);
        foreach (var r in rows)
        {
            int kind = (int)r[0];
            var l = new GameObject(new[] { "Lantern", "Crystal Glow", "Lava Glow", "Fungus Glow", "Daylight" }[Mathf.Clamp(kind, 0, 4)]).AddComponent<Light>();
            l.transform.SetParent(holder, false);
            l.transform.position = B2U(r[1], r[2], r[3]);
            l.type = LightType.Point;
            l.color = new Color(r[4], r[5], r[6]);
            l.range = r[7];
            l.intensity = r[8];
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.shadows = kind == 1 ? LightShadows.Soft : LightShadows.None;   // a lantern's own glass mustn't block it
            if (kind == 0) { l.transform.position += Vector3.down * 0.3f; l.intensity *= 1.3f; l.range *= 1.15f; }
            if (kind == 1) { l.intensity *= 1.5f; l.range *= 1.35f; }
        }
        Debug.Log("[CaveSetup] lights " + rows.Count);
    }

    /// <summary>A very dim light along the paths so the rock never goes completely black (you still want a lamp).</summary>
    static void FillLights(Transform root, List<float[]> pathNodes)
    {
        var holder = new GameObject("Mine Fill").transform;
        holder.SetParent(root, false);
        for (int i = 0; i < pathNodes.Count; i++)
        {
            var n = pathNodes[i];
            if ((int)n[3] != 3 && i % 2 != 0) continue;                    // the deep gets one at every point
            var l = new GameObject("Fill").AddComponent<Light>();
            l.transform.SetParent(holder, false);
            l.transform.position = B2U(n[0], n[1], n[2]) + Vector3.up * 2.2f;
            l.type = LightType.Point;
            int area = (int)n[3];
            l.color = area == 1 ? new Color(0.45f, 0.6f, 0.85f) : area == 2 ? new Color(0.8f, 0.4f, 0.2f) : area == 3 ? new Color(0.4f, 0.65f, 0.6f) : new Color(0.7f, 0.58f, 0.45f);
            l.range = area == 3 ? 14f : 10f;
            l.intensity = area == 3 ? 1.6f : 0.6f;
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.shadows = LightShadows.None;
        }
    }

    static void Probes(Transform root, List<float[]> pathNodes)
    {
        var pts = new List<Vector3>();
        foreach (var n in pathNodes)
        {
            Vector3 p = B2U(n[0], n[1], n[2]);
            pts.Add(p + Vector3.up * 0.8f);
            pts.Add(p + Vector3.up * 2.6f);
            foreach (var d in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
                pts.Add(p + d * 1.8f + Vector3.up * 1.5f);
        }
        var lpg = new GameObject("Mine Light Probes").AddComponent<LightProbeGroup>();
        lpg.transform.SetParent(root, false);
        for (int i = 0; i < pts.Count; i++) pts[i] = lpg.transform.InverseTransformPoint(pts[i]);   // probe positions are local
        lpg.probePositions = pts.ToArray();
        // reflections: one big probe round the whole mine (so nothing reflects the sky), sharper ones in the caverns
        var all = new GameObject("Mine Reflections").AddComponent<ReflectionProbe>();
        all.transform.SetParent(root, false);
        all.transform.position = B2U(28f, -28f, -12f);
        all.size = new Vector3(200f, 80f, 220f);
        Probe(all, 64, 0);
        foreach (var (name, x, y, z, sx, sy, sz) in new[] { ("Hub", 0f, 0f, 2f, 32f, 14f, 26f), ("Crystal", 60f, 46f, 0f, 42f, 22f, 34f),
                                                             ("Lava", 30f, -72f, -8f, 48f, 24f, 34f), ("Deep", 86f, -98f, -16f, 48f, 30f, 42f) })
        {
            var rp = new GameObject("Reflections " + name).AddComponent<ReflectionProbe>();
            rp.transform.SetParent(root, false);
            rp.transform.position = B2U(x, y, z);
            rp.size = new Vector3(sx, sy, sz);
            Probe(rp, 128, 1);
        }
    }

    static void Probe(ReflectionProbe rp, int res, int importance)
    {
        rp.mode = ReflectionProbeMode.Baked;
        rp.resolution = res;
        rp.hdr = false;
        rp.importance = importance;
        rp.boxProjection = importance > 0;
    }

    // ------------------------------------------------------------------ ore veins
    static List<OreNode> Ores(Transform root, List<float[]> rows, Dictionary<string, (Mesh mesh, Material[] mats)> protos)
    {
        var holder = new GameObject("Ore Veins").transform;
        holder.SetParent(root, false);
        var list = new List<OreNode>();
        protos.TryGetValue("P_OreStub", out var stub);
        Vector3 stubOut = protos.TryGetValue("P_Ore_Coal", out var coalProto) ? OutOf(coalProto.mesh, coalProto.mats) : Vector3.right;
        var rng = new System.Random(9);
        foreach (var r in rows)
        {
            int type = (int)r[0];
            if (!protos.TryGetValue("P_Ore_" + OreTypes[type], out var proto)) continue;
            Vector3 n = Dir3(r[4], r[5], r[6]);
            Vector3 p = B2U(r[1], r[2], r[3]) - n * 0.1f;
            Vector3 outLocal = OutOf(proto.mesh, proto.mats);
            var go = new GameObject("Ore " + list.Count + " " + OreTypes[type]);
            go.transform.SetParent(holder, false);
            go.transform.SetPositionAndRotation(p, Quaternion.AngleAxis((float)rng.NextDouble() * 360f, n) * Quaternion.FromToRotation(outLocal, n));
            go.AddComponent<MeshFilter>().sharedMesh = proto.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = proto.mats;
            mr.lightProbeUsage = LightProbeUsage.BlendProbes;
            var solid = go.AddComponent<MeshCollider>();
            solid.sharedMesh = proto.mesh;
            solid.convex = true;
            var det = new GameObject("Reach") { layer = s_OreLayer };
            det.transform.SetParent(go.transform, false);
            var sc = det.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.5f;
            sc.center = outLocal * 0.15f;
            GameObject stubGo = null;
            if (stub.mesh)
            {
                stubGo = new GameObject("Mined Out");
                stubGo.transform.SetParent(go.transform, false);
                stubGo.AddComponent<MeshFilter>().sharedMesh = stub.mesh;
                var sr = stubGo.AddComponent<MeshRenderer>();
                sr.sharedMaterials = stub.mats;
                sr.lightProbeUsage = LightProbeUsage.BlendProbes;
                stubGo.SetActive(false);
            }
            var node = go.AddComponent<OreNode>();
            node.outLocal = outLocal;
            node.ore = (Ore)type;
            node.full = mr;
            node.stub = stubGo;
            node.solid = solid;
            node.detect = sc;
            list.Add(node);
        }
        return list;
    }

    /// <summary>Which way a vein's ore points in its mesh: from the middle of its rock to the middle of its ore.</summary>
    static Vector3 OutOf(Mesh mesh, Material[] mats)
    {
        if (!mesh || mesh.subMeshCount < 2) return Vector3.right;
        var v = mesh.vertices;
        Vector3 rock = Vector3.zero, ore = Vector3.zero;
        int nr = 0, no = 0;
        for (int sm = 0; sm < mesh.subMeshCount; sm++)
        {
            bool isRock = sm < mats.Length && mats[sm] && mats[sm].name.Contains("OreRock");
            foreach (int i in mesh.GetIndices(sm))
            {
                if (isRock) { rock += v[i]; nr++; }
                else { ore += v[i]; no++; }
            }
        }
        if (nr == 0 || no == 0) return Vector3.right;
        Vector3 d = ore / no - rock / nr;
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.right;
    }

    // ------------------------------------------------------------------ gates
    static void Gates(Transform root, List<float[]> rows)
    {
        foreach (var r in rows)
        {
            int level = (int)r[0];
            Vector3 p = B2U(r[1], r[2], r[3]);
            Vector3 f = Dir3(r[4], r[5], 0f);
            float w = r[7], h = r[8];
            var g = new GameObject("Gate (level " + level + ")").transform;
            g.SetParent(root, true);
            g.SetPositionAndRotation(p, Quaternion.LookRotation(f, Vector3.up));
            var vis = new List<Renderer>();
            for (int k = 0; k < 6; k++)
            {
                var plank = Box(g, s_Wood, new Vector3(0f, 0.35f + k * h * 0.15f, 0f), new Vector3(w * 1.1f, 0.22f, 0.07f), Quaternion.Euler(0f, 0f, (k % 2 == 0 ? 1 : -1) * 4f));
                vis.Add(plank.GetComponent<Renderer>());
                Object.DestroyImmediate(plank.GetComponent<Collider>());
            }
            foreach (float x in new[] { -w * 0.42f, w * 0.42f })
            {
                var post = Box(g, s_Wood, new Vector3(x, h * 0.5f, -0.08f), new Vector3(0.2f, h, 0.2f), Quaternion.identity);
                vis.Add(post.GetComponent<Renderer>());
                Object.DestroyImmediate(post.GetComponent<Collider>());
            }
            var sign = Box(g, s_Red, new Vector3(0f, h * 0.48f, -0.12f), new Vector3(1.4f, 0.55f, 0.04f), Quaternion.identity);
            vis.Add(sign.GetComponent<Renderer>());
            Object.DestroyImmediate(sign.GetComponent<Collider>());
            var signs = new List<GameObject>();
            foreach (float side in new[] { -1f, 1f })                       // readable from both sides
                signs.Add(Sign(g, "LOCKED", "BUY LEVEL " + level + " IN THE SHOP", level, null, new Vector2(1280f, 470f),
                               new Vector3(0f, h * 0.48f, -0.12f + side * 0.025f), Quaternion.Euler(0f, side < 0 ? 0f : 180f, 0f)).gameObject);
            var block = new GameObject("Blocker").AddComponent<BoxCollider>();
            block.transform.SetParent(g, false);
            block.center = new Vector3(0f, h * 0.5f, 0f);
            block.size = new Vector3(w * 1.3f, h * 1.2f, 0.5f);
            var gate = g.gameObject.AddComponent<CaveGate>();
            gate.level = level;
            gate.blockers = new Collider[] { block };
            gate.visuals = vis.ToArray();
            gate.signs = signs.ToArray();
        }
    }

    // ------------------------------------------------------------------ the hub's machines
    static PickaxeRack Hub(Transform root)
    {
        Physics.SyncTransforms();                                          // so the machines can find the floor
        var crusher = BuildCrusher(root);
        var stash = BuildStash(root);
        var rack = BuildBench(root);
        var shop = BuildShop(root);
        shop.rack = rack;
        return rack;
    }

    // ------------------------------------------------------------------ the monster lab
    // Against a wall of the hub: the four monsters you can buy stand life-size on plinths under spotlights, and a
    // touch board in front shows each one (turning on its card) with BUY (mine level 5), WEAR and a free TRY.
    static void MonsterLab(Transform root, List<float[]> nodes)
    {
        if (nodes.Count < 9) return;
        Vector3 hub = B2U(nodes[0][0], nodes[0][1], nodes[0][2]);
        if (Physics.Raycast(hub + Vector3.up * 2f, Vector3.down, out var hubFloor, 6f)) hub = hubFloor.point;
        var tunnels = new List<Vector3>();
        foreach (int i in new[] { 1, 2, 3, 8 })
        {
            Vector3 d = B2U(nodes[i][0], nodes[i][1], nodes[i][2]) - hub;
            d.y = 0f;
            tunnels.Add(d.normalized);
        }
        var keep = new List<Vector3>();
        foreach (var m in new[] { "CRUSHER", "STASH", "SHOP", "RACK", "ARRIVE", "EXIT" }) if (s_Marks.ContainsKey(m)) keep.Add(Mark(m));
        Physics.SyncTransforms();
        float best = float.MaxValue;
        Vector3 bestAt = Vector3.zero, bestFace = Vector3.forward;
        for (int ai = 0; ai < 72; ai++)
        {
            float a = ai / 72f * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            bool tunnel = false;
            foreach (var tu in tunnels) if (Vector3.Angle(tu, dir) < 30f) tunnel = true;
            if (tunnel) continue;
            if (!Physics.Raycast(hub + Vector3.up * 1.5f, dir, out var wall, 18f, ~0, QueryTriggerInteraction.Ignore)) continue;
            for (float back = 1.4f; back <= 2.6f; back += 0.4f)
            {
                Vector3 probe = wall.point - dir * back;
                probe.y = hub.y + 1.6f;
                if (!Physics.Raycast(probe, Vector3.down, out var floor, 4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                Vector3 c = floor.point;
                if (Mathf.Abs(c.y - hub.y) > 0.8f) continue;
                bool near = false;
                foreach (var k in keep) if (new Vector2(k.x - c.x, k.z - c.z).sqrMagnitude < 5.2f * 5.2f) near = true;
                if (near) continue;
                var rot = Quaternion.LookRotation(dir);                    // +Z to the wall: you stand on its -Z side, by the hub
                if (Physics.CheckBox(c + rot * new Vector3(0f, 1.45f, 0.0f), new Vector3(2.35f, 1.2f, 1.25f), rot, ~0, QueryTriggerInteraction.Ignore)) continue;
                bool flat = true;
                foreach (float x in new[] { -2.2f, -1.1f, 1.1f, 2.2f })
                    foreach (float z in new[] { 0.6f, -1.0f })
                    {
                        Vector3 q = c + rot * new Vector3(x, 0f, z);
                        if (!Physics.Raycast(q + Vector3.up * 1.5f, Vector3.down, out var h2, 3f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(h2.point.y - c.y) > 0.3f) flat = false;
                    }
                if (!flat) continue;
                float score = new Vector2(c.x - hub.x, c.z - hub.z).magnitude + back * 0.5f;
                if (score < best)
                {
                    best = score;
                    bestAt = c;
                    bestFace = -dir;
                }
            }
        }
        if (best == float.MaxValue)
        {
            Debug.LogWarning("[CaveSetup] no room for the monster lab");
            return;
        }
        s_Marks["LAB"] = bestAt;
        s_Marks["LAB_F"] = bestAt + bestFace;
        var t = new GameObject("Monster Lab").transform;
        t.SetParent(root, true);
        t.SetPositionAndRotation(bestAt, Quaternion.LookRotation(-bestFace));    // like the shop: you stand on its -Z side
        Debug.Log("[CaveSetup] monster lab at " + bestAt + " facing " + bestFace);
        // the back wall: dark boards in an iron frame, the sign on top
        Part(t, s_Wood, new Vector3(0f, 1.55f, 0.95f), new Vector3(5.0f, 3.1f, 0.08f)).AddComponent<BoxCollider>();
        foreach (float x in new[] { -2.5f, 2.5f }) Part(t, s_Iron, new Vector3(x, 1.6f, 0.9f), new Vector3(0.14f, 3.2f, 0.14f));
        Part(t, s_Iron, new Vector3(0f, 3.12f, 0.9f), new Vector3(5.1f, 0.12f, 0.14f));
        Part(t, s_Red, new Vector3(0f, 2.82f, 0.88f), new Vector3(3.2f, 0.5f, 0.05f));
        Sign(t, "MONSTER LAB", "", 0, null, new Vector2(3000f, 460f), new Vector3(0f, 2.82f, 0.852f), Quaternion.identity, false, new Color(1f, 0.45f, 0.35f));
        // plinths and statues
        var stat = new GameObject[MonsterKinds.Count];
        for (int k = 0; k < MonsterKinds.Count; k++) stat[k] = MonsterSetup.Statue(k);
        float[] xs = { -1.7f, -0.57f, 0.57f, 1.7f };
        for (int k = 1; k < MonsterKinds.Count; k++)
        {
            float x = xs[k - 1];
            var plinth = Prim(PrimitiveType.Cylinder, t, s_Iron, new Vector3(x, 0.32f, 0.4f), new Vector3(0.8f, 0.32f, 0.8f), Quaternion.identity);
            plinth.name = "Plinth " + MonsterKinds.Names[k];
            Part(t, s_Paint, new Vector3(x, 0.655f, 0.4f), new Vector3(0.62f, 0.03f, 0.62f));
            var statue = stat[k];
            if (statue)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(statue);
                go.transform.SetParent(t, false);
                go.transform.localPosition = new Vector3(x, 0.67f, 0.42f);       // up high: seen over the board
                go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);        // statues face +Z: turn them to you
                go.transform.localScale = Vector3.one * 0.85f;
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            Sign(t, MonsterKinds.Names[k], MonsterKinds.Weapons[k], 0, null, new Vector2(900f, 260f), new Vector3(x, 0.4f, -0.0f),
                 Quaternion.identity, true, new Color(1f, 0.82f, 0.55f));
            var spot = new GameObject("Statue Light " + MonsterKinds.Names[k]).AddComponent<Light>();
            spot.transform.SetParent(t, false);
            spot.transform.localPosition = new Vector3(x, 2.95f, -0.35f);
            spot.transform.localRotation = Quaternion.LookRotation(new Vector3(0f, -1.3f, 0.55f));
            spot.type = LightType.Spot;
            spot.spotAngle = 52f;
            spot.range = 4f;
            spot.intensity = 2.2f;
            spot.color = new Color(1f, 0.86f, 0.7f);
            spot.shadows = LightShadows.None;
            spot.lightmapBakeType = LightmapBakeType.Mixed;
        }
        // the touch board, leaning back on a stand in front of the statues
        var lab = t.gameObject.AddComponent<MonsterLab>();
        Quaternion slope = Quaternion.Euler(54f, 0f, 0f);                    // low and tipped back: the statues show over it
        Vector3 at = new Vector3(0f, 1.0f, -1.0f);
        Part(t, s_Iron, at + slope * new Vector3(0f, 0f, 0.026f), new Vector3(1.64f, 0.66f, 0.04f), slope);
        Part(t, s_Wood, new Vector3(0f, 0.45f, -0.84f), new Vector3(1.5f, 0.9f, 0.3f)).AddComponent<BoxCollider>();
        lab.uiAnchor = UiAnchor(t, "Monster Board", at - slope * new Vector3(0f, 0f, 0.003f), slope);
        lab.uiSize = new Vector2(1560f, 600f);
        lab.statues = stat;
    }

    // ------------------------------------------------------------------ crusher
    // After old stamp mills and roll crushers: a riveted red body on iron legs, a hazard-striped funnel with two
    // spiked rollers inside, a big spoked flywheel on the side that spins while it works, a chute pouring out the
    // front, an amber beacon on top, and a control post with a screen and a big red mushroom button.
    static CaveCrusher BuildCrusher(Transform root)
    {
        var t = Station(root, "Crusher", "CRUSHER");
        var solid = t.gameObject.AddComponent<BoxCollider>();
        solid.center = new Vector3(0.1f, 1.0f, 0.25f);
        solid.size = new Vector3(1.9f, 2.0f, 1.3f);
        foreach (var (x, z) in new[] { (-0.62f, -0.2f), (0.62f, -0.2f), (-0.62f, 0.7f), (0.62f, 0.7f) })
            Part(t, s_Iron, new Vector3(x, 0.32f, z), new Vector3(0.16f, 0.64f, 0.16f));
        Part(t, s_Paint, new Vector3(0f, 0.95f, 0.25f), new Vector3(1.42f, 0.7f, 1.06f));
        Part(t, s_Hazard, new Vector3(0f, 1.32f, 0.25f), new Vector3(1.46f, 0.08f, 1.1f));
        Part(t, s_Iron, new Vector3(0f, 0.6f, 0.25f), new Vector3(1.5f, 0.06f, 1.14f));
        for (int k = 0; k < 4; k++)                                        // the funnel: four plates leaning outward
        {
            Quaternion yaw = Quaternion.Euler(0f, k * 90f, 0f);
            float half = k % 2 == 0 ? 0.53f : 0.71f;
            Vector3 pc = new Vector3(0f, 1.62f, 0.25f) + yaw * new Vector3(0f, 0f, -half - 0.12f);
            Part(t, s_Paint, pc, new Vector3(k % 2 == 0 ? 1.5f : 1.14f, 0.62f, 0.05f), yaw * Quaternion.Euler(-28f, 0f, 0f));
            Part(t, s_Hazard, pc + yaw * new Vector3(0f, 0.28f, -0.15f), new Vector3(k % 2 == 0 ? 1.84f : 1.46f, 0.08f, 0.08f), yaw * Quaternion.Euler(-28f, 0f, 0f));
        }
        var rollers = new Transform[2];
        for (int k = 0; k < 2; k++)
        {
            var roll = new GameObject("Roller").transform;
            roll.SetParent(t, false);
            roll.localPosition = new Vector3(0f, 1.36f, 0.06f + k * 0.38f);
            roll.localRotation = Quaternion.Euler(0f, 0f, 90f);
            Cyl(roll, s_Iron, Vector3.zero, 0.15f, 1.15f, Quaternion.identity);
            for (int j = 0; j < 8; j++)
                for (int r = -2; r <= 2; r++)
                    Part(roll, s_Steel, Quaternion.Euler(0f, j * 45f + r * 12f, 0f) * new Vector3(0.16f, r * 0.2f, 0f), new Vector3(0.09f, 0.06f, 0.05f), Quaternion.Euler(0f, j * 45f + r * 12f, 0f));
            rollers[k] = roll;
        }
        var wheel = Wheel(t, s_Iron, new Vector3(0.86f, 0.98f, 0.25f), 0.62f, 0.07f, 6, Quaternion.Euler(0f, 0f, 90f));
        Cyl(t, s_Iron, new Vector3(0.78f, 0.98f, 0.25f), 0.07f, 0.3f, Quaternion.Euler(0f, 0f, 90f));       // the axle
        Part(t, s_Iron, new Vector3(0.78f, 0.6f, 0.25f), new Vector3(0.12f, 0.75f, 0.14f));                  // its bearing post
        var chute = Part(t, s_Iron, new Vector3(0f, 0.55f, -0.52f), new Vector3(0.5f, 0.06f, 0.55f), Quaternion.Euler(-25f, 0f, 0f));
        foreach (float x in new[] { -0.25f, 0.25f })
            Part(t, s_Iron, new Vector3(x, 0.6f, -0.52f), new Vector3(0.04f, 0.14f, 0.55f), Quaternion.Euler(-25f, 0f, 0f));
        Part(t, s_Iron, new Vector3(0f, 1.05f, -0.285f), new Vector3(0.9f, 0.22f, 0.02f));
        Sign(t, "ORE CRUSHER", "", 0, null, new Vector2(840f, 190f), new Vector3(0f, 1.05f, -0.297f), Quaternion.identity);
        // the beacon on top of the funnel frame
        Part(t, s_Iron, new Vector3(-0.72f, 2.0f, 0.95f), new Vector3(0.06f, 0.6f, 0.06f));
        Cyl(t, s_Iron, new Vector3(-0.72f, 2.32f, 0.95f), 0.08f, 0.05f, Quaternion.identity);
        var beacon = Prim(PrimitiveType.Sphere, t, s_Beacon, new Vector3(-0.72f, 2.4f, 0.95f), new Vector3(0.15f, 0.17f, 0.15f), Quaternion.identity);
        Object.DestroyImmediate(beacon.GetComponent<Collider>());
        // control post: a tilted touch screen in a red housing, and under it the big red button in a yellow guard ring
        var post = new GameObject("Control Post").transform;
        post.SetParent(t, false);
        post.localPosition = new Vector3(-1.2f, 0f, -0.35f);
        post.localRotation = Quaternion.Euler(0f, 18f, 0f);
        Part(post, s_Iron, new Vector3(0f, 0.55f, 0.06f), new Vector3(0.14f, 1.1f, 0.14f));
        Part(post, s_Iron, new Vector3(0f, 0.03f, 0.04f), new Vector3(0.45f, 0.06f, 0.45f));
        Quaternion tilt = Quaternion.Euler(24f, 0f, 0f);                    // leaning back, so it faces up at you
        Vector3 screenAt = new Vector3(0f, 1.36f, 0.05f);
        Part(post, s_Paint, screenAt + tilt * new Vector3(0f, 0f, 0.035f), new Vector3(0.72f, 0.52f, 0.07f), tilt);
        var c = t.gameObject.AddComponent<CaveCrusher>();
        c.uiAnchor = UiAnchor(post, "Crusher Screen", screenAt - tilt * new Vector3(0f, 0f, 0.004f), tilt);
        c.uiSize = new Vector2(640f, 440f);
        Part(post, s_Paint, new Vector3(0f, 0.98f, -0.01f), new Vector3(0.34f, 0.3f, 0.1f));                 // the button's box
        Cyl(post, s_Hazard, new Vector3(0f, 0.99f, -0.07f), 0.13f, 0.04f, Quaternion.Euler(-90f, 0f, 0f));
        var btn = Key(post, c, "CRUSH", "", new Vector3(0f, 0.99f, -0.1f), new Vector3(0.18f, 0.18f, 0.08f), s_Red);
        btn.GetComponent<MeshFilter>().sharedMesh = SphereMesh();
        btn.transform.localScale = new Vector3(0.18f, 0.18f, 0.1f);
        Sign(post, "CRUSH", "", 0, null, new Vector2(300f, 66f), new Vector3(0f, 0.82f, -0.064f), Quaternion.identity, true);
        c.hopper = new GameObject("Hopper").transform;
        c.hopper.SetParent(t, false);
        c.hopper.localPosition = new Vector3(0f, 1.5f, 0.25f);
        c.rollers = rollers;
        c.spout = chute.transform;
        c.flywheel = wheel;
        c.beacon = beacon.GetComponent<Renderer>();
        c.beaconOn = s_BeaconOn;
        return c;
    }

    // ------------------------------------------------------------------ stash
    // An iron-bound sea chest: planked sides, a domed lid, dark iron bands and corner caps, a big lock plate and
    // rope handles, with a board on the wall behind it for the buttons.
    static CaveStash BuildStash(Transform root)
    {
        var t = Station(root, "Stash", "STASH");
        var body = Part(t, s_Wood, new Vector3(0f, 0.38f, 0.3f), new Vector3(1.3f, 0.76f, 0.8f));
        body.AddComponent<BoxCollider>();
        var lid = new GameObject("Lid").transform;
        lid.SetParent(t, false);
        lid.localPosition = new Vector3(0f, 0.76f, 0.7f);
        for (int k = 0; k < 5; k++)                                         // the dome: five slats round a curve
        {
            float a = Mathf.Lerp(-70f, 70f, k / 4f) * Mathf.Deg2Rad;
            Vector3 p = new Vector3(0f, Mathf.Cos(a) * 0.32f - 0.32f + 0.1f, -0.4f + Mathf.Sin(a) * 0.36f);
            Part(lid, s_Wood, p + Vector3.up * 0.1f, new Vector3(1.32f, 0.06f, 0.2f), Quaternion.Euler(Mathf.Rad2Deg * a, 0f, 0f));
        }
        Part(lid, s_Wood, new Vector3(-0.66f, 0.12f, -0.4f), new Vector3(0.04f, 0.26f, 0.8f));
        Part(lid, s_Wood, new Vector3(0.66f, 0.12f, -0.4f), new Vector3(0.04f, 0.26f, 0.8f));
        foreach (float x in new[] { -0.48f, 0f, 0.48f })
        {
            Part(t, s_Iron, new Vector3(x, 0.4f, 0.3f), new Vector3(0.09f, 0.79f, 0.83f));
            for (int k = 0; k < 5; k++)
            {
                float a = Mathf.Lerp(-70f, 70f, k / 4f) * Mathf.Deg2Rad;
                Vector3 p = new Vector3(x, Mathf.Cos(a) * 0.32f - 0.32f + 0.21f, -0.4f + Mathf.Sin(a) * 0.37f);
                Part(lid, s_Iron, p, new Vector3(0.1f, 0.03f, 0.21f), Quaternion.Euler(Mathf.Rad2Deg * a, 0f, 0f));
            }
        }
        foreach (var (x, z) in new[] { (-0.64f, -0.09f), (0.64f, -0.09f), (-0.64f, 0.69f), (0.64f, 0.69f) })
        {
            Part(t, s_Iron, new Vector3(x, 0.06f, z), new Vector3(0.1f, 0.12f, 0.1f));
            Part(t, s_Iron, new Vector3(x, 0.7f, z), new Vector3(0.1f, 0.12f, 0.1f));
        }
        Part(t, s_Iron, new Vector3(0f, 0.6f, -0.11f), new Vector3(0.2f, 0.26f, 0.03f));                  // the lock plate
        Part(t, s_Gold, new Vector3(0f, 0.6f, -0.13f), new Vector3(0.05f, 0.08f, 0.01f));
        foreach (float x in new[] { -0.67f, 0.67f })
            Part(t, s_Iron, new Vector3(x, 0.5f, 0.3f), new Vector3(0.04f, 0.06f, 0.3f));
        Sign(t, "STASH", "", 0, null, new Vector2(560f, 150f), new Vector3(0f, 0.28f, -0.124f), Quaternion.identity, true);
        // the board behind it, at the left: a screen and the buttons
        var board = new GameObject("Stash Board").transform;
        board.SetParent(t, false);
        board.localPosition = new Vector3(-1.25f, 0f, 0.15f);
        board.localRotation = Quaternion.Euler(0f, 16f, 0f);
        foreach (float x in new[] { -0.58f, 0.58f }) Part(board, s_Wood, new Vector3(x, 0.85f, 0.04f), new Vector3(0.09f, 1.7f, 0.09f));
        Part(board, s_Wood, new Vector3(0f, 1.18f, 0.06f), new Vector3(1.12f, 0.92f, 0.05f));
        var s = t.gameObject.AddComponent<CaveStash>();
        s.lid = lid;
        s.uiAnchor = UiAnchor(board, "Stash Screen", new Vector3(0f, 1.24f, 0.03f), Quaternion.identity);
        s.uiSize = new Vector2(1000f, 744f);
        return s;
    }

    // ------------------------------------------------------------------ pickaxe bench
    // A sturdy workbench with a pegboard behind it: each pickaxe has its outline painted on the board and a
    // nameplate saying whether you own it; the ones you own lie on the bench in front of their outline.
    static PickaxeRack BuildBench(Transform root)
    {
        var t = Station(root, "Pickaxe Bench", "RACK");
        var top = Part(t, s_Wood, new Vector3(0f, 0.82f, 0.2f), new Vector3(2.3f, 0.09f, 0.75f));
        top.AddComponent<BoxCollider>();
        foreach (var (x, z) in new[] { (-1.05f, -0.1f), (1.05f, -0.1f), (-1.05f, 0.5f), (1.05f, 0.5f) })
            Part(t, s_Wood, new Vector3(x, 0.4f, z), new Vector3(0.1f, 0.8f, 0.1f));
        Part(t, s_Wood, new Vector3(0f, 0.25f, 0.2f), new Vector3(2.2f, 0.05f, 0.65f));                    // shelf
        Part(t, s_Wood, new Vector3(0f, 1.55f, 0.6f), new Vector3(2.3f, 1.35f, 0.05f));                    // pegboard
        Part(t, s_Iron, new Vector3(0f, 2.25f, 0.58f), new Vector3(2.35f, 0.07f, 0.08f));
        Sign(t, "YOUR PICKAXES", "", 0, null, new Vector2(1100f, 160f), new Vector3(0f, 2.08f, 0.571f), Quaternion.identity);
        var rack = t.gameObject.AddComponent<PickaxeRack>();
        rack.pickaxes = BuildPickaxes();
        rack.slots = new Transform[4];
        rack.plateAnchors = new Transform[4];
        string[] names = { "STONE", "IRON", "GOLD", "DIAMOND" };
        for (int i = 0; i < 4; i++)
        {
            float x = -0.84f + i * 0.56f;
            // the painted outline: a pale shadow of a pickaxe on the board
            Part(t, s_Outline, new Vector3(x, 1.45f, 0.574f), new Vector3(0.05f, 0.72f, 0.004f));
            Part(t, s_Outline, new Vector3(x, 1.8f, 0.574f), new Vector3(0.46f, 0.06f, 0.004f), Quaternion.Euler(0f, 0f, 8f));
            Part(t, s_Iron, new Vector3(x - 0.1f, 1.62f, 0.54f), new Vector3(0.025f, 0.025f, 0.08f));         // two pegs
            Part(t, s_Iron, new Vector3(x + 0.1f, 1.62f, 0.54f), new Vector3(0.025f, 0.025f, 0.08f));
            rack.plateAnchors[i] = UiAnchor(t, "Plate " + names[i], new Vector3(x, 1.0f, 0.571f), Quaternion.identity);
            var slot = new GameObject("Slot " + (i + 1)).transform;
            slot.SetParent(t, false);
            slot.localPosition = new Vector3(x, 0.92f, 0.12f);
            slot.localRotation = Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(0f, 90f, 0f);
            rack.slots[i] = slot;
        }
        // a grindstone at the end of the bench
        Cyl(t, s_Steel, new Vector3(1.32f, 1.02f, 0.2f), 0.22f, 0.07f, Quaternion.Euler(0f, 0f, 90f));
        Part(t, s_Wood, new Vector3(1.32f, 0.86f, 0.2f), new Vector3(0.16f, 0.1f, 0.4f));
        return rack;
    }

    // ------------------------------------------------------------------ shop
    // A little wooden booth: a planked counter with a slanted touch screen on it (the four things for sale, each with
    // the real item turning on its card), lanterns on iron brackets either side, a striped awning with the sign on top,
    // and on the back board the level board: what each level opens and the ore you'll find there.
    static CaveShop BuildShop(Transform root)
    {
        var t = Station(root, "Shop", "SHOP");
        var counter = Part(t, s_Wood, new Vector3(0f, 0.5f, 0.15f), new Vector3(1.9f, 1.0f, 0.55f));
        counter.AddComponent<BoxCollider>();
        Part(t, s_Iron, new Vector3(0f, 1.02f, 0.15f), new Vector3(1.96f, 0.05f, 0.6f));
        foreach (float x in new[] { -0.92f, 0.92f })
        {
            Part(t, s_Wood, new Vector3(x, 1.3f, 0.75f), new Vector3(0.12f, 2.6f, 0.12f));
            Part(t, s_Iron, new Vector3(x * 1.08f, 2.0f, 0.62f), new Vector3(0.24f, 0.03f, 0.03f));        // lantern bracket
            Part(t, s_Iron, new Vector3(x * 1.17f, 1.88f, 0.62f), new Vector3(0.16f, 0.03f, 0.16f));
            var glass = Prim(PrimitiveType.Cylinder, t, s_Bulb, new Vector3(x * 1.17f, 1.76f, 0.62f), new Vector3(0.12f, 0.1f, 0.12f), Quaternion.identity);
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            Part(t, s_Iron, new Vector3(x * 1.17f, 1.64f, 0.62f), new Vector3(0.16f, 0.03f, 0.16f));
            var l = new GameObject("Shop Lantern").AddComponent<Light>();
            l.transform.SetParent(t, false);
            l.transform.localPosition = new Vector3(x * 1.17f, 1.7f, 0.45f);
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.4f);
            l.range = 4.5f;
            l.intensity = 1.6f;
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.shadows = LightShadows.None;
        }
        Part(t, s_Wood, new Vector3(0f, 1.78f, 0.78f), new Vector3(1.75f, 0.92f, 0.05f));                    // back board
        for (int k = 0; k < 4; k++)                                                                         // the awning
            Part(t, k % 2 == 0 ? s_Red : s_Cream, new Vector3(-0.72f + k * 0.48f, 2.62f, 0.45f), new Vector3(0.48f, 0.04f, 0.9f), Quaternion.Euler(-14f, 0f, 0f));
        Part(t, s_Wood, new Vector3(0f, 2.95f, 0.75f), new Vector3(1.6f, 0.4f, 0.06f));
        Sign(t, "MINE SHOP", "", 0, null, new Vector2(1500f, 360f), new Vector3(0f, 2.95f, 0.717f), Quaternion.identity, false, new Color(1f, 0.84f, 0.42f));
        var sh = t.gameObject.AddComponent<CaveShop>();
        // the touch screen, leaning back on the counter so it faces up at you, in an iron frame on a wooden stand
        Quaternion slope = Quaternion.Euler(48f, 0f, 0f);
        Vector3 at = new Vector3(0f, 1.25f, 0.11f);
        Part(t, s_Iron, at + slope * new Vector3(0f, 0f, 0.024f), new Vector3(1.38f, 0.6f, 0.04f), slope);
        Part(t, s_Wood, new Vector3(0f, 1.22f, 0.33f), new Vector3(1.3f, 0.36f, 0.06f));                     // what holds it up
        sh.uiAnchor = UiAnchor(t, "Shop Screen", at - slope * new Vector3(0f, 0f, 0.003f), slope);
        sh.uiSize = new Vector2(1300f, 550f);
        sh.boardAnchor = UiAnchor(t, "Level Board", new Vector3(0f, 1.82f, 0.752f), Quaternion.identity);
        sh.boardSize = new Vector2(1560f, 520f);
        return sh;
    }

    static GameObject Part(Transform parent, Material m, Vector3 pos, Vector3 size) => Part(parent, m, pos, size, Quaternion.identity);

    static GameObject Part(Transform parent, Material m, Vector3 pos, Vector3 size, Quaternion rot)
    {
        var go = Box(parent, m, pos, size, rot);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    static GameObject Cyl(Transform parent, Material m, Vector3 pos, float radius, float height, Quaternion rot)
    {
        var go = Prim(PrimitiveType.Cylinder, parent, m, pos, new Vector3(radius * 2f, height * 0.5f, radius * 2f), rot);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    /// <summary>A spoked iron wheel (rim made of short segments, spokes, a hub); its axis is its local up.</summary>
    static Transform Wheel(Transform parent, Material m, Vector3 center, float radius, float thick, int spokes, Quaternion rot)
    {
        var w = new GameObject("Flywheel").transform;
        w.SetParent(parent, false);
        w.localPosition = center;
        w.localRotation = rot;
        const int Segs = 16;
        float seg = 2f * Mathf.PI * radius / Segs * 1.08f;
        for (int k = 0; k < Segs; k++)
        {
            float a = k * 360f / Segs;
            Part(w, m, Quaternion.Euler(0f, a, 0f) * new Vector3(radius, 0f, 0f), new Vector3(thick * 1.6f, thick * 1.4f, seg), Quaternion.Euler(0f, a, 0f));
        }
        for (int k = 0; k < spokes; k++)
        {
            float a = k * 360f / spokes;
            Part(w, m, Quaternion.Euler(0f, a, 0f) * new Vector3(radius * 0.5f, 0f, 0f), new Vector3(radius, thick * 0.7f, thick), Quaternion.Euler(0f, a, 0f));
        }
        Cyl(w, m, Vector3.zero, radius * 0.18f, thick * 2.2f, Quaternion.identity);
        return w;
    }

    static Mesh s_Sphere;

    static Mesh SphereMesh()
    {
        if (s_Sphere) return s_Sphere;
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        s_Sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(tmp);
        return s_Sphere;
    }

    static Transform Station(Transform root, string name, string mark)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, true);
        Vector3 at = Mark(mark), face = Mark(mark + "_F") - at;
        face.y = 0f;
        // stand on the floor right under the marker
        if (Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var hit, 6f)) at = hit.point;
        t.SetPositionAndRotation(at, Quaternion.LookRotation(face.sqrMagnitude > 1e-4f ? -face.normalized : Vector3.forward, Vector3.up));
        // a work lamp hanging over it, lighting the machine and whoever uses it
        var lampPos = at - t.forward * 0.9f + Vector3.up * 2.7f;
        var l = new GameObject(name + " Lamp").AddComponent<Light>();
        l.transform.SetParent(t, true);
        l.transform.position = lampPos;
        l.type = LightType.Point;
        l.color = new Color(1f, 0.78f, 0.5f);
        l.range = 7.5f;
        l.intensity = 2.2f;
        l.lightmapBakeType = LightmapBakeType.Baked;
        l.shadows = LightShadows.None;
        var cord = Box(t, s_Steel, t.InverseTransformPoint(lampPos + Vector3.up * 0.6f), new Vector3(0.02f, 1.2f, 0.02f), Quaternion.identity);
        Object.DestroyImmediate(cord.GetComponent<Collider>());
        var shade = Prim(PrimitiveType.Cylinder, t, s_Steel, t.InverseTransformPoint(lampPos + Vector3.up * 0.05f), new Vector3(0.36f, 0.06f, 0.36f), Quaternion.identity);
        Object.DestroyImmediate(shade.GetComponent<Collider>());
        var bulb = Prim(PrimitiveType.Sphere, t, s_Bulb, t.InverseTransformPoint(lampPos - Vector3.up * 0.04f), Vector3.one * 0.14f, Quaternion.identity);
        Object.DestroyImmediate(bulb.GetComponent<Collider>());
        return t;
    }

    /// <summary>Where a UI screen goes: its middle, facing like the machine (its back, -Z, toward the player).</summary>
    static Transform UiAnchor(Transform parent, string name, Vector3 pos, Quaternion rot)
    {
        var a = new GameObject(name).transform;
        a.SetParent(parent, false);
        a.localPosition = pos;
        a.localRotation = rot;
        return a;
    }

    /// <summary>Painted words on a board (built as UI when the game starts): a title, a second line, a level badge, ore.</summary>
    static MineSign Sign(Transform parent, string title, string sub, int level, Ore[] ores, Vector2 sizeMm, Vector3 pos, Quaternion rot,
                         bool panel = false, Color? color = null)
    {
        var go = new GameObject("Sign " + title);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        var sign = go.AddComponent<MineSign>();
        sign.title = title;
        sign.subtitle = sub ?? "";
        sign.level = level;
        sign.ores = ores ?? new Ore[0];
        sign.size = sizeMm;
        sign.panel = panel;
        if (color.HasValue) sign.color = color.Value;
        return sign;
    }

    static GameObject Key(Transform parent, CavePanel panel, string id, string label, Vector3 pos, Vector3 size, Material m)
    {
        var key = Box(parent, m, pos, size, Quaternion.identity);
        key.name = "Button " + id;
        key.GetComponent<BoxCollider>().isTrigger = true;
        var ck = key.AddComponent<CaveKey>();
        ck.key = id;
        ck.panel = panel;
        ck.litMaterial = s_Lit;
        if (label.Length > 0)
        {
            var t = Label(parent, label, Color.white, size.x * 0.8f, size.y * 0.6f);
            t.transform.localPosition = pos + new Vector3(0f, 0f, -size.z * 0.5f - 0.004f);
        }
        return key;
    }

    static TextMesh Label(Transform parent, string text, Color color, float width, float height)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMesh>();
        t.font = s_Font;
        t.fontSize = 48;
        t.characterSize = 0.1f;
        t.anchor = TextAnchor.MiddleCenter;
        t.alignment = TextAlignment.Center;
        t.color = color;
        t.text = text;
        go.GetComponent<MeshRenderer>().sharedMaterial = s_Font.material;
        go.AddComponent<FitText>().size = new Vector2(width, height);
        return t;
    }

    static GameObject Box(Transform parent, Material m, Vector3 pos, Vector3 size, Quaternion rot) => Prim(PrimitiveType.Cube, parent, m, pos, size, rot);

    static GameObject Prim(PrimitiveType type, Transform parent, Material m, Vector3 pos, Vector3 scale, Quaternion rot)
    {
        var go = GameObject.CreatePrimitive(type);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    // ------------------------------------------------------------------ pickaxes
    static GameObject[] BuildPickaxes()
    {
        var res = new GameObject[4];
        var names = new[] { "Stone", "Iron", "Gold", "Diamond" };
        var heads = new[] { new Color(0.5f, 0.48f, 0.45f), new Color(0.74f, 0.75f, 0.78f), new Color(1f, 0.78f, 0.3f), new Color(0.55f, 0.95f, 1f) };
        var handle = new List<Vector2> { new Vector2(-0.004f, 0f), new Vector2(0f, 0.021f), new Vector2(0.008f, 0.026f), new Vector2(0.03f, 0.026f),
                                         new Vector2(0.045f, 0.021f), new Vector2(0.1f, 0.0195f), new Vector2(0.4f, 0.0185f), new Vector2(0.7f, 0.0175f),
                                         new Vector2(0.79f, 0.017f), new Vector2(0.795f, 0f) };
        var grip = new List<Vector2> { new Vector2(0.05f, 0f), new Vector2(0.05f, 0.0222f) };
        for (int k = 0; k <= 20; k++) grip.Add(new Vector2(0.05f + k * 0.01f, 0.0222f + (k % 2) * 0.0014f));   // the wrapped strip's ridges
        grip.Add(new Vector2(0.25f, 0.0222f));
        grip.Add(new Vector2(0.25f, 0f));
        var handleMesh = SaveMesh(ItemMeshes.Lathe("Item_Handle", handle, 14), "Handle");
        var gripMesh = SaveMesh(ItemMeshes.Lathe("Item_Grip", grip, 14), "Grip");
        var headMesh = SaveMesh(ItemMeshes.PickHead(0.62f, 0.056f, 0.042f, 0.085f), "PickHead");
        var eyeMesh = SaveMesh(ItemMeshes.RoundedBox("Item_PickEye", new Vector3(0.072f, 0.088f, 0.062f), 0.014f, 3), "PickEye");
        for (int i = 0; i < 4; i++)
        {
            var root = new GameObject("Pickaxe " + names[i]) { layer = s_GrabLayer };
            var headMat = Mat("Pick_" + names[i], "Standard");
            headMat.color = heads[i];
            headMat.SetTexture("_MainTex", i == 0 ? Tex("CaveRock") : null);
            headMat.SetFloat("_Metallic", i == 0 ? 0.05f : 0.85f);
            headMat.SetFloat("_Glossiness", i == 0 ? 0.2f : 0.72f);
            if (i == 3)
            {
                headMat.EnableKeyword("_EMISSION");
                headMat.SetColor("_EmissionColor", new Color(0.1f, 0.4f, 0.5f));
            }
            EditorUtility.SetDirty(headMat);
            Piece(root.transform, handleMesh, s_Wood, Vector3.zero, Quaternion.identity);
            Piece(root.transform, gripMesh, s_Leather, Vector3.zero, Quaternion.identity);
            Piece(root.transform, headMesh, headMat, new Vector3(0f, 0.74f, 0f), Quaternion.identity);
            Piece(root.transform, eyeMesh, i == 0 ? s_Iron : headMat, new Vector3(0f, 0.748f, 0f), Quaternion.identity);
            var shaft = root.AddComponent<CapsuleCollider>();                // simple shapes for the hands and the rock
            shaft.direction = 1;
            shaft.radius = 0.024f;
            shaft.height = 0.8f;
            shaft.center = new Vector3(0f, 0.39f, 0f);
            var head = root.AddComponent<BoxCollider>();
            head.center = new Vector3(0f, 0.71f, 0f);
            head.size = new Vector3(0.62f, 0.08f, 0.05f);
            var tip = new GameObject("Tip").transform;
            tip.SetParent(root.transform, false);
            tip.localPosition = new Vector3(0.3f, 0.665f, 0f);
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1.2f + i * 0.1f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var tool = root.AddComponent<MiningTool>();
            tool.tier = i + 1;
            tool.tip = tip;
            tool.tipReach = 0.17f;
            res[i] = PrefabUtility.SaveAsPrefabAsset(root, Dir + "/Pickaxe_" + names[i] + ".prefab");
            Object.DestroyImmediate(root);
        }
        return res;
    }

    // ------------------------------------------------------------------ the backpack and the head lamp (shown on the screens)
    // A canvas rucksack with a leather flap, a front pocket, two strapped buckles, a carry loop and shoulder straps.
    // Its front faces -Z, the way the screens show it.
    static GameObject BuildBackpack()
    {
        var root = new GameObject("Item Backpack");
        var body = SaveMesh(ItemMeshes.RoundedBox("Item_PackBody", new Vector3(0.3f, 0.36f, 0.17f), 0.06f, 5), "PackBody");
        var flap = SaveMesh(ItemMeshes.RoundedBox("Item_PackFlap", new Vector3(0.312f, 0.14f, 0.182f), 0.045f, 4), "PackFlap");
        var pocket = SaveMesh(ItemMeshes.RoundedBox("Item_PackPocket", new Vector3(0.22f, 0.13f, 0.06f), 0.026f, 3), "PackPocket");
        var strap = SaveMesh(ItemMeshes.RoundedBox("Item_PackStrap", new Vector3(0.032f, 0.17f, 0.012f), 0.005f, 2), "PackStrap");
        var buckle = SaveMesh(ItemMeshes.RoundedBox("Item_PackBuckle", new Vector3(0.044f, 0.032f, 0.014f), 0.006f, 2), "PackBuckle");
        var shoulder = SaveMesh(ItemMeshes.RoundedBox("Item_PackShoulder", new Vector3(0.05f, 0.32f, 0.022f), 0.01f, 2), "PackShoulder");
        var arc = new List<Vector3>();
        for (int k = 0; k <= 12; k++)
        {
            float a = k / 12f * Mathf.PI;
            arc.Add(new Vector3(Mathf.Cos(a) * 0.05f, Mathf.Sin(a) * 0.045f, 0f));
        }
        var loop = SaveMesh(ItemMeshes.Tube("Item_PackLoop", arc, 0.007f, 0.012f, Vector3.forward, false, 8), "PackLoop");
        Piece(root.transform, body, s_Pack, new Vector3(0f, 0.18f, 0f), Quaternion.identity);
        Piece(root.transform, flap, s_Leather, new Vector3(0f, 0.32f, -0.004f), Quaternion.Euler(-4f, 0f, 0f));
        Piece(root.transform, pocket, s_Pack, new Vector3(0f, 0.11f, -0.095f), Quaternion.identity);
        foreach (float x in new[] { -0.075f, 0.075f })
        {
            Piece(root.transform, strap, s_Leather, new Vector3(x, 0.235f, -0.098f), Quaternion.Euler(-6f, 0f, 0f));
            Piece(root.transform, buckle, s_Gold, new Vector3(x, 0.17f, -0.104f), Quaternion.identity);
            Piece(root.transform, shoulder, s_Leather, new Vector3(x * 1.1f, 0.19f, 0.094f), Quaternion.Euler(4f, 0f, 0f));
        }
        Piece(root.transform, loop, s_Leather, new Vector3(0f, 0.388f, 0.02f), Quaternion.identity);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Dir + "/Item_Backpack.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // A miner's head lamp: an elastic band round the head with a strap over the top, and at the front a yellow lamp
    // with a glowing lens. Its lens faces -Z, the way the screens show it.
    static GameObject BuildLamp()
    {
        var root = new GameObject("Item Head Lamp");
        var ring = new List<Vector3>();
        for (int k = 0; k < 36; k++)
        {
            float a = k / 36f * Mathf.PI * 2f;
            ring.Add(new Vector3(Mathf.Cos(a) * 0.095f, 0f, Mathf.Sin(a) * 0.11f));
        }
        var band = SaveMesh(ItemMeshes.Tube("Item_LampBand", ring, 0.004f, 0.012f, Vector3.up, true, 8), "LampBand");
        var over = new List<Vector3>();
        for (int k = 0; k <= 16; k++)
        {
            float a = k / 16f * Mathf.PI;
            over.Add(new Vector3(Mathf.Cos(a) * 0.095f, Mathf.Sin(a) * 0.085f, 0f));
        }
        var top = SaveMesh(ItemMeshes.Tube("Item_LampStrap", over, 0.004f, 0.01f, Vector3.forward, false, 8), "LampStrap");
        var housing = SaveMesh(ItemMeshes.Lathe("Item_LampHousing", new List<Vector2>
        {
            new Vector2(0f, 0f), new Vector2(0f, 0.024f), new Vector2(0.006f, 0.03f), new Vector2(0.03f, 0.032f), new Vector2(0.032f, 0.037f),
            new Vector2(0.041f, 0.037f), new Vector2(0.041f, 0.031f), new Vector2(0.036f, 0.031f), new Vector2(0.036f, 0f),
        }, 20), "LampHousing");
        var lens = SaveMesh(ItemMeshes.Lathe("Item_LampLens", new List<Vector2>
        {
            new Vector2(0f, 0f), new Vector2(0f, 0.031f), new Vector2(0.003f, 0.029f), new Vector2(0.006f, 0.018f), new Vector2(0.007f, 0f),
        }, 20), "LampLens");
        var clip = SaveMesh(ItemMeshes.RoundedBox("Item_LampClip", new Vector3(0.05f, 0.042f, 0.014f), 0.006f, 2), "LampClip");
        Piece(root.transform, band, s_Fabric, Vector3.zero, Quaternion.identity);
        Piece(root.transform, top, s_Fabric, Vector3.zero, Quaternion.identity);
        Quaternion forward = Quaternion.Euler(-90f, 0f, 0f);                 // the lathe's up becomes the lamp's front (-Z)
        Piece(root.transform, clip, s_Iron, new Vector3(0f, 0f, -0.112f), Quaternion.identity);
        Piece(root.transform, housing, s_LampBody, new Vector3(0f, 0f, -0.116f), forward);
        Piece(root.transform, lens, s_Bulb, new Vector3(0f, 0f, -0.116f - 0.034f), forward);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Dir + "/Item_HeadLamp.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>
    /// The materials of the ore pieces you pick up (and see turning on the screens). The veins in the walls glow so you
    /// can find them in the dark; the pieces glow only a little, so their facets and shine show: glossy black coal,
    /// rusty iron, shiny gold, cyan crystal, deep red ruby, icy diamond, a stone fossil and old bone.
    /// </summary>
    static Material[] ItemMaterials()
    {
        var specs = new (string name, Color color, float metal, float smooth, Color glow, string tex)[]
        {
            ("Item_Coal", new Color(0.07f, 0.07f, 0.08f), 0.25f, 0.8f, Color.black, null),
            ("Item_Iron", new Color(0.66f, 0.36f, 0.22f), 0.35f, 0.38f, new Color(0.03f, 0.012f, 0.005f), "CaveRock"),
            ("Item_Gold", new Color(1f, 0.78f, 0.28f), 0.55f, 0.72f, new Color(0.24f, 0.15f, 0.02f), null),      // not fully metal: it'd mirror the dark cave and go black
            ("Item_Crystal", new Color(0.25f, 0.75f, 1f), 0.1f, 0.92f, new Color(0.06f, 0.3f, 0.5f), null),
            ("Item_Ruby", new Color(0.85f, 0.06f, 0.12f), 0.2f, 0.95f, new Color(0.14f, 0.005f, 0.02f), null),
            ("Item_Diamond", new Color(0.78f, 0.9f, 1f), 0.3f, 0.97f, new Color(0.16f, 0.26f, 0.34f), null),     // icy even under warm lamps
            ("", Color.white, 0f, 0f, Color.black, null),
            ("Item_Bone", new Color(0.9f, 0.86f, 0.74f), 0f, 0.3f, new Color(0.04f, 0.035f, 0.03f), null),
        };
        var res = new Material[8];
        for (int i = 0; i < 8; i++)
        {
            if (specs[i].name.Length == 0) { res[i] = s_Fossil; continue; }
            var m = Mat(specs[i].name, "Standard");
            m.color = specs[i].color;
            m.SetTexture("_MainTex", Tex(specs[i].tex));
            m.SetFloat("_Metallic", specs[i].metal);
            m.SetFloat("_Glossiness", specs[i].smooth);
            if (specs[i].glow.maxColorComponent > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", specs[i].glow);
            }
            else m.DisableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            res[i] = m;
        }
        return res;
    }

    static GameObject Piece(Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion rot)
    {
        var go = new GameObject(mesh.name.Replace("Item_", ""));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    /// <summary>Keeps a made-in-code mesh as an asset (so prefabs can use it), reusing the old asset if there is one.</summary>
    static Mesh SaveMesh(Mesh mesh, string name)
    {
        string dir = Dir + "/Items";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Dir, "Items");
        string path = dir + "/" + name + ".asset";
        var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (old)
        {
            EditorUtility.CopySerialized(mesh, old);
            Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(old);
            return old;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // ------------------------------------------------------------------ signs, crates, embers, dust
    // Signposts at the hub's tunnel mouths (where each tunnel goes, the level it needs and real pieces of the ore
    // you'll find there), crates and barrels round the hub's walls, embers rising off the lava, dust drifting in the
    // lamp light, sparkles in the crystal caves and spores in the deep.
    static void Dressing(Transform root, List<float[]> nodes)
    {
        if (nodes.Count < 9) return;
        Vector3 N(int i) => B2U(nodes[i][0], nodes[i][1], nodes[i][2]);
        Vector3 hub = N(0);
        var signs = new (int to, string title, string sub, int level, Ore[] ores)[]
        {
            (1, "NORTH MINE", "COAL, IRON AND OLD BONES", 0, new[] { Ore.Coal, Ore.Iron, Ore.Bones }),
            (2, "CRYSTAL CAVES", "CRYSTAL AND GOLD", 2, new[] { Ore.Crystal, Ore.Gold }),
            (3, "LAVA DEPTHS", "AND PAST THEM, THE DEEP (LEVEL 4)", 3, new[] { Ore.Ruby, Ore.Gold, Ore.Diamond }),
            (8, "WAY OUT", "BACK TO THE FOREST", 0, new Ore[0]),
        };
        foreach (var sg in signs)
        {
            Vector3 dir = N(sg.to) - hub;
            dir.y = 0f;
            dir.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 at = hub + dir * 8.5f + side * 2.2f;
            bool found = false;
            foreach (float along in new[] { 8.5f, 7f, 10f })
            {
                foreach (float off in new[] { 2.2f, -2.2f, 3.2f, -3.2f })
                {
                    Vector3 c = hub + dir * along + side * off;
                    bool clear = true;
                    foreach (var m in new[] { "CRUSHER", "STASH", "SHOP", "RACK", "LAB" })
                    {
                        if (!s_Marks.ContainsKey(m)) continue;
                        Vector3 q = Mark(m);
                        if (new Vector2(q.x - c.x, q.z - c.z).sqrMagnitude < 4.2f * 4.2f) clear = false;
                    }
                    if (!clear || !Physics.Raycast(c + Vector3.up * 3f, Vector3.down, out var h2, 8f)) continue;
                    at = h2.point;
                    found = true;
                    break;
                }
                if (found) break;
            }
            if (!found && Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 8f)) at = hit.point;
            var post = new GameObject("Signpost " + sg.title).transform;
            post.SetParent(root, true);
            post.SetPositionAndRotation(at, Quaternion.LookRotation(dir, Vector3.up));     // read from the hub side
            Box(post, s_Wood, new Vector3(0f, 1.0f, 0f), new Vector3(0.12f, 2.0f, 0.12f), Quaternion.identity);
            float tilt = UnityEngine.Random.Range(-2.5f, 2.5f);
            Part(post, s_Wood, new Vector3(0f, 1.75f, -0.08f), new Vector3(1.55f, 0.56f, 0.05f), Quaternion.Euler(0f, 0f, tilt));
            Part(post, s_Iron, new Vector3(0f, 2.03f, -0.08f), new Vector3(1.57f, 0.03f, 0.06f), Quaternion.Euler(0f, 0f, tilt));
            Sign(post, sg.title, sg.sub, sg.level, sg.ores, new Vector2(1460f, 500f), new Vector3(0f, 1.75f, -0.109f), Quaternion.Euler(0f, 0f, tilt));
        }
        // crates and barrels along the hub's walls (clear of the machines and the tunnel mouths)
        var rng = new System.Random(17);
        var avoid = new List<Vector3>();
        foreach (var m in new[] { "CRUSHER", "STASH", "SHOP", "RACK", "LAB" }) if (s_Marks.ContainsKey(m)) avoid.Add(Mark(m));
        if (s_Marks.ContainsKey("LAB")) foreach (float x in new[] { -2.2f, 2.2f }) avoid.Add(Mark("LAB") + Quaternion.LookRotation(Mark("LAB_F") - Mark("LAB")) * new Vector3(x, 0f, 0f));
        foreach (int i in new[] { 1, 2, 3, 8 }) { Vector3 d = N(i) - hub; d.y = 0f; avoid.Add(hub + d.normalized * 11f); avoid.Add(hub + d.normalized * 8.5f); }
        int placed = 0;
        for (int k = 0; k < 120 && placed < 12; k++)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            Vector3 at = hub + new Vector3(Mathf.Cos(a) * 10.5f, 0f, Mathf.Sin(a) * 8.5f);
            if (avoid.Exists(q => (new Vector3(q.x, at.y, q.z) - at).sqrMagnitude < 9f)) continue;
            if (!Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 8f)) continue;
            at = hit.point;
            avoid.Add(at);
            placed++;
            var prop = new GameObject(k % 3 == 0 ? "Barrel" : "Crate").transform;
            prop.SetParent(root, true);
            prop.SetPositionAndRotation(at, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            if (k % 3 == 0)
            {
                Prim(PrimitiveType.Cylinder, prop, s_Wood, new Vector3(0f, 0.45f, 0f), new Vector3(0.6f, 0.45f, 0.6f), Quaternion.identity);
                foreach (float y in new[] { 0.15f, 0.75f }) Cyl(prop, s_Iron, new Vector3(0f, y, 0f), 0.31f, 0.04f, Quaternion.identity);
            }
            else
            {
                float sz = 0.55f + (float)rng.NextDouble() * 0.3f;
                Box(prop, s_Wood, new Vector3(0f, sz * 0.5f, 0f), Vector3.one * sz, Quaternion.identity);
                foreach (float y in new[] { 0.04f, sz - 0.04f })
                    Part(prop, s_Iron, new Vector3(0f, y, 0f), new Vector3(sz + 0.02f, 0.05f, sz + 0.02f));
                if (rng.NextDouble() < 0.5)                                     // a smaller one stacked on top
                    Box(prop, s_Wood, new Vector3(0.05f, sz + sz * 0.35f, 0.04f), Vector3.one * sz * 0.7f, Quaternion.Euler(0f, 20f, 0f));
            }
            foreach (var r in prop.GetComponentsInChildren<Renderer>())
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
        }
        var add = Mat("Mine_Glow", "Legacy Shaders/Particles/Additive");
        add.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/T_Mote.png"));
        add.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        EditorUtility.SetDirty(add);
        Motes(root, "Lava Embers", N(6) + Vector3.up * 0.5f, new Vector3(30f, 2f, 18f), 90, 0.02f, 0.05f, new Color(1f, 0.5f, 0.12f, 1f), 0.5f, 4f, add, 0.4f);
        Motes(root, "Hub Dust", hub + Vector3.up * 2.5f, new Vector3(22f, 4f, 18f), 120, 0.012f, 0.03f, new Color(1f, 0.85f, 0.6f, 0.3f), 0.05f, 12f, add, 0f);
        Motes(root, "Crystal Sparkles", N(4) + Vector3.up * 3f, new Vector3(28f, 8f, 22f), 80, 0.015f, 0.035f, new Color(0.5f, 0.9f, 1f, 0.7f), 0.08f, 6f, add, 0f);
        Motes(root, "Deep Spores", N(7) + Vector3.up * 2f, new Vector3(30f, 6f, 26f), 90, 0.015f, 0.04f, new Color(0.4f, 1f, 0.8f, 0.6f), 0.06f, 9f, add, 0.05f);
    }

    static void Motes(Transform root, string name, Vector3 center, Vector3 box, int max, float size0, float size1, Color color, float speed, float life, Material mat, float rise)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, true);
        go.transform.position = center;
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
        main.startColor = color;
        main.maxParticles = max;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -rise * 0.2f;
        var em = ps.emission;
        em.rateOverTime = max / life;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = box;
        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = Mathf.Max(0.05f, speed * 1.5f);
        noise.frequency = 0.3f;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.maxParticleSize = 0.02f;
    }

    // ------------------------------------------------------------------ the two doors
    static void Doors(Transform env, Transform root)
    {
        if (!BigForestSetup.TryMark("CAVE", out Vector3 rockCave)) { Debug.LogWarning("[CaveSetup] no rock cave in the forest"); return; }
        Physics.SyncTransforms();
        if (!FindDoorSpot(rockCave, out Vector3 at, out Vector3 outward))
        {
            Debug.LogWarning("[CaveSetup] no clear rock face by the rock cave: the door stands at the cave marker");
            at = rockCave;
            if (Physics.Raycast(rockCave + Vector3.up * 3f, Vector3.down, out var h0, 10f)) at = h0.point;
            outward = Vector3.forward;
        }

        // in the forest: a timber mine entrance set into the rock face, a short dark tunnel behind it, and a sign
        var entrance = new GameObject("Mine Entrance").transform;
        entrance.SetParent(env, true);
        entrance.SetPositionAndRotation(at, Quaternion.LookRotation(outward, Vector3.up));     // +Z: out, toward you as you walk up
        foreach (float x in new[] { -1.15f, 1.15f })
            Box(entrance, s_Wood, new Vector3(x, 1.25f, 0f), new Vector3(0.24f, 2.5f, 0.24f), Quaternion.Euler(0f, 0f, -x * 3f));
        Box(entrance, s_Wood, new Vector3(0f, 2.55f, 0f), new Vector3(2.9f, 0.28f, 0.3f), Quaternion.identity);
        var signBoard = Box(entrance, s_Wood, new Vector3(0f, 3.0f, -0.05f), new Vector3(1.6f, 0.5f, 0.06f), Quaternion.Euler(0f, 0f, 2f));
        Object.DestroyImmediate(signBoard.GetComponent<Collider>());
        Sign(entrance, "THE MINE", "ORE, MONEY AND DANGER", 0, new[] { Ore.Coal, Ore.Gold, Ore.Diamond }, new Vector2(1500f, 470f),
             new Vector3(0f, 3.0f, -0.015f), Quaternion.Euler(0f, 180f, 2f));
        var black = Mat("Mine_Dark", "Unlit/Color");
        black.color = Color.black;
        EditorUtility.SetDirty(black);
        // the tunnel: its walls, roof, floor and end, all facing inward, black (it runs on into the rock behind)
        const float tw = 2.2f, th = 2.4f, td = 3.6f;
        foreach (var (pos, size, rot) in new (Vector3, Vector3, Quaternion)[]
        {
            (new Vector3(0f, th * 0.5f, -td), new Vector3(tw, th, 1f), Quaternion.identity),                       // the far end
            (new Vector3(-tw * 0.5f, th * 0.5f, -td * 0.5f), new Vector3(td, th, 1f), Quaternion.Euler(0f, 90f, 0f)),
            (new Vector3(tw * 0.5f, th * 0.5f, -td * 0.5f), new Vector3(td, th, 1f), Quaternion.Euler(0f, -90f, 0f)),
            (new Vector3(0f, th, -td * 0.5f), new Vector3(tw, td, 1f), Quaternion.Euler(90f, 0f, 0f)),
            (new Vector3(0f, 0.02f, -td * 0.5f), new Vector3(tw, td, 1f), Quaternion.Euler(-90f, 0f, 0f)),
        })
        {
            // a quad shows its face toward -Z; turned round first, each one ends up facing into the tunnel
            var q = Prim(PrimitiveType.Quad, entrance, black, pos, size, rot * Quaternion.Euler(0f, 180f, 0f));
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
        var inPortal = new GameObject("Into The Mine").transform;
        inPortal.SetParent(env, true);
        inPortal.SetPositionAndRotation(entrance.TransformPoint(new Vector3(0f, 1.3f, -1.1f)), entrance.rotation);   // just inside the frame
        var pin = inPortal.gameObject.AddComponent<CavePortal>();
        pin.size = new Vector3(2.3f, 3.0f, 1.6f);
        pin.intoCave = true;
        pin.destination = MarkerTransform(root, "Arrive", Mark("ARRIVE"), Mark("ARRIVE_LOOK"));
        pin.lookAt = MarkerTransform(root, "Arrive Look", Mark("ARRIVE_LOOK"), Mark("ARRIVE_LOOK") + Vector3.forward);
        var fade = Mat("Cave_Fade", "Sprites/Default");
        fade.color = Color.black;
        EditorUtility.SetDirty(fade);
        pin.fadeMaterial = fade;

        // in the mine: walk toward the daylight to come back out in front of the door, facing away from it
        var outPortal = new GameObject("Out Of The Mine").transform;
        outPortal.SetParent(root, true);
        outPortal.SetPositionAndRotation(Mark("EXIT") + Vector3.up * 1.2f, Quaternion.identity);
        var pout = outPortal.gameObject.AddComponent<CavePortal>();
        pout.size = new Vector3(3.6f, 3.6f, 3.6f);
        pout.intoCave = false;
        pout.fadeMaterial = fade;
        var outside = new GameObject("Out Here").transform;
        outside.SetParent(env, true);
        Vector3 outAt = at + outward * 3.2f;
        if (Physics.Raycast(outAt + Vector3.up * 3f, Vector3.down, out var h1, 8f)) outAt = h1.point;
        outside.position = outAt;
        var look = new GameObject("Out Look").transform;
        look.SetParent(env, true);
        look.position = at + outward * 12f + Vector3.up;
        pout.destination = outside;
        pout.lookAt = look;
        Debug.Log("[CaveSetup] door at " + at.ToString("F1") + " facing " + outward.ToString("F2") + " (rock cave " + rockCave.ToString("F1") + ")");
    }

    /// <summary>
    /// Looks around the forest's rock cave for where a mine door fits: room for the doorway, open walkable ground in
    /// front of it, and rock (not a tree) right behind it, so it looks dug into the rock. The closest spot wins.
    /// </summary>
    static bool FindDoorSpot(Vector3 cave, out Vector3 bestAt, out Vector3 bestOut)
    {
        bestAt = cave;
        bestOut = Vector3.forward;
        float best = float.MaxValue;
        const int mask = ~(1 << 2);                                            // not the invisible edge walls
        bool Ground(Vector3 p, out float y)
        {
            y = 0f;
            if (!Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var h, 9f, mask, QueryTriggerInteraction.Ignore)) return false;
            y = h.point.y;
            return true;
        }
        for (float r = 0f; r <= 12f; r += 0.75f)
            for (int ai = 0; ai < (r == 0f ? 1 : 32); ai++)
            {
                Vector3 p = cave + Quaternion.Euler(0f, ai * 11.25f, 0f) * Vector3.forward * r;
                if (!Physics.Raycast(p + Vector3.up * 8f, Vector3.down, out var g, 20f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (!g.collider.name.StartsWith("S_Ground")) continue;               // stand on the ground, not on a rock
                Vector3 at = g.point;
                for (int fi = 0; fi < 24; fi++)
                {
                    Vector3 fwd = Quaternion.Euler(0f, fi * 15f, 0f) * Vector3.forward;
                    Vector3 side = Vector3.Cross(Vector3.up, fwd);
                    var rot = Quaternion.LookRotation(fwd, Vector3.up);
                    // the ground under the posts is about level (the space is tested above knee height: slopes are fine)
                    if (!Ground(at + side * 1.15f, out float yl) || !Ground(at - side * 1.15f, out float yr) ||
                        Mathf.Abs(yl - at.y) > 0.45f || Mathf.Abs(yr - at.y) > 0.45f) continue;
                    // room for the doorway itself, and for you to walk up to it
                    if (Physics.CheckBox(at + Vector3.up * 1.65f, new Vector3(1.25f, 1.05f, 0.3f), rot, mask, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.CheckBox(at + Vector3.up * 1.65f + fwd * 2.8f, new Vector3(1.3f, 0.9f, 2.2f), rot, mask, QueryTriggerInteraction.Ignore)) continue;
                    // the ground in front is walkable (no cliff, no wall)
                    bool flat = true;
                    foreach (float d in new[] { 1.5f, 3f, 4.5f })
                        if (!Ground(at + fwd * d, out float yf) || Mathf.Abs(yf - at.y) > 0.9f) flat = false;
                    if (!flat) continue;
                    // rock or hillside right behind it, so it looks dug in
                    if (!Physics.Raycast(at + Vector3.up * 1.2f - fwd * 0.35f, -fwd, out var back, 2.5f, mask, QueryTriggerInteraction.Ignore)) continue;
                    var prop = back.collider.transform.parent;
                    bool rock = prop && (prop.name.StartsWith("Slab") || prop.name.StartsWith("Rock"));
                    bool hill = back.collider.name.StartsWith("S_Ground");
                    if (!rock && !hill) continue;
                    float score = r + back.distance * 0.8f + (rock ? 0f : 1.5f);           // rock is nicer than a bank of earth
                    if (score < best)
                    {
                        best = score;
                        bestAt = at;
                        bestOut = fwd;
                    }
                }
            }
        return best < float.MaxValue;
    }

    // ------------------------------------------------------------------ assets
    /// <summary>A soft white dot (for embers, dust, sparkles and spores).</summary>
    static void MoteTexture()
    {
        string p = Dir + "/Textures/T_Mote.png";
        if (File.Exists(p)) return;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = new Vector2(x - n * 0.5f + 0.5f, y - n * 0.5f + 0.5f).magnitude / (n * 0.5f);
                float a = Mathf.Pow(Mathf.Clamp01(1f - d), 2.2f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        File.WriteAllBytes(p, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(p);
    }

    /// <summary>The mine screens' picture sheet (Resources/MineUI.png): sharp, see-through edges, never squashed.</summary>
    static void ImportUiSheet()
    {
        const string p = "Assets/Gorilla/Resources/MineUI.png";
        if (!File.Exists(p)) { Debug.LogWarning("[CaveSetup] no UI sheet (run make_mine_ui.py)"); return; }
        AssetDatabase.ImportAsset(p);
        var ti = (TextureImporter)AssetImporter.GetAtPath(p);
        ti.textureType = TextureImporterType.Default;
        ti.alphaIsTransparency = true;
        ti.sRGBTexture = true;
        ti.mipmapEnabled = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 4;
        ti.maxTextureSize = 1024;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        var android = ti.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.format = TextureImporterFormat.RGBA32;
        android.maxTextureSize = 1024;
        ti.SetPlatformTextureSettings(android);
        ti.SaveAndReimport();
    }

    static void ImportTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Dir + "/Textures" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            bool normal = Path.GetFileNameWithoutExtension(p).EndsWith("_N");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = 512;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 2;
            ti.SaveAndReimport();
        }
    }

    static Texture2D Tex(string name) => string.IsNullOrEmpty(name) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/T_" + name + ".png");

    static Dictionary<string, Material> MakeMaterials(MatSpec[] specs)
    {
        var res = new Dictionary<string, Material>();
        foreach (var s in specs)
        {
            var c = s.color;
            var color = new Color(c[0], c[1], c[2]);
            Material m;
            if (s.name == "M_CaveRock")
            {
                m = Mat(s.name, "Gorilla/CaveRock");
                m.SetTexture("_MainTex", Tex("CaveRock"));
                m.SetTexture("_BumpMap", Tex("CaveRock_N"));
                m.SetTexture("_Basalt", Tex("Basalt"));
                m.SetTexture("_BasaltN", Tex("Basalt_N"));
                m.SetFloat("_Tile", 3f);
                m.SetColor("_Color", new Color(1.45f, 1.32f, 1.15f));             // the raw rock texture is very dark
                m.SetColor("_CrystalTint", new Color(1.0f, 1.12f, 1.4f));
                m.SetColor("_DeepTint", new Color(0.9f, 1.05f, 0.95f));
            }
            else if (s.name == "M_Lava")
            {
                m = Mat(s.name, "Gorilla/Lava");
                m.SetTexture("_MainTex", Tex("CaveRock"));
                m.SetFloat("_Glow", 3.6f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            }
            else
            {
                m = Mat(s.name, "Standard");
                m.SetColor("_Color", color);
                m.SetFloat("_Metallic", s.metal);
                m.SetFloat("_Glossiness", s.smooth);
                var tex = Tex(s.tex);
                m.SetTexture("_MainTex", tex);
                var nrm = Tex(string.IsNullOrEmpty(s.tex) ? null : s.tex + "_N");
                m.SetTexture("_BumpMap", nrm);
                if (nrm) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
                if (tex) m.mainTextureScale = Vector2.one * (s.name == "M_Timber" ? 0.8f : 0.5f);
                var e = s.emission;
                if (e != null && e.Length == 3 && e[0] + e[1] + e[2] > 0f)
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor", new Color(e[0], e[1], e[2]));
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
                }
                else
                {
                    m.DisableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                }
                m.enableInstancing = true;
            }
            EditorUtility.SetDirty(m);
            res[s.name] = m;
        }
        return res;
    }

    static void MachineMaterials()
    {
        s_Wood = Mat("Mine_Wood", "Standard");
        s_Wood.color = new Color(0.42f, 0.29f, 0.17f);
        s_Wood.SetTexture("_MainTex", Tex("Timber"));
        s_Wood.SetFloat("_Glossiness", 0.15f);
        s_Steel = Mat("Mine_Steel", "Standard");
        s_Steel.color = new Color(0.36f, 0.37f, 0.38f);
        s_Steel.SetFloat("_Metallic", 0.75f);
        s_Steel.SetFloat("_Glossiness", 0.45f);
        s_Red = Mat("Mine_Red", "Standard");
        s_Red.color = new Color(0.62f, 0.1f, 0.06f);
        s_Red.SetFloat("_Glossiness", 0.4f);
        s_KeyMat = Mat("Mine_Key", "Standard");
        s_KeyMat.color = new Color(0.2f, 0.21f, 0.22f);
        s_KeyMat.SetFloat("_Glossiness", 0.5f);
        s_Lit = Mat("Mine_KeyLit", "Standard");
        s_Lit.color = new Color(0.9f, 1f, 0.9f);
        s_Lit.EnableKeyword("_EMISSION");
        s_Lit.SetColor("_EmissionColor", new Color(0.5f, 1.4f, 0.6f));
        s_ScreenMat = Mat("Mine_Screen", "Standard");
        s_ScreenMat.color = new Color(0.01f, 0.02f, 0.015f);
        s_ScreenMat.SetFloat("_Glossiness", 0.9f);
        s_ScreenMat.EnableKeyword("_EMISSION");
        s_ScreenMat.SetColor("_EmissionColor", new Color(0.01f, 0.06f, 0.03f));
        s_Bulb = Mat("Mine_Bulb", "Standard");
        s_Bulb.color = new Color(1f, 0.85f, 0.6f);
        s_Bulb.EnableKeyword("_EMISSION");
        s_Bulb.SetColor("_EmissionColor", new Color(3f, 2.2f, 1.2f));
        s_Bulb.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
        s_Paint = Mat("Mine_Paint", "Standard");
        s_Paint.color = Color.white;
        s_Paint.SetTexture("_MainTex", Tex("Paint"));
        s_Paint.SetTexture("_BumpMap", Tex("Paint_N"));
        s_Paint.EnableKeyword("_NORMALMAP");
        s_Paint.SetFloat("_Metallic", 0.35f);
        s_Paint.SetFloat("_Glossiness", 0.42f);
        s_Hazard = Mat("Mine_Hazard", "Standard");
        s_Hazard.color = Color.white;
        s_Hazard.SetTexture("_MainTex", Tex("Hazard"));
        s_Hazard.mainTextureScale = new Vector2(4f, 1f);
        s_Hazard.SetFloat("_Glossiness", 0.35f);
        s_Iron = Mat("Mine_Iron", "Standard");
        s_Iron.color = Color.white;
        s_Iron.SetTexture("_MainTex", Tex("Iron"));
        s_Iron.SetFloat("_Metallic", 0.6f);
        s_Iron.SetFloat("_Glossiness", 0.38f);
        s_Gold = Mat("Mine_Brass", "Standard");
        s_Gold.color = new Color(0.9f, 0.7f, 0.3f);
        s_Gold.SetFloat("_Metallic", 0.5f);
        s_Gold.SetFloat("_Glossiness", 0.7f);
        s_Gold.EnableKeyword("_EMISSION");
        s_Gold.SetColor("_EmissionColor", new Color(0.2f, 0.14f, 0.03f));
        s_Green = Mat("Mine_KeyGreen", "Standard");
        s_Green.color = new Color(0.15f, 0.45f, 0.2f);
        s_Green.SetFloat("_Glossiness", 0.5f);
        s_Cream = Mat("Mine_Canvas", "Standard");
        s_Cream.color = new Color(0.78f, 0.72f, 0.58f);
        s_Cream.SetFloat("_Glossiness", 0.1f);
        s_Outline = Mat("Mine_Outline", "Standard");
        s_Outline.color = new Color(0.85f, 0.82f, 0.72f);
        s_Outline.SetFloat("_Glossiness", 0.05f);
        s_Beacon = Mat("Mine_Beacon", "Standard");
        s_Beacon.color = new Color(1f, 0.55f, 0.1f);
        s_Beacon.SetFloat("_Glossiness", 0.8f);
        s_Beacon.EnableKeyword("_EMISSION");
        s_Beacon.SetColor("_EmissionColor", new Color(0.3f, 0.12f, 0.01f));
        s_BeaconOn = Mat("Mine_BeaconOn", "Standard");
        s_BeaconOn.color = new Color(1f, 0.6f, 0.1f);
        s_BeaconOn.EnableKeyword("_EMISSION");
        s_BeaconOn.SetColor("_EmissionColor", new Color(4f, 1.6f, 0.2f));
        s_Pack = Mat("Mine_PackCanvas", "Standard");
        s_Pack.color = new Color(0.5f, 0.42f, 0.27f);
        s_Pack.SetFloat("_Glossiness", 0.12f);
        s_Leather = Mat("Mine_Leather", "Standard");
        s_Leather.color = new Color(0.32f, 0.18f, 0.09f);
        s_Leather.SetFloat("_Glossiness", 0.38f);
        s_LampBody = Mat("Mine_LampBody", "Standard");
        s_LampBody.color = new Color(0.96f, 0.72f, 0.12f);
        s_LampBody.SetFloat("_Glossiness", 0.62f);
        s_Fabric = Mat("Mine_Band", "Standard");
        s_Fabric.color = new Color(0.13f, 0.13f, 0.15f);
        s_Fabric.SetFloat("_Glossiness", 0.1f);
        s_Fossil = Mat("Mine_Fossil", "Standard");
        s_Fossil.color = new Color(0.78f, 0.64f, 0.46f);
        s_Fossil.SetTexture("_MainTex", Tex("CaveRock"));
        s_Fossil.mainTextureScale = new Vector2(2f, 2f);
        s_Fossil.SetFloat("_Glossiness", 0.28f);
        s_Fossil.EnableKeyword("_EMISSION");
        s_Fossil.SetColor("_EmissionColor", new Color(0.06f, 0.045f, 0.025f));
        s_Wood.mainTextureScale = new Vector2(1.5f, 1.5f);
        foreach (var m in new[] { s_Wood, s_Steel, s_Red, s_KeyMat, s_Lit, s_ScreenMat, s_Bulb, s_Paint, s_Hazard, s_Iron, s_Gold, s_Green, s_Cream, s_Outline, s_Beacon, s_BeaconOn, s_Pack, s_Leather, s_LampBody, s_Fabric, s_Fossil })
            EditorUtility.SetDirty(m);
    }

    static Material Mat(string name, string shader)
    {
        string dir = Dir + "/Materials";
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Dir, "Materials");
        string p = dir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(p);
        if (!m)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, p);
        }
        m.shader = Shader.Find(shader);
        return m;
    }

    static List<float[]> ParseRows(string json, string key)
    {
        var rows = new List<float[]>();
        int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
        if (i < 0) return rows;
        i = json.IndexOf('[', i) + 1;
        var cur = new List<float>();
        var sb = new System.Text.StringBuilder();
        bool inRow = false;
        for (; i < json.Length; i++)
        {
            char ch = json[i];
            if (ch == '[') { inRow = true; cur.Clear(); }
            else if (ch == ']' || ch == ',')
            {
                if (inRow && sb.Length > 0) cur.Add(float.Parse(sb.ToString(), CultureInfo.InvariantCulture));
                sb.Clear();
                if (ch == ']')
                {
                    if (!inRow) break;
                    rows.Add(cur.ToArray());
                    inRow = false;
                }
            }
            else if (inRow && !char.IsWhiteSpace(ch)) sb.Append(ch);
        }
        return rows;
    }
}
