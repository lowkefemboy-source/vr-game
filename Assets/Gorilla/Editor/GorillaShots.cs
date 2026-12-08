using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Pictures for checking work without a headset, rendered at the Quest's quality level.
/// Batch use (Unity closed, no -quit, no -nographics; each one exits Unity by itself):
///   -executeMethod GorillaShots.ForestShots -shotDir &lt;folder&gt; [-shotTag name]
///       Big Forest views at eye height, the set-piece cameras and a map seen from above.
///   -executeMethod GorillaShots.GoreShots -shotDir &lt;folder&gt; [-shotTag name]
///       Play mode: one gore gorilla torn in half (the halves pulled apart like two hands would) and one with
///       its head ripped off, photographed at several moments and close up.
/// </summary>
[InitializeOnLoad]
public static class GorillaShots
{
    const string GoreKey = "GorillaShots.Gore";
    const int W = 640, H = 400;
    const int QuestQuality = 2;

    static GorillaShots()
    {
        if (SessionState.GetBool(GoreKey, false)) EditorApplication.update += GoreTick;
        if (SessionState.GetBool(TestKey, false)) EditorApplication.update += CaveTestTick;
    }

    const string TestKey = "GorillaShots.CaveTest";

    // ------------------------------------------------------------------ helpers
    static string Arg(string name, string fallback)
    {
        var args = System.Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == name) return args[i + 1];
        return fallback;
    }

    static string ShotDir()
    {
        string d = Path.GetFullPath(Arg("-shotDir", "Library/GorillaShots")).Replace('\\', '/').TrimEnd('/') + "/";
        Directory.CreateDirectory(d);
        return d;
    }

    static string Tag => Arg("-shotTag", "shot");

    static Dictionary<string, Transform> Marks()
    {
        var res = new Dictionary<string, Transform>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            if (!res.ContainsKey(t.name)) res[t.name] = t;
        return res;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    static Texture2D Grab(Camera cam, int w, int h)
    {
        var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
        var old = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = old;
        RenderTexture.ReleaseTemporary(rt);
        return tex;
    }

    /// <summary>Tiles (first = top left) into one picture.</summary>
    static void Save(string path, List<Texture2D> tiles, int cols)
    {
        if (tiles.Count == 0) return;
        int w = tiles[0].width, h = tiles[0].height;
        int rows = (tiles.Count + cols - 1) / cols;
        var outTex = new Texture2D(w * cols, h * rows, TextureFormat.RGB24, false);
        var black = new Color32[w * cols * h * rows];
        outTex.SetPixels32(black);
        for (int i = 0; i < tiles.Count; i++)
        {
            int col = i % cols, row = rows - 1 - i / cols;
            outTex.SetPixels(col * w, row * h, w, h, tiles[i].GetPixels());
        }
        outTex.Apply();
        File.WriteAllBytes(path, outTex.EncodeToPNG());
        Object.DestroyImmediate(outTex);
        foreach (var t in tiles) Object.DestroyImmediate(t);
        Debug.Log("[GorillaShots] saved " + path);
    }

    static Camera NewCamera(float fov)
    {
        var cam = new GameObject("Shot Camera").AddComponent<Camera>();
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 300f;
        cam.enabled = false;
        return cam;
    }

    // ------------------------------------------------------------------ Big Forest
    /// <summary>Rebuild the Big Forest scene (with its lighting bake), then take the forest pictures.</summary>
    public static void ForestPass()
    {
        GorillaSetup.BuildBigForestOnly();
        ForestShots();
    }

    /// <summary>Rebuild the Big Forest scene with the mine (and the bake), then take pictures inside the mine.</summary>
    public static void CavePass()
    {
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-noRebuild") < 0) GorillaSetup.BuildBigForestOnly();
        CaveShots(false);
        ForestShots();
    }

    /// <summary>
    /// Quick look at the mine alone: build it into its own scene (Assets/Gorilla/Cave/CavePreview.unity, not in the
    /// game), bake just that, take the mine pictures. Minutes instead of the whole Big Forest.
    /// </summary>
    public static void CaveLookPass()
    {
        const string path = "Assets/Gorilla/Cave/CavePreview.unity";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var env = new GameObject("Environment").transform;
        int grab = LayerMask.NameToLayer("Grabbable"), ore = LayerMask.NameToLayer("Ore");
        CaveSetup.Build(env, grab < 0 ? 0 : grab, ore < 0 ? 0 : ore);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        RenderSettings.skybox = null;
        EditorSceneManager.SaveScene(scene, path);
        BigForestSetup.Bake();
        EditorSceneManager.SaveScene(scene, path);
        CaveShots(true, path);
    }

    /// <summary>Views inside the mine (its camera markers), lit as it is when you're down there.</summary>
    public static void CaveShots(bool exit = true, string scenePath = "Assets/Gorilla/GorillaBigForest.unity")
    {
        string dir = ShotDir();
        EditorSceneManager.OpenScene(scenePath);
        QualitySettings.SetQualityLevel(QuestQuality, true);
        ShaderUtil.allowAsyncCompilation = false;
        var world = Object.FindAnyObjectByType<CaveWorld>(FindObjectsInactive.Include);
        if (!world)
        {
            Debug.LogError("[GorillaShots] no mine in the Big Forest");
            if (exit) EditorApplication.Exit(1);
            return;
        }
        bool fogWas = RenderSettings.fog;
        var fogModeWas = RenderSettings.fogMode;
        Color fogColorWas = RenderSettings.fogColor;
        float fogDensityWas = RenderSettings.fogDensity;
        Vector4 shadeWas = Shader.GetGlobalVector("_ForestFogShade");
        foreach (var r in world.forestRoots) if (r) r.SetActive(false);
        foreach (Transform c in world.transform) c.gameObject.SetActive(true);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = world.caveFog;
        RenderSettings.fogDensity = world.caveFogDensity;
        Shader.SetGlobalVector("_ForestFogShade", Vector4.zero);
        // a save part-way through the game, so the screens have something to show: level 2, a stone pickaxe, the
        // head lamp, a backpack with some ore in it and a few pieces kept in the stash
        CaveSave.ResetForTest();
        CaveSave.GiveForTest(1010);
        CaveSave.Buy(CaveSave.Item.Tool);
        CaveSave.Buy(CaveSave.Item.Level);
        CaveSave.Buy(CaveSave.Item.Lamp);
        foreach (var (o, count) in new[] { (Ore.Iron, 4), (Ore.Bones, 2) }) for (int k = 0; k < count; k++) CaveSave.AddToBag(o, out _);
        CaveSave.BagToStash();
        foreach (var (o, count) in new[] { (Ore.Coal, 5), (Ore.Iron, 2), (Ore.Gold, 2), (Ore.Crystal, 1) }) for (int k = 0; k < count; k++) CaveSave.AddToBag(o, out _);
        foreach (var sign in Object.FindObjectsByType<MineSign>()) sign.Build();
        foreach (var rack in Object.FindObjectsByType<PickaxeRack>()) rack.Refresh();
        foreach (var panel in Object.FindObjectsByType<CavePanel>()) panel.Redraw();       // build and fill the machine screens
        Canvas.ForceUpdateCanvases();
        foreach (var f in Object.FindObjectsByType<FitText>())                             // shrink text to fit, as the game does
        {
            var mr = f.GetComponent<MeshRenderer>();
            Vector3 b = mr.localBounds.size;
            if (b.x > 1e-5f && b.y > 1e-5f) f.transform.localScale = Vector3.one * Mathf.Min(f.size.x / b.x, f.size.y / b.y);
        }
        var m = Marks();
        var views = new List<(Vector3 eye, Vector3 at)>();
        foreach (var c in new[] { "CAM_HUB", "CAM_MINE", "CAM_CRYSTAL", "CAM_LAVA", "CAM_DEEP" })
            if (m.ContainsKey(c) && m.ContainsKey(c + "_T")) views.Add((m[c].position, m[c + "_T"].position));
        if (m.TryGetValue("BRIDGE", out var bridge))                                          // the lava river from its bridge
            views.Add((bridge.position + Vector3.up * 1.6f + world.transform.right * 1.5f, bridge.position + world.transform.forward * 8f - Vector3.up * 1f));
        foreach (var name in new[] { "Crusher", "Stash", "Shop", "Pickaxe Bench", "Monster Lab" })   // the machines up close
        {
            if (!m.TryGetValue(name, out var t)) continue;
            views.Add((t.position - t.forward * 2.3f + Vector3.up * 1.6f, t.position + Vector3.up * 1.0f));
        }
        var seen = new HashSet<Ore>();                                                    // a vein of each kind
        foreach (var node in world.nodes)
        {
            if (!node || !seen.Add(node.ore)) continue;
            views.Add((node.transform.position + node.Out * 1.1f + Vector3.up * 0.25f, node.transform.position));
        }
        var cam = NewCamera(70f);
        var tiles = new List<Texture2D>();
        foreach (var (eye, at) in views)
        {
            cam.transform.position = eye;
            cam.transform.LookAt(at);
            tiles.Add(Grab(cam, W, H));
        }
        Save(dir + Tag + "_cave_views.png", tiles, 4);

        // every screen straight on, about where you'd stand to use it
        Canvas.ForceUpdateCanvases();
        var ui = new List<Texture2D>();
        foreach (var (name, dist) in new[] { ("Crusher Screen", 0.62f), ("Stash Screen", 1.0f), ("Shop Screen", 1.05f), ("Level Board", 1.35f), ("Monster Board", 1.35f),
                                              ("Plate STONE", 0.55f), ("Signpost CRYSTAL CAVES", 2.4f) })
        {
            if (!m.TryGetValue(name, out var a)) { Debug.LogWarning("[GorillaShots] no " + name); continue; }
            Vector3 at = a.position + (name.StartsWith("Signpost") ? Vector3.up * 1.75f : Vector3.zero);
            Vector3 f = name.StartsWith("Signpost") ? a.forward : a.forward;
            cam.transform.position = at - f * dist;
            cam.transform.rotation = Quaternion.LookRotation(f, a.up);
            ui.Add(Grab(cam, 960, 600));
        }
        Save(dir + Tag + "_cave_ui.png", ui, 2);

        // the items themselves in a row, lit from the front: the eight ores, the four pickaxes, the backpack, the lamp
        var lineup = new GameObject("Item Lineup");
        lineup.hideFlags = HideFlags.DontSave;
        Vector3 c0 = (world.hub ? world.hub.position : world.transform.position) + Vector3.up * 1.4f;
        Vector3 right = Vector3.right, toCam = Vector3.back;
        var made = new List<GameObject>();
        for (int i = 0; i < 8; i++) made.Add(MineUI.OreModel((Ore)i));
        if (world.pickaxeModels != null) foreach (var pm in world.pickaxeModels) made.Add(MineUI.Copy(pm));
        made.Add(MineUI.Copy(world.backpackModel));
        made.Add(MineUI.Copy(world.lampModel));
        for (int i = 0; i < made.Count; i++)
        {
            var g = made[i];
            if (!g) continue;
            g.transform.SetParent(lineup.transform, false);
            bool ore = i < 8;
            int col = ore ? i : i - 8, cols = ore ? 8 : 6;
            float size = ore ? 0.24f : 0.42f;
            var b = new Bounds();
            bool first = true;
            foreach (var mr in g.GetComponentsInChildren<MeshRenderer>())
            {
                if (first) { b = mr.bounds; first = false; } else b.Encapsulate(mr.bounds);
            }
            float k = size / Mathf.Max(0.001f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
            g.transform.localScale = Vector3.one * k;
            g.transform.position = c0 + right * ((col - (cols - 1) * 0.5f) * (ore ? 0.3f : 0.5f)) + Vector3.up * (ore ? 0.32f : -0.3f) - b.center * k;
            g.transform.rotation = ore ? Quaternion.Euler(-20f, 35f, 0f) : (i < 12 ? Quaternion.Euler(0f, 0f, -35f) : Quaternion.Euler(0f, 25f, 0f));
        }
        var key = new GameObject("Lineup Light") { hideFlags = HideFlags.DontSave }.AddComponent<Light>();
        key.type = LightType.Point;
        key.range = 6f;
        key.intensity = 1.3f;
        key.color = new Color(1f, 0.92f, 0.82f);
        key.transform.position = c0 + toCam * 1.6f + Vector3.up * 1.2f + right * 0.8f;
        cam.transform.position = c0 + toCam * 2.1f;
        cam.transform.LookAt(c0);
        Save(dir + Tag + "_cave_items.png", new List<Texture2D> { Grab(cam, 1280, 720) }, 1);
        Object.DestroyImmediate(lineup);
        Object.DestroyImmediate(key.gameObject);

        // back up in the forest: the mine's door in the rock cave, from the path and up close
        foreach (Transform c in world.transform) c.gameObject.SetActive(false);
        foreach (var r in world.forestRoots) if (r) r.SetActive(true);
        RenderSettings.fog = fogWas;
        RenderSettings.fogMode = fogModeWas;
        RenderSettings.fogColor = fogColorWas;
        RenderSettings.fogDensity = fogDensityWas;
        Shader.SetGlobalVector("_ForestFogShade", shadeWas);
        var door = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude);
        foreach (var t in door)
        {
            if (t.name != "Mine Entrance") continue;
            foreach (var sign in t.GetComponentsInChildren<MineSign>()) sign.Build();
            Canvas.ForceUpdateCanvases();
            var doorTiles = new List<Texture2D>();
            foreach (float d in new[] { 7f, 3.2f })
            {
                cam.transform.position = t.position + t.forward * d + Vector3.up * 1.5f;
                cam.transform.LookAt(t.position + Vector3.up * (d > 5f ? 1.6f : 2.3f));
                doorTiles.Add(Grab(cam, W, H));
            }
            Save(dir + Tag + "_cave_door.png", doorTiles, 2);
            break;
        }
        CaveSave.ResetForTest();
        Object.DestroyImmediate(cam.gameObject);
        if (exit) EditorApplication.Exit(0);
    }

    /// <summary>
    /// The gorilla's and the monster's faces, the way the voice moves them: quiet, talking (mouth open) and
    /// screaming (mouth wide, eyes popped). Saves &lt;tag&gt;_faces.png.
    /// </summary>
    public static void AvatarShots()
    {
        string dir = ShotDir();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        QualitySettings.SetQualityLevel(QuestQuality, true);
        ShaderUtil.allowAsyncCompilation = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.42f, 0.4f, 0.38f);
        RenderSettings.skybox = null;
        var key = new GameObject("Key").AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.15f;
        key.color = new Color(1f, 0.95f, 0.88f);
        var fill = new GameObject("Fill").AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.intensity = 0.45f;
        fill.color = new Color(0.7f, 0.8f, 1f);
        var cam = NewCamera(28f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
        var tiles = new List<Texture2D>();
        foreach (var (path, jaw) in new[] { ("Assets/Gorilla/Model/Ape_PlayerModel.fbx", 26f), ("Assets/Gorilla/Model/Monster_PlayerModel.fbx", 30f) })
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            Transform head = null, eyeL = null, eyeR = null;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "head") head = t;
                else if (t.name == "eye.L") eyeL = t;
                else if (t.name == "eye.R") eyeR = t;
            }
            if (!head || !eyeL || !eyeR) { Object.DestroyImmediate(go); continue; }
            Vector3 eyes = (eyeL.position + eyeR.position) * 0.5f;
            Vector3 fwd = Vector3.ProjectOnPlane(eyes - head.position, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.5f) fwd = go.transform.forward;
            float size = Vector3.Distance(eyeL.position, eyeR.position);
            var face = VoiceFace.Add(go.transform, null, null, jaw);
            key.transform.rotation = Quaternion.LookRotation(-fwd + Vector3.down * 0.6f + Vector3.Cross(Vector3.up, fwd) * 0.5f);
            fill.transform.rotation = Quaternion.LookRotation(-fwd - Vector3.Cross(Vector3.up, fwd) * 0.8f);
            var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var (open, scream) in new[] { (0f, false), (0.55f, false), (1f, true) })
            {
                face.PoseNow(open, scream);
                // the editor doesn't re-skin a model between pictures, so freeze the pose into plain meshes
                var frozen = new List<GameObject>();
                foreach (var smr in skins)
                {
                    var baked = new Mesh();
                    smr.BakeMesh(baked, true);
                    var copy = new GameObject("Frozen " + smr.name);
                    copy.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                    copy.AddComponent<MeshFilter>().sharedMesh = baked;
                    copy.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                    frozen.Add(copy);
                    smr.enabled = false;
                }
                cam.transform.position = eyes + fwd * size * 9f + Vector3.up * size * 0.6f;
                cam.transform.LookAt(eyes - Vector3.up * size * 0.9f);
                tiles.Add(Grab(cam, 480, 480));
                foreach (var f in frozen)
                {
                    Object.DestroyImmediate(f.GetComponent<MeshFilter>().sharedMesh);
                    Object.DestroyImmediate(f);
                }
                foreach (var smr in skins) smr.enabled = true;
            }
            Object.DestroyImmediate(go);
        }
        Save(dir + Tag + "_faces.png", tiles, 3);
        Object.DestroyImmediate(cam.gameObject);
        EditorApplication.Exit(0);
    }

    /// <summary>
    /// Every map: three views from where you spawn, one from high above, and the computer up close.
    /// Saves &lt;tag&gt;_map_school.png, _map_forest.png and _map_bigforest.png.
    /// </summary>
    /// <summary>The five monsters in a studio lit like the mine: front and back three-quarter views and a close look at
    /// each weapon, from the same posed statues the monster lab uses. Saves _monsters.png.</summary>
    public static void MonsterShots()
    {
        string dir = ShotDir();
        MonsterSetup.Import();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        QualitySettings.SetQualityLevel(QuestQuality, true);
        ShaderUtil.allowAsyncCompilation = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.2f, 0.19f, 0.2f);
        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        var key = new GameObject("Key").AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.1f;
        key.color = new Color(1f, 0.9f, 0.78f);
        key.transform.rotation = Quaternion.Euler(38f, 200f, 0f);
        key.shadows = LightShadows.Soft;
        var rim = new GameObject("Rim").AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.intensity = 0.8f;
        rim.color = new Color(0.55f, 0.65f, 1f);
        rim.transform.rotation = Quaternion.Euler(25f, 20f, 0f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale = Vector3.one * 6f;
        var fm = new Material(Shader.Find("Standard")) { color = new Color(0.12f, 0.11f, 0.1f) };
        floor.GetComponent<Renderer>().sharedMaterial = fm;
        var cam = NewCamera(34f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.075f, 0.09f);
        var tiles = new List<Texture2D>();
        for (int k = 0; k < MonsterKinds.Count; k++)
        {
            var prefab = MonsterSetup.Statue(k);
            if (!prefab) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = Vector3.zero;
            var b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            Vector3 mid = b.center;
            float size = b.extents.magnitude;
            foreach (var (yaw, up, dist) in new[] { (28f, 0.18f, 2.9f), (205f, 0.25f, 2.9f) })
            {
                Vector3 dirv = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                cam.transform.position = mid + dirv * size * dist + Vector3.up * size * up;
                cam.transform.LookAt(mid);
                tiles.Add(Grab(cam, 420, 520));
            }
            Transform weapon = null;                                              // the weapon up close
            foreach (Transform c in go.transform)
                if (c.name.StartsWith("W_") && (weapon == null || c.name.Contains(".R"))) weapon = c;
            var wb = weapon ? weapon.GetComponent<Renderer>().bounds : new Bounds(mid + Vector3.up * size * 0.3f, Vector3.one * 0.3f);
            if (weapon)
                foreach (Transform c in go.transform)
                    if (c.name.StartsWith("W_") && c.name.Contains(weapon.name.Contains(".R") ? ".R" : ".L")) wb.Encapsulate(c.GetComponent<Renderer>().bounds);
            Vector3 wpos = wb.center;
            Vector3 side = (wpos - mid);
            side.y = 0f;
            side = side.sqrMagnitude > 1e-4f ? side.normalized : Vector3.right;
            cam.transform.position = wpos + (Vector3.forward * 0.85f + side * 0.35f + Vector3.up * 0.3f).normalized * Mathf.Max(wb.extents.magnitude * 2.6f, 0.5f);
            cam.transform.LookAt(wpos);
            tiles.Add(Grab(cam, 420, 520));
            Object.DestroyImmediate(go);
        }
        Save(dir + Tag + "_monsters.png", tiles, 3);
        Debug.Log("[GorillaShots] monsters saved to " + dir);
        EditorApplication.Exit(0);
    }

    /// <summary>A gorilla and QUAKE killed (head gone) and left to the ragdoll: before, falling, down, and back to
    /// life. Physics is stepped by hand in the editor. Saves _ragdoll.png.</summary>
    public static void RagdollShots()
    {
        string dir = ShotDir();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        QualitySettings.SetQualityLevel(QuestQuality, true);
        ShaderUtil.allowAsyncCompilation = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.48f);
        RenderSettings.skybox = null;
        var key = new GameObject("Key").AddComponent<Light>();
        key.type = LightType.Directional;
        key.intensity = 1.1f;
        key.shadows = LightShadows.Soft;
        key.transform.rotation = Quaternion.Euler(50f, 160f, 0f);
        var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ground.transform.position = new Vector3(0f, -0.5f, 0f);
        ground.transform.localScale = new Vector3(30f, 1f, 30f);
        ground.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = new Color(0.32f, 0.3f, 0.27f) };
        var cam = NewCamera(38f);
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
        cam.transform.position = new Vector3(1.0f, 1.6f, -4.6f);
        cam.transform.LookAt(new Vector3(1.0f, 0.45f, 0f));
        var bodies = new List<(GameObject go, ApeAvatar av)>();
        foreach (var (path, x, scale) in new[] { ("Assets/Gorilla/Model/Ape_PlayerModel.fbx", 0f, 0.66f), ("Assets/Gorilla/Model/Monsters/Monster_Hammer.fbx", 2.0f, 0.66f * 1.35f) })
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.transform.position = new Vector3(x, 0.05f, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            go.transform.localScale = Vector3.one * scale;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.name == "head") t.localScale = Vector3.one * 0.001f;          // killed: the head is gone
            var av = go.AddComponent<ApeAvatar>();
            av.model = go.transform;
            bodies.Add((go, av));
        }
        var tiles = new List<Texture2D>();
        void Shot()
        {
            var frozen = new List<GameObject>();
            foreach (var (go, _) in bodies)
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var baked = new Mesh();
                    smr.BakeMesh(baked, true);
                    var copy = new GameObject("Frozen");
                    copy.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
                    copy.AddComponent<MeshFilter>().sharedMesh = baked;
                    copy.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
                    frozen.Add(copy);
                    smr.enabled = false;
                }
            tiles.Add(Grab(cam, 640, 400));
            foreach (var f in frozen) Object.DestroyImmediate(f);
            foreach (var (go, _) in bodies)
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.enabled = true;
        }
        Shot();
        Physics.simulationMode = SimulationMode.Script;
        var rags = new List<Ragdoll>();
        foreach (var (go, av) in bodies) rags.Add(Ragdoll.Begin(av, new Vector3(0.3f, 1.1f, 1.8f), null));
        for (int i = 0; i < 24; i++) Physics.Simulate(1f / 60f);
        Shot();
        for (int i = 0; i < 120; i++) Physics.Simulate(1f / 60f);
        Shot();
        foreach (var r in rags) if (r) r.Stop();
        Shot();
        Physics.simulationMode = SimulationMode.FixedUpdate;
        Save(dir + Tag + "_ragdoll.png", tiles, 2);
        Debug.Log("[GorillaShots] ragdoll saved to " + dir);
        EditorApplication.Exit(0);
    }

    public static void MapShots()
    {
        string dir = ShotDir();
        foreach (var (path, name) in new[] { ("Assets/Gorilla/GorillaTest.unity", "school"), ("Assets/Gorilla/GorillaForest.unity", "forest"), ("Assets/Gorilla/GorillaBigForest.unity", "bigforest") })
        {
            if (!File.Exists(path)) continue;
            EditorSceneManager.OpenScene(path);
            QualitySettings.SetQualityLevel(QuestQuality, true);
            ShaderUtil.allowAsyncCompilation = false;
            foreach (var f in Object.FindObjectsByType<FitText>())                         // shrink text to fit, as the game does
            {
                var mr = f.GetComponent<MeshRenderer>();
                Vector3 b = mr.localBounds.size;
                if (b.x > 1e-5f && b.y > 1e-5f) f.transform.localScale = Vector3.one * Mathf.Min(f.size.x / b.x, f.size.y / b.y);
            }
            var loco = Object.FindAnyObjectByType<ApeLocomotion>();
            foreach (var r in Object.FindObjectsByType<Renderer>())                        // not your own body
                if (r.GetComponentInParent<ApeLocomotion>()) r.enabled = false;
            Vector3 spawn = loco ? loco.transform.position : Vector3.zero;
            Vector3 fwd = loco ? Flat(loco.transform.forward) : Vector3.forward;
            var cam = NewCamera(72f);
            var tiles = new List<Texture2D>();
            foreach (float yaw in new[] { 0f, 120f, -120f })
            {
                Vector3 e = spawn + Vector3.up * 1.3f;
                cam.transform.position = e;
                cam.transform.rotation = Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * fwd + Vector3.down * 0.08f);
                tiles.Add(Grab(cam, W, H));
            }
            var pc = Object.FindAnyObjectByType<GorillaComputer>();
            if (pc)
            {
                Vector3 c = pc.transform.position + Vector3.up * 1.2f;
                cam.transform.position = c - pc.transform.forward * 1.6f + Vector3.up * 0.35f;
                cam.transform.LookAt(c);
                tiles.Add(Grab(cam, W, H));
            }
            // from high above: everything above ground level (the mine far below is left out)
            var world = Object.FindAnyObjectByType<CaveWorld>(FindObjectsInactive.Include);
            Bounds all = new Bounds(spawn, Vector3.one);
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer || (world && r.transform.IsChildOf(world.transform))) continue;
                if (r.bounds.size.magnitude > 2000f || r.bounds.center.y < spawn.y - 60f) continue;
                all.Encapsulate(r.bounds);
            }
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            float span = Mathf.Max(all.size.x, all.size.z);
            cam.farClipPlane = span * 4f;
            cam.transform.position = all.center + new Vector3(-0.55f, 0.75f, -0.55f).normalized * span * 0.95f;
            cam.transform.LookAt(all.center);
            tiles.Add(Grab(cam, W, H));
            RenderSettings.fog = fog;
            Save(dir + Tag + "_map_" + name + ".png", tiles, tiles.Count > 4 ? 3 : 2);
            Object.DestroyImmediate(cam.gameObject);
        }
        EditorApplication.Exit(0);
    }

    /// <summary>
    /// The mine's door in the Big Forest from above and from eight sides, with coloured balls on the door (red),
    /// the walk-in box (green) and where you come back out (blue). Saves &lt;tag&gt;_door_check.png.
    /// </summary>
    public static void DoorShots()
    {
        string dir = ShotDir();
        EditorSceneManager.OpenScene("Assets/Gorilla/GorillaBigForest.unity");
        QualitySettings.SetQualityLevel(QuestQuality, true);
        ShaderUtil.allowAsyncCompilation = false;
        var m = Marks();
        if (!m.TryGetValue("Mine Entrance", out var door)) { Debug.LogError("[GorillaShots] no mine door"); EditorApplication.Exit(1); return; }
        foreach (var sign in door.GetComponentsInChildren<MineSign>()) sign.Build();
        Canvas.ForceUpdateCanvases();
        GameObject Ball(Vector3 at, Color c)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            b.transform.position = at;
            b.transform.localScale = Vector3.one * 0.6f;
            var mat = new Material(Shader.Find("Unlit/Color")) { color = c };
            b.GetComponent<Renderer>().sharedMaterial = mat;
            return b;
        }
        Ball(door.position + Vector3.up * 1f, Color.red);
        if (m.TryGetValue("Into The Mine", out var inside)) Ball(inside.position, Color.green);
        if (m.TryGetValue("Out Here", out var outHere)) Ball(outHere.position + Vector3.up * 1f, Color.blue);
        Debug.Log("[GorillaShots] door at " + door.position + " facing " + door.forward + (inside ? ", walk-in box at " + inside.position : "") + (outHere ? ", come out at " + outHere.position : ""));
        var cam = NewCamera(70f);
        var tiles = new List<Texture2D>();
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false;
        cam.orthographic = true;
        cam.orthographicSize = 14f;
        cam.transform.SetPositionAndRotation(door.position + Vector3.up * 60f, Quaternion.LookRotation(Vector3.down, door.forward));
        tiles.Add(Grab(cam, W, H));
        cam.orthographic = false;
        RenderSettings.fog = fog;
        for (int k = 0; k < 8; k++)
        {
            Vector3 d = Quaternion.Euler(0f, k * 45f, 0f) * door.forward;
            Vector3 eye = door.position + d * 6f;
            if (Physics.Raycast(eye + Vector3.up * 20f, Vector3.down, out var hit, 40f)) eye = hit.point;
            cam.transform.position = eye + Vector3.up * 1.6f;
            cam.transform.LookAt(door.position + Vector3.up * 1.5f);
            tiles.Add(Grab(cam, W, H));
        }
        Save(dir + Tag + "_door_check.png", tiles, 3);
        Object.DestroyImmediate(cam.gameObject);
        EditorApplication.Exit(0);
    }

    public static void ForestShots()
    {
        string dir = ShotDir();
        EditorSceneManager.OpenScene("Assets/Gorilla/GorillaBigForest.unity");
        QualitySettings.SetQualityLevel(QuestQuality, true);
        ShaderUtil.allowAsyncCompilation = false;
        var m = Marks();
        foreach (var r in Object.FindObjectsByType<Renderer>())                // the player's own body and the computer's
            if (r.GetComponentInParent<ApeLocomotion>() || r.GetComponent<TextMesh>()) r.enabled = false;   // unshrunk text
        var views = new List<(Vector3 eye, Vector3 at)>();
        const float Eye = 1.15f;
        if (m.TryGetValue("SPAWN", out var sp) && m.TryGetValue("SPAWN_LOOK", out var sl))
        {
            Vector3 e = sp.position + Vector3.up * (Eye - 0.15f);
            Vector3 f = Flat(sl.position - sp.position);
            views.Add((e, e + f * 10f));
            views.Add((e, e + Quaternion.Euler(0f, 120f, 0f) * f * 10f));
            views.Add((e, e + Quaternion.Euler(0f, -120f, 0f) * f * 10f + Vector3.up * 1.5f));
        }
        foreach (var c in new[] { "CAM_A", "CAM_B", "CAM_C" })
            if (m.ContainsKey(c) && m.ContainsKey(c + "_T")) views.Add((m[c].position, m[c + "_T"].position));
        // toward the sun from the spawn (it sets in the fog), and into two of the glades (Blender map coordinates)
        var sunLight = RenderSettings.sun;
        if (sunLight && m.TryGetValue("SPAWN", out var sp2))
        {
            Vector3 e = sp2.position + Vector3.up * (Eye - 0.15f);
            views.Add((e, e + Flat(-sunLight.transform.forward) * 10f + Vector3.up * 1.2f));
        }
        if (m.ContainsKey("CAL_O") && m.ContainsKey("CAL_X") && m.ContainsKey("CAL_Y"))
        {
            Vector3 o = m["CAL_O"].position, ax = m["CAL_X"].position - o, ay = m["CAL_Y"].position - o;
            Vector3 Map(float bx, float by)
            {
                Vector3 p = o + ax * bx + ay * by;
                return Physics.Raycast(p + Vector3.up * 60f, Vector3.down, out var hit, 120f) ? hit.point : p;
            }
            foreach (var (gx, gy, fx, fy) in new[] { (28f, 6f, 16f, 2f), (-26f, 30f, -14f, 24f) })
                views.Add((Map(fx, fy) + Vector3.up * Eye, Map(gx, gy) + Vector3.up * 1.5f));
        }
        foreach (var n in new[] { "FIRE", "LAMP", "CAVE" })
        {
            if (!m.TryGetValue(n, out var t)) continue;
            Vector3 from = t.position + new Vector3(4.5f, 0f, -4.5f);
            if (Physics.Raycast(from + Vector3.up * 30f, Vector3.down, out var hit, 60f)) from = hit.point;
            views.Add((from + Vector3.up * Eye, t.position + Vector3.up * 0.6f));
        }
        var cam = NewCamera(70f);
        var tiles = new List<Texture2D>();
        foreach (var (eye, at) in views)
        {
            cam.transform.position = eye;
            cam.transform.LookAt(at);
            tiles.Add(Grab(cam, W, H));
        }
        Save(dir + Tag + "_forest_views.png", tiles, 3);

        // the whole map from above, no fog, everything at full detail
        RenderSettings.fog = false;
        QualitySettings.lodBias = 30f;
        cam.orthographic = true;
        cam.orthographicSize = 142f;
        cam.transform.SetPositionAndRotation(new Vector3(0f, 250f, 0f), Quaternion.Euler(90f, 0f, 0f));
        cam.farClipPlane = 600f;
        Save(dir + Tag + "_forest_map.png", new List<Texture2D> { Grab(cam, 1024, 1024) }, 1);
        Object.DestroyImmediate(cam.gameObject);
        EditorApplication.Exit(0);
    }

    // ------------------------------------------------------------------ mine rules test (play mode)
    /// <summary>
    /// Plays the mine's rules for real in the Big Forest scene: breaks veins, takes the pieces (and tries to take the
    /// same piece twice), fills the backpack past full, crushes, stashes, buys and gets caught, checking after each
    /// step that ore and money only ever move, never appear twice. Writes PASS/FAIL lines to the log.
    /// </summary>
    public static void CaveTest()
    {
        SessionState.SetBool(TestKey, true);
        SessionState.SetString(TestKey + ".dir", ShotDir());
        EditorSceneManager.OpenScene("Assets/Gorilla/GorillaBigForest.unity");
        EditorApplication.EnterPlaymode();
    }

    static int s_TestStep, s_Fails;
    static float s_TestAt;
    static double s_TestDeadline;
    static int s_BagBefore, s_PiecesBroken;

    static void Check(bool ok, string what)
    {
        if (!ok) s_Fails++;
        Debug.Log("[CaveTest] " + (ok ? "PASS " : "FAIL ") + what);
    }

    static void CaveTestTick()
    {
        if (s_TestDeadline == 0) s_TestDeadline = EditorApplication.timeSinceStartup + 240;
        if (EditorApplication.timeSinceStartup > s_TestDeadline)
        {
            Debug.LogError("[CaveTest] timed out at step " + s_TestStep);
            EditorApplication.Exit(1);
        }
        if (!EditorApplication.isPlaying) return;
        float t = Time.timeSinceLevelLoad;
        var world = CaveWorld.Instance;
        var loco = Object.FindAnyObjectByType<ApeLocomotion>();
        try
        {
            switch (s_TestStep)
            {
                case 0:                                                     // walk into the mine door like a player would
                    if (t < 1.5f || !world || !loco) return;
                    CavePortal door = null;
                    foreach (var p in Object.FindObjectsByType<CavePortal>()) if (p.intoCave) door = p;
                    Check(door != null, "the Big Forest has a door into the mine");
                    if (door)
                    {
                        Vector3 off = loco.head.position - loco.transform.position;
                        loco.Teleport(door.transform.position - off);
                    }
                    s_TestStep = 100;
                    s_TestAt = t;
                    break;
                case 100:
                    if (t - s_TestAt < 2.5f) return;
                    var fade = GameObject.Find("Cave Fade");
                    Check(world.Inside, "walking into the door takes you into the mine");
                    Check(!fade || !fade.GetComponent<Renderer>().enabled, "the screen fades back in after the door (no black)");
                    CaveSave.ResetForTest();
                    world.SetInside(true);
                    Check(world.Inside && !world.forestRoots[0].activeSelf, "going in hides the forest and shows the mine");
                    Check(CaveSave.Money == 0 && CaveSave.BagCount == 0 && CaveSave.Level == 1, "a new save starts empty at level 1");
                    s_TestStep = 1;
                    s_TestAt = t;
                    break;
                case 1:                                                     // break every coal and iron vein we can find (8 of them)
                    int broken = 0;
                    foreach (var n in world.nodes)
                    {
                        if (broken >= 8 || n.Broken || CaveSave.ToolNeeded[(int)n.ore] > 0) continue;
                        world.Hit(n, 1000f);
                        Check(n.Broken, "vein " + n.id + " (" + n.ore + ") breaks once it has taken enough");
                        world.Hit(n, 1000f);                                  // hitting a broken vein does nothing
                        broken++;
                    }
                    s_PiecesBroken = Object.FindObjectsByType<OreChunk>().Length;
                    Check(s_PiecesBroken >= 8, "the veins dropped pieces of ore (" + s_PiecesBroken + ")");
                    s_TestStep = 2;
                    s_TestAt = t;
                    break;
                case 2:                                                     // bring every piece to the player's hand
                    if (t - s_TestAt < 0.8f) return;
                    foreach (var c in Object.FindObjectsByType<OreChunk>())
                    {
                        var rb = c.GetComponent<Rigidbody>();
                        if (rb) rb.isKinematic = true;
                        c.transform.position = loco.rightHand.position;
                    }
                    s_TestStep = 3;
                    s_TestAt = t;
                    break;
                case 3:
                    if (t - s_TestAt < 1.0f) return;
                    int expect = Mathf.Min(s_PiecesBroken, CaveSave.Capacity);
                    Check(CaveSave.BagCount == expect, "every piece within reach went in the backpack once (" + CaveSave.BagCount + " of " + expect + ", room " + CaveSave.Capacity + ")");
                    s_BagBefore = CaveSave.BagCount;
                    // ask for pieces that were already taken: nothing more may arrive
                    for (int k = 0; k < 40; k++) world.Claim(k, Fusion.PlayerRef.None);
                    Check(CaveSave.BagCount == s_BagBefore, "asking again for pieces already taken adds nothing");
                    s_TestStep = 4;
                    s_TestAt = t;
                    break;
                case 4:                                                     // the backpack can't go past full
                    for (int k = 0; k < 40; k++) CaveSave.AddToBag(Ore.Coal, out _);
                    Check(CaveSave.BagCount == CaveSave.Capacity, "the backpack stops at full (" + CaveSave.BagCount + "/" + CaveSave.Capacity + ")");
                    int coal = CaveSave.Bag(Ore.Coal);
                    bool swapped = CaveSave.AddToBag(Ore.Gold, out int dropped);
                    Check(swapped && CaveSave.BagCount == CaveSave.Capacity && CaveSave.Bag(Ore.Gold) >= 1, "a better piece pushes out the cheapest when full (dropped " + (dropped >= 0 ? CaveSave.Names[dropped] : "none") + ")");
                    // stash: everything moves, nothing is copied
                    int total = CaveSave.BagCount + CaveSave.StashCount;
                    CaveSave.BagToStash();
                    Check(CaveSave.BagCount == 0 && CaveSave.StashCount == total, "PUT ALL moves the whole backpack into the stash");
                    CaveSave.StashToBag();
                    Check(CaveSave.BagCount == CaveSave.Capacity && CaveSave.BagCount + CaveSave.StashCount == total, "TAKE ALL takes back only what fits, and nothing is lost or copied");
                    CaveSave.BagToStash((int)Ore.Gold);
                    Check(CaveSave.Bag(Ore.Gold) == 0, "PUT one kind moves only that kind");
                    // crusher
                    int value = CaveSave.BagValue;
                    long money = CaveSave.Money;
                    var sold = new int[8];
                    int paid = CaveSave.SellBag(sold);
                    Check(paid == value && CaveSave.Money == money + value && CaveSave.BagCount == 0, "the crusher pays exactly what the backpack was worth ($" + paid + ")");
                    Check(CaveSave.SellBag(sold) == 0 && CaveSave.Money == money + value, "crushing an empty backpack pays nothing");
                    // shop
                    CaveSave.GiveForTest(100000);
                    long before = CaveSave.Money;
                    Check(CaveSave.WhyNot(CaveSave.Item.Tool, out int cost, out _) == "" && CaveSave.Buy(CaveSave.Item.Tool) && CaveSave.Money == before - cost && CaveSave.Tool == 1, "buying the stone pickaxe pays its price once");
                    Check(CaveSave.WhyNot(CaveSave.Item.Tool, out _, out _).StartsWith("NEEDS LEVEL") && !CaveSave.Buy(CaveSave.Item.Tool), "the iron pickaxe needs level 2");
                    Check(CaveSave.Buy(CaveSave.Item.Level) && CaveSave.Level == 2, "buying a level works");
                    Check(CaveSave.Buy(CaveSave.Item.Lamp) && CaveSave.Lamp && !CaveSave.Buy(CaveSave.Item.Lamp), "the head lamp can be bought once");
                    var gate = Object.FindObjectsByType<CaveGate>();
                    int open = 0;
                    foreach (var gt in gate) if (gt.level <= CaveSave.Level && !gt.blockers[0].enabled) open++;
                    if (open < 1)
                        Debug.Log("[CaveTest] gates seen " + gate.Length + " (all " + Object.FindObjectsByType<CaveGate>(FindObjectsInactive.Include).Length
                                  + "), inside " + world.Inside + ", level " + CaveSave.Level);
                    Check(open >= 1, "level 2 opens the crystal caves gate");
                    // caught
                    CaveSave.AddToBag(Ore.Diamond, out _);
                    int stashBefore = CaveSave.StashCount;
                    CaveSave.LoseBag();
                    Check(CaveSave.BagCount == 0 && CaveSave.StashCount == stashBefore, "getting caught empties the backpack but not the stash");
                    s_TestStep = 5;
                    s_TestAt = t;
                    break;
                case 5:                                                     // veins grow back
                    world.RegrowSoonForTest();
                    s_TestStep = 6;
                    s_TestAt = t;
                    break;
                case 6:
                    if (t - s_TestAt < 3.5f) return;
                    int still = 0;
                    foreach (var n in world.nodes) if (n.Broken) still++;
                    Check(still == 0, "mined-out veins grow back (" + still + " still mined out)");
                    world.SetInside(false);
                    // the monster lab: buying needs level 5 and the money, you only wear what you own
                    var role = PlayerRole.Local;
                    Check(CaveSave.WhyNotMonster(2).StartsWith("NEEDS LEVEL") && !CaveSave.BuyMonster(2), "a monster can't be bought before level 5");
                    CaveSave.GiveForTest(60000);
                    while (CaveSave.Level < CaveSave.MaxLevel && CaveSave.Buy(CaveSave.Item.Level)) { }
                    long m0 = CaveSave.Money;
                    Check(CaveSave.BuyMonster(2) && CaveSave.Money == m0 - MonsterKinds.Price[2] && CaveSave.OwnsMonster(2) && CaveSave.MonsterKind == 2 && !CaveSave.BuyMonster(2),
                          "QUAKE costs its price once, and you wear it");
                    Check(!CaveSave.SelectMonster(4) && CaveSave.SelectMonster(0) && CaveSave.MonsterKind == 0, "you can only wear monsters you own");
                    if (role) Check(role.Wear(2) && role.Kind == 2 && role.Wear(0) && role.Kind == 0, "wearing a monster you own makes it yours");
                    var lab = Object.FindAnyObjectByType<MonsterLab>(FindObjectsInactive.Include);
                    Check(lab && lab.statues != null && lab.statues.Length == MonsterKinds.Count, "the mine has its monster lab");
                    Check(!world.Inside && world.forestRoots[0].activeSelf, "coming out shows the forest again");
                    Debug.Log("[CaveTest] DONE, " + (s_Fails == 0 ? "ALL PASSED" : s_Fails + " FAILED"));
                    SessionState.SetBool(TestKey, false);
                    EditorApplication.update -= CaveTestTick;
                    EditorApplication.Exit(s_Fails == 0 ? 0 : 2);
                    break;
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError("[CaveTest] " + e);
            EditorApplication.Exit(1);
        }
    }

    // ------------------------------------------------------------------ gore (play mode)
    public static void GoreShots()
    {
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rebuildNpc") >= 0) GorillaSetup.BuildNpcOnly();
        SessionState.SetBool(GoreKey, true);
        SessionState.SetString(GoreKey + ".dir", ShotDir());
        SessionState.SetString(GoreKey + ".tag", Tag);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        QualitySettings.SetQualityLevel(QuestQuality, true);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(38f, 160f, 0f);
        sun.intensity = 1.05f;
        sun.color = new Color(1f, 0.95f, 0.88f);
        sun.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.46f, 0.48f, 0.54f);
        RenderSettings.ambientEquatorColor = new Color(0.33f, 0.32f, 0.31f);
        RenderSettings.ambientGroundColor = new Color(0.12f, 0.1f, 0.09f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.transform.localScale = Vector3.one * 3f;
        floor.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Standard")) { color = new Color(0.36f, 0.34f, 0.32f) };
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Gorilla/GorillaNPC.prefab");
        var a = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        a.name = "NPC Split";
        a.transform.SetPositionAndRotation(new Vector3(0f, -0.19f, 0f), Quaternion.identity);
        var b = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        b.name = "NPC Head";
        b.transform.SetPositionAndRotation(new Vector3(3f, -0.19f, 0f), Quaternion.identity);
        EditorApplication.EnterPlaymode();
    }

    static int s_Stage;
    static double s_Deadline;
    static float s_SplitAt;
    static Rigidbody[] s_Halves;
    static Vector3[] s_Start;
    static Vector3 s_Axis, s_Center, s_Fwd;
    static Rigidbody s_Head, s_HeadTorso;
    static GorillaNPC s_SplitNpc;
    static Vector3 s_Neck, s_NeckOut, s_HeadCap;
    static readonly List<Texture2D> s_Tiles = new List<Texture2D>();
    static Camera s_Cam;
    static readonly float[] Moments = { 0.12f, 0.35f, 0.7f, 1.6f };

    static void GoreTick()
    {
        if (s_Deadline == 0) s_Deadline = EditorApplication.timeSinceStartup + 240;
        if (EditorApplication.timeSinceStartup > s_Deadline)
        {
            Debug.LogError("[GorillaShots] gore shots timed out at stage " + s_Stage);
            EditorApplication.Exit(1);
        }
        if (!EditorApplication.isPlaying) return;
        float t = Time.timeSinceLevelLoad;
        try
        {
            if (s_Stage == 0 && t > 1.2f) Begin();
            else if (s_Stage >= 1 && s_Stage <= Moments.Length)
            {
                Pull(t);
                if (t >= s_SplitAt + Moments[s_Stage - 1])
                {
                    Shoot(s_Center + s_Fwd * 1.05f + Vector3.up * 0.28f, s_Center + Vector3.up * 0.02f, 52f);
                    s_Stage++;
                }
            }
            else if (s_Stage == Moments.Length + 1)
            {
                Pull(t);
                Closeups();
                SaveAndQuit();
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError("[GorillaShots] " + e);
            EditorApplication.Exit(1);
        }
    }

    static void Begin()
    {
        s_Cam = NewCamera(50f);
        GorillaNPC split = null, headNpc = null;
        foreach (var n in Object.FindObjectsByType<GorillaNPC>())
            if (n.name == "NPC Split") split = n; else headNpc = n;

        // head rip: keep the body standing so the neck stump can be photographed
        if (headNpc)
        {
            foreach (var p in headNpc.GetComponentsInChildren<GorePart>())
            {
                if (p.kind != GorePart.Kind.Head) continue;
                Vector3 neck = Vector3.zero;
                int k = 0;
                foreach (var s in p.stumpPoints ?? new Transform[0]) if (s) { neck += s.position; k++; }
                s_Neck = k > 0 ? neck / k : p.transform.position;
                s_Head = p.GetComponent<Rigidbody>();
                s_HeadTorso = headNpc.torso;
                s_NeckOut = s_HeadTorso ? (s_Neck - s_HeadTorso.worldCenterOfMass).normalized : Vector3.up;
                s_HeadCap = s_Head ? s_Head.transform.InverseTransformDirection(s_Neck - s_Head.worldCenterOfMass).normalized : Vector3.down;
                p.Rip(0f);
                break;
            }
            if (s_HeadTorso) s_HeadTorso.isKinematic = true;
            if (s_Head)
            {
                s_Head.isKinematic = true;
                s_Head.transform.position = headNpc.transform.position + new Vector3(0.9f, 0.9f, 0.4f);
            }
        }

        // torn in half, with nobody holding it: the halves are then pulled apart the way two hands would
        s_SplitNpc = split;
        if (split)
        {
            s_Fwd = Flat(split.transform.forward);
            foreach (var spot in split.GetComponentsInChildren<NpcGoreSpot>(true))
                if (spot.kind == NpcGoreSpot.Kind.Torso) { spot.TearOut(null, null, null); break; }
            var halves = new List<Rigidbody>();
            foreach (var rb in Object.FindObjectsByType<Rigidbody>())
                if (rb.name == "Torn Half") halves.Add(rb);
            s_Halves = halves.ToArray();
            s_Start = new Vector3[s_Halves.Length];
            s_Center = Vector3.zero;
            for (int i = 0; i < s_Halves.Length; i++)
            {
                s_Halves[i].isKinematic = true;
                s_Start[i] = s_Halves[i].position;
                s_Center += s_Start[i] / s_Halves.Length;
            }
            s_Axis = s_Halves.Length == 2 ? Flat(s_Start[0] - s_Start[1]) : Vector3.right;
            Debug.Log("[GorillaShots] halves " + s_Halves.Length);
        }
        s_SplitAt = Time.timeSinceLevelLoad;
        s_Stage = 1;
    }

    static void Pull(float t)
    {
        if (s_Halves == null) return;
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - s_SplitAt) / 1.1f));
        for (int i = 0; i < s_Halves.Length; i++)
        {
            if (!s_Halves[i]) continue;
            Vector3 dir = Flat(s_Start[i] - s_Center);
            s_Halves[i].transform.position = s_Start[i] + dir * 0.2f * k + Vector3.up * 0.04f * k;
        }
    }

    static void Shoot(Vector3 eye, Vector3 at, float fov)
    {
        s_Cam.fieldOfView = fov;
        s_Cam.transform.position = eye;
        s_Cam.transform.LookAt(at);
        s_Tiles.Add(Grab(s_Cam, W, H));
    }

    static void Closeups()
    {
        // three-quarter view onto one cut face, then straight onto it with the other half out of the way
        if (s_Halves != null && s_Halves.Length == 2 && s_Halves[0] && s_Halves[1])
        {
            Vector3 faceB = s_Halves[1].worldCenterOfMass;
            Shoot(s_Center + s_Axis * 0.55f + s_Fwd * 0.75f + Vector3.up * 0.25f, faceB + s_Axis * 0.05f, 48f);
            foreach (var r in s_Halves[0].GetComponentsInChildren<Renderer>()) r.enabled = false;
            Shoot(faceB + s_Axis * 0.75f + s_Fwd * 0.12f + Vector3.up * 0.1f, faceB + s_Axis * 0.05f, 46f);
            foreach (var r in s_Halves[0].GetComponentsInChildren<Renderer>()) r.enabled = true;
        }
        // what fell out, on the floor under the gap
        Vector3 floor = new Vector3(s_Center.x, 0.05f, s_Center.z);
        Shoot(floor + s_Fwd * 0.7f + Vector3.up * 0.45f, floor, 55f);
        foreach (var o in Object.FindObjectsByType<MeshFilter>())
            if (o.name.StartsWith("Organ")) Debug.Log("[GorillaShots] " + o.name + " at " + o.transform.position.ToString("F2") + " size " + o.GetComponent<Renderer>().bounds.size.ToString("F3"));
        // one of each organ side by side, up close
        if (s_SplitNpc)
        {
            var kinds = (GoreMeshes.Organ[])System.Enum.GetValues(typeof(GoreMeshes.Organ));
            for (int i = 0; i < kinds.Length; i++)
            {
                var o = new GameObject("Show " + kinds[i]);
                o.transform.SetPositionAndRotation(new Vector3(-5f + i * 0.17f, 0.07f, 0f), Quaternion.Euler(0f, 30f * i, 0f));
                o.AddComponent<MeshFilter>().sharedMesh = GoreMeshes.Get(kinds[i]);
                var mats = s_SplitNpc.organMaterials;
                o.AddComponent<MeshRenderer>().sharedMaterial = mats != null && i < mats.Length ? mats[i] : null;
            }
            Shoot(new Vector3(-5f + 0.34f, 0.32f, -0.42f), new Vector3(-5f + 0.34f, 0.06f, 0f), 50f);
        }
        // the neck stump on the body, and the ripped head's underside
        Vector3 outDir = s_NeckOut.sqrMagnitude > 0.5f ? s_NeckOut : Vector3.up;
        Vector3 side = Vector3.Cross(outDir, Vector3.up).sqrMagnitude > 1e-3f ? Vector3.Cross(outDir, Vector3.up).normalized : Vector3.right;
        Shoot(s_Neck + outDir * 0.42f + s_Fwd * 0.18f + side * 0.08f, s_Neck, 46f);
        if (s_Head)
        {
            Vector3 cap = s_Head.transform.TransformDirection(s_HeadCap);
            Vector3 c = s_Head.worldCenterOfMass;
            Shoot(c + cap * 0.45f + Vector3.up * 0.08f, c + cap * 0.08f, 46f);
        }
    }

    static void SaveAndQuit()
    {
        string dir = SessionState.GetString(GoreKey + ".dir", ShotDir());
        string tag = SessionState.GetString(GoreKey + ".tag", "shot");
        Save(dir + tag + "_gore.png", s_Tiles, 4);
        SessionState.SetBool(GoreKey, false);
        EditorApplication.update -= GoreTick;
        EditorApplication.Exit(0);
    }
}
