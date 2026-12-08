using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The four buyable monsters (made by Ape_PlayerModel/monster_blender/monsters.py): imports their models and
/// materials (from the material list exported next to each model), wires each weapon part (W_bone_part) to follow
/// its bone and gives every weapon hand its MonsterArm, and bakes posed statues for the mine's monster lab.
/// </summary>
public static class MonsterSetup
{
    const string Dir = "Assets/Gorilla/Model/Monsters";

    [System.Serializable]
    class Spec
    {
        public string name;
        public float[] color;
        public float rough = 0.6f;
        public float metal;
        public string tex;
        public float[] emit;
        public string emit_tex;
        public bool clip;
        public float tile = 1f;
    }

    [System.Serializable]
    class Info
    {
        public Spec[] materials;
        public string[] rigid;
    }

    public static GameObject Asset(int kind)
    {
        if (kind <= 0) return AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Gorilla/Model/Monster_PlayerModel.fbx");
        return AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "/" + MonsterKinds.Models[kind] + ".fbx");
    }

    // ------------------------------------------------------------------ import
    public static void Import()
    {
        if (!Directory.Exists(Dir)) return;
        Directory.CreateDirectory(Dir + "/Materials");
        foreach (var json in Directory.GetFiles(Dir, "*.json"))
        {
            string fbx = json.Replace('\\', '/').Replace(".json", ".fbx");
            var mi = AssetImporter.GetAtPath(fbx) as ModelImporter;
            if (mi == null)
            {
                Debug.LogWarning("[MonsterSetup] no model for " + json);
                continue;
            }
            var info = JsonUtility.FromJson<Info>(File.ReadAllText(json));
            var made = new Dictionary<string, Material>();                 // first every material (fixing a texture
            foreach (var s in info.materials) made[s.name] = Make(s);      // re-imports it, which would drop links)
            mi = AssetImporter.GetAtPath(fbx) as ModelImporter;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var kv in made)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
            mi.SaveAndReimport();
        }
        AssetDatabase.SaveAssets();
    }

    static Texture2D Tex(string file, bool alpha)
    {
        if (string.IsNullOrEmpty(file)) return null;
        string p = Dir + "/Textures/" + file;
        if (AssetImporter.GetAtPath(p) is TextureImporter ti)
        {
            int max = file.Contains("Eye") || file.Contains("Chain") ? 512 : 1024;
            if (!ti.sRGBTexture || ti.maxTextureSize != max || ti.alphaIsTransparency != alpha || !ti.mipmapEnabled)
            {
                ti.sRGBTexture = true;
                ti.maxTextureSize = max;
                ti.alphaIsTransparency = alpha;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
    }

    static Material Make(Spec s)
    {
        string path = Dir + "/Materials/" + s.name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var std = Shader.Find("Standard");
        if (!m)
        {
            m = new Material(std);
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = std;
        Color c = s.color != null && s.color.Length >= 3 ? new Color(s.color[0], s.color[1], s.color[2]) : Color.white;
        m.color = c.gamma;                                   // Blender's colours are linear
        m.mainTexture = Tex(s.tex, s.clip);
        m.mainTextureScale = Vector2.one * (s.tile > 0f ? s.tile : 1f);
        m.SetFloat("_Glossiness", Mathf.Clamp01(1f - s.rough));
        m.SetFloat("_Metallic", s.metal);
        if (s.clip)
        {
            m.SetFloat("_Mode", 1f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", 0.5f);
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else
        {
            m.SetFloat("_Mode", 0f);
            m.SetOverrideTag("RenderType", "");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = -1;
        }
        if (s.emit != null && s.emit.Length >= 3 && (s.emit[0] + s.emit[1] + s.emit[2]) > 0f)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(s.emit[0], s.emit[1], s.emit[2]));
            m.SetTexture("_EmissionMap", Tex(s.emit_tex, false));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        else
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ weapons
    /// <summary>Make every W_bone_part follow its bone, and give each weapon hand a MonsterArm. For a mirror copy
    /// (or anything that only shows), pass the real body's arms as sources.</summary>
    public static MonsterArm[] Weapons(GameObject model, MonsterArm[] sources = null)
    {
        var root = model.transform;
        var parts = new List<(Transform t, string bone, string what)>();
        var bones = new Dictionary<string, Transform>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("W_"))
            {
                if (!bones.ContainsKey(t.name)) bones[t.name] = t;
                continue;
            }
            string rest = t.name.Substring(2);
            int us = rest.LastIndexOf('_');
            if (us > 0) parts.Add((t, rest.Substring(0, us), rest.Substring(us + 1)));
        }
        foreach (var p in parts)
        {
            if (!bones.TryGetValue(p.bone, out var b))
            {
                Debug.LogWarning("[MonsterSetup] " + model.name + ": no bone " + p.bone + " for " + p.t.name);
                continue;
            }
            p.t.SetParent(root, true);
            p.t.gameObject.AddComponent<BoneFollow>().Bind(b, root);
        }
        var arms = new List<MonsterArm>();
        foreach (var side in new[] { "L", "R" })
        {
            var mine = parts.Where(p => p.bone.EndsWith("." + side)).ToList();
            Transform Get(string what) => mine.FirstOrDefault(p => p.what == what).t;
            MonsterArm arm = null;
            Transform saw = Get("Saw"), drill = Get("Drill"), hammer = Get("Hammer");
            var claws = mine.Where(p => p.what == "Claw").Select(p => p.t).ToArray();
            if (saw)
            {
                var chain = Get("Chain");
                arm = saw.gameObject.AddComponent<MonsterArm>();
                arm.kind = MonsterArm.Kind.Saw;
                arm.chain = chain ? chain.GetComponent<Renderer>() : null;
                arm.blades = new[] { chain ? chain : saw };
            }
            else if (drill)
            {
                var bit = Get("Bit");
                arm = drill.gameObject.AddComponent<MonsterArm>();
                arm.kind = MonsterArm.Kind.Drill;
                arm.spinner = bit;
                arm.spinAxis = bit ? LongAxis(bit) : Vector3.right;
                arm.blades = new[] { bit ? bit : drill };
            }
            else if (hammer)
            {
                arm = hammer.gameObject.AddComponent<MonsterArm>();
                arm.kind = MonsterArm.Kind.Hammer;
                arm.blades = new[] { hammer };
            }
            else if (claws.Length > 0)
            {
                var main = claws.FirstOrDefault(c => c.name.Contains("index")) ?? claws[0];
                arm = main.gameObject.AddComponent<MonsterArm>();
                arm.kind = MonsterArm.Kind.Claws;
                arm.blades = claws;
            }
            if (!arm) continue;
            arm.right = side == "R";
            if (sources != null) arm.source = sources.FirstOrDefault(s => s && s.kind == arm.kind && s.right == arm.right);
            arms.Add(arm);
        }
        return arms.ToArray();
    }

    static Vector3 LongAxis(Transform t)
    {
        var mf = t.GetComponent<MeshFilter>();
        if (!mf || !mf.sharedMesh) return Vector3.right;
        Vector3 e = mf.sharedMesh.bounds.extents;
        return e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
    }

    // ------------------------------------------------------------------ statues
    /// <summary>A still, posed copy of a monster (arms forward, weapons up) as one prefab, for the lab and its cards.</summary>
    public static GameObject Statue(int kind)
    {
        var asset = Asset(kind);
        if (!asset) return null;
        Directory.CreateDirectory(Dir + "/Statues");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.transform.position = Vector3.zero;
        var follows = new List<BoneFollow>();
        Weapons(go);
        follows.AddRange(go.GetComponentsInChildren<BoneFollow>(true));
        Vector3 fwd = Pose(go.transform);
        var statue = new GameObject("Statue_" + MonsterKinds.Models[kind]);
        var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
        var mesh = new Mesh { name = MonsterKinds.Names[kind] + " statue" };
        smr.BakeMesh(mesh, true);
        string meshPath = Dir + "/Statues/" + MonsterKinds.Models[kind] + "_Statue.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);
        var body = new GameObject("Body");
        body.transform.SetParent(statue.transform, false);
        body.transform.SetPositionAndRotation(smr.transform.position, smr.transform.rotation);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        body.AddComponent<MeshRenderer>().sharedMaterials = smr.sharedMaterials;
        foreach (var f in follows)
        {
            float s = f.root.lossyScale.x;
            Vector3 pos = f.bone.position + f.bone.rotation * (f.offsetPos * s);
            Quaternion rot = f.bone.rotation * f.offsetRot;
            var part = new GameObject(f.name);
            part.transform.SetParent(statue.transform, false);
            part.transform.SetPositionAndRotation(pos, rot);
            part.transform.localScale = f.transform.lossyScale;
            part.AddComponent<MeshFilter>().sharedMesh = f.GetComponent<MeshFilter>().sharedMesh;
            part.AddComponent<MeshRenderer>().sharedMaterials = f.GetComponent<MeshRenderer>().sharedMaterials;
        }
        Object.DestroyImmediate(go);
        Quaternion face = Quaternion.FromToRotation(fwd, Vector3.forward);      // every statue looks down +Z
        foreach (Transform c in statue.transform)
            c.SetPositionAndRotation(face * c.position, face * c.rotation);
        string path = Dir + "/Statues/" + MonsterKinds.Models[kind] + "_Statue.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(statue, path);
        Object.DestroyImmediate(statue);
        return prefab;
    }

    /// <summary>Elbows out, forearms raised out to the sides: weapons on show, ready to swing.</summary>
    static Vector3 Pose(Transform root)
    {
        Transform F(string n) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n);
        var head = F("head");
        var eyeL = F("eye.L");
        var eyeR = F("eye.R");
        var chest = F("chest");
        if (!head || !eyeL || !eyeR || !chest) return Vector3.forward;
        Vector3 fwd = (eyeL.position + eyeR.position) * 0.5f - head.position;
        fwd.y = 0f;
        fwd.Normalize();
        foreach (var s in new[] { "L", "R" })
        {
            var up = F("upper_arm." + s);
            var lo = F("forearm." + s);
            var hand = F("hand." + s);
            if (!up || !lo || !hand) continue;
            Vector3 outward = up.position - chest.position;
            outward.y = 0f;
            outward = Vector3.ProjectOnPlane(outward, fwd).normalized;
            Vector3 a = (outward * 0.62f + Vector3.down * 0.72f + fwd * 0.22f).normalized;      // elbows out
            Vector3 b = (outward * 0.62f + Vector3.up * 0.18f + fwd * 0.62f).normalized;        // weapons out and up
            up.rotation = Quaternion.FromToRotation((lo.position - up.position).normalized, a) * up.rotation;
            lo.rotation = Quaternion.FromToRotation((hand.position - lo.position).normalized, b) * lo.rotation;
        }
        return fwd;
    }
}
