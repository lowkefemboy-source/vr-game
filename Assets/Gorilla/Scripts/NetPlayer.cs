using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// One player in a multiplayer room (Photon Fusion, shared mode). The owner copies their head, hands,
/// fingers, fur colour and gorilla/monster role into the network; everyone else sees a gorilla or monster
/// driven by them. The monster can tear other players' heads and arms off (pull, squeeze, punch or axe):
/// the owner of the body decides what came off, everyone sees the gore, and the victim grows back.
/// </summary>
[DefaultExecutionOrder(100)]   // after ApeAvatar has posed the bones
public class NetPlayer : NetworkBehaviour
{
    [Header("Synced (NetworkTransform on each)")]
    public Transform head;
    public Transform leftHand;
    public Transform rightHand;

    [Header("How the others see you")]
    public Transform avatarRoot;
    public ApeAvatar gorillaAvatar;
    public ApeAvatar monsterAvatar;
    [Tooltip("The monsters you can buy, kinds 1-4 (RIPSAW, QUAKE, BORER, STALKER).")]
    public ApeAvatar[] monsterForms;
    public ApeFurColor fur;
    public float monsterScale = 1.35f;

    [Header("Losing parts")]
    public Material deathMaterial;
    public float respawnSeconds = 4f;
    public float regrowSeconds = 15f;

    [Networked] public NetworkBool IsMonster { get; set; }
    /// <summary>Which monster (0 = the beast) and which weapon hands are running (bit 1 left, bit 2 right).</summary>
    [Networked] public byte Kind { get; set; }
    [Networked] public byte Weapons { get; set; }
    [Networked] public Vector3 FurRgb { get; set; }
    [Networked] public Vector3 LeftFingers { get; set; }
    [Networked] public Vector3 RightFingers { get; set; }
    [Networked] public NetworkBool HoldLeft { get; set; }
    [Networked] public NetworkBool HoldRight { get; set; }
    /// <summary>Parts torn off: 1 head (dead), 2 left arm, 4 right arm.</summary>
    [Networked] public byte Ripped { get; set; }
    [Networked] public NetworkBool Crushed { get; set; }
    [Networked] public PlayerRef RippedBy { get; set; }
    [Networked] public byte RippedHand { get; set; }
    [Networked] public TickTimer Regrow { get; set; }
    [Networked] public NetworkString<_16> Name { get; set; }
    /// <summary>Mine gear others can see: pickaxe tier in the left (bits 0-2) and right hand (3-5), head lamp on (6).</summary>
    [Networked] public byte Gear { get; set; }

    public static readonly List<NetPlayer> All = new List<NetPlayer>();
    public static NetPlayer Local { get; private set; }

    /// <summary>Your name (set on the computer), shown above your head to the others.</summary>
    public static string LocalName
    {
        get
        {
            if (string.IsNullOrEmpty(s_Name))
            {
                s_Name = PlayerPrefs.GetString("name", "");
                if (s_Name.Length == 0)
                {
                    s_Name = "GORILLA" + Random.Range(100, 1000);
                    PlayerPrefs.SetString("name", s_Name);
                }
            }
            return s_Name;
        }
        set
        {
            s_Name = string.IsNullOrEmpty(value) ? s_Name : value.ToUpperInvariant();
            PlayerPrefs.SetString("name", s_Name);
            PlayerPrefs.Save();
        }
    }
    static string s_Name;

    TextMesh m_Tag;
    GameHud m_Hud;
    bool m_WasForced;
    float m_ShiftReady;
    bool m_Shifted, m_ClickWas;
    GameState.Mode m_LastMode = (GameState.Mode)255;
    GameState.Phase m_LastPhase;

    // the owner's own rig
    ApeLocomotion m_Loco;
    PlayerRole m_Role;
    ApeFurColor m_LocalFur;
    HandGrabber m_LeftGrab, m_RightGrab;
    ApeAvatar[] m_LocalAvatars;
    GameObject m_Veil;
    readonly float[] m_Damage = new float[3];

    // what this machine shows
    NetBodyPart[] m_Hit;
    byte m_Shown, m_Predicted;
    float m_PredictedAt;
    int m_ShownMonster = -1;
    Vector3 m_ShownFur = new Vector3(-1f, -1f, -1f);

