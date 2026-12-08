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
    static int s_FirstPersonLayer, s_MirrorLayer, s_GrabLayer, s_OreLayer;
    static GameObject s_NpcPrefab, s_Axe, s_Computer, s_NetPlayer, s_GameState, s_CaveNet;
    const float NpcScale = 0.8f;

    [MenuItem("Tools/Gorilla/Rebuild Gorilla Player and Test Scene")]
    public static void BuildAll()
    {
        AssetDatabase.Refresh();
        s_FirstPersonLayer = EnsureLayer("FirstPersonBody");
        s_MirrorLayer = EnsureLayer("MirrorBody");
        s_GrabLayer = EnsureLayer("Grabbable");
        s_OreLayer = EnsureLayer("Ore");
        ConfigureTextures();
        EnsureTextMaterial();
        var mats = CreateBodyMaterials();
        ConfigureModel(Root + "/Model/Ape_PlayerModel.fbx", mats);
        ConfigureModel(Root + "/Model/Ape_PlayerModel_Quest.fbx", mats);
        ConfigureMonster(Root + "/Model/Monster_PlayerModel.fbx", CreateMonsterMaterials());
        MonsterSetup.Import();                                             // RIPSAW, QUAKE, BORER, STALKER
        s_NpcPrefab = BuildNPC(mats);
        var prefab = BuildPlayer(Root + "/Model/Ape_PlayerModel.fbx", Root + "/GorillaPlayer.prefab");
        BuildPlayer(Root + "/Model/Ape_PlayerModel_Quest.fbx", Root + "/GorillaPlayer_Quest.prefab");
        s_Axe = BuildAxe();
        s_Computer = BuildComputer();
        s_NetPlayer = BuildNetPlayer();
        s_GameState = BuildGameState();
        s_CaveNet = BuildCaveNet();
        BuildForestScene(prefab, Root + "/GorillaForest.unity");
        BuildBigForestScene(prefab, Root + "/GorillaBigForest.unity");
        BuildTestScene(prefab, Root + "/GorillaTest.unity");
        AssetDatabase.SaveAssets();
        Debug.Log("[GorillaSetup] Done: " + Root + "/GorillaTest.unity");
    }

    /// <summary>The material world text uses at runtime (DepthText), kept in Resources so it ships with the game.</summary>
    static void EnsureTextMaterial()
    {
        const string path = Root + "/Resources/Text3D.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Gorilla/Text3D");
        if (!shader) { Debug.LogWarning("[GorillaSetup] Gorilla/Text3D shader missing"); return; }
        if (!m)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = shader;
        EditorUtility.SetDirty(m);
    }

    /// <summary>Rebuild only the gore gorilla prefab with its gore textures and materials (every scene uses the prefab).</summary>
    [MenuItem("Tools/Gorilla/Rebuild Gore Gorilla Only")]
    public static void BuildNpcOnly()
    {
        AssetDatabase.Refresh();
        s_FirstPersonLayer = EnsureLayer("FirstPersonBody");
        s_MirrorLayer = EnsureLayer("MirrorBody");
        s_GrabLayer = EnsureLayer("Grabbable");
        ConfigureTextures();
        s_NpcPrefab = BuildNPC(CreateBodyMaterials());
        AssetDatabase.SaveAssets();
        Debug.Log("[GorillaSetup] gore gorilla rebuilt");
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
        // torn-in-half cross-section, organs and tissue strings (Ape_PlayerModel/gore_tex/make_gore_tex.py)
        Tune("Ape_Wound_Torso.png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 1024; ti.alphaSource = TextureImporterAlphaSource.FromInput; });
        Tune("Ape_Wound_Torso_N.png", ti => { ti.textureType = TextureImporterType.NormalMap; ti.maxTextureSize = 1024; });
        Tune("Ape_Wound_Torso_H.png", ti =>
        {
            ti.sRGBTexture = false;
            ti.isReadable = true;                      // the game reads it to make the cut faces lumpy
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.maxTextureSize = 128;
        });
        foreach (var o in new[] { "Heart", "Lung", "Liver", "Kidney", "Stomach", "Gut" })
            Tune("Gore_Organ_" + o + ".png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 256; ti.alphaSource = TextureImporterAlphaSource.FromInput; });
        Tune("Gore_Tissue_N.png", ti => { ti.textureType = TextureImporterType.NormalMap; ti.maxTextureSize = 256; });
        Tune("Gore_Fiber.png", ti => { ti.sRGBTexture = true; ti.maxTextureSize = 256; ti.alphaSource = TextureImporterAlphaSource.FromInput; });
        Tune("Gore_Fiber_N.png", ti => { ti.textureType = TextureImporterType.NormalMap; ti.maxTextureSize = 256; });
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
        var wound = Shader.Find("Gorilla/WoundSkin");          // skin that takes real holes
        if (wound) m.shader = wound;
        else Debug.LogWarning("[GorillaSetup] Gorilla/WoundSkin shader missing, wounds won't show");
        m.SetTexture("_MeatTex", LoadTex("Ape_Wound_Arm.png"));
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
        var forms = new System.Collections.Generic.List<PlayerRole.Form>();     // the monsters you can buy
        for (int k = 1; k < MonsterKinds.Count; k++)
        {
            var asset = MonsterSetup.Asset(k);
            if (!asset) { forms.Add(null); continue; }
            var fModel = AddModel(asset, MonsterKinds.Names[k] + " Body", root.transform, s_FirstPersonLayer);
            var fCopy = AddModel(asset, MonsterKinds.Names[k] + " Mirror Body", root.transform, s_MirrorLayer);
            var fMirror = root.AddComponent<ApeMirrorBody>();
            fMirror.source = fModel.transform;
            fMirror.copy = fCopy.transform;
            var fAvatar = root.AddComponent<ApeAvatar>();
            fAvatar.model = fModel.transform;
            fAvatar.head = head;
            fAvatar.leftHand = leftHand;
            fAvatar.rightHand = rightHand;
            fAvatar.maxArmStretch = 2.0f;
            var arms = MonsterSetup.Weapons(fModel);
            MonsterSetup.Weapons(fCopy, arms);
            forms.Add(new PlayerRole.Form { drivers = new Behaviour[] { fAvatar, fMirror }, models = new[] { fModel, fCopy }, arms = arms });
        }
        role.forms = forms.ToArray();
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
        var no = root.AddComponent<Fusion.NetworkObject>();
        no.Flags |= Fusion.NetworkObjectFlags.DestroyWhenStateAuthorityLeaves;   // your body leaves with you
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
        np.monsterForms = new ApeAvatar[MonsterKinds.Count - 1];               // the monsters you can buy
        for (int k = 1; k < MonsterKinds.Count; k++)
        {
            var asset = MonsterSetup.Asset(k);
            if (!asset) continue;
            var a = Body(asset, MonsterKinds.Names[k]);
            MonsterSetup.Weapons(a.gameObject);
            a.gameObject.SetActive(false);
            np.monsterForms[k - 1] = a;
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
        var voice = root.AddComponent<VoiceChat>();                          // their voice, from their head
        voice.mouth = np.head;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/NetPlayer.prefab");
        Object.DestroyImmediate(root);
        RebuildNetworkPrefabs();
        return prefab;
    }

    /// <summary>Keeps the room's game mode and round; always owned by the room's master client.</summary>
    static GameObject BuildGameState()
    {
        var root = new GameObject("NetGameState");
        var no = root.AddComponent<Fusion.NetworkObject>();
        no.Flags |= Fusion.NetworkObjectFlags.MasterClientObject;
        root.AddComponent<GameState>();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/NetGameState.prefab");
        Object.DestroyImmediate(root);
        RebuildNetworkPrefabs();
        return prefab;
    }

    /// <summary>The mine's shared rules online (who breaks veins, who gets each piece); owned by the master client.</summary>
    static GameObject BuildCaveNet()
    {
        var root = new GameObject("NetCave");
        var no = root.AddComponent<Fusion.NetworkObject>();
        no.Flags |= Fusion.NetworkObjectFlags.MasterClientObject;
        root.AddComponent<CaveNet>();
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/NetCave.prefab");
        Object.DestroyImmediate(root);
        RebuildNetworkPrefabs();
        return prefab;
    }

    // Fusion only spawns prefabs that are in its prefab table.
    static void RebuildNetworkPrefabs()
    {
        var util = System.Type.GetType("Fusion.Editor.NetworkProjectConfigUtilities, Fusion.Unity.Editor");
        var rebuild = util?.GetMethod("RebuildPrefabTable", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (rebuild != null) rebuild.Invoke(null, null);
        else Debug.LogWarning("[GorillaSetup] could not rebuild the Fusion prefab table");
    }

    static void AddNetwork()
    {
        if (!s_NetPlayer) return;
        var net = new GameObject("Network").AddComponent<GorillaNetwork>();
        net.playerPrefab = s_NetPlayer.GetComponent<Fusion.NetworkObject>();
        if (s_GameState) net.gameStatePrefab = s_GameState.GetComponent<Fusion.NetworkObject>();
        if (s_CaveNet) net.caveNetPrefab = s_CaveNet.GetComponent<Fusion.NetworkObject>();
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
        // A sturdy old desk with a chunky monitor and a full keyboard. You face it from -Z.
        var root = new GameObject("GorillaComputer");
        var desk = SolidMat("PC_Desk", new Color(0.33f, 0.22f, 0.14f), 0.35f, 0f);
        var deskEdge = SolidMat("PC_DeskEdge", new Color(0.2f, 0.13f, 0.08f), 0.4f, 0f);
        var casing = SolidMat("PC_Casing", new Color(0.17f, 0.18f, 0.19f), 0.45f, 0.1f);
        var bezel = SolidMat("PC_Bezel", new Color(0.09f, 0.09f, 0.1f), 0.5f, 0f);
        var beige = SolidMat("PC_Beige", new Color(0.78f, 0.75f, 0.67f), 0.45f, 0f);
        var dark = SolidMat("PC_Dark", new Color(0.14f, 0.15f, 0.17f), 0.45f, 0f);
        var green = SolidMat("PC_Green", new Color(0.16f, 0.55f, 0.24f), 0.45f, 0f);
        var redKey = SolidMat("PC_Red", new Color(0.65f, 0.13f, 0.1f), 0.45f, 0f);
        var orange = SolidMat("PC_Orange", new Color(0.86f, 0.47f, 0.1f), 0.45f, 0f);
        var lit = SolidMat("PC_KeyLit", new Color(0.75f, 1f, 0.8f), 0.6f, 0f);
        lit.EnableKeyword("_EMISSION");
        lit.SetColor("_EmissionColor", new Color(0.5f, 1.4f, 0.6f));
        var led = SolidMat("PC_Led", new Color(0.2f, 1f, 0.3f), 0.6f, 0f);
        led.EnableKeyword("_EMISSION");
        led.SetColor("_EmissionColor", new Color(0.3f, 2f, 0.4f));
        var screenMat = SolidMat("PC_Screen", new Color(0.01f, 0.02f, 0.015f), 0.92f, 0f);
        screenMat.EnableKeyword("_EMISSION");
        screenMat.SetColor("_EmissionColor", new Color(0.01f, 0.07f, 0.03f));
        foreach (var m in new[] { lit, led, screenMat }) EditorUtility.SetDirty(m);

        // desk: top with a dark front edge, legs, a drawer cabinet
        Prim(PrimitiveType.Cube, root, desk, new Vector3(0f, 0.74f, 0.06f), new Vector3(1.3f, 0.04f, 0.72f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, deskEdge, new Vector3(0f, 0.74f, -0.3f), new Vector3(1.32f, 0.05f, 0.025f), Quaternion.identity);
        foreach (var (x, z) in new[] { (-0.6f, -0.24f), (-0.6f, 0.36f), (0.25f, -0.24f), (0.25f, 0.36f) })
            Prim(PrimitiveType.Cube, root, deskEdge, new Vector3(x, 0.36f, z), new Vector3(0.06f, 0.72f, 0.06f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, desk, new Vector3(0.47f, 0.36f, 0.06f), new Vector3(0.36f, 0.72f, 0.62f), Quaternion.identity);
        for (int d = 0; d < 3; d++)
        {
            Prim(PrimitiveType.Cube, root, deskEdge, new Vector3(0.47f, 0.14f + d * 0.21f, -0.255f), new Vector3(0.32f, 0.17f, 0.012f), Quaternion.identity);
            Prim(PrimitiveType.Cube, root, casing, new Vector3(0.47f, 0.17f + d * 0.21f, -0.265f), new Vector3(0.1f, 0.015f, 0.015f), Quaternion.identity);
        }

        // monitor: casing, a bezel around a recessed screen, a power light, a stand
        Prim(PrimitiveType.Cube, root, casing, new Vector3(0f, 1.08f, 0.33f), new Vector3(0.62f, 0.5f, 0.44f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, casing, new Vector3(0f, 1.08f, 0.6f), new Vector3(0.42f, 0.34f, 0.2f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, bezel, new Vector3(0f, 1.305f, 0.1f), new Vector3(0.62f, 0.05f, 0.03f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, bezel, new Vector3(0f, 0.86f, 0.1f), new Vector3(0.62f, 0.06f, 0.03f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, bezel, new Vector3(-0.285f, 1.08f, 0.1f), new Vector3(0.05f, 0.5f, 0.03f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, bezel, new Vector3(0.285f, 1.08f, 0.1f), new Vector3(0.05f, 0.5f, 0.03f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, led, new Vector3(0.24f, 0.86f, 0.083f), new Vector3(0.014f, 0.014f, 0.005f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, casing, new Vector3(0f, 0.79f, 0.33f), new Vector3(0.14f, 0.06f, 0.14f), Quaternion.identity);
        Prim(PrimitiveType.Cube, root, casing, new Vector3(0f, 0.765f, 0.33f), new Vector3(0.34f, 0.015f, 0.28f), Quaternion.identity);
        var scr = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(scr.GetComponent<Collider>());
        scr.transform.SetParent(root.transform, false);
        scr.transform.localPosition = new Vector3(0f, 1.085f, 0.108f);
        scr.transform.localScale = new Vector3(0.52f, 0.39f, 1f);
        scr.GetComponent<Renderer>().sharedMaterial = screenMat;
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var text = Label(root.transform, "ROOM", font, new Color(0.55f, 1f, 0.6f), 0.47f, 0.34f);
        text.transform.localPosition = new Vector3(-0.235f, 1.255f, 0.104f);
        text.anchor = TextAnchor.UpperLeft;
        text.richText = true;
        var pc = root.AddComponent<GorillaComputer>();
        pc.screen = text;
        var brand = Label(root.transform, "GORILLA OS", font, new Color(0.55f, 0.55f, 0.55f), 0.12f, 0.02f);
        brand.transform.localPosition = new Vector3(0f, 0.86f, 0.083f);

        // keyboard: a dark base with page keys on top, then numbers, letters, and the option / enter row
        Prim(PrimitiveType.Cube, root, dark, new Vector3(0f, 0.774f, -0.09f), new Vector3(0.92f, 0.03f, 0.4f), Quaternion.identity);
        void Key(string id, string label, float x, float z, float w, Material m, Color textColor)
        {
            var key = Prim(PrimitiveType.Cube, root, m, new Vector3(x, 0.797f, z), new Vector3(w, 0.018f, 0.05f), Quaternion.identity);
            key.name = "Key " + id;
            key.GetComponent<BoxCollider>().isTrigger = true;
            var ck = key.AddComponent<ComputerKey>();
            ck.key = id;
            ck.computer = pc;
            ck.litMaterial = lit;
            var t = Label(root.transform, label, font, textColor, w * 0.82f, 0.028f);
            t.transform.localPosition = new Vector3(x, 0.8075f, z);
            t.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }
        string[] pages = { "ROOM", "NAME", "COLOR", "TURN", "MODE", "MONSTER", "MAP" };
        for (int i = 0; i < pages.Length; i++)
            Key(pages[i], pages[i], -0.36f + i * 0.12f, 0.07f, 0.11f, dark, new Color(0.7f, 1f, 0.75f));
        string[] rows = { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" };
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
                Key(rows[r][c].ToString(), rows[r][c].ToString(), -0.27f + r * 0.015f + c * 0.06f, 0.005f - r * 0.06f, 0.052f, beige, Color.black);
        Key("OPT1", "OPTION 1", -0.33f, -0.245f, 0.105f, orange, Color.black);
        Key("OPT2", "OPTION 2", -0.21f, -0.245f, 0.105f, orange, Color.black);
        Key("OPT3", "OPTION 3", -0.09f, -0.245f, 0.105f, orange, Color.black);
        Key("DEL", "DELETE", 0.04f, -0.245f, 0.12f, redKey, Color.white);
        Key("ENTER", "ENTER", 0.24f, -0.245f, 0.22f, green, Color.white);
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

    /// <summary>The Big Forest: a huge foggy old-growth forest made in Blender (see BigForestSetup).</summary>
    static void BuildBigForestScene(GameObject playerPrefab, string scenePath)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var env = new GameObject("Environment").transform;
        var pts = BigForestSetup.Build(env);
        var frame = SolidMat("BigForest_MirrorFrame", new Color(0.3f, 0.21f, 0.13f), 0.25f, 0f);
        if (pts.ok) BuildMirror(env, pts.mirror, pts.mirrorNormal, new Vector2(1.3f, 1.9f), frame);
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
        CaveSetup.Build(env, s_GrabLayer, s_OreLayer);                 // the mine, far below (walk in at the rock cave)
        new GameObject("Horror Ambience").AddComponent<HorrorAmbience>();
        AddNetwork();
        EditorSceneManager.SaveScene(scene, scenePath);
        BigForestSetup.Bake();
        EditorSceneManager.SaveScene(scene, scenePath);
        BigForestSetup.Capture(System.IO.Path.GetFullPath("Ape_PlayerModel/renders/bigforest_unity.png"));
    }

    /// <summary>Rebuild only the Big Forest scene from the prefabs already on disk (quicker than BuildAll).</summary>
    [MenuItem("Tools/Gorilla/Rebuild Big Forest Only")]
    public static void BuildBigForestOnly()
    {
        AssetDatabase.Refresh();
        s_FirstPersonLayer = EnsureLayer("FirstPersonBody");
        s_MirrorLayer = EnsureLayer("MirrorBody");
        s_GrabLayer = EnsureLayer("Grabbable");
        s_NpcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/GorillaNPC.prefab");
        s_Axe = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/FireAxe.prefab");
        s_Computer = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/GorillaComputer.prefab");
        s_NetPlayer = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/NetPlayer.prefab");
        s_GameState = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/NetGameState.prefab");
        s_OreLayer = EnsureLayer("Ore");
        s_CaveNet = BuildCaveNet();
        EnsureTextMaterial();
        BuildBigForestScene(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/GorillaPlayer.prefab"), Root + "/GorillaBigForest.unity");
        AssetDatabase.SaveAssets();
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
        Material Meat(string name, string albedo, string normal, Color tint, float bump, float wet)
        {
            var m = ShaderMat(name, "Gorilla/Meat");
            m.SetTexture("_MainTex", LoadTex(albedo));
            m.SetTexture("_BumpMap", normal != null ? LoadTex(normal) : null);
            m.SetColor("_Color", tint);
            m.SetFloat("_BumpScale", bump);
            m.SetFloat("_Wet", wet);
            EditorUtility.SetDirty(m);
            return m;
        }
        var strand = Meat("Gore_Strand", "Gore_Fiber.png", "Gore_Fiber_N.png", new Color(0.42f, 0.02f, 0.03f), 0.8f, 0.92f);
        var cutFace = Meat("Gore_CutFace", "Ape_Wound_Torso.png", "Ape_Wound_Torso_N.png", Color.white, 1.1f, 0.92f);
        var organMats = new[]
        {
            Meat("Gore_Heart", "Gore_Organ_Heart.png", "Gore_Tissue_N.png", Color.white, 0.8f, 0.92f),
            Meat("Gore_Lung", "Gore_Organ_Lung.png", "Gore_Tissue_N.png", Color.white, 1.2f, 0.75f),
            Meat("Gore_Liver", "Gore_Organ_Liver.png", "Gore_Tissue_N.png", Color.white, 0.5f, 0.95f),
            Meat("Gore_Stomach", "Gore_Organ_Stomach.png", "Gore_Tissue_N.png", Color.white, 0.9f, 0.9f),
            Meat("Gore_Kidney", "Gore_Organ_Kidney.png", "Gore_Tissue_N.png", Color.white, 0.6f, 0.9f),
            Meat("Gore_Gut", "Gore_Organ_Gut.png", "Gore_Tissue_N.png", Color.white, 0.9f, 0.95f),
        };
        var fiberMats = new[]
        {
            Meat("Gore_Fiber_Muscle", "Gore_Fiber.png", "Gore_Fiber_N.png", new Color(0.56f, 0.06f, 0.07f), 1f, 0.85f),
            Meat("Gore_Fiber_Fat", "Gore_Fiber.png", "Gore_Fiber_N.png", new Color(0.92f, 0.78f, 0.5f), 1f, 0.72f),
            Meat("Gore_Fiber_Membrane", "Gore_Fiber.png", "Gore_Fiber_N.png", new Color(0.86f, 0.56f, 0.55f), 0.6f, 0.95f),
            strand,
        };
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
        npc.cutFaceMaterial = cutFace;
        npc.cutFaceRelief = LoadTex("Ape_Wound_Torso_H.png");
        npc.organMaterials = organMats;
        npc.fiberMaterials = fiberMats;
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
        AddGoreSpots(npc, head, torso, mats[2]);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, Root + "/GorillaNPC.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    /// <summary>
    /// Two eyes the monster can gouge out (found from the eye material on the head piece) and a belly it can
    /// tear open to pull the guts out (on the front of the torso, below the chest).
    /// </summary>
    static void AddGoreSpots(GorillaNPC npc, Transform head, Transform torso, Material eyeMat)
    {
        var mf = head.GetComponent<MeshFilter>();
        var mr = head.GetComponent<MeshRenderer>();
        Vector3 eyesWorld = head.position + head.forward * 0.1f;
        if (mf && mr && mf.sharedMesh && mf.sharedMesh.isReadable)
        {
            var mesh = mf.sharedMesh;
            int sub = System.Array.IndexOf(mr.sharedMaterials, eyeMat);
            if (sub >= 0 && sub < mesh.subMeshCount)
            {
                var verts = mesh.vertices;
                var sums = new Vector3[2];
                var counts = new int[2];
                foreach (int i in mesh.GetIndices(sub))
                {
                    int s = verts[i].x >= 0f ? 0 : 1;
                    sums[s] += verts[i];
                    counts[s]++;
                }
                Vector3 mid = Vector3.zero;
                for (int s = 0; s < 2; s++)
                {
                    if (counts[s] == 0) continue;
                    Vector3 c = sums[s] / counts[s];
                    float rad = 0f;
                    foreach (int i in mesh.GetIndices(sub))
                        if ((verts[i].x >= 0f ? 0 : 1) == s) rad += (verts[i] - c).magnitude;
                    rad /= counts[s];
                    var go = new GameObject(s == 0 ? "Eye Spot L" : "Eye Spot R") { layer = s_GrabLayer };
                    go.transform.SetParent(head, false);
                    go.transform.localPosition = c;
                    go.transform.localRotation = Quaternion.LookRotation((c - mesh.bounds.center).normalized, Vector3.up);
                    go.AddComponent<SphereCollider>().radius = rad * 1.6f;
                    go.AddComponent<Rigidbody>().isKinematic = true;
                    var spot = go.AddComponent<NpcGoreSpot>();
                    spot.kind = s == 0 ? NpcGoreSpot.Kind.EyeLeft : NpcGoreSpot.Kind.EyeRight;
                    spot.npc = npc;
                    spot.radius = rad * head.lossyScale.x;
                    spot.eyeMaterial = eyeMat;
                    mid += head.TransformPoint(c) * 0.5f;
                }
                eyesWorld = mid;
            }
            else Debug.LogWarning("[GorillaSetup] no eye material on the NPC head, no eye spots");
        }
        var tf = torso.GetComponent<MeshFilter>();
        if (!tf || !tf.sharedMesh) return;
        var b = tf.sharedMesh.bounds;
        Vector3 center = torso.TransformPoint(b.center);
        Vector3 fwd = Flat(eyesWorld - center);
        float reach = 0f;
        for (int k = 0; k < 8; k++)
        {
            Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((k & 1) * 2 - 1, (k >> 1 & 1) * 2 - 1, (k >> 2 & 1) * 2 - 1));
            reach = Mathf.Max(reach, Vector3.Dot(torso.TransformPoint(corner) - center, fwd));
        }
        float height = b.size.y * torso.lossyScale.y;
        var belly = new GameObject("Guts Spot") { layer = s_GrabLayer };
        belly.transform.SetParent(torso, false);
        belly.transform.position = center + fwd * reach * 0.82f - Vector3.up * height * 0.12f;
        belly.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        var box = belly.AddComponent<BoxCollider>();
        box.size = new Vector3(0.18f, 0.14f, 0.1f) / Mathf.Max(torso.lossyScale.x, 1e-4f);
        belly.AddComponent<Rigidbody>().isKinematic = true;
        var gs = belly.AddComponent<NpcGoreSpot>();
        gs.kind = NpcGoreSpot.Kind.Guts;
        gs.npc = npc;
        gs.radius = 0.07f;
        var guts = ShaderMat("Gore_Guts", "Gorilla/Meat");
        guts.SetTexture("_MainTex", LoadTex("Gore_Organ_Gut.png"));
        guts.SetTexture("_BumpMap", LoadTex("Gore_Tissue_N.png"));
        guts.SetColor("_Color", Color.white);
        guts.SetFloat("_BumpScale", 0.9f);
        guts.SetFloat("_Wet", 0.95f);
        EditorUtility.SetDirty(guts);
        gs.eyeMaterial = guts;
        // the whole body: both hands on it, pull them apart and it tears in half
        var whole = new GameObject("Body Spot") { layer = s_GrabLayer };
        whole.transform.SetParent(torso, false);
        whole.transform.position = center;
        whole.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        whole.AddComponent<BoxCollider>().size = b.size * 1.08f;
        whole.AddComponent<Rigidbody>().isKinematic = true;
        var ws = whole.AddComponent<NpcGoreSpot>();
        ws.kind = NpcGoreSpot.Kind.Torso;
        ws.npc = npc;
        ws.radius = 0.2f;
        ws.eyeMaterial = guts;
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
