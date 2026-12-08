using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Puts the Blender-built horror school (Assets/Gorilla/School/School.fbx, made by the scratchpad script
/// build_school.py) into the test scene: textures and materials from School_Materials.json, static flags
/// and colliders, lights from the markers the Blender script left (fluorescent panels, dying tubes,
/// exit sign, moonlight), light and reflection probes, fog and a night sky. Bake() bakes the lighting.
/// </summary>
public static class SchoolSetup
{
    const string Dir = "Assets/Gorilla/School";
    const int IgnoreRaycast = 2;

    [Serializable]
    class MatSpec
    {
        public string name, tex, mode;
        public float[] color, emission;
        public float smooth, metal;
        public bool collide, isStatic;
    }

    [Serializable]
    class MatList
    {
        public MatSpec[] items;
    }

    public struct Points
    {
        public bool ok;
        public Vector3 spawn, spawnLook, npc, npcLook, mirror, mirrorNormal, pc, pcFace;
        public List<Vector3> axes;
    }

    static Dictionary<string, Vector3> s_Marks = new Dictionary<string, Vector3>();

    public static Points Build(Transform parent)
    {
        var specs = JsonUtility.FromJson<MatList>(File.ReadAllText(Dir + "/School_Materials.json")).items;
        ImportTextures();
        var mats = MakeMaterials(specs);
        var spec = new Dictionary<string, MatSpec>();
        foreach (var s in specs) spec[s.name] = s;

        string path = Dir + "/School.fbx";
        var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.globalScale = 1f;
        mi.importAnimation = false;
        mi.animationType = ModelImporterAnimationType.None;
        mi.importCameras = false;
        mi.importLights = false;
        mi.generateSecondaryUV = true;                     // lightmap UVs
        mi.secondaryUVHardAngle = 88f;
        mi.secondaryUVPackMargin = 4f;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        foreach (var kv in mats) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        mi.SaveAndReimport();

        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = "School";
        go.transform.SetParent(parent, false);

        s_Marks = new Dictionary<string, Vector3>();
        var tubes = new Dictionary<string, Renderer>();
        var vols = new List<Bounds>();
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
            if (n.StartsWith("COL_"))                      // invisible: keeps you inside (windows, stairwell)
            {
                t.gameObject.AddComponent<MeshCollider>();
                Object.DestroyImmediate(r);
                t.gameObject.layer = IgnoreRaycast;
            }
            else if (n.StartsWith("VOL_"))
            {
                vols.Add(r.bounds);
                dead.Add(t.gameObject);
            }
            else if (n.StartsWith("FLICK_"))
            {
                tubes[n.Substring(6)] = r;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            else
            {
                MatSpec s = r.sharedMaterial && spec.TryGetValue(r.sharedMaterial.name, out var ms) ? ms : null;
                if (s == null || s.isStatic)
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic |
                        StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);
                if (s == null || s.collide) t.gameObject.AddComponent<MeshCollider>();
                if (s != null && s.mode != "opaque") r.shadowCastingMode = ShadowCastingMode.Off;
                if (n.StartsWith("S_Out_") || n.StartsWith("S_Stair_"))
                {
                    var so = new SerializedObject(r);
                    so.FindProperty("m_ScaleInLightmap").floatValue = 0.3f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }
        foreach (var d in dead) Object.DestroyImmediate(d);
        Debug.Log("[SchoolSetup] school bounds " + WorldBounds(go).size + ", markers " + s_Marks.Count + ", rooms " + vols.Count);

        Atmosphere();
        Lights(parent, mats, tubes);
        Probes(parent, vols);

        var p = new Points { ok = s_Marks.ContainsKey("SPAWN") && s_Marks.ContainsKey("MIRROR") };
        if (!p.ok) Debug.LogWarning("[SchoolSetup] markers missing from School.fbx");
        p.spawn = Mark("SPAWN");
        p.spawnLook = Mark("SPAWN_LOOK");
        p.npc = Mark("NPC");
        p.npcLook = Mark("NPC_LOOK");
        p.mirror = Mark("MIRROR");
        p.mirrorNormal = (Mark("MIRROR_N") - p.mirror).normalized;
        p.pc = Mark("PC");
        p.pcFace = Mark("PC_FACE");
        p.axes = new List<Vector3>();
        foreach (var kv in s_Marks)
            if (kv.Key.StartsWith("AXE")) p.axes.Add(kv.Value);
        return p;
    }

    static Vector3 Mark(string n) => s_Marks.TryGetValue(n, out var v) ? v : Vector3.zero;

    static Bounds WorldBounds(GameObject go)
    {
        var b = new Bounds(go.transform.position, Vector3.zero);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
        return b;
    }

    // ------------------------------------------------------------------ look
    static void Atmosphere()
    {
        var sky = Mat("Night_Sky", "Skybox/Procedural");
        sky.SetFloat("_SunSize", 0.03f);
        sky.SetFloat("_AtmosphereThickness", 0.35f);
        sky.SetColor("_SkyTint", new Color(0.1f, 0.12f, 0.2f));
        sky.SetColor("_GroundColor", new Color(0.02f, 0.02f, 0.02f));
        sky.SetFloat("_Exposure", 0.12f);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.05f, 0.06f, 0.09f);
        RenderSettings.ambientEquatorColor = new Color(0.03f, 0.033f, 0.045f);
        RenderSettings.ambientGroundColor = new Color(0.015f, 0.015f, 0.018f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.045f;
        RenderSettings.fogColor = new Color(0.012f, 0.013f, 0.018f);
    }

    static void Lights(Transform parent, Dictionary<string, Material> mats, Dictionary<string, Renderer> tubes)
    {
        var root = new GameObject("Lights").transform;
        root.SetParent(parent, false);
        foreach (var kv in s_Marks)
        {
            string n = kv.Key;
            Vector3 p = kv.Value;
            if (n.StartsWith("LA_") && !n.EndsWith("_X"))
            {
                Vector3 axis = s_Marks.TryGetValue(n + "_X", out var px) ? (px - p).normalized : Vector3.right;
                var l = NewLight("Fluorescent " + n.Substring(3), root, p, LightType.Rectangle, new Color(0.82f, 1f, 0.88f), 2.6f, LightmapBakeType.Baked);
                l.transform.rotation = Quaternion.LookRotation(Vector3.down, axis);
                l.areaSize = new Vector2(0.5f, 1.1f);
                l.range = 9f;
            }
            else if (n.StartsWith("LF_"))
            {
                string id = n.Substring(3);
                var l = NewLight("Dying Tube " + id, root, p, LightType.Point, new Color(0.8f, 0.95f, 1f), 1.7f, LightmapBakeType.Realtime);
                l.range = 6.5f;
                l.shadows = LightShadows.None;
                var f = l.gameObject.AddComponent<FlickerLight>();
                f.lamp = l;
                f.onMaterial = mats["M_LightOn"];
                f.offMaterial = mats["M_LightOff"];
                f.brokenness = id == "Bath" ? 0.75f : id == "Class" ? 0.6f : 0.45f;
                if (tubes.TryGetValue(id, out var tube)) f.tube = tube;
            }
            else if (n == "LX_Exit")
            {
                NewLight("Exit Glow", root, p, LightType.Point, new Color(1f, 0.12f, 0.06f), 1.8f, LightmapBakeType.Baked).range = 4f;
            }
        }
        if (s_Marks.TryGetValue("MOON_A", out var a) && s_Marks.TryGetValue("MOON_B", out var b))
        {
            var moon = NewLight("Moon", root, a, LightType.Directional, new Color(0.55f, 0.65f, 1f), 0.55f, LightmapBakeType.Baked);
            moon.transform.rotation = Quaternion.LookRotation((b - a).normalized);
            moon.shadows = LightShadows.Soft;
            moon.shadowAngle = 1.2f;
            RenderSettings.sun = moon;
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

    static void Probes(Transform parent, List<Bounds> rooms)
    {
        var pts = new List<Vector3>();
        foreach (var b in rooms)
        {
            for (float x = b.min.x + 0.4f; x < b.max.x - 0.2f; x += 1.5f)
                for (float z = b.min.z + 0.4f; z < b.max.z - 0.2f; z += 1.5f)
                    foreach (float h in new[] { 0.35f, 1.3f, 2.4f })
                        pts.Add(new Vector3(x, b.min.y + h, z));
            var rp = new GameObject("Reflection Probe").AddComponent<ReflectionProbe>();
            rp.transform.SetParent(parent, false);
            rp.transform.position = b.center;
            rp.mode = ReflectionProbeMode.Baked;
            rp.boxProjection = true;
            rp.size = b.size + Vector3.one * 0.1f;
            rp.resolution = 128;
            rp.hdr = false;
        }
        var lpg = new GameObject("Light Probes").AddComponent<LightProbeGroup>();
        lpg.transform.SetParent(parent, false);
        lpg.probePositions = pts.ToArray();
    }

    /// <summary>Bakes lightmaps, light probes and reflection probes for the open (saved) scene.</summary>
    public static bool Bake()
    {
        string path = Dir + "/SchoolLighting.lighting";
        var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (!ls)
        {
            ls = new LightingSettings();
            AssetDatabase.CreateAsset(ls, path);
        }
        ls.bakedGI = true;
        ls.realtimeGI = false;
        ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
        ls.lightmapResolution = 14f;
        ls.lightmapPadding = 3;
        ls.lightmapMaxSize = 2048;
        ls.directSampleCount = 32;
        ls.indirectSampleCount = 160;
        ls.environmentSampleCount = 64;
        ls.maxBounces = 2;
        ls.ao = true;
        ls.aoMaxDistance = 0.6f;
        ls.aoExponentIndirect = 1f;
        ls.aoExponentDirect = 0.3f;
        ls.directionalityMode = LightmapsMode.NonDirectional;
        ls.lightmapCompression = LightmapCompression.NormalQuality;
        ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
        ls.filteringMode = LightingSettings.FilterMode.Auto;
        EditorUtility.SetDirty(ls);
        AssetDatabase.SaveAssets();
        Lightmapping.lightingSettings = ls;
        var t0 = DateTime.Now;
        bool ok = Lightmapping.Bake();
        Debug.Log("[SchoolSetup] lighting bake " + (ok ? "done" : "FAILED") + " in " + (DateTime.Now - t0).TotalSeconds.ToString("0") + " s, lightmaps " + LightmapSettings.lightmaps.Length);
        return ok;
    }

    /// <summary>Batch entry: rebuild everything (incl. bake), save preview pictures, build the APK.</summary>
    public static void PreviewAndBuild()
    {
        GorillaSetup.BuildAll();
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/Gorilla/GorillaTest.unity");
        Capture(Path.GetFullPath("Ape_PlayerModel/renders/school_preview.png"));
        GorillaBuild.BuildQuest();
    }

    static void Capture(string path)
    {
        var views = new List<(Vector3, Vector3)>();
        foreach (var c in new[] { "CAM_A", "CAM_B", "CAM_C" })
            if (s_Marks.ContainsKey(c) && s_Marks.ContainsKey(c + "_T")) views.Add((s_Marks[c], s_Marks[c + "_T"]));
        if (views.Count == 0) return;
        const int W = 640, H = 400;
        var cam = new GameObject("Preview Camera").AddComponent<Camera>();
        cam.fieldOfView = 75f;
        cam.nearClipPlane = 0.03f;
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
        try { File.WriteAllBytes(path, outTex.EncodeToPNG()); }
        catch (IOException e) { Debug.LogWarning("[Preview] couldn't save " + path + " (is it open in another program?): " + e.Message); }   // only a picture: never stop the build for it
        Object.DestroyImmediate(cam.gameObject);
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(outTex);
        Debug.Log("[SchoolSetup] preview saved " + path);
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
            bool decal = n.Contains("Blood") || n.Contains("Paper") || n.Contains("Poster") || n.Contains("Clock");
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !normal;
            ti.alphaIsTransparency = n.Contains("Blood") || n.Contains("Fence");
            ti.wrapMode = decal ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.maxTextureSize = 1024;
            ti.anisoLevel = n.Contains("Floor") || n.Contains("Wall") || n.Contains("Ceiling") ? 4 : 1;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();
        }
    }

    static Dictionary<string, Material> MakeMaterials(MatSpec[] specs)
    {
        var res = new Dictionary<string, Material>();
        foreach (var s in specs)
        {
            var m = Mat(s.name, "Standard");
            var c = s.color;
            m.SetColor("_Color", new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f));
            m.SetFloat("_Glossiness", s.smooth);
            m.SetFloat("_Metallic", s.metal);
            Texture2D tex = null, nrm = null;
            if (!string.IsNullOrEmpty(s.tex))
            {
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/T_" + s.tex + ".png");
                nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Textures/T_" + s.tex + "_N.png");
            }
            m.SetTexture("_MainTex", tex);
            m.SetTexture("_BumpMap", nrm);
            if (nrm) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            var e = s.emission;
            if (e != null && e.Length == 3 && e[0] + e[1] + e[2] > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(e[0], e[1], e[2]));
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                m.DisableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            SetMode(m, s.mode);
            EditorUtility.SetDirty(m);
            res[s.name] = m;
        }
        return res;
    }

    internal static void SetMode(Material m, string mode)
    {
        m.DisableKeyword("_ALPHATEST_ON");
        m.DisableKeyword("_ALPHABLEND_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.SetOverrideTag("RenderType", "");
        if (mode == "cutout")
        {
            m.SetFloat("_Mode", 1);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.SetInt("_SrcBlend", (int)BlendMode.One);
            m.SetInt("_DstBlend", (int)BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", 0.45f);
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else if (mode == "transparent")
        {
            m.SetFloat("_Mode", 3);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.One);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            m.SetFloat("_Mode", 0);
            m.SetInt("_SrcBlend", (int)BlendMode.One);
            m.SetInt("_DstBlend", (int)BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.renderQueue = -1;
        }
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
