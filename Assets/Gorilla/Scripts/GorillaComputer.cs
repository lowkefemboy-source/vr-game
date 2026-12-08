using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The in-game computer: poke the keys with your pointer finger. Pages (tabs across the top of the screen):
/// join a room by code or a public room, your name, fur colour, turning, vote for the room's next game mode,
/// monster or gorilla (Casual only: the other modes pick the monster), and vote for the next map (on your own,
/// out of a room, it just takes you there). Settings are saved.
/// </summary>
public class GorillaComputer : MonoBehaviour
{
    public TextMesh screen;

    enum Page { Room, Name, Color, Turn, Mode, Monster, Map }

    static readonly string[] PageNames = { "ROOM", "NAME", "COLOR", "TURN", "MODE", "MONSTER", "MAP" };
    static string[] Maps => GameState.Maps;
    static string[] MapNames => GameState.MapNames;
    static readonly string[] ModeHelp = { "PICK YOUR OWN SIDE", "RIPPED GORILLAS TURN", "ONE MONSTER, 3 MINUTES", "WHO IS IT?" };
    const string Bright = "#8CFF9A", Dim = "#2C7040", Note = "#FFB050";

    Page m_Page;
    string m_Code = "", m_Name = "", m_Status = "OFFLINE", m_Note = "";
    int m_Channel, m_Map;
    readonly int[] m_Rgb = new int[3];
    AudioSource m_Click;
    float m_NextRedraw;

    void Start()
    {
        m_Rgb[0] = PlayerPrefs.GetInt("furR", 4);
        m_Rgb[1] = PlayerPrefs.GetInt("furG", 3);
        m_Rgb[2] = PlayerPrefs.GetInt("furB", 2);
        m_Code = PlayerPrefs.GetString("roomCode", "");
        m_Name = NetPlayer.LocalName;
        m_Map = System.Array.IndexOf(Maps, SceneManager.GetActiveScene().name);
        if (m_Map < 0) m_Map = 0;
        ApplyColor();
        m_Click = gameObject.AddComponent<AudioSource>();
        m_Click.spatialBlend = 1f;
        m_Click.maxDistance = 6f;
        Redraw();
    }

    public void Press(string key, Vector3 where)
    {
        m_Click.pitch = Random.Range(1.6f, 2.0f);
        m_Click.PlayOneShot(HorrorAudio.Tick, 0.35f);
        int page = System.Array.IndexOf(PageNames, key);
        if (page >= 0)
        {
            m_Page = (Page)page;
            m_Note = "";
        }
        else PageKey(key);
        Redraw();
    }

    void PageKey(string key)
    {
        bool digit = key.Length == 1 && char.IsDigit(key[0]);
        bool character = key.Length == 1;
        m_Note = "";
        switch (m_Page)
        {
            case Page.Room:
                if (key == "DEL" && m_Code.Length > 0) m_Code = m_Code.Substring(0, m_Code.Length - 1);
                else if (character && m_Code.Length < 10) m_Code += key;
                else if (key == "ENTER" && m_Code.Length > 0) Join(m_Code);
                else if (key == "OPT1") Join(null);
                else if (key == "OPT2" && GorillaNetwork.Instance) GorillaNetwork.Instance.Leave();
                PlayerPrefs.SetString("roomCode", m_Code);
                break;
            case Page.Name:
                if (key == "DEL" && m_Name.Length > 0) m_Name = m_Name.Substring(0, m_Name.Length - 1);
                else if (character && m_Name.Length < 12) m_Name += key;
                else if (key == "ENTER" && m_Name.Length > 0)
                {
                    NetPlayer.LocalName = m_Name;
                    m_Note = "SAVED";
                }
                break;
            case Page.Color:
                if (key == "OPT1") m_Channel = 0;
                else if (key == "OPT2") m_Channel = 1;
                else if (key == "OPT3") m_Channel = 2;
                else if (digit)
                {
                    m_Rgb[m_Channel] = key[0] - '0';
                    ApplyColor();
                }
                break;
            case Page.Turn:
                if (key == "OPT1") ApeTurn.CurrentMode = ApeTurn.Mode.Snap;
                else if (key == "OPT2") ApeTurn.CurrentMode = ApeTurn.Mode.Smooth;
                else if (key == "OPT3") ApeTurn.CurrentMode = ApeTurn.Mode.Off;
                else if (digit) ApeTurn.Speed = key[0] - '0';
                break;
            case Page.Mode:
                if (digit && key[0] >= '1' && key[0] <= '4')
                {
                    if (InRoom) GameState.Instance.RPC_Vote(false, (byte)(key[0] - '1'));
                    else m_Note = "JOIN A ROOM TO VOTE";
                }
                break;
            case Page.Monster:
                if (PlayerRole.Local && key == "OPT3")                       // next monster you own
                {
                    int k = CaveSave.MonsterKind;
                    for (int i = 1; i <= MonsterKinds.Count; i++)
                    {
                        int next = (k + i) % MonsterKinds.Count;
                        if (CaveSave.OwnsMonster(next)) { PlayerRole.Local.Wear(next); break; }
                    }
                    if (CaveSave.MonsterKind == k) m_Note = "BUY MORE MONSTERS IN THE MINE'S MONSTER LAB";
                }
                else if (PlayerRole.Local && PlayerRole.Local.lockedByMode) m_Note = "THE GAME MODE PICKS THE MONSTER";
                else if (PlayerRole.Local && (key == "OPT1" || key == "OPT2")) PlayerRole.Local.SetMonster(key == "OPT1");
                break;
            case Page.Map:
                int pick = key == "OPT1" ? 0 : key == "OPT2" ? 1 : key == "OPT3" ? 2 : -1;
                if (InRoom)
                {
                    if (pick >= 0) GameState.Instance.RPC_Vote(true, (byte)pick);   // the room votes; nobody leaves alone
                }
                else if (pick >= 0) m_Map = pick;
                else if (key == "ENTER" && Maps[m_Map] != SceneManager.GetActiveScene().name) SceneManager.LoadScene(Maps[m_Map]);
                break;
        }
        PlayerPrefs.Save();
    }

