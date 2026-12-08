using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Gorilla or monster. The monster is bigger, wears a monster body, and is the only one who can rip, crush, punch
/// apart or chop the gorillas. Which monster: the horned beast everyone has, or one bought in the mine's monster lab
/// (RIPSAW, QUAKE, BORER, STALKER), each with its own weapon hand(s). Any monster can be tried free for a minute.
/// </summary>
public class PlayerRole : MonoBehaviour
{
    public bool isMonster;
    public float monsterScale = 1.35f;
    /// <summary>The room's game mode decides who is the monster (the computer can't change it).</summary>
    [System.NonSerialized] public bool lockedByMode;
    [Header("Gorilla")]
    public Behaviour[] gorillaDrivers;
    public GameObject[] gorillaModels;
    [Header("Monster")]
    public Behaviour[] monsterDrivers;
    public GameObject[] monsterModels;

    [System.Serializable]
    public class Form
    {
        public Behaviour[] drivers;
        public GameObject[] models;     // your body, then its mirror copy
        public MonsterArm[] arms;       // your body's weapon hands (they do the hitting)
    }
    [Tooltip("The monsters you can buy: kinds 1-4 (RIPSAW, QUAKE, BORER, STALKER).")]
    public Form[] forms;

    public static PlayerRole Local { get; private set; }
    /// <summary>The monster you are when you're the monster (0 = the beast), counting a free try.</summary>
    public int Kind => m_TryKind >= 0 ? m_TryKind : CaveSave.MonsterKind;
    /// <summary>The monster being tried (-1 = none) and the seconds left.</summary>
    public int TryingKind => m_TryKind;
    public float TryLeft => m_TryKind >= 0 ? Mathf.Max(0f, m_TryUntil - Time.time) : 0f;

    int m_TryKind = -1, m_ShownKind = -1;
    bool m_TryMadeMonster;
    float m_TryUntil;
    HandGrabber m_Left, m_Right;

    void Awake() => Local = this;

    void Start()
    {
        foreach (var g in GetComponentsInChildren<HandGrabber>(true))
            if (g.node == XRNode.LeftHand) m_Left = g;
            else m_Right = g;
        SetMonster(PlayerPrefs.GetInt("monster", 0) == 1);
        MicInput.Ensure();                                                 // your voice: for the voice chat and your face
        if (gorillaModels != null && gorillaModels.Length > 0 && gorillaModels[0])
            VoiceFace.Add(gorillaModels[0].transform, () => MicInput.Level, () => MicInput.Screaming);
        if (monsterModels != null && monsterModels.Length > 0 && monsterModels[0])
            VoiceFace.Add(monsterModels[0].transform, () => MicInput.Level, () => MicInput.Screaming, 30f);
        if (forms != null)
            foreach (var f in forms)
                if (f != null && f.models != null && f.models.Length > 0 && f.models[0])
                    VoiceFace.Add(f.models[0].transform, () => MicInput.Level, () => MicInput.Screaming, 30f);
        CaveSave.Changed += OnSaveChanged;
    }

    void OnDestroy() => CaveSave.Changed -= OnSaveChanged;

    void OnSaveChanged()
    {
        if (Kind != m_ShownKind) Apply();
    }

    void Update()
    {
        if (m_TryKind >= 0 && Time.time >= m_TryUntil) EndTry();
    }

    public void SetMonster(bool monster, bool save = true)
    {
        isMonster = monster;
        if (save)
        {
            PlayerPrefs.SetInt("monster", monster ? 1 : 0);
            PlayerPrefs.Save();
        }
        Apply();
    }

    /// <summary>Wear a monster you own; it shows right away when you're the monster.</summary>
    public bool Wear(int kind)
    {
        if (!CaveSave.SelectMonster(kind)) return false;
        if (m_TryKind >= 0) EndTry();
        Apply();
        return true;
    }

    /// <summary>Try any monster for a minute. If the game mode lets you pick, it makes you the monster for that minute.</summary>
    public bool Try(int kind)
    {
        if (kind < 0 || kind >= MonsterKinds.Count) return false;
        if (!isMonster && lockedByMode) return false;
        m_TryKind = kind;
        m_TryUntil = Time.time + MonsterKinds.TrySeconds;
        if (!isMonster)
        {
            m_TryMadeMonster = true;
            SetMonster(true, false);
        }
        else Apply();
        return true;
    }

    void EndTry()
    {
        m_TryKind = -1;
        if (m_TryMadeMonster)
        {
            m_TryMadeMonster = false;
            if (!lockedByMode)
            {
                SetMonster(false, false);
                return;
            }
        }
        Apply();
    }

    void Apply()
    {
        int kind = Kind;
        bool monster = isMonster;
        bool hasForm = kind > 0 && forms != null && kind <= forms.Length && forms[kind - 1] != null &&
                       forms[kind - 1].models != null && forms[kind - 1].models.Length > 0;
        bool beast = monster && !hasForm;
        foreach (var b in gorillaDrivers) if (b) b.enabled = !monster;
        Show(gorillaModels, !monster);
        foreach (var b in monsterDrivers) if (b) b.enabled = beast;
        Show(monsterModels, beast);
        MonsterArm left = null, right = null;
        if (forms != null)
            for (int i = 0; i < forms.Length; i++)
            {
                var f = forms[i];
                if (f == null) continue;
                bool on = monster && hasForm && kind == i + 1;
                if (f.drivers != null) foreach (var b in f.drivers) if (b) b.enabled = on;
                Show(f.models, on);
                if (f.arms == null) continue;
                foreach (var a in f.arms)
                {
                    if (!a) continue;
                    a.hand = on ? (a.right ? m_Right : m_Left) : null;
                    if (on && a.right) right = a;
                    else if (on) left = a;
                }
            }
        if (m_Left) m_Left.arm = left;
        if (m_Right) m_Right.arm = right;
        transform.localScale = Vector3.one * (monster ? monsterScale : 1f);
        m_ShownKind = kind;
    }

    /// <summary>Which weapon hands are running right now (bit 1 left, bit 2 right), for the network.</summary>
    public byte WeaponsRunning
    {
        get
        {
            byte b = 0;
            if (m_Left && m_Left.arm && m_Left.arm.Running) b |= 1;
            if (m_Right && m_Right.arm && m_Right.arm.Running) b |= 2;
            return b;
        }
    }

    static void Show(GameObject[] models, bool on)
    {
        if (models == null) return;
        foreach (var m in models)
            if (m)
                foreach (var r in m.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
    }
}
