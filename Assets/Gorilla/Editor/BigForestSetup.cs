using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Puts the Blender-built Big Forest (Assets/Gorilla/BigForest, made by Ape_PlayerModel/bigforest_blender/
/// build_bigforest.py) into a scene: materials (blended ground, wind-blown foliage, light shafts), ground with
/// colliders, every tree, log and rock from BigForest_Instances.json with two LODs and climbable colliders,
/// undergrowth that disappears in the distance, the creek, lights from the markers (low dusk sun, campfire,
/// a lantern in the cabin), fog, light and reflection probes. Bake() bakes the lighting.
/// </summary>
public static class BigForestSetup
{
    const string Dir = "Assets/Gorilla/BigForest";
    const int IgnoreRaycast = 2;

    [Serializable]
    class MatSpec
    {
        public string name, tex, mode, shader;
        public float[] color, emission, tile, tiles;
        public string[] layers;
        public float smooth, metal;
        public bool collide, isStatic;
    }

    [Serializable]
    class MatList
    {
        public MatSpec[] items;
    }

    [Serializable]
    class ProtoList
    {
        public string[] protos;
    }

    class Proto
    {
        public string name;
        public Mesh lod0, lod1, col;
        public Material[] mats0, mats1;
        public float size;
    }

    static Dictionary<string, Vector3> s_Marks = new Dictionary<string, Vector3>();

    public static SchoolSetup.Points Build(Transform parent)
    {
        var specs = JsonUtility.FromJson<MatList>(File.ReadAllText(Dir + "/BigForest_Materials.json")).items;
        ImportTextures();
        var mats = MakeMaterials(specs);
        var spec = new Dictionary<string, MatSpec>();
        foreach (var s in specs) spec[s.name] = s;

        string path = Dir + "/BigForest.fbx";
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.globalScale = 1f;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importCameras = false;
        mi.importLights = false;
        mi.importNormals = ModelImporterNormals.Import;
        mi.generateSecondaryUV = true;
        mi.secondaryUVHardAngle = 88f;
        mi.secondaryUVPackMargin = 4f;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "Big Forest";
        go.transform.SetParent(parent, false);

        s_Marks = new Dictionary<string, Vector3>();
        var protos = new Dictionary<string, Proto>();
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
            if (n.StartsWith("P_"))                          // tree / rock / log prototype, placed below
            {
                int cut = n.LastIndexOf('_');
                string pn = n.Substring(2, cut - 2), kind = n.Substring(cut + 1);
                if (!protos.TryGetValue(pn, out var p)) protos[pn] = p = new Proto { name = pn };
                if (kind == "L0") { p.lod0 = mesh; p.mats0 = r.sharedMaterials; p.size = mesh.bounds.size.magnitude * 0.6f; }
                else if (kind == "L1") { p.lod1 = mesh; p.mats1 = r.sharedMaterials; }
                else p.col = mesh;
                dead.Add(t.gameObject);
            }
            else if (n.StartsWith("COL_"))                   // invisible walls at the edge of the world
            {
                t.gameObject.AddComponent<MeshCollider>();
                Object.DestroyImmediate(r);
                t.gameObject.layer = IgnoreRaycast;
            }
            else if (n.StartsWith("K_"))                     // undergrowth: probe-lit, gone beyond ~45 m
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                var lg = t.gameObject.AddComponent<LODGroup>();
                lg.SetLODs(new[] { new LOD(Mathf.Clamp01(lg.size / (2f * 45f)), new Renderer[] { r }) });
                lg.fadeMode = LODFadeMode.None;
            }
            else if (n.StartsWith("W_") || n.StartsWith("X_"))  // water, light shafts
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            else                                               // ground and set pieces: static, lightmapped, solid
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
                    StaticEditorFlags.ReflectionProbeStatic);
                t.gameObject.AddComponent<MeshCollider>();
                if (n.StartsWith("S_Ground"))
                {
                    var so = new SerializedObject(r);
                    so.FindProperty("m_ScaleInLightmap").floatValue = 0.45f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }
        foreach (var d in dead) Object.DestroyImmediate(d);
        Debug.Log("[BigForestSetup] prototypes " + protos.Count + ", markers " + s_Marks.Count);

        PlaceInstances(parent, protos);
        Atmosphere();
        Lights(parent);
        Probes(parent);

        var pt = new SchoolSetup.Points { ok = s_Marks.ContainsKey("SPAWN") };
        pt.spawn = Mark("SPAWN");
        pt.spawnLook = Mark("SPAWN_LOOK");
        pt.npc = Mark("NPC");
        pt.npcLook = Mark("NPC_LOOK");
        pt.mirror = Mark("MIRROR");
        pt.mirrorNormal = (Mark("MIRROR_N") - pt.mirror).normalized;
        pt.pc = Mark("PC");
        pt.pcFace = Mark("PC_FACE");
        pt.axes = new List<Vector3>();
        foreach (var kv in s_Marks)
            if (kv.Key.StartsWith("AXE")) pt.axes.Add(kv.Value);
        return pt;
    }

    static Vector3 Mark(string n) => s_Marks.TryGetValue(n, out var v) ? v : Vector3.zero;

    // ------------------------------------------------------------------ trees, rocks and logs
    static void PlaceInstances(Transform parent, Dictionary<string, Proto> protos)
    {
        string json = File.ReadAllText(Dir + "/BigForest_Instances.json");
        var names = JsonUtility.FromJson<ProtoList>(json).protos;
        var rows = ParseRows(json, "items");
        // Blender -> Unity: where the FBX import put Blender's origin and unit axes
        Vector3 o = Mark("CAL_O");
        var M = Matrix4x4.identity;
        M.SetColumn(0, Mark("CAL_X") - o);
        M.SetColumn(1, Mark("CAL_Y") - o);
        M.SetColumn(2, Mark("CAL_Z") - o);
        var Mi = M.inverse;
        var root = new GameObject("Forest").transform;
        root.SetParent(parent, false);
        var holders = new Dictionary<string, Transform>();
        int placed = 0;
        foreach (var row in rows)
        {
            string pn = names[(int)row[0]];
            if (!protos.TryGetValue(pn, out var p) || p.lod0 == null) continue;
            var Rb = Matrix4x4.identity;
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    Rb[r, c] = row[4 + r * 3 + c];
            float scale = new Vector3(Rb[0, 0], Rb[1, 0], Rb[2, 0]).magnitude;
            var Ru = M * Rb * Mi;
            Vector3 fwd = Ru.GetColumn(2), up = Ru.GetColumn(1);
            Vector3 pos = o + (Vector3)(M * new Vector4(row[1], row[2], row[3], 0f));

            if (!holders.TryGetValue(pn, out var holder))
            {
                holder = new GameObject(pn).transform;
                holder.SetParent(root, false);
                holders[pn] = holder;
            }
            var inst = new GameObject(pn).transform;
            inst.SetParent(holder, false);
            inst.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd, up));
            inst.localScale = Vector3.one * scale;
            GameObjectUtility.SetStaticEditorFlags(inst.gameObject, StaticEditorFlags.ContributeGI);

            var r0 = Part(inst, "LOD0", p.lod0, p.mats0);
            var lods = new List<LOD>();
            bool big = pn.StartsWith("Fir") || pn.StartsWith("Giant") || pn.StartsWith("Broad") || pn.StartsWith("Snag");
            float near = pn.StartsWith("Giant") ? 55f : big ? 38f : 24f;
            float far = pn.StartsWith("Giant") ? 150f : big ? 115f : 70f;
            float size = p.size * scale;
            if (p.lod1 != null)
            {
                var r1 = Part(inst, "LOD1", p.lod1, p.mats1);
                lods.Add(new LOD(Mathf.Clamp01(size / (2f * near)), new Renderer[] { r0 }));
                lods.Add(new LOD(Mathf.Clamp01(size / (2f * far)), new Renderer[] { r1 }));
            }
            else lods.Add(new LOD(Mathf.Clamp01(size / (2f * far)), new Renderer[] { r0 }));
            var lg = inst.gameObject.AddComponent<LODGroup>();
            lg.SetLODs(lods.ToArray());
            lg.fadeMode = LODFadeMode.None;
            if (p.col != null)
            {
                var c = new GameObject("Collider");
                c.transform.SetParent(inst, false);
                c.AddComponent<MeshCollider>().sharedMesh = p.col;
                GameObjectUtility.SetStaticEditorFlags(c, 0);
            }
            placed++;
        }
        Debug.Log("[BigForestSetup] placed " + placed + " trees, logs and rocks");
    }

    static Renderer Part(Transform inst, string name, Mesh mesh, Material[] mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(inst, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterials = mats;
        r.receiveGI = ReceiveGI.LightProbes;                     // lit by probes, still casts baked shadows
        r.lightProbeUsage = LightProbeUsage.BlendProbes;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI);
        return r;
    }

    static List<float[]> ParseRows(string json, string key)
    {
        var rows = new List<float[]>();
        int i = json.IndexOf("\"" + key + "\"", StringComparison.Ordinal);
        i = json.IndexOf('[', i) + 1;
        var cur = new List<float>();
        var sb = new System.Text.StringBuilder();
        bool inRow = false;
        for (; i < json.Length; i++)
        {
            char ch = json[i];
            if (ch == '[')
            {
                inRow = true;
                cur.Clear();
            }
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

    // ------------------------------------------------------------------ look
    static void Atmosphere()
    {
        var sky = Mat("Dusk_Sky", "Skybox/Procedural");
        sky.SetFloat("_SunSize", 0.05f);
        sky.SetFloat("_AtmosphereThickness", 1.4f);
        sky.SetColor("_SkyTint", new Color(0.46f, 0.47f, 0.52f));
        sky.SetColor("_GroundColor", new Color(0.2f, 0.19f, 0.18f));
        sky.SetFloat("_Exposure", 0.75f);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.3f, 0.32f, 0.37f);
        RenderSettings.ambientEquatorColor = new Color(0.22f, 0.22f, 0.24f);
        RenderSettings.ambientGroundColor = new Color(0.09f, 0.08f, 0.07f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.021f;
        RenderSettings.fogColor = new Color(0.36f, 0.37f, 0.4f);
    }

    static void Lights(Transform parent)
    {
        var root = new GameObject("Lights").transform;
        root.SetParent(parent, false);
        if (s_Marks.TryGetValue("SUN_A", out var a) && s_Marks.TryGetValue("SUN_B", out var b))
        {
            var sun = NewLight("Low Sun", root, a, LightType.Directional, new Color(1f, 0.72f, 0.48f), 1.2f, LightmapBakeType.Baked);
            sun.transform.rotation = Quaternion.LookRotation((b - a).normalized);
            sun.shadows = LightShadows.Soft;
            sun.shadowAngle = 2f;
            RenderSettings.sun = sun;
        }
        if (s_Marks.TryGetValue("FIRE", out var fire))
        {
            var glow = NewLight("Campfire Glow", root, fire, LightType.Point, new Color(1f, 0.55f, 0.2f), 1.4f, LightmapBakeType.Baked);
            glow.range = 9f;
            var live = NewLight("Campfire", root, fire + Vector3.up * 0.2f, LightType.Point, new Color(1f, 0.5f, 0.18f), 1.4f, LightmapBakeType.Realtime);
            live.range = 7f;
            live.shadows = LightShadows.None;
            live.gameObject.AddComponent<FireFlicker>();
        }
        if (s_Marks.TryGetValue("LAMP", out var lamp))
        {
            var l = NewLight("Cabin Lantern", root, lamp, LightType.Point, new Color(1f, 0.7f, 0.35f), 1.6f, LightmapBakeType.Baked);
            l.range = 6f;
        }
    }

    static Light NewLight(string name, Transform parent, Vector3 pos, LightType type, Color color, float intensity, LightmapBakeType bake)
    {
        var l = new GameObject(name).AddComponent<Light>();
        l.transform.SetParent(parent, false);
        l.transform.position = pos;
        l.type = type;
        l.color = color;
        l.intensity = intensity;
        l.lightmapBakeType = bake;
        l.shadows = LightShadows.Soft;
        return l;
    }

    static void Probes(Transform parent)
    {
        Physics.SyncTransforms();
        var pts = new List<Vector3>();
        for (float x = -133f; x <= 133f; x += 7f)
            for (float z = -133f; z <= 133f; z += 7f)
            {
                if (!Physics.Raycast(new Vector3(x, 200f, z), Vector3.down, out var hit, 400f, ~(1 << IgnoreRaycast), QueryTriggerInteraction.Ignore))
                    continue;
                pts.Add(hit.point + Vector3.up * 1.2f);
                pts.Add(hit.point + Vector3.up * 6f);
            }
        var lpg = new GameObject("Light Probes").AddComponent<LightProbeGroup>();
        lpg.transform.SetParent(parent, false);
        lpg.probePositions = pts.ToArray();
        foreach (var (name, size) in new[] { ("SPAWN", 40f), ("FIRE", 30f), ("CAVE", 20f) })
        {
            if (!s_Marks.TryGetValue(name, out var p)) continue;
            var rp = new GameObject("Reflection Probe " + name).AddComponent<ReflectionProbe>();
            rp.transform.SetParent(parent, false);
            rp.transform.position = p + Vector3.up * 2f;
            rp.mode = ReflectionProbeMode.Baked;
            rp.size = Vector3.one * size;
            rp.resolution = 128;
            rp.hdr = false;
        }
        Debug.Log("[BigForestSetup] light probes " + pts.Count);
    }

    /// <summary>Bakes lightmaps, light probes and reflection probes for the open (saved) scene.</summary>
    public static bool Bake()
    {
        string path = Dir + "/BigForestLighting.lighting";
        var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (!ls)
        {
            ls = new LightingSettings();
            AssetDatabase.CreateAsset(ls, path);
        }
        ls.bakedGI = true;
        ls.realtimeGI = false;
        ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        ls.lightmapResolution = 4f;
        ls.lightmapPadding = 3;
        ls.lightmapMaxSize = 2048;
        ls.directSampleCount = 24;
        ls.indirectSampleCount = 96;
        ls.environmentSampleCount = 64;
        ls.maxBounces = 2;
        ls.ao = true;
        ls.aoMaxDistance = 1.2f;
        ls.aoExponentIndirect = 1f;
        ls.aoExponentDirect = 0.4f;
        ls.directionalityMode = LightmapsMode.NonDirectional;
        ls.lightmapCompression = LightmapCompression.NormalQuality;
        ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
        ls.filteringMode = LightingSettings.FilterMode.Auto;
        EditorUtility.SetDirty(ls);
        AssetDatabase.SaveAssets();
        Lightmapping.lightingSettings = ls;
        var t0 = DateTime.Now;
        bool ok = Lightmapping.Bake();
        Debug.Log("[BigForestSetup] lighting bake " + (ok ? "done" : "FAILED") + " in " + (DateTime.Now - t0).TotalSeconds.ToString("0") + " s, lightmaps " + LightmapSettings.lightmaps.Length);
        return ok;
    }

    /// <summary>Renders the preview cameras the Blender script marked (CAM_A..C) into one picture.</summary>
    public static void Capture(string path)
    {
        var views = new List<(Vector3, Vector3)>();
        foreach (var c in new[] { "CAM_A", "CAM_B", "CAM_C" })
            if (s_Marks.ContainsKey(c) && s_Marks.ContainsKey(c + "_T")) views.Add((s_Marks[c], s_Marks[c + "_T"]));
        if (views.Count == 0) return;
        const int W = 640, H = 400;
        var cam = new GameObject("Preview Camera").AddComponent<Camera>();
        cam.fieldOfView = 80f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 200f;
        var rt = new RenderTexture(W, H, 24) { antiAliasing = 4 };
        cam.targetTexture = rt;
        var outTex = new Texture2D(W * views.Count, H, TextureFormat.RGB24, false);
        ShaderUtil.allowAsyncCompilation = false;
        for (int i = 0; i < views.Count; i++)
        {
            cam.transform.position = views[i].Item1;
            cam.transform.LookAt(views[i].Item2);
            cam.Render();
            RenderTexture.active = rt;
            outTex.ReadPixels(new Rect(0, 0, W, H), i * W, 0);
        }
        outTex.Apply();
        RenderTexture.active = null;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, outTex.EncodeToPNG());
        Object.DestroyImmediate(cam.gameObject);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(outTex);
        Debug.Log("[BigForestSetup] preview saved " + path);
    }

    // ------------------------------------------------------------------ assets
    static void ImportTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Dir + "/Textures" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(p);
            string n = Path.GetFileNameWithoutExtension(p);
            bool normal = n.EndsWith("_N");
            bool card = n.Contains("Needles") || n.Contains("Leaves") || n.Contains("Fern") || n.Contains("Grass") || n.Contains("Shaft") || n.Contains("Blood");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.alphaIsTransparency = card;
            ti.wrapMode = card ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.maxTextureSize = n.Contains("Ground") || n.Contains("Bark") ? 1024 : 512;
            ti.anisoLevel = n.Contains("Ground") || n.Contains("Path") ? 4 : 1;
            ti.mipmapEnabled = true;
            ti.mipMapsPreserveCoverage = card;                  // foliage keeps its shape in the distance
            ti.alphaTestReferenceValue = 0.45f;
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
            var color = new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f);
            Material m;
            if (s.shader == "ground")
            {
                m = Mat(s.name, "Gorilla/ForestGround");
                m.SetTexture("_MainTex", Tex(s.layers[0]));
                m.SetTexture("_Tex1", Tex(s.layers[1]));
                m.SetTexture("_Tex2", Tex(s.layers[2]));
                m.SetTexture("_Tex3", Tex(s.layers[3]));
                m.SetVector("_Tiles", new Vector4(s.tiles[0], s.tiles[1], s.tiles[2], s.tiles[3]));
            }
            else if (s.shader == "foliage")
            {
                m = Mat(s.name, "Gorilla/Foliage");
                m.SetTexture("_MainTex", Tex(s.tex));
                m.SetFloat("_Cutoff", 0.45f);
                m.SetFloat("_Wind", s.name.Contains("Grass") ? 0.12f : s.name.Contains("Fern") ? 0.09f : s.name.Contains("Leaves") ? 0.11f : 0.07f);
                m.enableInstancing = true;
            }
            else if (s.shader == "shaft")
            {
                m = Mat(s.name, "Gorilla/LightShaft");
                m.SetTexture("_MainTex", Tex(s.tex));
                m.SetColor("_Color", color);
            }
            else
            {
                m = Mat(s.name, "Standard");
                m.SetColor("_Color", color);
                m.SetFloat("_Glossiness", s.smooth);
                m.SetFloat("_Metallic", s.metal);
                var tex = Tex(s.tex);
                var nrm = string.IsNullOrEmpty(s.tex) ? null : Tex(s.tex + "_N");
                m.SetTexture("_MainTex", tex);
                m.SetTexture("_BumpMap", nrm);
                if (nrm) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
                if (s.tile != null && s.tile.Length == 2 && s.tile[0] > 0f)
                    m.mainTextureScale = new Vector2(1f / s.tile[0], 1f / s.tile[1]);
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
                    m.SetColor("_EmissionColor", Color.black);
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                }
                SchoolSetup.SetMode(m, s.mode);
                m.enableInstancing = true;
            }
            EditorUtility.SetDirty(m);
            res[s.name] = m;
        }
        return res;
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
}