    public override void Spawned()
    {
        All.Add(this);
        if (HasStateAuthority)
        {
            Local = this;
            m_Loco = FindAnyObjectByType<ApeLocomotion>();
            m_Role = PlayerRole.Local;
            if (m_Loco)
            {
                m_LocalFur = m_Loco.GetComponent<ApeFurColor>();
                m_LocalAvatars = m_Loco.GetComponents<ApeAvatar>();
                foreach (var g in m_Loco.GetComponentsInChildren<HandGrabber>(true))
                    if (g.node == XRNode.LeftHand) m_LeftGrab = g;
                    else m_RightGrab = g;
            }
            if (avatarRoot) avatarRoot.gameObject.SetActive(false);    // you see your own body, not this copy
            GorillaNPC.LocalRipped += OnLocalNpcRip;
            GorillaNPC.LocalCrushed += OnLocalNpcCrush;
            GorillaNPC.LocalSpot += OnLocalNpcSpot;
            if (m_Loco) m_Hud = GameHud.Create(m_Loco.head);
            Copy();
        }
        else
        {
            m_Hit = new NetBodyPart[3];
            for (int i = 0; i < 3; i++) m_Hit[i] = NetBodyPart.Create(this, 1 << i);
            var tag = new GameObject("Name Tag");
            tag.transform.SetParent(transform, false);
            m_Tag = tag.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            m_Tag.font = font;
            tag.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            m_Tag.fontSize = 48;
            m_Tag.characterSize = 0.012f;
            m_Tag.anchor = TextAnchor.LowerCenter;
            m_Tag.alignment = TextAlignment.Center;
            m_Tag.color = new Color(1f, 1f, 1f, 0.85f);
            DepthText.Apply(m_Tag);                          // no seeing names through walls (it gave hiders away)
        }
    }