    static bool InRoom => GameState.Instance && GameState.Instance.Object && GameState.Instance.Object.IsValid;

    void Join(string code)
    {
        if (GorillaNetwork.Instance) GorillaNetwork.Instance.Join(code);
        else m_Status = "NO NETWORK";
    }

    void ApplyColor()
    {
        PlayerPrefs.SetInt("furR", m_Rgb[0]);
        PlayerPrefs.SetInt("furG", m_Rgb[1]);
        PlayerPrefs.SetInt("furB", m_Rgb[2]);
        var fur = PlayerRole.Local ? PlayerRole.Local.GetComponent<ApeFurColor>() : FindAnyObjectByType<ApeFurColor>();
        if (fur) fur.SetFurColor09(m_Rgb[0], m_Rgb[1], m_Rgb[2]);
    }

    // The room status and the round clock change on their own: keep the screen up to date.
    void Update()
    {
        string status = GorillaNetwork.Instance ? GorillaNetwork.Instance.Status : m_Status;
        bool changed = status != m_Status;
        m_Status = status;
        if (changed || ((m_Page == Page.Mode || m_Page == Page.Room || m_Page == Page.Map) && Time.time >= m_NextRedraw))
        {
            m_NextRedraw = Time.time + 1f;
            Redraw();
        }
    }

    static string Col(string color, string text) => "<color=" + color + ">" + text + "</color>";

    static string RoomMode()
    {
        var gs = GameState.Instance;
        if (!gs) return "-";
        string s = GameState.ModeNames[(int)gs.CurrentMode];
        if (gs.CurrentPhase == GameState.Phase.Ended) return s + " (" + gs.Banner + ")";
        if (gs.CurrentMode == GameState.Mode.Hunt || gs.CurrentMode == GameState.Mode.Shapeshifter)
        {
            int t = Mathf.CeilToInt(gs.SecondsLeft);
            s += "  " + t / 60 + ":" + (t % 60).ToString("00");
        }
        return s;
    }

    // "VOTE ENDS IN 12s" or "NEXT: BIG FOREST HUNT"
    static void VoteHeader(StringBuilder sb)
    {
        var gs = GameState.Instance;
        if (!InRoom) { sb.Append('\n'); return; }
        if (gs.Voting) sb.Append(Col(Note, "VOTE ENDS IN " + Mathf.CeilToInt(gs.VoteSecondsLeft) + "s"));
        else if (gs.HasNext) sb.Append(Col(Note, "NEXT: " + gs.NextText));
        else sb.Append("FIRST VOTE STARTS A 20s VOTE");
        sb.Append('\n').Append('\n');
    }

    // one choice with its votes; yours is lit up
    static string VoteRow(bool map, int i, string label)
    {
        var gs = GameState.Instance;
        if (!InRoom) return "  " + label;
        var me = gs.Runner.LocalPlayer;
        int mine = map ? gs.MapVoteOf(me) : gs.ModeVoteOf(me);
        int n = gs.Count(map, i);
        string text = label + (n > 0 ? "  [" + n + "]" : "");
        return i == mine ? Col(Bright, "> " + text) : "  " + text;
    }

