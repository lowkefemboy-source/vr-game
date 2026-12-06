using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The in-game computer: poke the keys to join a room by code or a public room, change your fur colour,
/// pick snap/smooth turning, become the monster, or travel to another map. Settings are saved.
/// </summary>
public class GorillaComputer : MonoBehaviour
{
    public TextMesh screen;

    enum Page { Room, Color, Turn, Monster, Map }

    static readonly string[] Maps = { "GorillaTest", "GorillaForest" };
    static readonly string[] MapNames = { "SCHOOL", "FOREST" };

    Page m_Page;
    string m_Code = "";
    string m_Status = "OFFLINE";
    int m_Channel, m_Map;
    readonly int[] m_Rgb = new int[3];
    AudioSource m_Click;

    void Start()
    {
        m_Rgb[0] = PlayerPrefs.GetInt("furR", 4);
        m_Rgb[1] = PlayerPrefs.GetInt("furG", 3);
        m_Rgb[2] = PlayerPrefs.GetInt("furB", 2);
        m_Code = PlayerPrefs.GetString("roomCode", "");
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
        switch (key)
        {
            case "ROOM": m_Page = Page.Room; break;
            case "COLOR": m_Page = Page.Color; break;
            case "TURN": m_Page = Page.Turn; break;
            case "MONSTER": m_Page = Page.Monster; break;
            case "MAP": m_Page = Page.Map; break;
            default: PageKey(key); break;
        }
        Redraw();
    }

    void PageKey(string key)
    {
        bool digit = key.Length == 1 && char.IsDigit(key[0]);
        switch (m_Page)
        {
            case Page.Room:
                if (key == "DEL" && m_Code.Length > 0) m_Code = m_Code.Substring(0, m_Code.Length - 1);
                else if (key.Length == 1 && m_Code.Length < 10) m_Code += key;
                else if (key == "ENTER" && m_Code.Length > 0) Join(m_Code);
                else if (key == "OPT1") Join(null);
                else if (key == "OPT2" && GorillaNetwork.Instance) GorillaNetwork.Instance.Leave();
                PlayerPrefs.SetString("roomCode", m_Code);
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
            case Page.Monster:
                if (PlayerRole.Local && (key == "OPT1" || key == "OPT2")) PlayerRole.Local.SetMonster(key == "OPT1");
                break;
            case Page.Map:
                if (key == "OPT1") m_Map = 0;
                else if (key == "OPT2") m_Map = 1;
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

    // The room status changes on its own (connecting, players joining): keep the screen up to date.
    void Update()
    {
        string status = GorillaNetwork.Instance ? GorillaNetwork.Instance.Status : m_Status;
        if (status == m_Status) return;
        m_Status = status;
        if (m_Page == Page.Room) Redraw();
    }

    void ApplyColor()
    {
        PlayerPrefs.SetInt("furR", m_Rgb[0]);
        PlayerPrefs.SetInt("furG", m_Rgb[1]);
        PlayerPrefs.SetInt("furB", m_Rgb[2]);
        var fur = PlayerRole.Local ? PlayerRole.Local.GetComponent<ApeFurColor>() : FindAnyObjectByType<ApeFurColor>();
        if (fur) fur.SetFurColor09(m_Rgb[0], m_Rgb[1], m_Rgb[2]);
    }

    void Redraw()
    {
        if (!screen) return;
        string body;
        switch (m_Page)
        {
            case Page.Room:
                body = "ROOM CODE: " + (m_Code.Length > 0 ? m_Code : "_") + "\nSTATUS: " + m_Status +
                       "\n\nTYPE A CODE, PRESS ENTER\nTO JOIN THAT ROOM.\nOPTION 1: JOIN PUBLIC\nOPTION 2: LEAVE";
                break;
            case Page.Color:
                string[] n = { "RED", "GREEN", "BLUE" };
                body = "";
                for (int i = 0; i < 3; i++) body += (i == m_Channel ? "> " : "  ") + n[i] + ": " + m_Rgb[i] + "\n";
                body += "\nOPTION 1/2/3 PICKS A COLOR,\nNUMBERS 0-9 SET IT.";
                break;
            case Page.Turn:
                body = "TURN: " + ApeTurn.CurrentMode.ToString().ToUpper() + "   SPEED: " + ApeTurn.Speed +
                       "\n\nRIGHT STICK TURNS YOU.\nOPTION 1: SNAP\nOPTION 2: SMOOTH\nOPTION 3: NONE\nNUMBERS 0-9: SPEED";
                break;
            case Page.Monster:
                bool m = PlayerRole.Local && PlayerRole.Local.isMonster;
                body = "YOU ARE: " + (m ? "THE MONSTER" : "A GORILLA") +
                       "\n\nONLY THE MONSTER CAN RIP,\nCRUSH, PUNCH OR CHOP.\nOPTION 1: BE THE MONSTER\nOPTION 2: BE A GORILLA";
                break;
            default:
                body = "MAP: " + MapNames[m_Map] + "\n\nOPTION 1: SCHOOL\nOPTION 2: FOREST\nPRESS ENTER TO GO THERE\n\nGORE SOUNDS: ICYSOAP (ITCH.IO)";
                break;
        }
        screen.text = "== " + m_Page.ToString().ToUpper() + " ==\n" + body;
    }
}
