using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;

/// <summary>
/// OWNER MENU: test tools for the game's owner.
///   Open/close: hold Y (left controller) and B (right controller) together for 2 seconds.
///   The first time on a headset it asks for the PIN (below), then remembers that headset.
///   Poke the buttons with your pointing finger: money, mine level, best gear, all monsters, a backpack of diamonds,
///   be a monster or a gorilla, switch monster, and jump into or out of the mine or back to the start.
/// TO REMOVE IT: delete the folder Assets/Gorilla/Scripts/Owner. Nothing else in the game uses this file.
/// </summary>
public class OwnerMenu : CavePanel
{
    const string Pin = "7319";                              // change to your own digits
    const string UnlockKey = "ripps_owner_unlocked";
    const float HoldSeconds = 2f;
    const float W = 720f, H = 600f;

    static OwnerMenu s_Open;
    static Watcher s_Watcher;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (s_Watcher) return;
        var go = new GameObject("Owner Menu (delete Scripts/Owner to remove it)");
        DontDestroyOnLoad(go);
        s_Watcher = go.AddComponent<Watcher>();
    }

    /// <summary>Watches for the two-button hold, and remembers where you started in each map.</summary>
    class Watcher : MonoBehaviour
    {
        public Vector3 spawn;
        public bool hasSpawn;
        float m_Held;
        bool m_Fired;

        void OnEnable() => SceneManager.sceneLoaded += OnScene;
        void OnDisable() => SceneManager.sceneLoaded -= OnScene;
        void Start() => Remember();

        void OnScene(Scene s, LoadSceneMode mode)
        {
            hasSpawn = false;
            Invoke(nameof(Remember), 0.5f);
        }

        void Remember()
        {
            var loco = FindAnyObjectByType<ApeLocomotion>();
            if (!loco) return;
            spawn = loco.head.position;
            hasSpawn = true;
        }

        void Update()
        {
            if (Held(XRNode.LeftHand) && Held(XRNode.RightHand))
            {
                m_Held += Time.unscaledDeltaTime;
                if (m_Held >= HoldSeconds && !m_Fired)
                {
                    m_Fired = true;
                    Toggle();
                }
            }
            else
            {
                m_Held = 0f;
                m_Fired = false;
            }
        }

        static bool Held(XRNode node)
        {
            var d = InputDevices.GetDeviceAtXRNode(node);
            return d.isValid && d.TryGetFeatureValue(CommonUsages.secondaryButton, out bool b) && b;
        }
    }

    static void Toggle()
    {
        if (s_Open)
        {
            Destroy(s_Open.gameObject);
            s_Open = null;
            return;
        }
        var loco = FindAnyObjectByType<ApeLocomotion>();
        if (!loco) return;
        Vector3 fwd = loco.head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
        float s = Mathf.Max(loco.transform.lossyScale.x, 0.5f);         // the monster is bigger
        var go = new GameObject("Owner Menu Panel");
        go.SetActive(false);
        go.transform.SetPositionAndRotation(loco.head.position + fwd * 0.5f * s - Vector3.up * 0.22f * s,
                                            Quaternion.LookRotation(fwd) * Quaternion.Euler(22f, 0f, 0f));   // tipped back, facing you
        var menu = go.AddComponent<OwnerMenu>();
        menu.uiSize = new Vector2(W, H);
        go.SetActive(true);
        s_Open = menu;
        foreach (var node in new[] { XRNode.LeftHand, XRNode.RightHand })
            InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0u, 0.6f, 0.15f);
    }

    // ------------------------------------------------------------------ the screen
    static bool Unlocked => PlayerPrefs.GetInt(UnlockKey, 0) == 1;

    Text m_Note, m_Status, m_PinText;
    readonly System.Collections.Generic.List<GameObject> m_PinKeys = new System.Collections.Generic.List<GameObject>();
    readonly System.Collections.Generic.List<GameObject> m_MenuKeys = new System.Collections.Generic.List<GameObject>();
    string m_Typed = "", m_NoteText = "";
    Color m_NoteColor = MineUI.Dim;
    float m_NoteUntil, m_ResetArmed;

    static readonly (string key, string label, Color color)[] Buttons =
    {
        ("M1K", "+$1,000", MineUI.Green), ("M10K", "+$10,000", MineUI.Green), ("M100K", "+$100,000", MineUI.Green),
        ("LEVEL", "MAX MINE LEVEL", MineUI.Blue), ("GEAR", "BEST GEAR", MineUI.Blue), ("MONSTERS", "OWN ALL MONSTERS", MineUI.Blue),
        ("DIAMONDS", "BAG OF DIAMONDS", MineUI.Blue), ("BEMON", "BE THE MONSTER", MineUI.Red), ("BEGOR", "BE A GORILLA", MineUI.Gray),
        ("NEXTMON", "NEXT MONSTER", MineUI.Red), ("MINE", "GO TO THE MINE", MineUI.Amber), ("LEAVE", "LEAVE THE MINE", MineUI.Amber),
        ("SPAWN", "GO TO START", MineUI.Amber), ("RESET", "RESET SAVE", MineUI.Gray), ("LOCK", "LOCK MENU", MineUI.Gray),
    };

    protected override void Build()
    {
        MineUI.Img(Root, "Panel", 0f, 0f, W, H, Color.white);
        MineUI.Img(Root, "Button", 10f, 10f, W - 20f, 64f, new Color32(40, 40, 52, 255));
        MineUI.Txt(Root, "OWNER MENU", 26f, 10f, 300f, 64f, 34, MineUI.Gold);
        m_Note = MineUI.Txt(Root, "", 320f, 10f, W - 340f, 64f, 20, MineUI.Dim, TextAnchor.MiddleRight, true);
        // the PIN pad
        m_PinText = MineUI.Txt(Root, "", 0f, 96f, W, 70f, 48, MineUI.Ink, TextAnchor.MiddleCenter);
        m_PinKeys.Add(m_PinText.gameObject);
        string[] pad = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "CLR", "0", "OK" };
        for (int i = 0; i < pad.Length; i++)
        {
            float x = W * 0.5f - 165f + (i % 3) * 112f, y = 180f + (i / 3) * 96f;
            var k = Button(Root, "PIN" + pad[i], pad[i], x, y, 100f, 84f, pad[i] == "OK" ? MineUI.Green : pad[i] == "CLR" ? MineUI.Gray : MineUI.Blue, null, 34);
            m_PinKeys.Add(k.gameObject);
        }
        // the tools
        for (int i = 0; i < Buttons.Length; i++)
        {
            var (key, label, color) = Buttons[i];
            float bw = (W - 40f - 2 * 12f) / 3f, x = 20f + (i % 3) * (bw + 12f), y = 92f + (i / 3) * 84f;
            m_MenuKeys.Add(Button(Root, key, label, x, y, bw, 72f, color, null, 21).gameObject);
        }
        m_Status = MineUI.Txt(Root, "", 20f, H - 84f, W - 220f, 70f, 20, MineUI.Ink, TextAnchor.MiddleLeft, true);
        m_MenuKeys.Add(m_Status.gameObject);
        m_MenuKeys.Add(Button(Root, "CLOSE", "CLOSE", W - 190f, H - 82f, 170f, 66f, MineUI.Red, null, 24).gameObject);
    }

    protected override void Draw()
    {
        bool open = Unlocked;
        foreach (var g in m_PinKeys) if (g) g.SetActive(!open);
        foreach (var g in m_MenuKeys) if (g) g.SetActive(open);
        if (!open) MineUI.Set(m_PinText, m_Typed.Length == 0 ? "ENTER PIN" : new string('*', m_Typed.Length), MineUI.Ink);
        var role = PlayerRole.Local;
        string who = role && role.isMonster ? MonsterKinds.Names[role.Kind] : "A GORILLA";
        int owned = 0;
        for (int k = 1; k < MonsterKinds.Count; k++) if (CaveSave.OwnsMonster(k)) owned++;
        MineUI.Set(m_Status, MineUI.Money(CaveSave.Money) + "   LEVEL " + CaveSave.Level + "   MONSTERS " + owned + "/4\nYOU ARE " + who, MineUI.Ink);
        MineUI.Set(m_Note, Time.time < m_NoteUntil ? m_NoteText : open ? "HOLD Y + B TO CLOSE" : "", Time.time < m_NoteUntil ? m_NoteColor : MineUI.Dim);
    }

    void Update()
    {
        if (m_NoteText.Length > 0 && Time.time > m_NoteUntil)
        {
            m_NoteText = "";
            Redraw();
        }
    }

    void Note(string text, Color color)
    {
        m_NoteText = text;
        m_NoteColor = color;
        m_NoteUntil = Time.time + 3.5f;
    }

    public override void Press(string key)
    {
        if (key.StartsWith("PIN")) PressPin(key.Substring(3));
        else if (Unlocked) PressTool(key);
        Redraw();
    }

    void PressPin(string k)
    {
        if (k == "CLR") m_Typed = "";
        else if (k == "OK")
        {
            if (m_Typed == Pin)
            {
                PlayerPrefs.SetInt(UnlockKey, 1);
                PlayerPrefs.Save();
                Note("UNLOCKED ON THIS HEADSET", MineUI.Good);
            }
            else Note("WRONG PIN", MineUI.Bad);
            m_Typed = "";
        }
        else if (m_Typed.Length < 8) m_Typed += k;
    }

    void PressTool(string key)
    {
        var role = PlayerRole.Local;
        switch (key)
        {
            case "M1K": CaveSave.GiveForTest(1000); Note("+$1,000", MineUI.Good); break;
            case "M10K": CaveSave.GiveForTest(10000); Note("+$10,000", MineUI.Good); break;
            case "M100K": CaveSave.GiveForTest(100000); Note("+$100,000", MineUI.Good); break;
            case "LEVEL": MaxLevel(); Note("MINE LEVEL " + CaveSave.Level, MineUI.Good); break;
            case "GEAR":
                MaxLevel();
                CaveSave.GiveForTest(20000);
                for (int i = 0; i < 8 && CaveSave.Buy(CaveSave.Item.Tool); i++) { }
                for (int i = 0; i < 8 && CaveSave.Buy(CaveSave.Item.Pack); i++) { }
                CaveSave.Buy(CaveSave.Item.Lamp);
                Note("DIAMOND PICKAXE, BIG BACKPACK, LAMP", MineUI.Good);
                break;
            case "MONSTERS":
                MaxLevel();
                CaveSave.GiveForTest(30000);
                for (int k = 1; k < MonsterKinds.Count; k++) CaveSave.BuyMonster(k);
                Note("YOU OWN ALL 4 MONSTERS", MineUI.Good);
                break;
            case "DIAMONDS":
                for (int i = 0; i < 400 && CaveSave.BagCount < CaveSave.Capacity; i++)
                    if (!CaveSave.AddToBag(Ore.Diamond, out _)) break;
                Note("BACKPACK FULL OF DIAMONDS", MineUI.Good);
                break;
            case "BEMON":
                if (role && role.lockedByMode) Note("THE GAME MODE PICKS THE MONSTER", MineUI.Bad);
                else if (role) { role.SetMonster(true); Note("YOU ARE " + MonsterKinds.Names[role.Kind], MineUI.Good); }
                break;
            case "BEGOR":
                if (role && role.lockedByMode) Note("THE GAME MODE PICKS THE MONSTER", MineUI.Bad);
                else if (role) { role.SetMonster(false); Note("YOU ARE A GORILLA", MineUI.Good); }
                break;
            case "NEXTMON":
                if (!role) break;
                for (int i = 1; i <= MonsterKinds.Count; i++)
                {
                    int next = (CaveSave.MonsterKind + i) % MonsterKinds.Count;
                    if (CaveSave.OwnsMonster(next)) { role.Wear(next); break; }
                }
                Note("YOUR MONSTER: " + MonsterKinds.Names[CaveSave.MonsterKind], MineUI.Good);
                break;
            case "MINE": GoMine(); break;
            case "LEAVE": LeaveMine(); break;
            case "SPAWN": GoStart(); break;
            case "RESET":
                if (Time.time < m_ResetArmed)
                {
                    CaveSave.ResetForTest();
                    m_ResetArmed = 0f;
                    Note("SAVE RESET", MineUI.Bad);
                }
                else
                {
                    m_ResetArmed = Time.time + 3f;
                    Note("PRESS RESET AGAIN TO WIPE THE SAVE", MineUI.Amber);
                }
                break;
            case "LOCK":
                PlayerPrefs.SetInt(UnlockKey, 0);
                PlayerPrefs.Save();
                Note("LOCKED", MineUI.Dim);
                break;
            case "CLOSE": Toggle(); break;
        }
    }

    static void MaxLevel()
    {
        CaveSave.GiveForTest(30000);
        for (int i = 0; i < 8 && CaveSave.Level < CaveSave.MaxLevel; i++)
            if (!CaveSave.Buy(CaveSave.Item.Level)) break;
    }

    // ------------------------------------------------------------------ moving you
    static CaveWorld World => CaveWorld.Instance ? CaveWorld.Instance : FindAnyObjectByType<CaveWorld>(FindObjectsInactive.Include);

    static void Move(Vector3 headTo)
    {
        var loco = FindAnyObjectByType<ApeLocomotion>();
        if (!loco) return;
        Vector3 offset = loco.head.position - loco.transform.position;     // keep your real-world spot in the rig
        offset.y = 0f;
        loco.Teleport(headTo - offset);
    }

    void GoMine()
    {
        var w = World;
        if (!w || !w.arrive)
        {
            Note("NO MINE HERE: GO TO THE BIG FOREST", MineUI.Bad);
            return;
        }
        w.SetInside(true);
        Move(w.arrive.position);
        Toggle();
    }

    void LeaveMine()
    {
        var w = World;
        CavePortal exit = null;
        foreach (var p in FindObjectsByType<CavePortal>(FindObjectsInactive.Include))
            if (!p.intoCave && p.destination) exit = p;
        if (!w || !exit)
        {
            Note("NO MINE HERE", MineUI.Bad);
            return;
        }
        w.SetInside(false);
        Move(exit.destination.position);
        Toggle();
    }

    void GoStart()
    {
        if (!s_Watcher || !s_Watcher.hasSpawn)
        {
            Note("DON'T KNOW WHERE YOU STARTED", MineUI.Bad);
            return;
        }
        var w = World;
        if (w && w.Inside) w.SetInside(false);
        Move(s_Watcher.spawn);
        Toggle();
    }
}