    void Redraw()
    {
        if (!screen) return;
        var sb = new StringBuilder();
        for (int i = 0; i < PageNames.Length; i++)
            sb.Append(Col(i == (int)m_Page ? Bright : Dim, PageNames[i])).Append(i < PageNames.Length - 1 ? " " : "\n");
        sb.Append('\n');
        switch (m_Page)
        {
            case Page.Room:
                sb.Append("ROOM CODE: ").Append(m_Code.Length > 0 ? m_Code : "_").Append('\n');
                sb.Append("STATUS: ").Append(m_Status).Append('\n');
                sb.Append("MODE: ").Append(RoomMode()).Append("\n\n");
                sb.Append("TYPE A CODE, PRESS ENTER\nOPTION 1: JOIN PUBLIC\nOPTION 2: LEAVE");
                break;
            case Page.Name:
                sb.Append("YOUR NAME: ").Append(m_Name).Append("_\n\n");
                sb.Append("TYPE A NAME, PRESS ENTER.\nTHE OTHERS SEE IT\nABOVE YOUR HEAD.");
                break;
            case Page.Color:
                string[] n = { "RED", "GREEN", "BLUE" };
                for (int i = 0; i < 3; i++)
                    sb.Append(i == m_Channel ? Col(Bright, "> " + n[i] + ": " + m_Rgb[i]) : "  " + n[i] + ": " + m_Rgb[i]).Append('\n');
                sb.Append("\nOPTION 1/2/3 PICKS A COLOR,\nNUMBERS 0-9 SET IT.");
                break;
            case Page.Turn:
                sb.Append("TURN: ").Append(ApeTurn.CurrentMode.ToString().ToUpper()).Append("   SPEED: ").Append(ApeTurn.Speed);
                sb.Append("\n\nRIGHT STICK TURNS YOU.\nOPTION 1: SNAP\nOPTION 2: SMOOTH\nOPTION 3: NONE\nNUMBERS 0-9: SPEED");
                break;
            case Page.Mode:
                sb.Append("ROOM MODE: ").Append(RoomMode()).Append('\n');
                VoteHeader(sb);
                for (int i = 0; i < GameState.ModeNames.Length; i++)
                    sb.Append(VoteRow(false, i, (i + 1) + " " + GameState.ModeNames[i] + " - " + ModeHelp[i])).Append('\n');
                sb.Append(InRoom ? "PRESS 1-4 TO VOTE" : "JOIN A ROOM TO VOTE");
                break;
            case Page.Monster:
                bool m = PlayerRole.Local && PlayerRole.Local.isMonster;
                int kind = PlayerRole.Local ? PlayerRole.Local.Kind : 0;
                sb.Append("YOU ARE: ").Append(m ? MonsterKinds.Names[kind] : "A GORILLA").Append("\n");
                sb.Append("YOUR MONSTER: ").Append(MonsterKinds.Names[CaveSave.MonsterKind]).Append(" (").Append(MonsterKinds.Weapons[CaveSave.MonsterKind]).Append(")\n\n");
                if (PlayerRole.Local && PlayerRole.Local.lockedByMode) sb.Append("THE GAME MODE PICKS\nWHO IS THE MONSTER.\n");
                else sb.Append("OPTION 1: BE THE MONSTER\nOPTION 2: BE A GORILLA\n");
                sb.Append("OPTION 3: NEXT MONSTER YOU OWN");
                break;
            default:
                if (InRoom)
                {
                    sb.Append("MAP: ").Append(MapNames[Mathf.Max(0, GameState.MapIndex(SceneManager.GetActiveScene().name))]).Append('\n');
                    VoteHeader(sb);
                    for (int i = 0; i < MapNames.Length; i++)
                        sb.Append(VoteRow(true, i, "OPTION " + (i + 1) + ": " + MapNames[i])).Append('\n');
                    sb.Append("PRESS AN OPTION TO VOTE").Append('\n');
                }
                else
                {
                    sb.Append("MAP: ").Append(MapNames[m_Map]).Append('\n').Append('\n');
                    for (int i = 0; i < MapNames.Length; i++)
                        sb.Append(i == m_Map ? Col(Bright, "OPTION " + (i + 1) + ": " + MapNames[i]) : "OPTION " + (i + 1) + ": " + MapNames[i]).Append('\n');
                    sb.Append("PRESS ENTER TO GO THERE").Append('\n');
                }
                sb.Append('\n').Append(Col(Dim, "GORE SOUNDS: ICYSOAP (ITCH.IO)"));
                break;
        }
        if (m_Note.Length > 0) sb.Append('\n').Append(Col(Note, m_Note));
        screen.text = sb.ToString();
    }
}
