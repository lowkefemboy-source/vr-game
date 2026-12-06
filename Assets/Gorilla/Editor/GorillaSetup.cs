using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

/// <summary>
/// Builds the gorilla player prefab and a test scene.
/// Menu: Tools > Gorilla > Rebuild Gorilla Player and Test Scene.
/// Also runnable from the command line with -executeMethod GorillaSetup.BuildAll.
/// </summary>
public static class GorillaSetup
{
    const string Root = "Assets/Gorilla";
    const string Tex = Root + "/Model/textures/";
    const string MatDir = Root + "/Materials/";
    const int IgnoreRaycast = 2;
    const float ModelScale = 0.66f;      // gorilla size (1 = 1.25 m tall)
    static int s_FirstPersonLayer, s_MirrorLayer, s_GrabLayer;
    static GameObject s_NpcPrefab, s_Axe, s_Computer, s_NetPlayer;
    const float NpcScale = 0.8f;

    [MenuItem("Tools/Gorilla/Rebuild Gorilla Player and Test Scene")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh();
        s_FirstPersonLayer = EnsureLayer("FirstPersonBody");
        s_MirrorLayer = EnsureLayer("MirrorBody");
        s_GrabLayer = EnsureLayer("Grabbable");
        ConfigureTextures();
        var mats = CreateBodyMaterials();
        ConfigureModel(Root + "/Model/Ape_PlayerModel.fbx", mats);
        ConfigureModel(Root + "/Model/Ape_PlayerModel_Quest.fbx", mats);
        ConfigureMonster(Root + "/Model/Monster_PlayerModel.fbx", CreateMonsterMaterials());
        s_NpcPrefab = BuildNPC(mats);
        var prefab = BuildPlayer(Root + "/Model/Ape_PlayerModel.fbx", Root + "/GorillaPlayer.prefab");
        BuildPlayer(Root + "/Model/Ape_PlayerModel_Quest.fbx", Root + "/GorillaPlayer_Quest.prefab");
        s_Axe = BuildAxe();
        s_Computer = BuildComputer();
        s_NetPlayer = BuildNetPlayer();
        BuildForestScene(prefab, Root + "/GorillaForest.unity");
        BuildTestScene(prefab, Root + "/GorillaTest.unity");
        AssetDatabase.SaveAssets();
        Debug.Log("[GorillaSetup] Done: " + Root + "/GorillaTest.unity");
    }

