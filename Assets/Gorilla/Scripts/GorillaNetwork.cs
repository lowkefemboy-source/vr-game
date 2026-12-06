using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Multiplayer rooms (Photon Fusion, shared mode) for the computer: join a room by code, or a public room.
/// Rooms belong to a map; changing map takes you to the same room code in the new map.
/// One of these lives across scene loads.
/// </summary>
public class GorillaNetwork : MonoBehaviour
{
    public NetworkObject playerPrefab;
    public NetworkObject gameStatePrefab;
    public int maxPlayers = 10;

    public static GorillaNetwork Instance { get; private set; }
    public string Status { get; private set; } = "OFFLINE";

    NetworkRunner m_Runner;
    string m_Code;                // the room you're in (null = public)
    bool m_Busy, m_InRoom, m_Rejoin;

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
            Status = (m_Code == null ? "PUBLIC" : "ROOM " + m_Code) + "  " + n + "/" + maxPlayers + " PLAYERS";
        }
        else
        {
            m_InRoom = false;
            Status = "DISCONNECTED";
        }
    }

    /// <summary>Join the room with this code (made if nobody is in it), or a public room when code is null.</summary>
    public void Join(string code) => _ = JoinAsync(code);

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
        Join(m_Code);
    }

    async Task JoinAsync(string code)
    {
        if (m_Busy) return;
        m_Busy = true;
        await LeaveAsync();
        m_Code = code;
        Status = "CONNECTING...";
        var go = new GameObject("Network Runner");
        DontDestroyOnLoad(go);
        m_Runner = go.AddComponent<NetworkRunner>();
        m_Runner.ProvideInput = false;
        var spawner = go.AddComponent<NetPlayerSpawner>();
        spawner.prefab = playerPrefab;
        spawner.gameState = gameStatePrefab;
        int map = SceneManager.GetActiveScene().buildIndex;
        StartGameResult result = await m_Runner.StartGame(new StartGameArgs
        {
            GameMode = GameMode.Shared,
            SessionName = code == null ? null : "ROOM_" + code + "_" + map,
            IsVisible = code == null,
            PlayerCount = maxPlayers,
            SessionProperties = new Dictionary<string, SessionProperty> { ["map"] = map },
        });
        m_InRoom = result.Ok;
        if (!result.Ok)
        {
            Status = "FAILED: " + result.ShutdownReason.ToString().ToUpper();
            Debug.LogWarning("[GorillaNetwork] could not join: " + result.ShutdownReason + " " + result.ErrorMessage);
            if (m_Runner) Destroy(m_Runner.gameObject);
            m_Runner = null;
        }
        m_Busy = false;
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

    public void PlayerJoined(PlayerRef player)
    {
        if (player != Runner.LocalPlayer) return;
        if (prefab) Runner.Spawn(prefab, Vector3.zero, Quaternion.identity, player);
        // the first one in the room starts the game mode keeper (it moves on if they leave)
        if (gameState && Runner.IsSharedModeMasterClient && !GameState.Instance) Runner.Spawn(gameState);
    }
}
