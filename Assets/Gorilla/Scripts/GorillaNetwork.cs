using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Multiplayer rooms (Photon Fusion, shared mode) for the computer: join a room by code, or a public room.
/// Rooms belong to a map; when the room votes for another map everyone moves to the same room in the new map
/// (a public room gets a shared name there and stays public). One of these lives across scene loads.
/// </summary>
public class GorillaNetwork : MonoBehaviour
{
    public NetworkObject playerPrefab;
    public NetworkObject gameStatePrefab;
    [Tooltip("The mine's shared rules (only spawned in a map that has a mine).")]
    public NetworkObject caveNetPrefab;
    public int maxPlayers = 10;

    public static GorillaNetwork Instance { get; private set; }
    public string Status { get; private set; } = "OFFLINE";

    NetworkRunner m_Runner;
    string m_Code;                // the room you're in (null = public)
    bool m_Busy, m_InRoom, m_Rejoin;
    bool m_Open;                  // a room with a code that strangers can still find (a public room that moved map)
    static GameState.Mode s_PendingMode;
    static float s_PendingUntil;

    /// <summary>The code of the room you're in (null in a public room you found yourself).</summary>
    public string RoomCode => m_Code;
    /// <summary>Strangers can find this room (public).</summary>
    public bool IsPublic => m_Code == null || m_Open;

    /// <summary>The room voted for a mode and moved here for it: the room's new game keeper starts it (once).</summary>
    public static bool TakePendingMode(out GameState.Mode mode)
    {
        mode = s_PendingMode;
        if (Time.realtimeSinceStartup > s_PendingUntil) return false;
        s_PendingUntil = 0f;
        return true;
    }

    void Awake()
    {
        if (Instance && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Instance = null;
    }

    void Update()
    {
        if (!m_InRoom || m_Busy) return;
        if (m_Runner && m_Runner.IsRunning)
        {
            int n = m_Runner.SessionInfo != null ? m_Runner.SessionInfo.PlayerCount : 1;
            Status = (m_Code == null || m_Open ? "PUBLIC" : "ROOM " + m_Code) + "  " + n + "/" + maxPlayers + " PLAYERS";
        }
        else
        {
            m_InRoom = false;
            Status = "DISCONNECTED";
        }
    }

    /// <summary>Join the room with this code (made if nobody is in it), or a public room when code is null.</summary>
    public void Join(string code)
    {
        m_Open = false;
        s_PendingUntil = 0f;
        _ = JoinAsync(code, code != null);
    }

    /// <summary>The room voted for another map: go there and into the same room (everyone in it does the same).</summary>
    public void MoveTo(string scene, string code, bool open, GameState.Mode mode)
    {
        s_PendingMode = mode;
        s_PendingUntil = Time.realtimeSinceStartup + 60f;
        _ = MoveAsync(scene, code, open);
    }

    async Task MoveAsync(string scene, string code, bool open)
    {
        await Task.Delay(700);                 // let the "move" message reach everyone before anyone leaves
        m_Code = code;
        m_Open = open;
        m_Rejoin = true;
        await LeaveAsync();
        SceneManager.LoadScene(scene);
    }

    public void Leave()
    {
        m_Rejoin = false;
        _ = LeaveAsync();
        Status = "OFFLINE";
    }

    /// <summary>Go to another map, and back into the same room there.</summary>
    public void ChangeMap(string scene) => _ = ChangeMapAsync(scene);

    async Task ChangeMapAsync(string scene)
    {
        m_Rejoin = m_InRoom;
        await LeaveAsync();
        SceneManager.LoadScene(scene);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!m_Rejoin) return;
        m_Rejoin = false;
        _ = JoinAsync(m_Code, false);
    }

    /// <summary>Join a room. follow: a room code you typed may already be open in another map (your friends are
    /// there): if it isn't open here, look in the other maps and go to theirs.</summary>
    async Task JoinAsync(string code, bool follow)
    {
        if (m_Busy) return;
        m_Busy = true;
        await LeaveAsync();
        m_Code = code;
        Status = "CONNECTING...";
        int map = SceneManager.GetActiveScene().buildIndex;
        if (code != null && follow && !await TryRoom(code, map, false, true))
        {
            for (int m = 0; m < SceneManager.sceneCountInBuildSettings; m++)
            {
                if (m == map || !await TryRoom(code, m, false, false)) continue;
                await LeaveAsync();                                         // found it: go to that map, then join there
                m_Code = code;
                m_Rejoin = true;
                m_Busy = false;
                Status = "GOING TO YOUR FRIENDS' MAP...";
                SceneManager.LoadScene(m);
                return;
            }
            await TryRoom(code, map, true, true);                             // nobody has it yet: make it here
        }
        else if (!m_InRoom) await TryRoom(code, map, true, true);
        m_Busy = false;
    }

    /// <summary>One try at a room. create = make it if nobody's in it; spawn = put your player in (off when only looking).</summary>
    async Task<bool> TryRoom(string code, int map, bool create, bool spawn)
    {
        var go = new GameObject("Network Runner");
        DontDestroyOnLoad(go);
        m_Runner = go.AddComponent<NetworkRunner>();
        m_Runner.ProvideInput = false;
        if (spawn)
        {
            var spawner = go.AddComponent<NetPlayerSpawner>();
            spawner.prefab = playerPrefab;
            spawner.gameState = gameStatePrefab;
            spawner.caveNet = caveNetPrefab;
        }
        StartGameResult result = await m_Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = code == null ? null : "ROOM_" + code + "_" + map,
            IsVisible = code == null || m_Open,
            PlayerCount = maxPlayers,
            SessionProperties = new Dictionary<string, SessionProperty> { ["map"] = map },
            EnableClientSessionCreation = create,
        });
        m_InRoom = result.Ok;
        if (!result.Ok)
        {
            if (create)
            {
                Status = "FAILED: " + result.ShutdownReason.ToString().ToUpper();
                Debug.LogWarning("[GorillaNetwork] could not join: " + result.ShutdownReason + " " + result.ErrorMessage);
            }
            if (m_Runner) Destroy(m_Runner.gameObject);
            m_Runner = null;
        }
        return result.Ok;
    }

    async Task LeaveAsync()
    {
        m_InRoom = false;
        if (!m_Runner) return;
        var runner = m_Runner;
        m_Runner = null;
        await runner.Shutdown();
    }
}

/// <summary>Spawns your own player when you join a room.</summary>
public class NetPlayerSpawner : SimulationBehaviour, IPlayerJoined
{
    public NetworkObject prefab;
    public NetworkObject gameState;
    public NetworkObject caveNet;

    public void PlayerJoined(PlayerRef player)
    {
        if (player != Runner.LocalPlayer) return;
        if (prefab) Runner.Spawn(prefab, Vector3.zero, Quaternion.identity, player);
        // the first one in the room starts the game mode keeper (it moves on if they leave), and the mine's
        if (gameState && Runner.IsSharedModeMasterClient && !GameState.Instance) Runner.Spawn(gameState);
        if (caveNet && Runner.IsSharedModeMasterClient && CaveWorld.Instance && !CaveNet.Instance) Runner.Spawn(caveNet);
    }
}