    // ------------------------------------------------------------------ textures / materials
    static void ConfigureTextures()
    {
        Tune("Ape_Normal.png", ti => ti.textureType = TextureImporterType.NormalMap);
        Tune("Ape_MetallicSmoothness.png", ti => { ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; });
        Tune("Ape_AO.png", ti => ti.sRGBTexture = false);
        Tune("Ape_FurGray.png", ti => ti.sRGBTexture = true);
        Tune("Ape_SkinAlbedo.png", ti => ti.sRGBTexture = true);
        Tune("Monster_Fur.png", ti => ti.sRGBTexture = true);
        Tune("Monster_Skin.png", ti => ti.sRGBTexture = true);
        Tune("Ape_Eye.png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 1024; });
        Tune("Ape_Wound_Neck.png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 1024; });
        Tune("Ape_Wound_Arm.png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 1024; });
        Tune("Ape_Wound_Neck_N.png", ti => { ti.textureType = TextureImporterType.NormalMap; ti.maxTextureSize = 1024; });
        Tune("Ape_Wound_Arm_N.png", ti => { ti.textureType = TextureImporterType.NormalMap; ti.maxTextureSize = 1024; });
        Tune("Ape_Gore_Bone.png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 512; });
    }

    static void Tune(string file, System.Action<TextureImporter> edit)
    {
        var ti = AssetImporter.GetAtPath(Tex + file) as TextureImporter;
        if (ti == null) { Debug.LogWarning("[GorillaSetup] Missing texture " + file); return; }
        ti.maxTextureSize = 2048;
        edit(ti);
        ti.SaveAndReimport();
    }

    static Texture2D LoadTex(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + file);

    static Material GetOrCreateMat(string name)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find("Standard");
        return m;
    }

    static Material[] CreateBodyMaterials()
    {
        var fur = BodyMat("Ape_Fur", "Ape_FurGray.png", new Color32(0x67, 0x47, 0x35, 0xFF));
        var skin = BodyMat("Ape_Skin", "Ape_SkinAlbedo.png", Color.white);
        var eye = GetOrCreateMat("Ape_Eye");
        eye.SetTexture("_MainTex", LoadTex("Ape_Eye.png"));
        eye.SetColor("_Color", Color.white);
        eye.SetFloat("_Glossiness", 0.9f);
        eye.SetFloat("_Metallic", 0f);
        var teeth = GetOrCreateMat("Ape_Teeth");
        teeth.SetColor("_Color", new Color32(0xE6, 0xDF, 0xCB, 0xFF));
        teeth.SetFloat("_Glossiness", 0.7f);
        teeth.SetFloat("_Metallic", 0f);
        foreach (var m in new[] { fur, skin, eye, teeth }) EditorUtility.SetDirty(m);
        return new[] { fur, skin, eye, teeth };
    }

    static Material BodyMat(string name, string albedo, Color color)
    {
        var m = GetOrCreateMat(name);
        m.SetTexture("_MainTex", LoadTex(albedo));
        m.SetColor("_Color", color);
        m.SetTexture("_BumpMap", LoadTex("Ape_Normal.png"));
        m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", LoadTex("Ape_MetallicSmoothness.png"));
        m.EnableKeyword("_METALLICGLOSSMAP");
        m.SetFloat("_GlossMapScale", 1f);
        m.SetTexture("_OcclusionMap", LoadTex("Ape_AO.png"));
        m.SetFloat("_OcclusionStrength", 0.8f);
        return m;
    }

    static void ConfigureModel(string path, Material[] mats)
    {
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi == null) { Debug.LogWarning("[GorillaSetup] Missing model " + path); return; }
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        string[] names = { "Ape_Fur", "Ape_Skin", "Ape_Eye_Mat", "Ape_Teeth_Mat" };
        for (int i = 0; i < names.Length; i++)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), names[i]), mats[i]);
        mi.SaveAndReimport();
    }

    // ------------------------------------------------------------------ player prefab
    static GameObject BuildPlayer(string modelPath, string prefabPath)
    {
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (modelAsset == null) { Debug.LogWarning("[GorillaSetup] Missing model " + modelPath); return null; }

        var root = new GameObject("GorillaPlayer") { layer = IgnoreRaycast };
        var body = root.AddComponent<Rigidbody>();
        body.mass = 1f;
        body.useGravity = false;
        body.freezeRotation = true;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;

        var space = Child("TrackingSpace", root.transform, Vector3.zero);

        var head = Child("Head", space, new Vector3(0f, 0.8f, 0f));
        var cam = head.gameObject.AddComponent<Camera>();
        cam.nearClipPlane = 0.03f;
        cam.farClipPlane = 500f;
        cam.cullingMask = ~(1 << s_MirrorLayer);
        head.gameObject.tag = "MainCamera";
        head.gameObject.AddComponent<AudioListener>();
        var headTracker = head.gameObject.AddComponent<XRNodeTracker>();
        headTracker.node = XRNode.Head;
        headTracker.requestFloorOrigin = true;
        headTracker.updateBeforeRender = true;

        var headCol = Child("HeadCollider", head, Vector3.zero);
        headCol.gameObject.layer = IgnoreRaycast;
        var headSphere = headCol.gameObject.AddComponent<SphereCollider>();
        headSphere.radius = 0.11f;

        var leftCtrl = Child("LeftController", space, new Vector3(-0.25f, 0.85f, 0.3f));
        leftCtrl.gameObject.AddComponent<XRNodeTracker>().node = XRNode.LeftHand;
        var rightCtrl = Child("RightController", space, new Vector3(0.25f, 0.85f, 0.3f));
        rightCtrl.gameObject.AddComponent<XRNodeTracker>().node = XRNode.RightHand;

        var bodyCol = Child("BodyCollider", root.transform, new Vector3(0f, 0.55f, 0f));
        bodyCol.gameObject.layer = IgnoreRaycast;
        var capsule = bodyCol.gameObject.AddComponent<CapsuleCollider>();
        capsule.radius = 0.16f;
        capsule.height = 0.55f;
        capsule.direction = 1;

        var leftHand = Child("LeftHand", root.transform, new Vector3(-0.25f, 0.85f, 0.3f));
        var rightHand = Child("RightHand", root.transform, new Vector3(0.25f, 0.85f, 0.3f));

        var loco = root.AddComponent<ApeLocomotion>();
        loco.head = head;
        loco.leftController = leftCtrl;
        loco.rightController = rightCtrl;
        loco.leftHand = leftHand;
        loco.rightHand = rightHand;
        loco.headCollider = headSphere;
        loco.bodyCollider = capsule;
        loco.gravityScale = 0.7f;
        loco.bodyHeight = 0.55f;
        loco.jumpMultiplier = 1.2f;
        loco.maxJumpSpeed = 7f;
        loco.armLengthMultiplier = 1.35f;
        loco.groundFriction = 7f;
        loco.locomotionLayers = ~((1 << IgnoreRaycast) | (1 << s_GrabLayer));   // hands grab gorillas, not push off them
        loco.handRadius = 0.06f;

        var model = AddModel(modelAsset, "GorillaModel", root.transform, s_FirstPersonLayer);
        // Full-body copy (with head) that only mirrors see.
        var mirrorAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/Ape_PlayerModel_Quest.fbx");
        var mirrorCopy = AddModel(mirrorAsset ? mirrorAsset : modelAsset, "GorillaMirrorBody", root.transform, s_MirrorLayer);
        var mirrorBody = root.AddComponent<ApeMirrorBody>();
        mirrorBody.source = model.transform;
        mirrorBody.copy = mirrorCopy.transform;

        var avatar = root.AddComponent<ApeAvatar>();
        avatar.model = model.transform;
        avatar.head = head;
        avatar.leftHand = leftHand;
        avatar.rightHand = rightHand;
        avatar.maxArmStretch = 2.0f;   // hands always reach the controllers (gtag rule); long arms mean it rarely stretches

        foreach (var (hand, node) in new[] { (leftHand, XRNode.LeftHand), (rightHand, XRNode.RightHand) })
        {
            var grabber = hand.gameObject.AddComponent<HandGrabber>();
            grabber.node = node;
            grabber.grabLayers = 1 << s_GrabLayer;
            var tip = new GameObject("Fingertip") { layer = IgnoreRaycast };            // presses computer keys
            tip.transform.SetParent(hand, false);
            tip.transform.localPosition = new Vector3(0f, -0.015f, 0.1f);
            var tc = tip.AddComponent<SphereCollider>();
            tc.isTrigger = true;
            tc.radius = 0.014f;
            var tb = tip.AddComponent<Rigidbody>();
            tb.isKinematic = true;
            tb.useGravity = false;
            tip.AddComponent<Fingertip>().node = node;
        }
        var turn = root.AddComponent<ApeTurn>();
        turn.trackingSpace = space;
        turn.head = head;
        var role = root.AddComponent<PlayerRole>();
        role.gorillaDrivers = new Behaviour[] { avatar, mirrorBody };
        role.gorillaModels = new[] { model, mirrorCopy };
        var monsterAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/Monster_PlayerModel.fbx");
        if (monsterAsset)
        {
            var mModel = AddModel(monsterAsset, "MonsterModel", root.transform, s_FirstPersonLayer);
            var mCopy = AddModel(monsterAsset, "MonsterMirrorBody", root.transform, s_MirrorLayer);
            var mMirror = root.AddComponent<ApeMirrorBody>();
            mMirror.source = mModel.transform;
            mMirror.copy = mCopy.transform;
            var mAvatar = root.AddComponent<ApeAvatar>();
            mAvatar.model = mModel.transform;
            mAvatar.head = head;
            mAvatar.leftHand = leftHand;
            mAvatar.rightHand = rightHand;
            mAvatar.maxArmStretch = 2.0f;
            role.monsterDrivers = new Behaviour[] { mAvatar, mMirror };
            role.monsterModels = new[] { mModel, mCopy };
        }
        var fur = root.AddComponent<ApeFurColor>();
        var furRenderers = new System.Collections.Generic.List<Renderer>();
        foreach (var m in new[] { model, mirrorCopy })
            foreach (var r in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (r.name.StartsWith("Ape_Body")) furRenderers.Add(r);
        fur.apeRenderers = furRenderers.ToArray();

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ------------------------------------------------------------------ multiplayer
    /// <summary>How other players appear: synced head and hands driving a gorilla or monster avatar.</summary>
    static GameObject BuildNetPlayer()
    {
        var gAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/Ape_PlayerModel_Quest.fbx");
        if (!gAsset) gAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/Ape_PlayerModel.fbx");
        var mAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Model/Monster_PlayerModel.fbx");
        var root = new GameObject("NetPlayer");
        root.AddComponent<Fusion.NetworkObject>();
        var np = root.AddComponent<NetPlayer>();
        Transform Synced(string n)
        {
            var t = new GameObject(n).transform;
            t.SetParent(root.transform, false);
            t.gameObject.AddComponent<Fusion.NetworkTransform>();
            return t;
        }
        np.head = Synced("Head");
        np.leftHand = Synced("LeftHand");
        np.rightHand = Synced("RightHand");
        var avatar = new GameObject("Avatar").transform;
        avatar.SetParent(root.transform, false);
        np.avatarRoot = avatar;
        ApeAvatar Body(GameObject asset, string n)
        {
            var go = AddModel(asset, n, avatar, 0);
            var a = go.AddComponent<ApeAvatar>();
            a.model = go.transform;
            a.head = np.head;
            a.leftHand = np.leftHand;
            a.rightHand = np.rightHand;
            a.hideHeadForLocalPlayer = false;
            a.readControllerButtons = false;
            a.maxArmStretch = 2f;
            foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;
            return a;
        }
        np.gorillaAvatar = Body(gAsset, "GorillaModel");
        if (mAsset)
        {
            np.monsterAvatar = Body(mAsset, "MonsterModel");
            np.monsterAvatar.gameObject.SetActive(false);
        }
        var fur = root.AddComponent<ApeFurColor>();
        var furRenderers = new System.Collections.Generic.List<Renderer>();
        foreach (var r in np.gorillaAvatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            if (r.name.StartsWith("Ape_Body")) furRenderers.Add(r);
        fur.apeRenderers = furRenderers.ToArray();
        np.fur = fur;

        string veilPath = MatDir + "DeathVeil.mat";
        var veil = AssetDatabase.LoadAssetAtPath<Material>(veilPath);
        if (!veil)
        {
            veil = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(veil, veilPath);
        }
        veil.color = new Color(0.35f, 0f, 0f, 0.9f);
        EditorUtility.SetDirty(veil);
        np.deathMaterial = veil;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/NetPlayer.prefab");
        Object.DestroyImmediate(root);
        // Fusion only spawns prefabs that are in its prefab table.
        var util = System.Type.GetType("Fusion.Editor.NetworkProjectConfigUtilities, Fusion.Unity.Editor");
        var rebuild = util?.GetMethod("RebuildPrefabTable", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (rebuild != null) rebuild.Invoke(null, null);
        else Debug.LogWarning("[GorillaSetup] could not rebuild the Fusion prefab table");
        return prefab;
    }

    static void AddNetwork()
    {
        if (!s_NetPlayer) return;
        new GameObject("Network").AddComponent<GorillaNetwork>().playerPrefab = s_NetPlayer.GetComponent<Fusion.NetworkObject>();
    }

    static GameObject AddModel(GameObject asset, string name, Transform parent, int layer)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localScale = Vector3.one * ModelScale;
        var animator = go.GetComponent<Animator>();
        if (animator) animator.enabled = false;   // ApeAvatar / ApeMirrorBody pose the bones
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        return go;
    }

    static int EnsureLayer(string name)
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers = tagManager.FindProperty("layers");
        for (int i = 8; i < 32; i++)
            if (layers.GetArrayElementAtIndex(i).stringValue == name) return i;
        for (int i = 8; i < 32; i++)
        {
            var sp = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(sp.stringValue)) continue;
            sp.stringValue = name;
            tagManager.ApplyModifiedProperties();
            return i;
        }
        Debug.LogError("[GorillaSetup] No free layer for " + name);
        return 0;
    }

    static Transform Child(string name, Transform parent, Vector3 localPos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    // ------------------------------------------------------------------ monster model
    static Material[] CreateMonsterMaterials()
    {
        var fur = BodyMat("Monster_Fur", "Monster_Fur.png", Color.white);
        var skin = BodyMat("Monster_Skin", "Monster_Skin.png", Color.white);
        var eye = GetOrCreateMat("Monster_Eye");
        eye.SetTexture("_MainTex", LoadTex("Ape_Eye.png"));
        eye.SetColor("_Color", new Color(1f, 0.3f, 0.1f));
        eye.SetFloat("_Glossiness", 0.9f);
        eye.EnableKeyword("_EMISSION");
        eye.SetColor("_EmissionColor", new Color(2.4f, 0.4f, 0.05f));       // glowing eyes
        eye.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        var teeth = GetOrCreateMat("Monster_Teeth");
        teeth.SetColor("_Color", new Color(0.62f, 0.55f, 0.38f));
        teeth.SetFloat("_Glossiness", 0.5f);
        var bone = GetOrCreateMat("Monster_Bone");
        bone.SetColor("_Color", new Color(0.36f, 0.3f, 0.22f));
        bone.SetFloat("_Glossiness", 0.35f);
        foreach (var m in new[] { fur, skin, eye, teeth, bone }) EditorUtility.SetDirty(m);
        return new[] { fur, skin, eye, teeth, bone };
    }

    static void ConfigureMonster(string path, Material[] mats)
    {
        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi == null) { Debug.LogWarning("[GorillaSetup] Missing monster model " + path); return; }
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        string[] names = { "Monster_Fur", "Monster_Skin", "Monster_Eye", "Monster_Teeth", "Monster_Bone" };
        for (int i = 0; i < names.Length; i++)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), names[i]), mats[i]);
        mi.SaveAndReimport();
    }

    // ------------------------------------------------------------------ fire axe
    static GameObject BuildAxe()
    {
        var root = new GameObject("FireAxe") { layer = s_GrabLayer };
        var wood = SolidMat("Axe_Handle", new Color(0.5f, 0.33f, 0.18f), 0.35f, 0f);
        var red = SolidMat("Axe_Red", new Color(0.62f, 0.04f, 0.03f), 0.6f, 0.3f);
        var steel = SolidMat("Axe_Steel", new Color(0.72f, 0.72f, 0.74f), 0.75f, 0.9f);
        Prim(PrimitiveType.Cylinder, root, wood, new Vector3(0f, 0.45f, 0f), new Vector3(0.045f, 0.45f, 0.045f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, red, new Vector3(0.02f, 0.86f, 0f), new Vector3(0.2f, 0.07f, 0.035f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, steel, new Vector3(0.14f, 0.86f, 0f), new Vector3(0.06f, 0.15f, 0.018f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, red, new Vector3(-0.12f, 0.855f, 0f), new Vector3(0.11f, 0.03f, 0.025f), Quaternion.Euler(0f, 0f, -12f));
        var blade = new GameObject("Blade").transform;
        blade.SetParent(root.transform, false);
        blade.localPosition = new Vector3(0.17f, 0.86f, 0f);
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = 1.6f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        root.AddComponent<GoreWeapon>().blade = blade;
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/FireAxe.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    static void PlaceAxe(Transform parent, Vector3 pos)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(s_Axe);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos + Vector3.up * 0.03f, Quaternion.Euler(0f, Random.Range(0f, 360f), 90f));
    }

    // ------------------------------------------------------------------ the computer
    static GameObject BuildComputer()
    {
        var root = new GameObject("GorillaComputer");
        var desk = SolidMat("PC_Desk", new Color(0.3f, 0.21f, 0.14f), 0.3f, 0f);
        var beige = SolidMat("PC_Beige", new Color(0.74f, 0.71f, 0.63f), 0.4f, 0f);
        var dark = SolidMat("PC_Dark", new Color(0.12f, 0.12f, 0.13f), 0.4f, 0f);
        var green = SolidMat("PC_Green", new Color(0.2f, 0.55f, 0.25f), 0.4f, 0f);
        var redKey = SolidMat("PC_Red", new Color(0.62f, 0.14f, 0.1f), 0.4f, 0f);
        var orange = SolidMat("PC_Orange", new Color(0.8f, 0.45f, 0.1f), 0.4f, 0f);
        var screenMat = SolidMat("PC_Screen", new Color(0f, 0f, 0f), 0.9f, 0f);
        screenMat.EnableKeyword("_EMISSION");
        screenMat.SetColor("_EmissionColor", new Color(0f, 0.05f, 0.02f));
        Prim(PrimitiveType.Cube, root, desk, new Vector3(0f, 0.72f, 0.12f), new Vector3(1.1f, 0.04f, 0.62f), Quaternion.identity);
        foreach (var (x, z) in new[] { (-0.5f, -0.14f), (0.5f, -0.14f), (-0.5f, 0.38f), (0.5f, 0.38f) })
            Prim(PrimitiveType.Cube, root, desk, new Vector3(x, 0.35f, z), new Vector3(0.05f, 0.7f, 0.05f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, beige, new Vector3(0f, 1.0f, 0.3f), new Vector3(0.52f, 0.44f, 0.42f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, beige, new Vector3(0f, 0.765f, 0.3f), new Vector3(0.3f, 0.05f, 0.25f), Quaternion.identity);
        var scr = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(scr.GetComponent<Collider>());
        scr.transform.SetParent(root.transform, false);
        scr.transform.localPosition = new Vector3(0f, 1.02f, 0.088f);
        scr.transform.localScale = new Vector3(0.44f, 0.34f, 1f);
        scr.GetComponent<Renderer>().sharedMaterial = screenMat;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var text = Label(root.transform, "== ROOM ==\nROOM CODE: _\nSTATUS: OFFLINE\n\nTYPE A CODE, PRESS ENTER\nTO JOIN THAT ROOM.\nOPTION 1: JOIN PUBLIC", font, new Color(0.45f, 1f, 0.55f), 0.36f, 0.26f);
        text.transform.localPosition = new Vector3(-0.2f, 1.17f, 0.085f);
        text.anchor = TextAnchor.UpperLeft;
        var pc = root.AddComponent<GorillaComputer>();
        pc.screen = text;
        Prim(PrimitiveType.Cube, root, beige, new Vector3(-0.04f, 0.75f, -0.04f), new Vector3(0.8f, 0.02f, 0.36f), Quaternion.identity);
        const float k = 0.058f;
        void Key(string id, string label, float x, float z, float w, Material m, Color textColor)
        {
            var key = Prim(PrimitiveType.Cube, root, m, new Vector3(x, 0.77f, z), new Vector3(w, 0.02f, 0.048f), Quaternion.identity);
            key.name = "Key " + id;
            key.GetComponent<BoxCollider>().isTrigger = true;
            var ck = key.AddComponent<ComputerKey>();
            ck.key = id;
            ck.computer = pc;
            var t = Label(root.transform, label, font, textColor, w * 0.85f, 0.03f);
            t.transform.localPosition = new Vector3(x, 0.7815f, z);
            t.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }
        string[] rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
                Key(rows[r][c].ToString(), rows[r][c].ToString(), -0.2f + (c + r * 0.35f) * k, 0.09f - r * k, 0.048f, beige, Color.black);
        string[] pages = { "ROOM", "COLOR", "TURN", "MONSTER", "MAP" };
        for (int i = 0; i < pages.Length; i++)
            Key(pages[i], pages[i], -0.36f, 0.09f - i * k * 0.8f, 0.1f, dark, Color.white);
        Key("OPT1", "OPTION 1", -0.17f, 0.09f - 4 * k, 0.1f, orange, Color.black);
        Key("OPT2", "OPTION 2", -0.06f, 0.09f - 4 * k, 0.1f, orange, Color.black);
        Key("OPT3", "OPTION 3", 0.05f, 0.09f - 4 * k, 0.1f, orange, Color.black);
        Key("DEL", "DELETE", 0.16f, 0.09f - 4 * k, 0.1f, redKey, Color.white);
        Key("ENTER", "ENTER", 0.29f, 0.09f - 4 * k, 0.14f, green, Color.white);
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/GorillaComputer.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    static TextMesh Label(Transform parent, string text, Font font, Color color, float width, float height)
    {
        var go = new GameObject("Text");
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMesh>();
        t.font = font;
        t.fontSize = 48;
        t.characterSize = 0.1f;
        t.anchor = TextAnchor.MiddleCenter;
        t.color = color;
        t.text = text;
        go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        go.AddComponent<FitText>().size = new Vector2(width, height);
        return t;
    }

    static GameObject Prim(PrimitiveType type, GameObject root, Material m, Vector3 pos, Vector3 scale, Quaternion rot)
    {
        var go = GameObject.CreatePrimitive(type);
        go.layer = root.layer;
        go.transform.SetParent(root.transform, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = scale;
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    static Material SolidMat(string name, Color c, float gloss, float metal)
    {
        var m = GetOrCreateMat(name);
        m.SetColor("_Color", c);
        m.SetFloat("_Glossiness", gloss);
        m.SetFloat("_Metallic", metal);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Place(GameObject prefab, Transform parent, Vector3 pos, Vector3 facing)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Flat(facing)));
        return go;
    }

    // ------------------------------------------------------------------ night forest map
    static void BuildForestScene(GameObject playerPrefab, string scenePath)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var env = new GameObject("Environment").transform;
        GorillaMap.Build(env, LoadTex("Blood_Drop.png"));
        var sky = ShaderMat("Forest_NightSky", "Skybox/Procedural");
        sky.SetFloat("_SunSize", 0.045f);
        sky.SetFloat("_AtmosphereThickness", 0.5f);
        sky.SetColor("_SkyTint", new Color(0.15f, 0.2f, 0.35f));
        sky.SetColor("_GroundColor", new Color(0.03f, 0.03f, 0.04f));
        sky.SetFloat("_Exposure", 0.2f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.12f, 0.14f, 0.22f);
        RenderSettings.ambientEquatorColor = new Color(0.07f, 0.08f, 0.11f);
        RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.035f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.03f;
        RenderSettings.fogColor = new Color(0.03f, 0.04f, 0.065f);
        var moon = new GameObject("Moon").AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.6f, 0.7f, 1f);
        moon.intensity = 0.5f;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 0.8f;
        moon.transform.rotation = Quaternion.Euler(35f, 150f, 0f);
        RenderSettings.sun = moon;
        var frame = SolidMat("Forest_MirrorFrame", new Color(0.32f, 0.22f, 0.14f), 0.3f, 0f);
        BuildMirror(env, new Vector3(0f, 1.0f, 2.6f), new Vector3(0f, 0f, -1f), new Vector2(2.2f, 1.6f), frame);
        if (s_Computer) Place(s_Computer, env, new Vector3(2.2f, 0f, 0.4f), new Vector3(2.2f, 0f, 0.4f));
        if (s_Axe)
        {
            PlaceAxe(env, new Vector3(-2.3f, 0f, -1.7f));
            PlaceAxe(env, new Vector3(1.2f, 0f, -2.2f));
        }
        if (s_NpcPrefab != null)
        {
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(s_NpcPrefab);
            var pos = new Vector3(-1.9f, -0.19f, 0.8f);
            npc.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Flat(-pos)));
        }
        if (playerPrefab != null)
        {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.position = new Vector3(0f, 0.1f, 0f);
        }
        new GameObject("Horror Ambience").AddComponent<HorrorAmbience>();
        AddNetwork();
        EditorSceneManager.SaveScene(scene, scenePath);
    }

    // ------------------------------------------------------------------ test scene
    static void BuildTestScene(GameObject playerPrefab, string scenePath)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var env = new GameObject("Environment").transform;
        var pts = SchoolSetup.Build(env);                             // horror school (Blender model, see SchoolSetup)
        if (pts.ok) BuildMirror(env, pts.mirror, pts.mirrorNormal, new Vector2(2.44f, 0.94f), null);   // bathroom mirror
        if (pts.ok && s_Computer) Place(s_Computer, env, pts.pc, pts.pc - pts.pcFace);
        if (s_Axe) foreach (var a in pts.axes) PlaceAxe(env, a);
        if (s_NpcPrefab != null)
        {
            var npc = (GameObject)PrefabUtility.InstantiatePrefab(s_NpcPrefab);
            npc.transform.SetPositionAndRotation(pts.npc + Vector3.down * 0.19f, Quaternion.LookRotation(Flat(pts.npcLook - pts.npc)));
        }
        if (playerPrefab != null)
        {
            var player = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            player.transform.SetPositionAndRotation(pts.spawn + Vector3.up * 0.1f, Quaternion.LookRotation(Flat(pts.spawnLook - pts.spawn)));
        }
        new GameObject("Horror Ambience").AddComponent<HorrorAmbience>();
        AddNetwork();
        EditorSceneManager.SaveScene(scene, scenePath);
        SchoolSetup.Bake();
        EditorSceneManager.SaveScene(scene, scenePath);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    static void BuildMirror(Transform parent, Vector3 center, Vector3 normal, Vector2 size, Material frame)
    {
        string path = MatDir + "Mirror.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Gorilla/VRMirror"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = Shader.Find("Gorilla/VRMirror");
        EditorUtility.SetDirty(mat);

        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);   // visible side faces -Z
        quad.name = "Mirror";
        quad.transform.SetParent(parent, false);
        quad.transform.SetPositionAndRotation(center, Quaternion.LookRotation(-normal, Vector3.up));
        quad.transform.localScale = new Vector3(size.x, size.y, 1f);
        Object.DestroyImmediate(quad.GetComponent<Collider>());
        quad.GetComponent<Renderer>().sharedMaterial = mat;
        var mirror = quad.AddComponent<VRMirror>();
        mirror.reflectLayers = ~(1 << s_FirstPersonLayer);
        if (!frame) return;                                            // free-standing mirror gets a wooden frame
        var f = new GameObject("Mirror Frame").transform;
        f.SetParent(parent, false);
        f.SetPositionAndRotation(center, quad.transform.rotation);
        float w = size.x / 2f + 0.06f, h = size.y / 2f + 0.06f;
        foreach (var (pos, sz) in new[] { (new Vector3(0f, 0f, 0.05f), new Vector3(size.x + 0.2f, size.y + 0.2f, 0.06f)),
                     (new Vector3(0f, h, -0.01f), new Vector3(size.x + 0.24f, 0.12f, 0.1f)), (new Vector3(0f, -h, -0.01f), new Vector3(size.x + 0.24f, 0.12f, 0.1f)),
                     (new Vector3(-w, 0f, -0.01f), new Vector3(0.12f, size.y + 0.24f, 0.1f)), (new Vector3(w, 0f, -0.01f), new Vector3(0.12f, size.y + 0.24f, 0.1f)),
                     (new Vector3(-w, -center.y / 2f - h / 2f, 0.05f), new Vector3(0.1f, center.y, 0.1f)), (new Vector3(w, -center.y / 2f - h / 2f, 0.05f), new Vector3(0.1f, center.y, 0.1f)) })
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.transform.SetParent(f, false);
            b.transform.localPosition = pos;
            b.transform.localScale = sz;
            b.GetComponent<Renderer>().sharedMaterial = frame;
        }
    }

    static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material mat)
    {
        var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name;
        b.transform.SetParent(parent, false);
        b.transform.position = pos;
        b.transform.localScale = size;
        b.GetComponent<Renderer>().sharedMaterial = mat;
        return b;
    }

    // ------------------------------------------------------------------ gore gorilla
    static GameObject BuildNPC(Material[] mats)
    {
        string path = Root + "/Model/Gorilla_NPC_Parts.fbx";
        Material Wet(string name, string albedo, string normal)
        {
            var m = ShaderMat(name, "Standard");
            m.SetTexture("_MainTex", LoadTex(albedo));
            m.SetTexture("_BumpMap", LoadTex(normal));
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_BumpScale", 1.2f);
            m.SetFloat("_Glossiness", 0.82f);
            return m;
        }
        Material Flat(string name, Color c, float gloss, string tex = null)
        {
            var m = ShaderMat(name, "Standard");
            m.SetColor("_Color", c);
            if (tex != null) m.SetTexture("_MainTex", LoadTex(tex));
            m.SetFloat("_Glossiness", gloss);
            return m;
        }
        var woundNeck = Wet("Ape_Wound_Neck", "Ape_Wound_Neck.png", "Ape_Wound_Neck_N.png");
        var woundArm = Wet("Ape_Wound_Arm", "Ape_Wound_Arm.png", "Ape_Wound_Arm_N.png");
        var bone = Flat("Ape_Gore_Bone", Color.white, 0.45f, "Ape_Gore_Bone.png");
        var tissue = Flat("Ape_Gore_Tissue", new Color(0.75f, 0.45f, 0.45f), 0.75f);
        var vessel = Flat("Ape_Gore_Vessel", new Color(0.32f, 0.01f, 0.02f), 0.85f);
        var strand = Flat("Gore_Strand", new Color(0.42f, 0.02f, 0.03f), 0.85f);
        var drop = ShaderMat("Blood_Drop", "Legacy Shaders/Particles/Alpha Blended");
        drop.SetTexture("_MainTex", MakeTexture("Blood_Drop.png", 64, (u, v) =>
        {
            float r = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f);
            return new Color(1f, 1f, 1f, r * r * (3f - 2f * r));
        }));
        drop.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        var splat = ShaderMat("Blood_Splat", "Legacy Shaders/Transparent/Diffuse");
        splat.SetTexture("_MainTex", MakeTexture("Blood_Splat.png", 256, SplatPixel));
        splat.SetColor("_Color", Color.white);
        var chunk = Flat("Gore_Chunk", Color.white, 0.8f);
        chunk.SetTexture("_MainTex", MakeTexture("Gore_Chunk.png", 128, ChunkPixel));
        foreach (var m in new[] { woundNeck, woundArm, bone, tissue, vessel, strand, drop, splat, chunk }) EditorUtility.SetDirty(m);

        var mi = AssetImporter.GetAtPath(path) as ModelImporter;
        if (mi == null) { Debug.LogWarning("[GorillaSetup] Missing " + path); return null; }
        mi.animationType = ModelImporterAnimationType.Generic;
        mi.importAnimation = false;
        mi.isReadable = true;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        string[] names = { "Ape_Fur_Mat", "Ape_Skin_Mat", "Ape_Eye_Mat", "Ape_Teeth_Mat" };
        for (int i = 0; i < names.Length; i++)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), names[i]), mats[i]);
        var goreRemap = new (string, Material)[] { ("Ape_Wound_Neck_Mat", woundNeck), ("Ape_Wound_Arm_Mat", woundArm),
            ("Ape_Gore_Bone_Mat", bone), ("Ape_Gore_Tissue_Mat", tissue), ("Ape_Gore_Vessel_Mat", vessel) };
        foreach (var (src, dst) in goreRemap)
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), src), dst);
        mi.SaveAndReimport();

        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var root = new GameObject("GorillaNPC");
        var parts = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        parts.name = "Parts";
        parts.transform.SetParent(root.transform, false);
        parts.transform.localScale = Vector3.one * NpcScale;
        foreach (var t in parts.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = s_GrabLayer;
        Transform Part(string n)
        {
            foreach (var t in parts.GetComponentsInChildren<Transform>(true)) if (t.name == n) return t;
            return null;
        }
        var torso = Part("NPC_Torso");
        var head = Part("NPC_Head");
        var armL = Part("NPC_Arm.L");
        var armR = Part("NPC_Arm.R");
        if (!torso || !head || !armL || !armR)
        {
            Debug.LogWarning("[GorillaSetup] NPC parts missing in " + path);
            Object.DestroyImmediate(root);
            return null;
        }

        var npc = root.AddComponent<GorillaNPC>();
        var anim = parts.GetComponent<Animator>();
        if (anim) anim.enabled = false;
        var variants = new Renderer[8];
        for (int i = 0; i < 8; i++)
        {
            var v = Part("NPC_Intact_" + i);
            var smr = v ? v.GetComponent<SkinnedMeshRenderer>() : null;
            if (!smr) { Debug.LogWarning("[GorillaSetup] missing NPC_Intact_" + i); continue; }
            smr.updateWhenOffscreen = true;
            smr.enabled = i == 0;
            variants[i] = smr;
        }
        npc.intactVariants = variants;
        npc.skinBones = new[] { Part("B_Torso"), Part("B_Head"), Part("B_Arm.L"), Part("B_Arm.R") };
        npc.bodies = new[] { torso, head, armL, armR };
        foreach (var t in npc.bodies)
            if (t && t.TryGetComponent(out MeshRenderer mr)) mr.enabled = false;   // gory pieces show only once ripped
        npc.torso = Body(torso, 30f, true);
        npc.bloodDropMaterial = drop;
        npc.bloodSplatMaterial = splat;
        npc.strandMaterial = strand;
        npc.chunkMaterial = chunk;
        npc.boneMaterial = bone;
        npc.bloodHitLayers = ~((1 << IgnoreRaycast) | (1 << s_GrabLayer) | (1 << s_FirstPersonLayer) | (1 << s_MirrorLayer));

        Body(head, 4f, false);
        var hj = head.gameObject.AddComponent<ConfigurableJoint>();
        hj.connectedBody = npc.torso;
        hj.anchor = Vector3.zero;
        Stretchy(hj, HeadStretch);
        AddGore(head, GorePart.Kind.Head, npc, hj, HeadStretch,
                new[] { Part("FX_Neck_Artery.L"), Part("FX_Neck_Artery.R"), Part("FX_Neck_Cord") },
                new[] { Part("FX_Head_Artery.L"), Part("FX_Head_Artery.R"), Part("FX_Head_Cord") });

        foreach (var arm in new[] { armL, armR })
        {
            Body(arm, 3f, false);
            var aj = arm.gameObject.AddComponent<ConfigurableJoint>();
            aj.connectedBody = npc.torso;
            aj.anchor = Vector3.zero;
            Stretchy(aj, ArmStretch);
            string side = arm == armL ? ".L" : ".R";
            AddGore(arm, GorePart.Kind.Arm, npc, aj, ArmStretch,
                    new[] { Part("FX_Shoulder" + side + "_Artery") }, new[] { Part("FX_Arm" + side + "_Artery") });
        }

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/GorillaNPC.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    static Rigidbody Body(Transform t, float mass, bool kinematic)
    {
        var rb = t.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.isKinematic = kinematic;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.angularDamping = 0.6f;
        var mc = t.gameObject.AddComponent<MeshCollider>();
        mc.sharedMesh = t.GetComponent<MeshFilter>().sharedMesh;
        mc.convex = true;
        return rb;
    }

    const float HeadStretch = 0.06f, ArmStretch = 0.05f;

    /// <summary>
    /// Part keeps its pose (no rotating or swinging when grabbed) but can be pulled a few cm out of its
    /// socket against a spring (that's the stretch before it tears). The hard limit sits past the tear
    /// point so the tear is always reachable.
    /// </summary>
    static void Stretchy(ConfigurableJoint j, float stretch)
    {
        j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Locked;
        j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Limited;
        j.linearLimit = new SoftJointLimit { limit = stretch * 1.3f };
        var drive = new JointDrive { positionSpring = 8000f, positionDamper = 260f, maximumForce = float.MaxValue };
        j.xDrive = drive;
        j.yDrive = drive;
        j.zDrive = drive;
    }

    static void AddGore(Transform t, GorePart.Kind kind, GorillaNPC npc, Joint joint, float stretch, Transform[] stump, Transform[] ends)
    {
        var g = t.gameObject.AddComponent<GorePart>();
        g.kind = kind;
        g.npc = npc;
        g.joint = joint;
        g.maxStretch = stretch;
        float seam = kind == GorePart.Kind.Head ? 0.045f : 0.035f;
        foreach (var p in stump) if (p) seam = Mathf.Max(seam, Vector3.Distance(p.position, t.position) * 1.25f);
        g.seamRadius = Mathf.Min(seam, 0.09f);
        g.bit = kind == GorePart.Kind.Head ? 1 : t.name.EndsWith(".L") ? 2 : 4;
        g.pieceRenderer = t.GetComponent<MeshRenderer>();
        g.stumpPoints = stump;
        g.partPoints = ends;
        foreach (var p in stump) if (!p) Debug.LogWarning("[GorillaSetup] missing stump FX point on " + t.name);
        foreach (var p in ends) if (!p) Debug.LogWarning("[GorillaSetup] missing part FX point on " + t.name);
    }

    static Color SplatPixel(float u, float v)
    {
        Vector2 d = new Vector2(u - 0.5f, v - 0.5f);
        float r = d.magnitude * 2f;
        float a = Mathf.Atan2(d.y, d.x);
        float edge = 0.55f + 0.12f * Mathf.Sin(a * 5f + 1f) + 0.07f * Mathf.Sin(a * 11f + 2f)
                     + 0.12f * (Mathf.PerlinNoise(Mathf.Cos(a) * 2f + 3f, Mathf.Sin(a) * 2f + 3f) - 0.5f);
        float blob = Mathf.Clamp01((edge - r) * 25f);
        for (int i = 0; i < 6; i++)   // a few flung droplets
        {
            float ang = i * 1.9f + 0.4f;
            Vector2 c = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (0.34f + 0.05f * (i % 3));
            blob = Mathf.Max(blob, Mathf.Clamp01((0.035f + 0.01f * (i % 2) - (d - c).magnitude) * 60f));
        }
        float shade = 0.75f + 0.25f * Mathf.PerlinNoise(u * 9f, v * 9f);
        return new Color(0.42f * shade, 0.015f, 0.015f, blob * 0.93f);
    }

    /// <summary>Raw meat: dark red muscle fibres with a few streaks of fat.</summary>
    static Color ChunkPixel(float u, float v)
    {
        float warp = Mathf.PerlinNoise(u * 4f + 1f, v * 4f + 5f) * 6f;
        float fibre = 0.5f + 0.5f * Mathf.Sin(v * 40f + warp);
        float n = Mathf.PerlinNoise(u * 14f + 3f, v * 14f + 7f);
        float fat = Mathf.Clamp01((Mathf.PerlinNoise(u * 5f + 11f, v * 5f + 2f) - 0.64f) * 7f);
        var muscle = Color.Lerp(new Color(0.3f, 0.02f, 0.03f), new Color(0.6f, 0.08f, 0.09f), fibre * 0.55f + n * 0.45f);
        return Color.Lerp(muscle, new Color(0.85f, 0.72f, 0.55f), fat * 0.85f);
    }

    static Texture2D MakeTexture(string file, int size, System.Func<float, float, Color> pixel)
    {
        string path = Tex + file;
        var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                t.SetPixel(x, y, pixel((x + 0.5f) / size, (y + 0.5f) / size));
        System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
        Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path);
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        ti.alphaIsTransparency = true;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material ShaderMat(string name, string shader)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = Shader.Find(shader);
        return m;
    }

    static Material SceneMat(string name, Color color)
    {
        var m = GetOrCreateMat(name);
        m.SetColor("_Color", color);
        m.SetFloat("_Glossiness", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }
}
