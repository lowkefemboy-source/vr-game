using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The in-game computer: poke the keys with your pointer finger. Pages (tabs across the top of the screen):
/// join a room by code or a public room, your name, fur colour, turning, the room's game mode, monster or
/// gorilla, and the map. Settings are saved.
/// </summary>
public class GorillaComputer : MonoBehaviour
{
    public TextMesh screen;

    enum Page { Room, Name, Color, Turn, Mode, Monster, Map }

    static readonly string[] PageNames = { "ROOM", "NAME", "COLOR", "TURN", "MODE", "MONSTER", "MAP" };
    static readonly string[] Maps = { "GorillaTest", "GorillaForest", "GorillaBigForest" };
    static readonly string[] MapNames = { "SCHOOL", "FOREST", "BIG FOREST" };
    static readonly string[] ModeHelp = { "PICK YOUR OWN SIDE", "RIPPED GORILLAS TURN", "ONE MONSTER, 3 MINUTES", "WHO IS IT?" };
    const string Bright = "#8CFF9A", Dim = "#2C7040", Note = "#FFB050";

    Page m_Page;
    string m_Code = "", m_Name = "", m_Status = "OFFLINE", m_Note = "";
    int m_Channel, m_Map, m_ModePick = -1;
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
                if (digit && key[0] >= '1' && key[0] <= '4') m_ModePick = key[0] - '1';
                else if (key == "ENTER" && m_ModePick >= 0)
                {
                    if (GameState.Instance)
                    {
                        GameState.Instance.RPC_SetMode((byte)m_ModePick);
                        m_Note = "STARTING " + GameState.ModeNames[m_ModePick];
                    }
                    else m_Note = "JOIN A ROOM FIRST";
                }
                break;
            case Page.Monster:
                if (PlayerRole.Local && PlayerRole.Local.lockedByMode) m_Note = "THE GAME MODE PICKS THE MONSTER";
                else if (PlayerRole.Local && (key == "OPT1" || key == "OPT2")) PlayerRole.Local.SetMonster(key == "OPT1");
                break;
            case Page.Map:
                if (key == "OPT1") m_Map = 0;
                else if (key == "OPT2") m_Map = 1;
                else if (key == "OPT3") m_Map = 2;
                else if (key == "ENTER" && Maps[m_Map] != SceneManager.GetActiveScene().name)
                {
                    if (GorillaNetwork.Instance) GorillaNetwork.Instance.ChangeMap(Maps[m_Map]);   // same room, new map
                    else SceneManager.LoadScene(Maps[m_Map]);
                }
                break;
        }
        PlayerPrefs.Save();
    }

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
        if (changed || ((m_Page == Page.Mode || m_Page == Page.Room) && Time.time >= m_NextRedraw))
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
                sb.Append("ROOM MODE: ").Append(RoomMode()).Append("\n\n");
                for (int i = 0; i < GameState.ModeNames.Length; i++)
                {
                    string line = (i + 1) + " " + GameState.ModeNames[i] + " - " + ModeHelp[i];
                    sb.Append(i == m_ModePick ? Col(Bright, "> " + line) : "  " + line).Append('\n');
                }
                sb.Append("PRESS 1-4, THEN ENTER");
                break;
            case Page.Monster:
                bool m = PlayerRole.Local && PlayerRole.Local.isMonster;
                sb.Append("YOU ARE: ").Append(m ? "THE MONSTER" : "A GORILLA").Append("\n\n");
                if (PlayerRole.Local && PlayerRole.Local.lockedByMode) sb.Append("THE GAME MODE PICKS\nWHO IS THE MONSTER.");
                else sb.Append("ONLY THE MONSTER CAN RIP,\nCRUSH, PUNCH OR CHOP.\nOPTION 1: BE THE MONSTER\nOPTION 2: BE A GORILLA");
                break;
            default:
                sb.Append("MAP: ").Append(MapNames[m_Map]).Append("\n\n");
                for (int i = 0; i < MapNames.Length; i++)
                    sb.Append(i == m_Map ? Col(Bright, "OPTION " + (i + 1) + ": " + MapNames[i]) : "OPTION " + (i + 1) + ": " + MapNames[i]).Append('\n');
                sb.Append("PRESS ENTER TO GO THERE\n\n").Append(Col(Dim, "GORE SOUNDS: ICYSOAP (ITCH.IO)"));
                break;
        }
        if (m_Note.Length > 0) sb.Append('\n').Append(Col(Note, m_Note));
        screen.text = sb.ToString();
    }
}