    // Owner: the game mode picks the monster, the shapeshifter shifts with the right stick, the HUD says what's up.
    void Update()
    {
        if (Object == null || !Object.IsValid || !HasStateAuthority) return;
        FollowCarrier();
        LateUpdateHurt();
        var gs = GameState.Instance;
        var me = Object.StateAuthority;
        bool forced = gs && gs.CurrentMode != GameState.Mode.Casual;
        bool shifter = gs && gs.IsShapeshifter(me);
        bool click = false;
        if (shifter)
        {
            var dev = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (dev.isValid) dev.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out click);
            if (click && !m_ClickWas && Time.time >= m_ShiftReady)     // each click switches monster <-> gorilla, no time limit
            {
                m_Shifted = !m_Shifted;
                m_ShiftReady = Time.time + 0.35f;
            }
        }
        else m_Shifted = false;
        m_ClickWas = click;
        if (m_Role)
        {
            m_Role.lockedByMode = forced;
            if (forced)
            {
                bool want = gs.ModeSaysMonster(me) || (shifter && m_Shifted);
                if (m_Role.isMonster != want) m_Role.SetMonster(want, false);
            }
            else if (m_WasForced) m_Role.SetMonster(PlayerPrefs.GetInt("monster", 0) == 1, false);
            m_WasForced = forced;
        }
        if (!m_Hud) return;
        string vote = gs ? VoteLine(gs) : "";
        if (!gs || gs.CurrentMode == GameState.Mode.Casual)
        {
            m_Hud.Line = vote;
            m_LastMode = gs ? gs.CurrentMode : (GameState.Mode)255;
            return;
        }
        if (gs.CurrentMode != m_LastMode || gs.CurrentPhase != m_LastPhase)
        {
            m_LastMode = gs.CurrentMode;
            m_LastPhase = gs.CurrentPhase;
            m_Hud.Flash(gs.Banner.ToString(), 4f);
            m_ShiftReady = 0f;
            m_Shifted = false;
        }
        string clock = gs.CurrentMode == GameState.Mode.Infection ? "" : "  " + Clock(gs.SecondsLeft);
        string line;
        if (gs.CurrentPhase == GameState.Phase.Ended) line = gs.Banner.ToString();
        else if (shifter) line = m_Shifted ? "MONSTER NOW: CLICK RIGHT STICK TO HIDE" : "SHAPESHIFTER: CLICK RIGHT STICK";
        else if (gs.ModeSaysMonster(me)) line = "YOU ARE THE MONSTER";
        else line = gs.CurrentMode == GameState.Mode.Shapeshifter ? "SOMEONE HERE IS NOT A GORILLA" : "DON'T GET RIPPED";
        m_Hud.Line = GameState.ModeNames[(int)gs.CurrentMode] + clock + "\n" + line + (vote.Length > 0 ? "\n" + vote : "");
    }

    static string VoteLine(GameState gs)
    {
        if (gs.Voting) return "VOTING ENDS IN " + Mathf.CeilToInt(gs.VoteSecondsLeft) + "s";
        return gs.HasNext ? "NEXT: " + gs.NextText : "";
    }

    static string Clock(float s)
    {
        int t = Mathf.Max(0, Mathf.CeilToInt(s));
        return (t / 60) + ":" + (t % 60).ToString("00");
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        if (Local == this)
        {
            Local = null;
            GorillaNPC.LocalRipped -= OnLocalNpcRip;
            GorillaNPC.LocalCrushed -= OnLocalNpcCrush;
            GorillaNPC.LocalSpot -= OnLocalNpcSpot;
            ApplyToLocalBody(0);                                       // leaving the room puts you back together
            if (m_Role && m_WasForced) m_Role.SetMonster(PlayerPrefs.GetInt("monster", 0) == 1, false);
            if (m_Role) m_Role.lockedByMode = false;
            if (m_Hud) Destroy(m_Hud.gameObject);
            if (m_Hurt) Destroy(m_Hurt);
            HealWounds();                                                  // leaving heals you too
        }
        if (m_Hit != null)
            foreach (var h in m_Hit)
                if (h) Destroy(h.gameObject);
    }

    // ------------------------------------------------------------------ owner: send your body
    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        Copy();
        if (Ripped != 0 && Regrow.Expired(Runner))
        {
            if ((Ripped & 1) != 0 && m_Loco) m_Loco.Teleport(m_Loco.SpawnPoint);
            Ripped = 0;
            Crushed = false;
            Regrow = TickTimer.None;
            System.Array.Clear(m_Damage, 0, m_Damage.Length);
        }
    }

    void Copy()
    {
        if (!m_Loco) return;
        if ((Ripped & 1) == 0)                                          // a dead body stays where it fell
        {
            head.SetPositionAndRotation(m_Loco.head.position, m_Loco.head.rotation);
            leftHand.SetPositionAndRotation(m_Loco.leftHand.position, m_Loco.leftHand.rotation);
            rightHand.SetPositionAndRotation(m_Loco.rightHand.position, m_Loco.rightHand.rotation);
        }
        IsMonster = m_Role && m_Role.isMonster;
        Kind = (byte)(m_Role ? m_Role.Kind : 0);
        Weapons = m_Role ? m_Role.WeaponsRunning : (byte)0;
        if (m_LocalFur)
        {
            Color c = m_LocalFur.furColor;
            FurRgb = new Vector3(c.r, c.g, c.b);
        }
        var av = LocalAvatar();
        if (av)
        {
            LeftFingers = av.Fingers(true);
            RightFingers = av.Fingers(false);
        }
        HoldLeft = m_LeftGrab && m_LeftGrab.HoldingGore;
        HoldRight = m_RightGrab && m_RightGrab.HoldingGore;
        bool lamp = CaveSave.Lamp && CaveWorld.Instance && CaveWorld.Instance.Inside;
        Gear = (byte)((m_LeftGrab ? m_LeftGrab.HeldToolTier : 0) | (m_RightGrab ? m_RightGrab.HeldToolTier : 0) << 3 | (lamp ? 64 : 0));
        string name = LocalName;
        if (Name.ToString() != name) Name = name;
    }

    ApeAvatar LocalAvatar()
    {
        if (m_LocalAvatars == null) return null;
        foreach (var a in m_LocalAvatars)
            if (a && a.enabled) return a;
        return null;
    }

    // ------------------------------------------------------------------ everyone: show it
    public override void Render()
    {
        if (!HasStateAuthority)
        {
            int k = Kind;
            int m = !IsMonster ? 0 : k > 0 && monsterForms != null && k <= monsterForms.Length && monsterForms[k - 1] ? 1 + k : 1;
            if (m != m_ShownMonster)
            {
                m_ShownMonster = m;
                if (gorillaAvatar) gorillaAvatar.gameObject.SetActive(m == 0);
                if (monsterAvatar) monsterAvatar.gameObject.SetActive(m == 1);
                if (monsterForms != null)
                    for (int i = 0; i < monsterForms.Length; i++)
                        if (monsterForms[i]) monsterForms[i].gameObject.SetActive(m == i + 2);
                if (avatarRoot) avatarRoot.localScale = Vector3.one * (m >= 1 ? monsterScale : 1f);
            }
            if (m >= 2) ShowWeapons(m - 2, Weapons);
            Vector3 f = FurRgb;
            if (fur && f != m_ShownFur)
            {
                m_ShownFur = f;
                fur.SetFurColor(new Color(f.x, f.y, f.z));
            }
            var av = Shown;
            if (av)
            {
                av.remoteLeftFingers = LeftFingers;
                av.remoteRightFingers = RightFingers;
            }
        }
        if (!HasStateAuthority && Gear != m_ShownGear) ShowGear(Gear);
        if (m_Predicted != 0 && Time.time - m_PredictedAt > 3f)          // the owner never confirmed it
        {
            m_Predicted &= Ripped;
            SetHidden((byte)(m_Shown | m_Predicted));
        }
        byte now = Ripped;
        if (now != m_Shown) Show(now);
    }

    ApeAvatar Shown => m_ShownMonster == 1 ? monsterAvatar : m_ShownMonster >= 2 ? monsterForms[m_ShownMonster - 2] : gorillaAvatar;

    MonsterArm[][] m_FormArms;

    // Another player's chainsaw or drill: runs when theirs runs (it sounds and spins here too).
    void ShowWeapons(int form, byte running)
    {
        m_FormArms ??= new MonsterArm[monsterForms.Length][];
        var arms = m_FormArms[form] ??= monsterForms[form].GetComponentsInChildren<MonsterArm>(true);
        foreach (var a in arms)
            if (a) a.remoteRunning = (running & (a.right ? 2 : 1)) != 0;
    }

    IEnumerable<ApeAvatar> AllAvatars()
    {
        if (gorillaAvatar) yield return gorillaAvatar;
        if (monsterAvatar) yield return monsterAvatar;
        if (monsterForms != null)
            foreach (var a in monsterForms)
                if (a) yield return a;
    }

    // ------------------------------------------------------------------ mine gear on other players
    int m_ShownGear = -1;
    GameObject m_GearLeft, m_GearRight, m_GearLamp;
    static readonly Color[] PickColors = { Color.gray, new Color(0.45f, 0.43f, 0.4f), new Color(0.75f, 0.76f, 0.78f), new Color(1f, 0.78f, 0.3f), new Color(0.55f, 0.95f, 1f) };

    void ShowGear(byte gear)
    {
        m_ShownGear = gear;
        SetPick(ref m_GearLeft, leftHand, gear & 7);
        SetPick(ref m_GearRight, rightHand, (gear >> 3) & 7);
        bool lamp = (gear & 64) != 0;
        if (lamp && !m_GearLamp && head)
        {
            m_GearLamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(m_GearLamp.GetComponent<Collider>());
            m_GearLamp.name = "Head Lamp";
            m_GearLamp.transform.SetParent(head, false);
            m_GearLamp.transform.localPosition = new Vector3(0f, 0.08f, 0.08f);
            m_GearLamp.transform.localScale = new Vector3(0.05f, 0.035f, 0.03f);
            var m = new Material(Shader.Find("Standard")) { color = new Color(1f, 0.9f, 0.7f) };
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(2f, 1.7f, 1.2f));
            m_GearLamp.GetComponent<Renderer>().sharedMaterial = m;
        }
        if (m_GearLamp) m_GearLamp.SetActive(lamp);
    }

    static void SetPick(ref GameObject shown, Transform hand, int tier)
    {
        if (shown && shown.name != "Pickaxe " + tier) { Destroy(shown); shown = null; }
        if (tier <= 0 || shown || !hand) return;
        shown = new GameObject("Pickaxe " + tier);
        shown.transform.SetParent(hand, false);
        var wood = new Material(Shader.Find("Standard")) { color = new Color(0.45f, 0.3f, 0.18f) };
        var metal = new Material(Shader.Find("Standard")) { color = PickColors[Mathf.Clamp(tier, 0, 4)] };
        metal.SetFloat("_Metallic", tier >= 2 ? 0.8f : 0.1f);
        metal.SetFloat("_Glossiness", 0.6f);
        var handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(handle.GetComponent<Collider>());
        handle.transform.SetParent(shown.transform, false);
        handle.transform.localPosition = new Vector3(0f, 0f, 0.25f);
        handle.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        handle.transform.localScale = new Vector3(0.035f, 0.32f, 0.035f);
        handle.GetComponent<Renderer>().sharedMaterial = wood;
        var headPiece = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(headPiece.GetComponent<Collider>());
        headPiece.transform.SetParent(shown.transform, false);
        headPiece.transform.localPosition = new Vector3(0f, 0f, 0.56f);
        headPiece.transform.localScale = new Vector3(0.05f, 0.42f, 0.05f);
        headPiece.GetComponent<Renderer>().sharedMaterial = metal;
    }

    void LateUpdate()
    {
        if (m_Hit == null || Object == null || !Object.IsValid) return;
        var av = Shown;
        if (!av || !av.Bone(0)) return;
        float s = avatarRoot ? avatarRoot.lossyScale.x : 1f;
        if (m_Tag)
        {
            var cam = Camera.main;
            m_Tag.text = Name.ToString();
            m_Tag.transform.position = head.position + Vector3.up * 0.32f * s;
            if (cam) m_Tag.transform.rotation = Quaternion.LookRotation(m_Tag.transform.position - cam.transform.position);
            m_Tag.gameObject.SetActive((m_Shown & 1) == 0);
        }
        byte gone = (byte)(m_Shown | m_Predicted);
        m_Hit[0].Place(head.position - head.forward * 0.03f * s, head.position, 0.15f * s, (gone & 1) == 0);
        for (int k = 0; k < 2; k++)
        {
            Transform elbow = av.Bone(1 + 2 * k), wrist = av.Bone(2 + 2 * k);
            Vector3 end = wrist.position + (wrist.position - elbow.position).normalized * 0.12f * s;
            m_Hit[1 + k].Place(elbow.position, end, 0.085f * s, (gone & (2 << k)) == 0);
        }
    }

    GameObject m_Hurt;
    Material m_HurtMat;
    float m_HurtAmount;

    // The bone of this body nearest a hit on the head (1) or an arm (2 left, 4 right).
    Transform NearestBone(ApeAvatar av, int bit, Vector3 point)
    {
        if (!av) return head;
        int[] candidates = bit == 1 ? new[] { 0 } : bit == 2 ? new[] { 5, 1, 2 } : new[] { 6, 3, 4 };
        Transform best = null;
        foreach (int i in candidates)
        {
            var b = av.Bone(i);
            if (b && (!best || (b.position - point).sqrMagnitude < (best.position - point).sqrMagnitude)) best = b;
        }
        return best ? best : head;
    }

    void HealWounds()
    {
        if (m_LocalAvatars != null)
            foreach (var a in m_LocalAvatars)
            {
                var w = a ? a.GetComponent<WoundSkin>() : null;
                if (w) w.Clear();
            }
        foreach (var a in AllAvatars())
        {
            var w = a.GetComponent<WoundSkin>();
            if (w) w.Clear();
        }
    }

    // You got hit: the view flashes red, harder the harder the hit.
    void Hurt(float amount)
    {
        m_HurtAmount = Mathf.Clamp01(m_HurtAmount + amount / 110f);
        if (m_Hurt || !m_Loco || !deathMaterial) return;
        m_Hurt = GameObject.CreatePrimitive(PrimitiveType.Quad);
        m_Hurt.name = "Hurt Flash";
        Destroy(m_Hurt.GetComponent<Collider>());
        m_Hurt.transform.SetParent(m_Loco.head, false);
        m_Hurt.transform.localPosition = new Vector3(0f, 0f, 0.09f);
        m_Hurt.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
        m_HurtMat = new Material(deathMaterial);
        var r = m_Hurt.GetComponent<MeshRenderer>();
        r.sharedMaterial = m_HurtMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void LateUpdateHurt()
    {
        if (!m_Hurt) return;
        m_HurtAmount = Mathf.MoveTowards(m_HurtAmount, 0f, Time.deltaTime * 0.9f);
        m_HurtMat.color = new Color(0.55f, 0f, 0f, m_HurtAmount * 0.7f);
        m_Hurt.SetActive(m_HurtAmount > 0.01f);
    }

    void Show(byte now)
    {
        byte added = (byte)(now & ~m_Shown);
        m_Shown = now;
        if (now == 0) m_Predicted = 0;
        if (now == 0) HealWounds();                                       // back in one piece: the wounds heal
        SetHidden((byte)(now | m_Predicted));
        if (HasStateAuthority) ApplyToLocalBody(now);
        for (int bit = 1; bit <= 4; bit <<= 1)
            if ((added & bit) != 0 && (m_Predicted & bit) == 0)           // (whoever tore it off already saw it)
                PartOff(bit, RippedBy, RippedHand, Crushed && bit == 1);
        UpdateRagdoll(now);
    }

    Ragdoll m_Ragdoll;

    // Everyone else sees a killed player's body drop limp, knocked away from whoever killed them, until they're back.
    void UpdateRagdoll(byte now)
    {
        if (HasStateAuthority) return;                                     // your own death shows as the red veil
        bool dead = (now & 1) != 0;
        if (dead && !m_Ragdoll)
        {
            var av = Shown;
            if (!av || !av.model) return;
            Vector3 away = -av.model.forward;
            foreach (var other in FindObjectsByType<NetPlayer>(FindObjectsSortMode.None))
                if (other != this && other.Object && other.Object.IsValid && other.Object.StateAuthority == RippedBy)
                    away = head.position - other.head.position;
            away.y = 0f;
            away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
            float s = IsMonster ? monsterScale : 1f;
            m_Ragdoll = Ragdoll.Begin(av, (away * 1.8f + Vector3.up * 1.1f) * s, transform);
        }
        else if (!dead && m_Ragdoll)
        {
            m_Ragdoll.Stop();
            m_Ragdoll = null;
        }
    }

    void SetHidden(byte gone)
    {
        foreach (var a in AllAvatars()) a.hiddenParts = gone;
    }

    // Your own body: missing arms can't climb or grab; no head and you're dead until you respawn.
    void ApplyToLocalBody(byte gone)
    {
        if (m_LocalAvatars != null)
            foreach (var a in m_LocalAvatars)
                if (a) a.hiddenParts = gone;
        bool dead = (gone & 1) != 0;
        if (m_Loco)
        {
            m_Loco.frozen = dead;
            m_Loco.leftDisabled = (gone & 2) != 0;
            m_Loco.rightDisabled = (gone & 4) != 0;
        }
        if (m_LeftGrab) m_LeftGrab.enabled = !dead && (gone & 2) == 0;
        if (m_RightGrab) m_RightGrab.enabled = !dead && (gone & 4) == 0;
        Veil(dead);
    }

    void Veil(bool on)
    {
        if (on && !m_Veil && m_Loco && deathMaterial)
        {
            m_Veil = GameObject.CreatePrimitive(PrimitiveType.Quad);
            m_Veil.name = "Death Veil";
            Destroy(m_Veil.GetComponent<Collider>());
            m_Veil.transform.SetParent(m_Loco.head, false);
            m_Veil.transform.localPosition = new Vector3(0f, 0f, 0.1f);
            m_Veil.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
            var r = m_Veil.GetComponent<MeshRenderer>();
            r.sharedMaterial = deathMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        if (m_Veil) m_Veil.SetActive(on);
    }

    // The part comes off here: blood and sounds, and the torn-off piece goes into the ripper's hand.
    void PartOff(int bit, PlayerRef by, int hand, bool crush)
    {
        var npc = GorillaNPC.Any;
        if (!npc) return;
        var av = HasStateAuthority ? LocalAvatar() : Shown;
        float scale = IsMonster ? monsterScale : 1f;
        Transform bone = av ? av.Bone(bit == 1 ? 0 : bit == 2 ? 5 : 6) : null;
        Vector3 cut = bit == 1 || !bone ? head.position + Vector3.down * 0.1f * scale : bone.position;
        Vector3 center = av && av.model ? av.model.position : cut + Vector3.down;
        Vector3 outward = (cut - center).normalized;
        Transform stump = bone ? bone.parent : null;
        if (crush)
        {
            npc.PlayerCrushFx(head.position, stump);
            return;
        }
        var piece = npc.MakeLoosePart(bit, cut, bone ? bone.rotation : head.rotation, scale);
        npc.PlayerRipFx(cut, outward, bit == 1, stump, piece ? piece.transform : null);
        if (!piece) return;
        var ripper = Find(by);
        if (hand < 2 && ripper && ripper == Local)
        {
            var g = hand == 0 ? ripper.m_LeftGrab : ripper.m_RightGrab;
            if (g) g.ForceGrab(piece);
        }
        else if (hand < 2 && ripper)
        {
            FollowHand.Attach(piece, hand == 0 ? ripper.leftHand : ripper.rightHand,
                () => ripper && ripper.Object && ripper.Object.IsValid && (hand == 0 ? (bool)ripper.HoldLeft : (bool)ripper.HoldRight));
        }
        else piece.linearVelocity = outward * 3f;
    }

    static NetPlayer Find(PlayerRef p)
    {
        foreach (var n in All)
            if (n && n.Object && n.Object.IsValid && n.Object.StateAuthority == p) return n;
        return null;
    }

    // ------------------------------------------------------------------ the monster carrying this player
    HandGrabber m_LocalCarrier;          // on the monster's machine: the hand that picked this player up
    NetPlayer m_Carrier;                 // on the victim's machine: who is carrying me
    byte m_CarryHand;
    Vector3 m_CarryOffset;

    public HandGrabber LocalCarrier => m_LocalCarrier;

    public void StartCarry(HandGrabber g)
    {
        if (m_LocalCarrier || (Ripped & 1) != 0 || !Object || !Object.IsValid) return;
        m_LocalCarrier = g;
        RPC_Carry((byte)(g.node == XRNode.RightHand ? 1 : 0), head.position - g.transform.position);
    }

    public void EndCarry(HandGrabber g, Vector3 velocity)
    {
        if (g != m_LocalCarrier) return;
        m_LocalCarrier = null;
        if (Object && Object.IsValid) RPC_Drop(velocity);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Carry(byte hand, Vector3 offset, RpcInfo info = default)
    {
        m_Carrier = Find(info.Source);
        m_CarryHand = hand;
        m_CarryOffset = offset;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Drop(Vector3 velocity, RpcInfo info = default)
    {
        if (!m_Carrier) return;
        m_Carrier = null;
        if (!m_Loco) return;
        m_Loco.frozen = (Ripped & 1) != 0;
        m_Loco.Fling(Vector3.ClampMagnitude(velocity * 1.4f, 12f));
    }

    // Victim: your body hangs from the monster's hand.
    void FollowCarrier()
    {
        if (!m_Carrier || !m_Loco) return;
        if (!m_Carrier.Object || !m_Carrier.Object.IsValid || (Ripped & 1) != 0)
        {
            m_Carrier = null;
            m_Loco.frozen = (Ripped & 1) != 0;
            return;
        }
        Transform h = m_CarryHand == 0 ? m_Carrier.leftHand : m_Carrier.rightHand;
        Vector3 delta = h.position + m_CarryOffset - m_Loco.head.position;
        m_Loco.frozen = true;
        if (delta.sqrMagnitude > 1e-6f) m_Loco.Teleport(m_Loco.transform.position + delta);
    }

    // ------------------------------------------------------------------ the monster hurting this player
    /// <summary>The local monster tore this part off: show it here right away and tell the owner.</summary>
    public void RequestRip(int bit, HandGrabber by, bool crush)
    {
        if (((Ripped | m_Predicted) & bit) != 0 || (Ripped & 1) != 0) return;
        byte hand = (byte)(by && by.node == XRNode.RightHand ? 1 : 0);
        m_Predicted |= (byte)bit;
        m_PredictedAt = Time.time;
        SetHidden((byte)(m_Shown | m_Predicted));
        PartOff(bit, Runner.LocalPlayer, crush ? 255 : hand, crush);
        RPC_Rip((byte)bit, hand, crush);
    }

    /// <summary>The local monster punched or bashed this part.</summary>
    public void SendHit(int bit, float amount, Vector3 point, Vector3 dir, HandGrabber by)
    {
        if (((Ripped | m_Predicted) & bit) != 0) return;
        RPC_Hit((byte)bit, amount, point, dir);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_Rip(byte bit, byte hand, NetworkBool crush, RpcInfo info = default)
    {
        Rip(bit, hand, crush, info.Source);
    }

    [Rpc(RpcSources.All, RpcTargets.All)]
    public void RPC_Hit(byte bit, float amount, Vector3 point, Vector3 dir, RpcInfo info = default)
    {
        var npc = GorillaNPC.Any;
        if (npc)
        {
            npc.HitEffect(point, dir, amount);
            var av = HasStateAuthority ? LocalAvatar() : Shown;
            var skin = av && av.model ? av.model.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            npc.Wound(WoundSkin.On(av), NearestBone(av, bit, point), point, dir, amount, skin, bit == 1 ? 0 : 1);   // a real hole in the skin where it landed
        }
        if (!HasStateAuthority) return;
        Hurt(amount);
        int i = bit == 1 ? 0 : bit == 2 ? 1 : 2;
        m_Damage[i] += amount;
        if (m_Damage[i] < 100f) return;
        m_Damage[i] = 0f;
        Rip(bit, 255, false, info.Source);                               // punched clean off: it flies
    }

    void Rip(byte bit, byte hand, bool crush, PlayerRef by)
    {
        if ((Ripped & bit) != 0 || (Ripped & 1) != 0) return;            // already gone, or already dead
        RippedBy = by;
        RippedHand = hand;
        Crushed = crush;
        Ripped |= bit;
        Regrow = TickTimer.CreateFromSeconds(Runner, (Ripped & 1) != 0 ? respawnSeconds : regrowSeconds);
        if (bit == 1 && GameState.Instance) GameState.Instance.RPC_Killed(Object.StateAuthority, by);   // the round keeps score
    }

    // ------------------------------------------------------------------ the gore gorilla, shared
    void OnLocalNpcRip(GorillaNPC npc, GorePart part)
    {
        if (!Object || !Object.IsValid) return;
        byte hand = 255;
        if (m_LeftGrab && m_LeftGrab.IsHolding(part.gameObject)) hand = 0;
        else if (m_RightGrab && m_RightGrab.IsHolding(part.gameObject)) hand = 1;
        RPC_NpcRip((byte)part.bit, hand);
    }

    void OnLocalNpcCrush(GorillaNPC npc, GorePart part)
    {
        if (Object && Object.IsValid) RPC_NpcCrush();
    }

    void OnLocalNpcSpot(GorillaNPC npc, int index, HandGrabber by)
    {
        if (!Object || !Object.IsValid || index < 0) return;
        RPC_NpcSpot((byte)index, (byte)(by && by.node == XRNode.RightHand ? 1 : 0));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.Proxies)]
    public void RPC_NpcSpot(byte index, byte hand)
    {
        var npc = GorillaNPC.Any;
        if (!npc) return;
        Transform h = hand == 0 ? leftHand : rightHand;
        npc.RemoteSpot(index, h, () => Object && Object.IsValid && (hand == 0 ? (bool)HoldLeft : (bool)HoldRight));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.Proxies)]
    public void RPC_NpcRip(byte bit, byte hand)
    {
        var npc = GorillaNPC.Any;
        if (!npc) return;
        Transform h = hand == 0 ? leftHand : hand == 1 ? rightHand : null;
        npc.RemoteRip(bit, h, () => Object && Object.IsValid && (hand == 0 ? (bool)HoldLeft : (bool)HoldRight));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.Proxies)]
    public void RPC_NpcCrush()
    {
        if (GorillaNPC.Any) GorillaNPC.Any.RemoteCrush();
    }
}

/// <summary>Another player's head or arm: the monster can grab and pull it, squeeze it, punch it or chop it off.</summary>
public class NetBodyPart : MonoBehaviour, IPullable
{
    public NetPlayer owner;
    public int bit;                         // 1 head, 2 left arm, 4 right arm
    public float ripDistance = 0.2f;        // metres the monster's hand must pull away...
    public float ripHold = 0.3f;            // ...for this long
    readonly List<HandGrabber> m_Holders = new List<HandGrabber>();
    Collider m_Collider;
    float m_Full, m_StartSpan;

    public static NetBodyPart Create(NetPlayer owner, int bit)
    {
        var go = new GameObject(bit == 1 ? "Head Hitbox" : bit == 2 ? "Left Arm Hitbox" : "Right Arm Hitbox");
        int layer = LayerMask.NameToLayer("Grabbable");
        if (layer >= 0) go.layer = layer;
        go.transform.SetParent(owner.transform, false);
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        var p = go.AddComponent<NetBodyPart>();
        p.owner = owner;
        p.bit = bit;
        if (bit == 1) p.m_Collider = go.AddComponent<SphereCollider>();
        else
        {
            var cap = go.AddComponent<CapsuleCollider>();
            cap.direction = 2;
            p.m_Collider = cap;
        }
        return p;
    }

    /// <summary>A sphere at a, or a capsule from a to b.</summary>
    public void Place(Vector3 a, Vector3 b, float radius, bool on)
    {
        if (m_Collider.enabled != on) m_Collider.enabled = on;
        if (!on) return;
        if (m_Collider is SphereCollider s)
        {
            transform.position = a;
            s.radius = radius;
            return;
        }
        var cap = (CapsuleCollider)m_Collider;
        Vector3 d = b - a;
        transform.SetPositionAndRotation((a + b) * 0.5f, d.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(d) : Quaternion.identity);
        cap.radius = radius;
        cap.height = d.magnitude + radius * 2f;
    }

    public void AddHolder(HandGrabber g)
    {
        if (!m_Holders.Contains(g)) m_Holders.Add(g);
        if (m_Holders.Count == 2) m_StartSpan = Span();
        if (g.IsMonster && owner) owner.StartCarry(g);                // the first monster hand on you picks you up
    }

    public void RemoveHolder(HandGrabber g)
    {
        m_Holders.Remove(g);
        m_Full = 0f;
        if (owner) owner.EndCarry(g, g.Velocity);                      // let go: you get thrown
    }

    float Span() => Vector3.Distance(m_Holders[0].transform.position, m_Holders[1].transform.position);

    /// <summary>The monster is pulling on it (metres, at normal size). True when it came off.</summary>
    public bool Pull(HandGrabber by, float pull)
    {
        if (!owner) return false;
        float t = Mathf.InverseLerp(0.04f, ripDistance, pull);
        by.Buzz(0.05f + 0.55f * t * t);
        if (bit == 1 && m_Holders.Count == 2 && m_StartSpan > 0.05f && Span() < m_StartSpan * 0.55f)   // squeezed
        {
            owner.RequestRip(1, by, true);
            foreach (var h in m_Holders.ToArray())
                if (h && h != by) h.Drop();
            return true;
        }
        if (by == owner.LocalCarrier) return false;                      // the carrying hand holds on; the other one rips
        m_Full = t >= 1f ? m_Full + Time.deltaTime : 0f;
        if (m_Full < ripHold) return false;
        owner.RequestRip(bit, by, false);
        return true;
    }

    public void Punch(HandGrabber by, Vector3 point, Vector3 velocity)
    {
        if (owner) owner.SendHit(bit, velocity.magnitude * 14f, point, velocity.normalized, by);
    }

    public void Chop(HandGrabber by, Vector3 point, Vector3 velocity, bool sharp, float speed)
    {
        if (!owner) return;
        if (sharp) owner.RequestRip(bit, by, false);
        else owner.SendHit(bit, speed * 10f, point, velocity.sqrMagnitude > 0.01f ? velocity.normalized : Vector3.down, by);
    }
}
